using Microsoft.EntityFrameworkCore;
using MixPay.Payments.Api.Data;

namespace MixPay.Payments.Api.Services;

public interface IInternalOpsService
{
    Task<TransferEntity?> GetTransferAsync(Guid transferId, CancellationToken ct = default);
    Task<IReadOnlyList<TransferEntity>> ListTransfersForClientAsync(Guid clientId, int take, CancellationToken ct = default);
    Task<PaymentLinkEntity?> GetPaymentLinkInternalAsync(Guid linkId, CancellationToken ct = default);
}

public class InternalOpsService : IInternalOpsService
{
    private readonly MixPayDbContext _db;

    public InternalOpsService(MixPayDbContext db) => _db = db;

    public Task<TransferEntity?> GetTransferAsync(Guid transferId, CancellationToken ct = default) =>
        _db.Transfers.AsNoTracking().FirstOrDefaultAsync(t => t.Id == transferId, ct);

    public Task<IReadOnlyList<TransferEntity>> ListTransfersForClientAsync(Guid clientId, int take, CancellationToken ct = default) =>
        _db.Transfers.AsNoTracking().Where(t => t.ClientId == clientId)
            .OrderByDescending(t => t.CreatedAt).Take(take).ToListAsync(ct)
            .ContinueWith(t => (IReadOnlyList<TransferEntity>)t.Result);

    public Task<PaymentLinkEntity?> GetPaymentLinkInternalAsync(Guid linkId, CancellationToken ct = default) =>
        _db.PaymentLinks.AsNoTracking().FirstOrDefaultAsync(p => p.Id == linkId, ct);
}

/// <summary>
/// Reconciliation report — raw SQL kept for finance (mixed ORM/SQL pattern).
/// </summary>
public interface IReconciliationService
{
    Task<IReadOnlyList<UnsettledTransferRow>> UnsettledTransfersAsync(CancellationToken ct = default);
}

public record UnsettledTransferRow(Guid TransferId, Guid ClientId, string Status, DateTime CreatedAt);

public class ReconciliationService : IReconciliationService
{
    private readonly MixPayDbContext _db;
    public ReconciliationService(MixPayDbContext db) => _db = db;

    public async Task<IReadOnlyList<UnsettledTransferRow>> UnsettledTransfersAsync(CancellationToken ct = default)
    {
        var sql = @"
            SELECT Id AS TransferId, ClientId, Status, CreatedAt
            FROM Transfers WHERE Status IN ('queued','submitted') AND CreatedAt < DATEADD(hour, -2, SYSUTCDATETIME())";
        return await _db.Database.SqlQueryRaw<UnsettledTransferRow>(sql).ToListAsync(ct);
    }
}
