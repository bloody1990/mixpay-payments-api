namespace MixPay.Payments.Api.Data;

public class CheckoutSessionEntity
{
    public Guid Id { get; set; }
    public Guid PaymentLinkId { get; set; }
    public Guid ClientId { get; set; }
    public string PayerAmount { get; set; } = "";
    public string PayerCurrency { get; set; } = "";
    public string Status { get; set; } = "amount_selected";
    public string? SelectedIntegration { get; set; }
    public string? IntegrationType { get; set; }
    public string? AuthStateJson { get; set; }
    public string? ProxyRouteId { get; set; }
    public Guid? TransferId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public PaymentLinkEntity? PaymentLink { get; set; }
}
