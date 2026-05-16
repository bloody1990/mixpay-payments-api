namespace MixPay.Payments.Api.Models;

public record CreateCheckoutSessionBody(
    Guid Id,
    Guid PaymentLinkId,
    Guid ClientId,
    string PayerAmount,
    string PayerCurrency,
    string Status);

public record PatchCheckoutSessionBody(
    string? Status = null,
    string? SelectedIntegration = null,
    string? IntegrationType = null,
    object? AuthStateJson = null,
    string? ProxyRouteId = null,
    Guid? TransferId = null);

public record ExecuteCheckoutTransferBody(
    Guid TransferId,
    string IntegrationId,
    string Amount,
    string Asset,
    string DestinationAddress);
