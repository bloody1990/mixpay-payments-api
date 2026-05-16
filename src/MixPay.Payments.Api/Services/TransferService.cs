using Microsoft.EntityFrameworkCore;
using MixPay.Payments.Api.Infrastructure.Messaging;
using MixPay.Payments.Api.Infrastructure.Telemetry;
using MixPay.Payments.Api.Caching;
using MixPay.Payments.Api.Clients;
using MixPay.Payments.Api.Data;
using MixPay.Payments.Api.Models;

namespace MixPay.Payments.Api.Services;

public interface ITransferService
{
    Task<TransferDto> InitiateAsync(Guid clientId, string requestId, CreateTransferRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<ConnectionDto>> ListConnectionsAsync(Guid clientId, CancellationToken ct = default);
    Task<TransferDto?> RetryAsync(Guid transferId, CancellationToken ct = default);
    Task OnConnectorStatusAsync(Guid transferId, string status, string? externalRef, CancellationToken ct = default);
}

public class TransferService : ITransferService
{
    private readonly MixPayDbContext _db;
    private readonly IExchangeClient _exchange;
    private readonly IWalletClient _wallet;
    private readonly IDataExportsClient _exports;
    private readonly ILedgerClient _ledger;
    private readonly INotificationsClient _notifications;
    private readonly IComplianceClient _compliance;
    private readonly IPricingClient _pricing;
    private readonly IMixPayEventBus _bus;
    private readonly IOnchainResolutionClient _onchain;
    private readonly ICacheService _cache;
    private readonly IMixPayTelemetry _telemetry;

    public TransferService(
        MixPayDbContext db,
        IExchangeClient exchange,
        IWalletClient wallet,
        IDataExportsClient exports,
        ILedgerClient ledger,
        INotificationsClient notifications,
        IComplianceClient compliance,
        IPricingClient pricing,
        IMixPayEventBus bus,
        IOnchainResolutionClient onchain,
        ICacheService cache,
        IMixPayTelemetry telemetry)
    {
        _db = db;
        _exchange = exchange;
        _wallet = wallet;
        _exports = exports;
        _ledger = ledger;
        _notifications = notifications;
        _compliance = compliance;
        _pricing = pricing;
        _bus = bus;
        _onchain = onchain;
        _cache = cache;
        _telemetry = telemetry;
    }

    public async Task<IReadOnlyList<ConnectionDto>> ListConnectionsAsync(Guid clientId, CancellationToken ct = default)
    {
        var cacheKey = $"connections:{clientId}";
        var cached = await _cache.GetAsync<List<ConnectionDto>>(cacheKey, ct);
        if (cached is not null) return cached;

        var rows = await _db.Connections.AsNoTracking()
            .Where(c => c.ClientId == clientId)
            .Select(c => new ConnectionDto(c.Id, c.Type, c.Provider, c.Label, c.Active))
            .ToListAsync(ct);

        await _cache.SetAsync(cacheKey, rows, TimeSpan.FromMinutes(5), ct);
        return rows;
    }

    public async Task<TransferDto> InitiateAsync(Guid clientId, string requestId, CreateTransferRequest request, CancellationToken ct = default)
    {
        var transferId = Guid.NewGuid();
        var entity = new TransferEntity
        {
            Id = transferId,
            ClientId = clientId,
            SourceType = request.SourceType,
            SourceId = request.SourceId,
            DestinationAddress = request.DestinationAddress,
            Amount = request.Amount,
            Asset = request.Asset,
            Network = request.Network,
            Status = "queued",
            CreatedAt = DateTime.UtcNow,
        };

        _db.Transfers.Add(entity);
        await _db.SaveChangesAsync(ct);

        await _bus.PublishAsync(MixPayTopics.Transfers, new MixPayEvent(
            "transfer.queued", clientId.ToString(), new { transferId }, requestId), ct);

        var result = await RouteTransferAsync(clientId, requestId, transferId, request, ct);

        entity.Status = result.Status;
        entity.ExternalRef = result.ExternalRef;
        await _db.SaveChangesAsync(ct);

        await FinalizeTransferAsync(clientId, requestId, transferId, request, result, ct);
        return result;
    }

    public async Task OnConnectorStatusAsync(Guid transferId, string status, string? externalRef, CancellationToken ct = default)
    {
        var entity = await _db.Transfers.FirstOrDefaultAsync(t => t.Id == transferId, ct);
        if (entity is null) return;

        entity.Status = status;
        entity.ExternalRef = externalRef ?? entity.ExternalRef;
        await _db.SaveChangesAsync(ct);

        var request = new CreateTransferRequest(
            entity.SourceType, entity.SourceId, entity.DestinationAddress,
            entity.Amount, entity.Asset, entity.Network);
        var dto = new TransferDto(transferId, status, externalRef, null);
        await FinalizeTransferAsync(entity.ClientId, Guid.NewGuid().ToString(), transferId, request, dto, ct);
    }

    public async Task<TransferDto?> RetryAsync(Guid transferId, CancellationToken ct = default)
    {
        var entity = await _db.Transfers.FirstOrDefaultAsync(t => t.Id == transferId, ct);
        if (entity is null || entity.Status != "failed") return null;

        var request = new CreateTransferRequest(
            entity.SourceType, entity.SourceId, entity.DestinationAddress,
            entity.Amount, entity.Asset, entity.Network);

        var result = await RouteTransferAsync(entity.ClientId, Guid.NewGuid().ToString(), transferId, request, ct);
        entity.Status = result.Status;
        entity.ExternalRef = result.ExternalRef;
        await _db.SaveChangesAsync(ct);
        await FinalizeTransferAsync(entity.ClientId, Guid.NewGuid().ToString(), transferId, request, result, ct);
        return result;
    }

    private async Task FinalizeTransferAsync(
        Guid clientId, string requestId, Guid transferId, CreateTransferRequest request,
        TransferDto result, CancellationToken ct)
    {
        await _cache.RemoveAsync($"connections:{clientId}", ct);

        var auditPayload = new { transferId, result.Status, request.Asset, request.Amount };
        _ = _exports.LogAuditAsync(requestId, clientId.ToString(), "transfer.initiated", auditPayload);

        await _bus.PublishAsync(MixPayTopics.Transfers, new MixPayEvent(
            "transfer.routed", clientId.ToString(), auditPayload, requestId), ct);
        await _bus.PublishAsync(MixPayTopics.Audit, new MixPayEvent(
            "audit.transfer", clientId.ToString(), auditPayload, requestId), ct);

        _ = _notifications.DispatchAsync(clientId.ToString(), "transfer.updated",
            new { transferId, result.Status, request.Asset }, ct);

        if (result.Status == "submitted" && string.IsNullOrEmpty(result.ExternalRef))
        {
            var resolved = await _onchain.TryResolveExecutionAsync(
                transferId, null, null, request.DestinationAddress, request.Amount, request.Asset ?? "ETH", request.Network, ct);
            if (resolved?.TxHash is not null)
            {
                var newStatus = resolved.ReceiptVerified ? "completed" : "submitted";
                await _db.Transfers.Where(t => t.Id == transferId)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(t => t.ExternalRef, resolved.TxHash)
                        .SetProperty(t => t.Status, newStatus), ct);
                result = new TransferDto(transferId, newStatus, resolved.TxHash, null);
            }
        }

        if (result.Status is "completed" or "submitted")
        {
            var settleAmt = decimal.TryParse(request.Amount, out var parsed) ? parsed : 0m;
            _ = _ledger.PostSettlementEntryAsync(clientId, transferId, settleAmt, ct);
            _ = _pricing.IngestSnapshotAsync(request.Asset, "transfer-settlement", 1m, ct);
            await _bus.PublishAsync(MixPayTopics.Transfers, new MixPayEvent(
                "transfer.completed", clientId.ToString(),
                new { transferId, result.Status, result.ExternalRef }, requestId), ct);
        }
        else if (result.Status == "failed")
        {
            _ = _compliance.OpenCaseIfHighRiskAsync(clientId, "failed_transfer", ct);
            await _bus.PublishAsync(MixPayTopics.Transfers, new MixPayEvent(
                "transfer.failed", clientId.ToString(),
                new { transferId, result.Message }, requestId), ct);
        }

        if (decimal.TryParse(request.Amount, out var amt) && amt >= 50_000m)
            _ = _compliance.OpenCaseIfHighRiskAsync(clientId, "large_transfer", ct);
    }

    private async Task<TransferDto> RouteTransferAsync(
        Guid clientId, string requestId, Guid transferId, CreateTransferRequest request, CancellationToken ct)
    {
        var connection = await _db.Connections.AsNoTracking()
            .Where(c => c.Id == request.SourceId && c.ClientId == clientId)
            .Select(c => new { c.Type, c.Provider })
            .FirstOrDefaultAsync(ct);

        if (connection is null)
            return new TransferDto(transferId, "failed", null, "Connection not found");

        var provider = connection.Provider.ToLowerInvariant();
        var started = DateTime.UtcNow;
        using var span = _telemetry.StartSpan("transfer.route", ("mixpay.provider", provider), ("mixpay.client_id", clientId.ToString()));

        _ = _pricing.GetLatestUsdPriceAsync(Guid.Empty, ct);

        TransferDto result;
        if (connection.Type is "wallet" or "custody")
            result = await _wallet.SubmitTransferAsync(requestId, clientId.ToString(), transferId, request, provider);
        else
            result = await _exchange.SubmitExchangeTransferAsync(provider, requestId, clientId.ToString(), transferId, request);

        _telemetry.RecordTransfer(provider, result.Status, DateTime.UtcNow - started);
        return result;
    }
}
