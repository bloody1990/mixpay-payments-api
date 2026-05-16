using System.Text;
using System.Text.Json;
using MixPay.Payments.Api.Models;

namespace MixPay.Payments.Api.Clients;

public interface IExchangeClient
{
    Task<TransferDto> SubmitExchangeTransferAsync(string provider, string requestId, string clientId, Guid transferId, CreateTransferRequest request);
}

public class ExchangeClient : IExchangeClient
{
    private readonly HttpClient _http;
    private readonly IConfiguration _config;

    public ExchangeClient(HttpClient http, IConfiguration config)
    {
        _http = http;
        _config = config;
    }

    public Task<TransferDto> SubmitExchangeTransferAsync(
        string provider, string requestId, string clientId, Guid transferId, CreateTransferRequest request)
    {
        var baseUrl = ResolveExchangeUrl(provider);
        if (baseUrl is null)
            return Task.FromResult(new TransferDto(transferId, "failed", null, $"No connector URL for provider: {provider}"));
        return PostTransferAsync(baseUrl, requestId, clientId, transferId, request);
    }

    private string? ResolveExchangeUrl(string provider)
    {
        var key = $"Exchanges:{provider.ToLowerInvariant()}";
        var url = _config[key];
        if (!string.IsNullOrEmpty(url)) return url;

        return provider.ToLowerInvariant() switch
        {
            "binance" => _config["Services:ExchangeBinance"],
            "coinbase" => _config["Services:ExchangeCoinbase"],
            "kraken" => _config["Services:ExchangeKraken"],
            "okx" => _config["Services:ExchangeOkx"],
            "gemini" => _config["Services:ExchangeGemini"],
            "bitstamp" => _config["Services:ExchangeBitstamp"],
            "bybit" => _config["Services:ExchangeBybit"],
            "kucoin" => _config["Services:ExchangeKucoin"],
            "gateio" => _config["Services:ExchangeGateio"],
            _ => null
        };
    }

    private async Task<TransferDto> PostTransferAsync(
        string baseUrl, string requestId, string clientId, Guid transferId, CreateTransferRequest request)
    {
        var payload = JsonSerializer.Serialize(new
        {
            transferId,
            clientId,
            request.DestinationAddress,
            request.Amount,
            request.Asset,
            request.Network
        });

        using var msg = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl.TrimEnd('/')}/v1/transfers")
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };
        msg.Headers.Add("X-MixPay-Request-Id", requestId);
        msg.Headers.Add("X-MixPay-Client-Id", clientId);
        msg.Headers.Add("X-MixPay-Service-Key", _config["MixPay:ServiceKey"]);

        var response = await _http.SendAsync(msg);
        var body = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
            return new TransferDto(transferId, "failed", null, $"Exchange error: {response.StatusCode}");

        var doc = JsonDocument.Parse(body);
        var status = doc.RootElement.GetProperty("status").GetString() ?? "submitted";
        var externalRef = doc.RootElement.TryGetProperty("externalRef", out var er) ? er.GetString() : null;
        return new TransferDto(transferId, status, externalRef, null);
    }
}

public interface IWalletClient
{
    Task<TransferDto> SubmitTransferAsync(string requestId, string clientId, Guid transferId, CreateTransferRequest request, string provider);
}

public class WalletClient : IWalletClient
{
    private readonly HttpClient _http;
    private readonly IConfiguration _config;

    public WalletClient(HttpClient http, IConfiguration config)
    {
        _http = http;
        _config = config;
    }

    public async Task<TransferDto> SubmitTransferAsync(
        string requestId, string clientId, Guid transferId, CreateTransferRequest request, string provider)
    {
        var baseUrl = ResolveWalletOrCustodyUrl(provider);
        var payload = JsonSerializer.Serialize(new
        {
            transferId,
            clientId,
            walletId = request.SourceId,
            vaultId = request.SourceId,
            portfolioId = request.SourceId,
            request.DestinationAddress,
            destination = request.DestinationAddress,
            request.Amount,
            request.Asset,
            request.Network
        });

        using var msg = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl.TrimEnd('/')}/v1/transfers")
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };
        msg.Headers.Add("X-MixPay-Request-Id", requestId);
        msg.Headers.Add("X-MixPay-Client-Id", clientId);
        msg.Headers.Add("X-MixPay-Service-Key", _config["MixPay:ServiceKey"]);

        var response = await _http.SendAsync(msg);
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
            return new TransferDto(transferId, "failed", null, body);

        var doc = JsonDocument.Parse(body);
        var status = doc.RootElement.GetProperty("status").GetString() ?? "submitted";
        var externalRef = doc.RootElement.TryGetProperty("externalRef", out var er) ? er.GetString()
            : doc.RootElement.TryGetProperty("txHash", out var tx) ? tx.GetString() : null;
        return new TransferDto(transferId, status, externalRef, null);
    }

    private string ResolveWalletOrCustodyUrl(string provider) => provider.ToLowerInvariant() switch
    {
        "fireblocks" => _config["Services:CustodyFireblocks"] ?? "http://localhost:5420",
        "copper" => _config["Services:CustodyCopper"] ?? "http://localhost:5421",
        "bitgo" => _config["Services:CustodyBitgo"] ?? "http://localhost:5422",
        "anchorage" => _config["Services:CustodyAnchorage"] ?? "http://localhost:5423",
        "safe" or "gnosis_safe" => _config["Services:WalletSafe"] ?? "http://localhost:5424",
        _ => _config["Services:WalletConnector"] ?? "http://localhost:5400"
    };
}

public interface IDataExportsClient
{
    Task LogAuditAsync(string requestId, string clientId, string eventType, object payload);
}

public class DataExportsClient : IDataExportsClient
{
    private readonly HttpClient _http;
    private readonly IConfiguration _config;

    public DataExportsClient(HttpClient http, IConfiguration config)
    {
        _http = http;
        _config = config;
    }

    public async Task LogAuditAsync(string requestId, string clientId, string eventType, object payload)
    {
        try
        {
            var baseUrl = _config["Services:DataExports"]!;
            var body = JsonSerializer.Serialize(new { eventType, clientId, payload, occurredAt = DateTime.UtcNow });
            using var msg = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl.TrimEnd('/')}/v1/exports/audit")
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            };
            msg.Headers.Add("X-MixPay-Request-Id", requestId);
            msg.Headers.Add("X-MixPay-Service-Key", _config["MixPay:ServiceKey"]);
            await _http.SendAsync(msg);
        }
        catch { }
    }
}
