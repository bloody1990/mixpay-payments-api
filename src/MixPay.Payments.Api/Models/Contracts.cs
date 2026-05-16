namespace MixPay.Payments.Api.Models;

public record CreatePaymentLinkRequest(
    string Amount,
    string Currency,
    int ExpiresInMinutes = 60,
    Dictionary<string, string>? Metadata = null);

public record PaymentLinkDto(
    Guid Id,
    string ClientId,
    string Amount,
    string Currency,
    string Status,
    DateTime ExpiresAt,
    string CheckoutUrl,
    Dictionary<string, string>? Metadata);

public record CreateTransferRequest(
    string SourceType,
    Guid SourceId,
    string DestinationAddress,
    string Amount,
    string Asset,
    string? Network = null);

public record TransferDto(
    Guid Id,
    string Status,
    string? ExternalRef,
    string? Message);

public record ConnectionDto(
    Guid Id,
    string Type,
    string Provider,
    string Label,
    bool Active);

public record ConnectorCallbackRequest(string Status, string? ExternalRef);
