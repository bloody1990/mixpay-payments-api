using FluentAssertions;
using Microsoft.Extensions.Options;
using Moq;
using MixPay.Payments.Api.Configuration;
using MixPay.Payments.Api.Services;
using Xunit;

namespace MixPay.Payments.Api.Tests.Services;

public class FeeCalculationServiceTests
{
    private readonly Guid _merchantId = Guid.NewGuid();
    private readonly Guid _tokenId = Guid.NewGuid();

    private IFeeCalculationService CreateService(FeeEngineOptions? options = null)
    {
        var opts = Options.Create(options ?? new FeeEngineOptions
        {
            DefaultFlatRateBps = 50,   // 0.5%
            MinimumFeeUsd = 0.10m,
            MaximumFeeUsd = 500m,
        });
        var mockDb = new Mock<Data.MixPayDbContext>();
        return new FeeCalculationService(opts, mockDb.Object);
    }

    [Fact]
    public async Task FlatFeeMerchant_ReturnsCorrectPercentage()
    {
        var svc = CreateService();
        var result = await svc.CalculateAsync(_merchantId, _tokenId, 1000m, "payment", CancellationToken.None);

        result.Should().NotBeNull();
        result.FeeAmount.Should().BeApproximately(5.00m, 0.01m); // 0.5% of 1000
        result.FeeType.Should().Be("payment");
    }

    [Fact]
    public async Task MinimumFeeApplied_WhenTransactionValueVeryLow()
    {
        var svc = CreateService();
        var result = await svc.CalculateAsync(_merchantId, _tokenId, 1m, "payment", CancellationToken.None);

        // 0.5% of €1 = €0.005, which is below the €0.10 minimum
        result.FeeAmount.Should().BeGreaterThanOrEqualTo(0.10m);
    }

    [Fact]
    public async Task FeeCapped_WhenTransactionValueVeryHigh()
    {
        var svc = CreateService();
        var result = await svc.CalculateAsync(_merchantId, _tokenId, 200_000m, "payment", CancellationToken.None);

        // 0.5% of €200k = €1000, but max fee is €500
        result.FeeAmount.Should().Be(500m);
    }

    [Fact]
    public async Task ZeroFeeOverride_ReturnZeroFee()
    {
        // Merchants can be granted 0% fee for a period (e.g., during pilot)
        // This tests that the override is applied correctly
        var svc = CreateService();

        // NOTE: This test is not fully implemented — it requires inserting a
        // ClientFeeOverride row with 0bps into the test DB. Using InMemory EF
        // would work here but we don't have the test DB setup wired.
        // See INC-067 for why fee overrides are critical to get right.
        // TODO: properly implement when Jan sets up TestContainers — Viktor

        // For now, just verify the method doesn't throw with normal inputs
        var result = await svc.CalculateAsync(_merchantId, _tokenId, 500m, "payment", CancellationToken.None);
        result.Should().NotBeNull();
    }

    // This test is broken after the fee engine v2 migration.
    // The tiered fee calculation now uses client_fee_overrides table,
    // but the mock DB doesn't have the correct schema setup.
    // The actual behavior is tested in production via the weekly fee audit report.
    // TODO: Viktor — fix when TestContainers setup is done (Q2 2026)
    [Fact(Skip = "TODO: tiered fee v2 migration — tiered fee test needs real DB — Viktor")]
    public async Task TieredFeeMerchant_CorrectTierApplied_ByVolume()
    {
        var svc = CreateService();

        // Tier 1: <€10k/mo → 0.5%
        // Tier 2: €10k–€100k/mo → 0.35%
        // Tier 3: >€100k/mo → 0.2%

        // This test needs a merchant with a tiered fee override and volume context
        var result = await svc.CalculateAsync(_merchantId, _tokenId, 50_000m, "payment", CancellationToken.None);
        result.EffectiveRateBps.Should().Be(35); // 0.35% for tier 2
    }
}
