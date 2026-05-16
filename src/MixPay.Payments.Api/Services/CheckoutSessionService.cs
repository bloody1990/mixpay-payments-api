using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MixPay.Payments.Api.Data;

namespace MixPay.Payments.Api.Services;

public interface ICheckoutSessionService
{
    Task<CheckoutSessionDto> CreateAsync(CreateCheckoutSessionRequest request, CancellationToken ct = default);
    Task<CheckoutSessionDto?> GetAsync(Guid sessionId, CancellationToken ct = default);
    Task<CheckoutSessionDto?> PatchAsync(Guid sessionId, PatchCheckoutSessionRequest patch, CancellationToken ct = default);
    Task<Guid?> ExecuteTransferAsync(Guid sessionId, ExecuteCheckoutTransferRequest request, ITransferService transfers, CancellationToken ct = default);
}

public record CreateCheckoutSessionRequest(
    Guid Id,
    Guid PaymentLinkId,
    Guid ClientId,
    string PayerAmount,
    string PayerCurrency,
    string Status);

public record PatchCheckoutSessionRequest(
    string? Status = null,
    string? SelectedIntegration = null,
    string? IntegrationType = null,
    object? AuthStateJson = null,
    string? ProxyRouteId = null,
    Guid? TransferId = null);

public record ExecuteCheckoutTransferRequest(
    Guid TransferId,
    string IntegrationId,
    string Amount,
    string Asset,
    string DestinationAddress);

public record CheckoutSessionDto(
    Guid Id,
    Guid PaymentLinkId,
    Guid ClientId,
    string PayerAmount,
    string PayerCurrency,
    string Status,
    string? SelectedIntegration,
    string? IntegrationType,
    object? AuthState,
    string? ProxyRouteId,
    Guid? TransferId);

public class CheckoutSessionService : ICheckoutSessionService
{
    private readonly MixPayDbContext _db;

    public CheckoutSessionService(MixPayDbContext db) => _db = db;

    public async Task<CheckoutSessionDto> CreateAsync(CreateCheckoutSessionRequest request, CancellationToken ct = default)
    {
        var entity = new CheckoutSessionEntity
        {
            Id = request.Id,
            PaymentLinkId = request.PaymentLinkId,
            ClientId = request.ClientId,
            PayerAmount = request.PayerAmount,
            PayerCurrency = request.PayerCurrency,
            Status = request.Status,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };
        _db.Set<CheckoutSessionEntity>().Add(entity);
        await _db.SaveChangesAsync(ct);
        return ToDto(entity);
    }

    public async Task<CheckoutSessionDto?> GetAsync(Guid sessionId, CancellationToken ct = default)
    {
        var entity = await _db.Set<CheckoutSessionEntity>().AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == sessionId, ct);
        return entity is null ? null : ToDto(entity);
    }

    public async Task<CheckoutSessionDto?> PatchAsync(Guid sessionId, PatchCheckoutSessionRequest patch, CancellationToken ct = default)
    {
        var entity = await _db.Set<CheckoutSessionEntity>().FirstOrDefaultAsync(s => s.Id == sessionId, ct);
        if (entity is null) return null;

        if (patch.Status is not null) entity.Status = patch.Status;
        if (patch.SelectedIntegration is not null) entity.SelectedIntegration = patch.SelectedIntegration;
        if (patch.IntegrationType is not null) entity.IntegrationType = patch.IntegrationType;
        if (patch.AuthStateJson is not null)
            entity.AuthStateJson = JsonSerializer.Serialize(patch.AuthStateJson);
        if (patch.ProxyRouteId is not null) entity.ProxyRouteId = patch.ProxyRouteId;
        if (patch.TransferId is not null) entity.TransferId = patch.TransferId;
        entity.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return ToDto(entity);
    }

    public async Task<Guid?> ExecuteTransferAsync(
        Guid sessionId,
        ExecuteCheckoutTransferRequest request,
        ITransferService transfers,
        CancellationToken ct = default)
    {
        var entity = await _db.Set<CheckoutSessionEntity>().FirstOrDefaultAsync(s => s.Id == sessionId, ct);
        if (entity is null) return null;

        var connection = await _db.Connections.AsNoTracking()
            .Where(c => c.ClientId == entity.ClientId && c.Provider == request.IntegrationId && c.Active)
            .Select(c => new { c.Id, c.Type })
            .FirstOrDefaultAsync(ct);

        if (connection is null)
        {
            entity.Status = "failed";
            entity.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);
            return null;
        }

        var sourceType = connection.Type;
        var result = await transfers.InitiateAsync(
            entity.ClientId,
            Guid.NewGuid().ToString(),
            new Models.CreateTransferRequest(
                sourceType,
                connection.Id,
                request.DestinationAddress,
                request.Amount,
                request.Asset,
                null),
            ct);

        entity.TransferId = result.Id;
        entity.Status = result.Status == "failed" ? "failed" : "confirmed";
        entity.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return result.Id;
    }

    private static CheckoutSessionDto ToDto(CheckoutSessionEntity e)
    {
        object? auth = null;
        if (!string.IsNullOrEmpty(e.AuthStateJson))
            auth = JsonSerializer.Deserialize<object>(e.AuthStateJson);
        return new CheckoutSessionDto(
            e.Id, e.PaymentLinkId, e.ClientId, e.PayerAmount, e.PayerCurrency, e.Status,
            e.SelectedIntegration, e.IntegrationType, auth, e.ProxyRouteId, e.TransferId);
    }
}
