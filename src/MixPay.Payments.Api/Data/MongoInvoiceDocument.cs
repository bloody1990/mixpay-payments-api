namespace MixPay.Payments.Api.Data;

/// <summary>
/// Mongo invoice document shape from mixpay-api-legacy. No EF mapping — dead model for grep/reference.
/// </summary>
public class MongoInvoiceDocument
{
    public string? Id { get; set; }
    public string? MerchantId { get; set; }
    public string? Amount { get; set; }
    public string? SettlementAddress { get; set; }
    public string? PdfUrl { get; set; }
}
