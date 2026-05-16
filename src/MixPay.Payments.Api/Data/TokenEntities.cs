namespace MixPay.Payments.Api.Data;

public class BlockchainEntity
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string ShortName { get; set; } = "";
    public string ChainType { get; set; } = "";
    public string NativeSymbol { get; set; } = "";
    public string? ExplorerUrl { get; set; }
    public int Confirmations { get; set; }
    public bool Active { get; set; } = true;
    public string? LogoUrl { get; set; }
    public string? BrandColorHex { get; set; }

    public ICollection<TokenEntity> Tokens { get; set; } = [];
}

public class TokenEntity
{
    public Guid Id { get; set; }
    public string Symbol { get; set; } = "";
    public string Name { get; set; } = "";
    public int BlockchainId { get; set; }
    public string? ContractAddress { get; set; }
    public int Decimals { get; set; }
    public string? TokenStandard { get; set; }
    public string? CoingeckoId { get; set; }
    public bool IsStablecoin { get; set; }
    public bool IsFiatPegged { get; set; }
    public string? PegCurrency { get; set; }
    public string RiskTier { get; set; } = "standard";
    public string ListingStatus { get; set; } = "listed";
    public string? PrimaryLogoUrl { get; set; }
    public string? MetadataJson { get; set; }

    public BlockchainEntity Blockchain { get; set; } = null!;
    public ICollection<TokenImageEntity> Images { get; set; } = [];
    public ICollection<TokenPriceSnapshotEntity> PriceSnapshots { get; set; } = [];
}

public class TokenImageEntity
{
    public Guid Id { get; set; }
    public Guid TokenId { get; set; }
    public string Variant { get; set; } = "";
    public string Url { get; set; } = "";
    public string? CdnPath { get; set; }
    public string MimeType { get; set; } = "image/png";
    public int? Width { get; set; }
    public int? Height { get; set; }
    public string? Sha256 { get; set; }
    public bool IsPrimary { get; set; }

    public TokenEntity Token { get; set; } = null!;
}

public class TokenPriceSnapshotEntity
{
    public Guid Id { get; set; }
    public Guid TokenId { get; set; }
    public string QuoteCurrency { get; set; } = "USD";
    public decimal Price { get; set; }
    public string Source { get; set; } = "";
    public DateTime CapturedAt { get; set; }

    public TokenEntity Token { get; set; } = null!;
}

public class ClientSupportedTokenEntity
{
    public Guid Id { get; set; }
    public Guid ClientId { get; set; }
    public Guid TokenId { get; set; }
    public string SettlementMode { get; set; } = "direct";
    public int DisplayOrder { get; set; }
    public bool Enabled { get; set; } = true;

    public TokenEntity Token { get; set; } = null!;
}

public class PayerAcceptedTokenEntity
{
    public Guid Id { get; set; }
    public Guid ClientId { get; set; }
    public Guid TokenId { get; set; }
    public string SourceType { get; set; } = "";
    public string? SourceProvider { get; set; }
    public bool Enabled { get; set; } = true;

    public TokenEntity Token { get; set; } = null!;
}

public class ConversionRouteEntity
{
    public Guid Id { get; set; }
    public Guid FromTokenId { get; set; }
    public Guid ToTokenId { get; set; }
    public string RouteType { get; set; } = "";
    public string Provider { get; set; } = "";
    public int EstimatedDurationSec { get; set; }
    public int MaxSlippageBps { get; set; }
    public bool Active { get; set; } = true;
    public string? ConfigJson { get; set; }
}

public class ConversionQuoteEntity
{
    public Guid Id { get; set; }
    public Guid ClientId { get; set; }
    public Guid? PaymentLinkId { get; set; }
    public Guid FromTokenId { get; set; }
    public Guid ToTokenId { get; set; }
    public string FromAmount { get; set; } = "";
    public string ToAmount { get; set; } = "";
    public decimal ExchangeRate { get; set; }
    public int SlippageBps { get; set; }
    public Guid? RouteId { get; set; }
    public decimal FeeTotalUsd { get; set; }
    public string? FeeBreakdownJson { get; set; }
    public string Status { get; set; } = "open";
    public DateTime ExpiresAt { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class FeeScheduleEntity
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string ScheduleType { get; set; } = "";
    public bool Active { get; set; } = true;
    public DateTime EffectiveFrom { get; set; }

    public ICollection<FeeRuleEntity> Rules { get; set; } = [];
}

public class FeeRuleEntity
{
    public Guid Id { get; set; }
    public Guid FeeScheduleId { get; set; }
    public string FeeType { get; set; } = "";
    public string Calculation { get; set; } = "";
    public int? RateBps { get; set; }
    public decimal? FlatAmount { get; set; }
    public decimal? MinFee { get; set; }
    public decimal? MaxFee { get; set; }
    public int Priority { get; set; }
}

public class ClientFeeOverrideEntity
{
    public Guid Id { get; set; }
    public Guid ClientId { get; set; }
    public string FeeType { get; set; } = "";
    public int? RateBps { get; set; }
    public decimal? FlatAmount { get; set; }
    public DateTime? WaiveUntil { get; set; }
}

public class ClientConversionConfigEntity
{
    public Guid ClientId { get; set; }
    public bool AutoConvertEnabled { get; set; } = true;
    public Guid? DefaultSettlementTokenId { get; set; }
    public int MaxSlippageBps { get; set; } = 75;
    public int QuoteTtlSeconds { get; set; } = 90;
    public bool AllowCrossChainConversion { get; set; }
    public string? PreferredRouteProviders { get; set; }
    public string? BlockedSourceTokensJson { get; set; }
}
