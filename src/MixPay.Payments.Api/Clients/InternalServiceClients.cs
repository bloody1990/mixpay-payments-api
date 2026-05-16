namespace MixPay.Payments.Api.Clients;

public interface ILedgerClient
{
    Task PostSettlementEntryAsync(Guid clientId, Guid transferId, decimal amount, CancellationToken ct = default);
}

public class LedgerClient : ILedgerClient
{
    private readonly HttpClient _http;
    private readonly IConfiguration _config;

    public LedgerClient(HttpClient http, IConfiguration config) { _http = http; _config = config; }

    public async Task PostSettlementEntryAsync(Guid clientId, Guid transferId, decimal amount, CancellationToken ct = default)
    {
        var baseUrl = _config["Services:Ledger"] ?? "http://localhost:5600";
        var accountResp = await _http.GetAsync($"{baseUrl}/internal/v1/accounts/by-client/{clientId}", ct);
        if (!accountResp.IsSuccessStatusCode) return;
        var doc = await accountResp.Content.ReadFromJsonAsync<AccountRef>(cancellationToken: ct);
        if (doc is null) return;
        await _http.PostAsJsonAsync($"{baseUrl}/internal/v1/entries", new
        {
            accountId = doc.Id,
            entryType = "settlement",
            amount,
            transferId,
            reference = "payments-api",
        }, ct);
    }

    private record AccountRef(Guid Id);
}

public interface INotificationsClient
{
    Task DispatchAsync(string clientId, string eventType, object payload, CancellationToken ct = default);
}

public class NotificationsClient : INotificationsClient
{
    private readonly HttpClient _http;
    private readonly IConfiguration _config;

    public NotificationsClient(HttpClient http, IConfiguration config) { _http = http; _config = config; }

    public async Task DispatchAsync(string clientId, string eventType, object payload, CancellationToken ct = default)
    {
        var baseUrl = _config["Services:Notifications"] ?? "http://localhost:5700";
        using var msg = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/internal/v1/webhooks/dispatch")
        {
            Content = JsonContent.Create(new { clientId, eventType, payload })
        };
        msg.Headers.Add("X-MixPay-Service-Key", _config["MixPay:ServiceKey"]);
        await _http.SendAsync(msg, ct);
    }
}

public interface IComplianceClient
{
    Task OpenCaseIfHighRiskAsync(Guid clientId, string caseType, CancellationToken ct = default);
}

public class ComplianceClient : IComplianceClient
{
    private readonly HttpClient _http;
    private readonly IConfiguration _config;

    public ComplianceClient(HttpClient http, IConfiguration config) { _http = http; _config = config; }

    public async Task OpenCaseIfHighRiskAsync(Guid clientId, string caseType, CancellationToken ct = default)
    {
        var baseUrl = _config["Services:Compliance"] ?? "http://localhost:5800";
        await _http.PostAsJsonAsync($"{baseUrl}/internal/v1/cases", new
        {
            client_id = clientId.ToString(),
            case_type = caseType,
        }, ct);
    }
}

public interface IPricingClient
{
    Task<decimal?> GetLatestUsdPriceAsync(Guid tokenId, CancellationToken ct = default);
    Task IngestSnapshotAsync(string tokenId, string source, decimal priceUsd, CancellationToken ct = default);
}

public class PricingClient : IPricingClient
{
    private readonly HttpClient _http;
    private readonly IConfiguration _config;

    public PricingClient(HttpClient http, IConfiguration config) { _http = http; _config = config; }

    public async Task<decimal?> GetLatestUsdPriceAsync(Guid tokenId, CancellationToken ct = default)
    {
        var baseUrl = _config["Services:Pricing"] ?? "http://localhost:5900";
        var resp = await _http.GetAsync($"{baseUrl}/internal/v1/prices/latest?tokenId={tokenId}", ct);
        if (!resp.IsSuccessStatusCode) return null;
        var doc = await resp.Content.ReadFromJsonAsync<PriceDoc>(cancellationToken: ct);
        return doc?.PriceUsd is double d ? (decimal)d : null;
    }

    public async Task IngestSnapshotAsync(string tokenId, string source, decimal priceUsd, CancellationToken ct = default)
    {
        var baseUrl = _config["Services:Pricing"] ?? "http://localhost:5900";
        await _http.PostAsJsonAsync($"{baseUrl}/internal/v1/prices/ingest", new
        {
            tokenId,
            source,
            priceUsd = (double)priceUsd,
        }, ct);
    }

    private record PriceDoc(double PriceUsd);
}

public interface IOnchainResolutionClient
{
    Task<OnchainResolveResult?> TryResolveExecutionAsync(
        Guid transferId,
        string? txHash,
        string? fromAddress,
        string toAddress,
        string amount,
        string asset,
        string? network,
        CancellationToken ct = default);
}

public sealed class OnchainResolveResult
{
    public string? TxHash { get; init; }
    public string Status { get; init; } = "pending";
    public bool ReceiptVerified { get; init; }
    public int Confirmations { get; init; }
}

public class OnchainResolutionClient : IOnchainResolutionClient
{
    private readonly HttpClient _http;
    private readonly IConfiguration _config;

    public OnchainResolutionClient(HttpClient http, IConfiguration config)
    {
        _http = http;
        _config = config;
    }

    public async Task<OnchainResolveResult?> TryResolveExecutionAsync(
        Guid transferId,
        string? txHash,
        string? fromAddress,
        string toAddress,
        string amount,
        string asset,
        string? network,
        CancellationToken ct = default)
    {
        var baseUrl = _config["Services:OnchainResolution"] ?? "http://localhost:6000";
        using var msg = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl.TrimEnd('/')}/internal/v1/resolve")
        {
            Content = JsonContent.Create(new
            {
                transfer_id = transferId.ToString(),
                chain_id = 1,
                network = string.IsNullOrEmpty(network) ? "ethereum" : network,
                tx_hash = txHash,
                from_address = fromAddress,
                to_address = toAddress,
                amount,
                asset,
            })
        };
        msg.Headers.Add("X-MixPay-Service-Key", _config["MixPay:ServiceKey"]);
        var resp = await _http.SendAsync(msg, ct);
        if (!resp.IsSuccessStatusCode) return null;
        var doc = await resp.Content.ReadFromJsonAsync<ResolveDoc>(cancellationToken: ct);
        if (doc is null) return null;
        return new OnchainResolveResult
        {
            TxHash = doc.TxHash,
            Status = doc.Status ?? "pending",
            ReceiptVerified = doc.ReceiptVerified,
            Confirmations = doc.Confirmations,
        };
    }

    private sealed record ResolveDoc(string? TxHash, string? Status, bool ReceiptVerified, int Confirmations);
}
