using Microsoft.EntityFrameworkCore;
using MixPay.Payments.Api.Configuration;
using MixPay.Payments.Api.Data;
using MixPay.Payments.Api.Models;

namespace MixPay.Payments.Api.Services;

public interface ITokenCatalogService
{
    Task<IReadOnlyList<TokenCatalogDto>> ListAsync(int? blockchainId, bool? stablecoinOnly, CancellationToken ct = default);
    Task<TokenCatalogDto?> GetAsync(Guid tokenId, CancellationToken ct = default);
}

public class TokenCatalogService : ITokenCatalogService
{
    private readonly MixPayDbContext _db;
    private readonly TokenCatalogOptions _opts;

    public TokenCatalogService(MixPayDbContext db, Microsoft.Extensions.Options.IOptions<TokenCatalogOptions> opts)
    {
        _db = db;
        _opts = opts.Value;
    }

    public async Task<IReadOnlyList<TokenCatalogDto>> ListAsync(int? blockchainId, bool? stablecoinOnly, CancellationToken ct = default)
    {
        var q = _db.Set<TokenEntity>().AsNoTracking()
            .Include(t => t.Blockchain)
            .Include(t => t.Images)
            .Where(t => t.ListingStatus == "listed");

        if (blockchainId.HasValue) q = q.Where(t => t.BlockchainId == blockchainId);
        if (stablecoinOnly == true) q = q.Where(t => t.IsStablecoin);

        var rows = await q.OrderBy(t => t.Symbol).ToListAsync(ct);
        return rows.Select(Map).ToList();
    }

    public async Task<TokenCatalogDto?> GetAsync(Guid tokenId, CancellationToken ct = default)
    {
        var row = await _db.Set<TokenEntity>().AsNoTracking()
            .Include(t => t.Blockchain)
            .Include(t => t.Images)
            .Include(t => t.PriceSnapshots.OrderByDescending(p => p.CapturedAt).Take(1))
            .FirstOrDefaultAsync(t => t.Id == tokenId, ct);
        return row is null ? null : Map(row);
    }

    private TokenCatalogDto Map(TokenEntity t)
    {
        var price = t.PriceSnapshots.OrderByDescending(p => p.CapturedAt).FirstOrDefault()?.Price;
        return new TokenCatalogDto(
            t.Id, t.Symbol, t.Name,
            new BlockchainDto(t.Blockchain.Id, t.Blockchain.Name, t.Blockchain.ShortName, t.Blockchain.LogoUrl, t.Blockchain.BrandColorHex),
            t.ContractAddress, t.Decimals, t.IsStablecoin, t.RiskTier, t.ListingStatus,
            t.PrimaryLogoUrl ?? $"{_opts.CdnBaseUrl}/tokens/{t.Symbol.ToLower()}/{_opts.DefaultImageVariant}.png",
            t.Images.Select(i => new TokenImageDto(i.Variant, i.Url, i.Width, i.Height, i.IsPrimary)).ToList(),
            price?.ToString("F6"));
    }
}
