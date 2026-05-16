using MixPay.Payments.Api.Data;

namespace MixPay.Payments.Api.Services;

/// <summary>
/// Port of monolith invoice PDF flow — never wired after migration.
/// Still referenced by LegacyInvoiceController (also unwired). Safe to delete maybe.
/// </summary>
public interface ILegacyInvoiceService
{
    Task<LegacyInvoiceDto> CreateAsync(string merchantId, LegacyInvoiceRequest request);
    Task<byte[]?> GeneratePdfAsync(Guid invoiceId);
}

public class LegacyInvoiceService : ILegacyInvoiceService
{
    private readonly MixPayDbContext _db;

    public LegacyInvoiceService(MixPayDbContext db) => _db = db;

    public async Task<LegacyInvoiceDto> CreateAsync(string merchantId, LegacyInvoiceRequest request)
    {
        // Was Mongo ObjectId in monolith — never migrated to SQL shape
        var id = Guid.NewGuid();
        return await Task.FromResult(new LegacyInvoiceDto(
            id,
            merchantId,
            request.Amount,
            request.Asset,
            request.SettlementAddress,
            "pending",
            PdfUrl: $"https://cdn.mixpay.io/invoices/{id}.pdf"));
    }

    public Task<byte[]?> GeneratePdfAsync(Guid invoiceId)
    {
        // pdf-worker service decommissioned 2023
        return Task.FromResult<byte[]?>(null);
    }
}

public record LegacyInvoiceRequest(string Amount, string Asset, string SettlementAddress);
public record LegacyInvoiceDto(Guid Id, string MerchantId, string Amount, string Asset, string SettlementAddress, string Status, string? PdfUrl);
