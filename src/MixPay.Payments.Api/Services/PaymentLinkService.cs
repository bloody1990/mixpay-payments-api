using Microsoft.EntityFrameworkCore;
using MixPay.Payments.Api.Data;
using MixPay.Payments.Api.Models;

namespace MixPay.Payments.Api.Services;

public interface IPaymentLinkService
{
    Task<PaymentLinkDto> CreateAsync(Guid clientId, CreatePaymentLinkRequest request, CancellationToken ct = default);
    Task<PaymentLinkDto?> GetAsync(Guid linkId, CancellationToken ct = default);
    Task<IReadOnlyList<PaymentLinkDto>> ListAsync(Guid clientId, CancellationToken ct = default);
}

public class PaymentLinkService : IPaymentLinkService
{
    private readonly MixPayDbContext _db;
    private readonly IConfiguration _config;

    public PaymentLinkService(MixPayDbContext db, IConfiguration config)
    {
        _db = db;
        _config = config;
    }

    public async Task<PaymentLinkDto> CreateAsync(Guid clientId, CreatePaymentLinkRequest request, CancellationToken ct = default)
    {
        var id = Guid.NewGuid();
        var expiresAt = DateTime.UtcNow.AddMinutes(request.ExpiresInMinutes);
        var baseUrl = _config["MixPay:CheckoutBaseUrl"] ?? "https://pay.mixpay.io";
        var checkoutUrl = $"{baseUrl.TrimEnd('/')}/checkout/{id}";

        var entity = new PaymentLinkEntity
        {
            Id = id,
            ClientId = clientId,
            Amount = request.Amount,
            Currency = request.Currency,
            Status = "pending",
            ExpiresAt = expiresAt,
            CheckoutUrl = checkoutUrl,
            MetadataJson = request.Metadata is null ? null : System.Text.Json.JsonSerializer.Serialize(request.Metadata),
            CreatedAt = DateTime.UtcNow,
        };

        _db.PaymentLinks.Add(entity);
        await _db.SaveChangesAsync(ct);

        return ToDto(entity, request.Metadata);
    }

    public async Task<PaymentLinkDto?> GetAsync(Guid linkId, CancellationToken ct = default)
    {
        var entity = await _db.PaymentLinks.AsNoTracking().FirstOrDefaultAsync(p => p.Id == linkId, ct);
        return entity is null ? null : ToDto(entity, ParseMeta(entity.MetadataJson));
    }

    public async Task<IReadOnlyList<PaymentLinkDto>> ListAsync(Guid clientId, CancellationToken ct = default)
    {
        var rows = await _db.PaymentLinks.AsNoTracking()
            .Where(p => p.ClientId == clientId)
            .OrderByDescending(p => p.CreatedAt)
            .ToListAsync(ct);
        return rows.Select(r => ToDto(r, ParseMeta(r.MetadataJson))).ToList();
    }

    private static Dictionary<string, string>? ParseMeta(string? json) =>
        json is null ? null : System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(json);

    private static PaymentLinkDto ToDto(PaymentLinkEntity e, Dictionary<string, string>? meta) =>
        new(e.Id, e.ClientId.ToString(), e.Amount, e.Currency, e.Status, e.ExpiresAt, e.CheckoutUrl, meta);
}
