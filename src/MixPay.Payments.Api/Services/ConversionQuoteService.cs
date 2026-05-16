using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MixPay.Payments.Api.Clients;
using MixPay.Payments.Api.Configuration;
using MixPay.Payments.Api.Infrastructure.Messaging;
using MixPay.Payments.Api.Caching;
using MixPay.Payments.Api.Data;
using MixPay.Payments.Api.Models;

namespace MixPay.Payments.Api.Services;

public interface IConversionQuoteService
{
    Task<ConversionQuoteDto?> CreateQuoteAsync(Guid clientId, CreateConversionQuoteRequest request, CancellationToken ct = default);
    Task<ConversionQuoteDto?> AcceptQuoteAsync(Guid clientId, Guid quoteId, CancellationToken ct = default);
    Task<ClientConversionConfigDto?> GetConfigAsync(Guid clientId, CancellationToken ct = default);
    Task<ClientConversionConfigDto> PatchConfigAsync(Guid clientId, PatchConversionConfigRequest patch, CancellationToken ct = default);
    Task<IReadOnlyList<SupportedTokenDto>> ListSupportedTokensAsync(Guid clientId, CancellationToken ct = default);
    Task<IReadOnlyList<PayerTokenDto>> ListPayerTokensAsync(Guid clientId, CancellationToken ct = default);
}

public class ConversionQuoteService : IConversionQuoteService
{
    private readonly MixPayDbContext _db;
    private readonly ITokenCatalogService _catalog;
    private readonly IFeeCalculationService _fees;
    private readonly IPricingClient _pricing;
    private readonly IMixPayEventBus _bus;
    private readonly ICacheService _cache;
    private readonly ConversionEngineOptions _opts;

    public ConversionQuoteService(
        MixPayDbContext db,
        ITokenCatalogService catalog,
        IFeeCalculationService fees,
        IPricingClient pricing,
        IMixPayEventBus bus,
        ICacheService cache,
        Microsoft.Extensions.Options.IOptions<ConversionEngineOptions> opts)
    {
        _db = db;
        _catalog = catalog;
        _fees = fees;
        _pricing = pricing;
        _bus = bus;
        _cache = cache;
        _opts = opts.Value;
    }

    public async Task<ConversionQuoteDto?> CreateQuoteAsync(Guid clientId, CreateConversionQuoteRequest request, CancellationToken ct = default)
    {
        var config = await _db.Set<ClientConversionConfigEntity>().AsNoTracking()
            .FirstOrDefaultAsync(c => c.ClientId == clientId, ct);

        var from = await _catalog.GetAsync(request.FromTokenId, ct);
        var to = await _catalog.GetAsync(request.ToTokenId, ct);
        if (from is null || to is null) return null;

        // Merchant must support settlement token
        var supported = await _db.Set<ClientSupportedTokenEntity>().AsNoTracking()
            .AnyAsync(s => s.ClientId == clientId && s.TokenId == request.ToTokenId && s.Enabled, ct);
        if (!supported) return null;

        // Payer token must be in accepted list (or same token = no conversion)
        if (request.FromTokenId != request.ToTokenId)
        {
            var payerOk = await _db.Set<PayerAcceptedTokenEntity>().AsNoTracking()
                .AnyAsync(p => p.ClientId == clientId && p.TokenId == request.FromTokenId && p.Enabled, ct);
            if (!payerOk) return null;
        }

        if (from.Blockchain.Id != to.Blockchain.Id && config?.AllowCrossChainConversion != true)
            return null;

        var rate = await ResolveRateAsync(request.FromTokenId, request.ToTokenId, ct);
        var liveFrom = await _pricing.GetLatestUsdPriceAsync(request.FromTokenId, ct);
        if (!decimal.TryParse(request.FromAmount, out var fromAmt)) return null;
        var toAmt = fromAmt * rate;
        var notionalUsd = fromAmt * (decimal.TryParse(from.LatestPriceUsd, out var fp) ? fp : 1m);
        var feeBreakdown = await _fees.CalculateAsync(clientId, request.FromTokenId, notionalUsd, "conversion", ct);

        var route = await _db.Set<ConversionRouteEntity>().AsNoTracking()
            .Where(r => r.FromTokenId == request.FromTokenId && r.ToTokenId == request.ToTokenId && r.Active)
            .OrderBy(r => r.EstimatedDurationSec)
            .FirstOrDefaultAsync(ct);

        var ttl = config?.QuoteTtlSeconds ?? _opts.DefaultQuoteTtlSeconds;
        var quote = new ConversionQuoteEntity
        {
            Id = Guid.NewGuid(),
            ClientId = clientId,
            PaymentLinkId = request.PaymentLinkId,
            FromTokenId = request.FromTokenId,
            ToTokenId = request.ToTokenId,
            FromAmount = request.FromAmount,
            ToAmount = toAmt.ToString("F8"),
            ExchangeRate = rate,
            SlippageBps = config?.MaxSlippageBps ?? _opts.DefaultSlippageBps,
            RouteId = route?.Id,
            FeeTotalUsd = decimal.Parse(feeBreakdown.TotalFeeUsd),
            FeeBreakdownJson = JsonSerializer.Serialize(feeBreakdown),
            Status = "open",
            ExpiresAt = DateTime.UtcNow.AddSeconds(ttl),
            CreatedAt = DateTime.UtcNow,
        };

        _db.Set<ConversionQuoteEntity>().Add(quote);
        await _db.SaveChangesAsync(ct);

        await _bus.PublishAsync(MixPayTopics.Conversion, new MixPayEvent(
            "conversion.quote_created", clientId.ToString(),
            new { quoteId = quote.Id, request.FromTokenId, request.ToTokenId, liveFrom }, null), ct);

        return MapQuote(quote, from, to, feeBreakdown, route);
    }

    public async Task<ConversionQuoteDto?> AcceptQuoteAsync(Guid clientId, Guid quoteId, CancellationToken ct = default)
    {
        var quote = await _db.Set<ConversionQuoteEntity>().FirstOrDefaultAsync(q => q.Id == quoteId && q.ClientId == clientId, ct);
        if (quote is null || quote.Status != "open" || quote.ExpiresAt < DateTime.UtcNow) return null;

        quote.Status = "accepted";
        await _db.SaveChangesAsync(ct);

        await _bus.PublishAsync(MixPayTopics.Conversion, new MixPayEvent(
            "conversion.quote_accepted", clientId.ToString(), new { quoteId }, null), ct);

        var from = await _catalog.GetAsync(quote.FromTokenId, ct);
        var to = await _catalog.GetAsync(quote.ToTokenId, ct);
        var fees = JsonSerializer.Deserialize<FeeBreakdownDto>(quote.FeeBreakdownJson ?? "{}");
        return MapQuote(quote, from!, to!, fees!, null);
    }

    public async Task<ClientConversionConfigDto?> GetConfigAsync(Guid clientId, CancellationToken ct = default)
    {
        var c = await _db.Set<ClientConversionConfigEntity>().AsNoTracking().FirstOrDefaultAsync(x => x.ClientId == clientId, ct);
        return c is null ? null : MapConfig(c);
    }

    public async Task<ClientConversionConfigDto> PatchConfigAsync(Guid clientId, PatchConversionConfigRequest patch, CancellationToken ct = default)
    {
        var c = await _db.Set<ClientConversionConfigEntity>().FirstOrDefaultAsync(x => x.ClientId == clientId, ct)
            ?? new ClientConversionConfigEntity { ClientId = clientId };

        if (patch.AutoConvertEnabled.HasValue) c.AutoConvertEnabled = patch.AutoConvertEnabled.Value;
        if (patch.DefaultSettlementTokenId.HasValue) c.DefaultSettlementTokenId = patch.DefaultSettlementTokenId;
        if (patch.MaxSlippageBps.HasValue) c.MaxSlippageBps = patch.MaxSlippageBps.Value;
        if (patch.QuoteTtlSeconds.HasValue) c.QuoteTtlSeconds = patch.QuoteTtlSeconds.Value;
        if (patch.AllowCrossChainConversion.HasValue) c.AllowCrossChainConversion = patch.AllowCrossChainConversion.Value;

        if (_db.Entry(c).State == EntityState.Detached)
            _db.Set<ClientConversionConfigEntity>().Add(c);
        await _db.SaveChangesAsync(ct);
        await _cache.RemoveAsync($"conversion-config:{clientId}", ct);
        return MapConfig(c);
    }

    public async Task<IReadOnlyList<SupportedTokenDto>> ListSupportedTokensAsync(Guid clientId, CancellationToken ct = default)
    {
        var rows = await _db.Set<ClientSupportedTokenEntity>().AsNoTracking()
            .Include(s => s.Token).ThenInclude(t => t.Blockchain)
            .Include(s => s.Token).ThenInclude(t => t.Images)
            .Where(s => s.ClientId == clientId)
            .OrderBy(s => s.DisplayOrder)
            .ToListAsync(ct);

        var catalog = new TokenCatalogService(_db, Microsoft.Extensions.Options.Options.Create(new TokenCatalogOptions()));
        return rows.Select(s => new SupportedTokenDto(
            s.TokenId, s.Token.Symbol, s.SettlementMode, s.DisplayOrder, s.Enabled,
            catalog.GetAsync(s.TokenId, ct).Result!)).ToList();
    }

    public async Task<IReadOnlyList<PayerTokenDto>> ListPayerTokensAsync(Guid clientId, CancellationToken ct = default)
    {
        var rows = await _db.Set<PayerAcceptedTokenEntity>().AsNoTracking()
            .Include(p => p.Token).ThenInclude(t => t.Blockchain)
            .Where(p => p.ClientId == clientId && p.Enabled)
            .ToListAsync(ct);

        var catalog = new TokenCatalogService(_db, Microsoft.Extensions.Options.Options.Create(new TokenCatalogOptions()));
        return rows.Select(p => new PayerTokenDto(
            p.TokenId, p.Token.Symbol, p.SourceType, p.SourceProvider,
            catalog.GetAsync(p.TokenId, ct).Result!)).ToList();
    }

    private async Task<decimal> ResolveRateAsync(Guid fromId, Guid toId, CancellationToken ct)
    {
        if (fromId == toId) return 1m;
        var cacheKey = $"rate:{fromId}:{toId}";
        var cached = await _cache.GetAsync<decimal>(cacheKey, ct);
        if (cached != default) return cached;

        var fromPrice = await _db.Set<TokenPriceSnapshotEntity>().AsNoTracking()
            .Where(p => p.TokenId == fromId).OrderByDescending(p => p.CapturedAt).Select(p => p.Price).FirstOrDefaultAsync(ct);
        var toPrice = await _db.Set<TokenPriceSnapshotEntity>().AsNoTracking()
            .Where(p => p.TokenId == toId).OrderByDescending(p => p.CapturedAt).Select(p => p.Price).FirstOrDefaultAsync(ct);
        var rate = toPrice == 0 ? 1m : fromPrice / toPrice;
        await _cache.SetAsync(cacheKey, rate, TimeSpan.FromSeconds(30), ct);
        return rate;
    }

    private static ConversionQuoteDto MapQuote(
        ConversionQuoteEntity q, TokenCatalogDto from, TokenCatalogDto to,
        FeeBreakdownDto fees, ConversionRouteEntity? route) =>
        new(q.Id, from, to, q.FromAmount, q.ToAmount, q.ExchangeRate.ToString("F8"), q.SlippageBps, fees,
            route is null ? null : new ConversionRouteDto(route.RouteType, route.Provider, route.EstimatedDurationSec),
            q.ExpiresAt, q.Status);

    private static ClientConversionConfigDto MapConfig(ClientConversionConfigEntity c) =>
        new(c.AutoConvertEnabled, c.DefaultSettlementTokenId, c.MaxSlippageBps, c.QuoteTtlSeconds,
            c.AllowCrossChainConversion,
            c.PreferredRouteProviders?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
}
