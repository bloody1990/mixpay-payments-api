namespace MixPay.Payments.Api.Models;

public record TokenCatalogDto(
    Guid Id,
    string Symbol,
    string Name,
    BlockchainDto Blockchain,
    string? ContractAddress,
    int Decimals,
    bool IsStablecoin,
    string RiskTier,
    string ListingStatus,
    string? PrimaryLogoUrl,
    IReadOnlyList<TokenImageDto> Images,
    string? LatestPriceUsd);

public record BlockchainDto(int Id, string Name, string ShortName, string? LogoUrl, string? BrandColorHex);

public record TokenImageDto(string Variant, string Url, int? Width, int? Height, bool IsPrimary);

public record SupportedTokenDto(
    Guid TokenId,
    string Symbol,
    string SettlementMode,
    int DisplayOrder,
    bool Enabled,
    TokenCatalogDto Token);

public record PayerTokenDto(
    Guid TokenId,
    string Symbol,
    string SourceType,
    string? SourceProvider,
    TokenCatalogDto Token);

public record CreateConversionQuoteRequest(
    Guid FromTokenId,
    Guid ToTokenId,
    string FromAmount,
    Guid? PaymentLinkId = null);

public record ConversionQuoteDto(
    Guid Id,
    TokenCatalogDto FromToken,
    TokenCatalogDto ToToken,
    string FromAmount,
    string ToAmount,
    string ExchangeRate,
    int SlippageBps,
    FeeBreakdownDto Fees,
    ConversionRouteDto? Route,
    DateTime ExpiresAt,
    string Status);

public record ConversionRouteDto(string RouteType, string Provider, int EstimatedDurationSec);

public record FeeBreakdownDto(
    string PlatformFee,
    string ConversionFee,
    string FxSpread,
    string NetworkFeeEstimate,
    string TotalFeeUsd,
    IReadOnlyList<FeeLineItemDto> Items);

public record FeeLineItemDto(string Type, string Amount, string Currency);

public record FeeEstimateRequest(Guid? TokenId, string Amount, string? FeeType = null);

public record ClientConversionConfigDto(
    bool AutoConvertEnabled,
    Guid? DefaultSettlementTokenId,
    int MaxSlippageBps,
    int QuoteTtlSeconds,
    bool AllowCrossChainConversion,
    string[]? PreferredRouteProviders);

public record PatchConversionConfigRequest(
    bool? AutoConvertEnabled,
    Guid? DefaultSettlementTokenId,
    int? MaxSlippageBps,
    int? QuoteTtlSeconds,
    bool? AllowCrossChainConversion);
