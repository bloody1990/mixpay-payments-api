namespace MixPay.Payments.Api.Configuration;

/// <summary>
/// Bound from appsettings FeeEngine section and overridden per-client from DB.
/// </summary>
public class FeeEngineOptions
{
    public const string SectionName = "FeeEngine";

    public Guid DefaultScheduleId { get; set; }
    public bool EnforceMinPlatformFee { get; set; } = true;
    public string RoundingMode { get; set; } = "bankers";
    public int QuoteCacheSeconds { get; set; } = 30;
    public Dictionary<string, int> FeeTypePriority { get; set; } = new()
    {
        ["platform"] = 10,
        ["conversion"] = 20,
        ["fx_spread"] = 30,
        ["network_pass_through"] = 100,
    };
}

public class ConversionEngineOptions
{
    public const string SectionName = "ConversionEngine";

    public int DefaultQuoteTtlSeconds { get; set; } = 90;
    public int MaxQuoteTtlSeconds { get; set; } = 300;
    public int DefaultSlippageBps { get; set; } = 50;
    public bool AllowCrossChainByDefault { get; set; }
    public string[] PreferredProviders { get; set; } = ["internal", "binance", "coinbase", "0x"];
    public CrossChainPolicy CrossChain { get; set; } = new();
}

public class CrossChainPolicy
{
    public bool Enabled { get; set; }
    public int[] AllowedBridgeBlockchainPairs { get; set; } = [];
    public int MaxBridgeWaitMinutes { get; set; } = 45;
}

public class TokenCatalogOptions
{
    public const string SectionName = "TokenCatalog";

    public string CdnBaseUrl { get; set; } = "https://cdn.mixpay.io";
    public int PriceSnapshotMaxAgeMinutes { get; set; } = 15;
    public bool IncludeDelistedInAdmin { get; set; }
    public string DefaultImageVariant { get; set; } = "logo_128";
}
