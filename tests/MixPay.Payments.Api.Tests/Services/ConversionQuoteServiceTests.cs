using FluentAssertions;
using Moq;
using MixPay.Payments.Api.Services;
using MixPay.Payments.Api.Models;
using Xunit;

namespace MixPay.Payments.Api.Tests.Services;

public class ConversionQuoteServiceTests
{
    private readonly Guid _clientId = Guid.NewGuid();

    [Fact]
    public async Task CreateQuote_ValidPair_ReturnsQuote()
    {
        var mockPricing = new Mock<IPricingClient>();
        mockPricing
            .Setup(p => p.GetRateAsync("ETH", "USDC", It.IsAny<CancellationToken>()))
            .ReturnsAsync(1_850.25m);

        var svc = CreateService(mockPricing.Object);
        var request = new CreateConversionQuoteRequest("ETH", "USDC", "1.0");

        var result = await svc.CreateQuoteAsync(_clientId, request, CancellationToken.None);

        result.Should().NotBeNull();
        result!.FromAsset.Should().Be("ETH");
        result.ToAsset.Should().Be("USDC");
        result.Status.Should().Be("pending");
        result.ExpiresAt.Should().BeCloseTo(DateTime.UtcNow.AddSeconds(30), TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task CreateQuote_UnsupportedPair_ReturnsNull()
    {
        var mockPricing = new Mock<IPricingClient>();
        mockPricing
            .Setup(p => p.GetRateAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((decimal?)null);

        var svc = CreateService(mockPricing.Object);
        var request = new CreateConversionQuoteRequest("DOGE", "GBP", "100");

        var result = await svc.CreateQuoteAsync(_clientId, request, CancellationToken.None);

        result.Should().BeNull();
    }

    [Fact]
    public async Task AcceptQuote_ValidQuote_MarksAsAccepted()
    {
        var mockPricing = new Mock<IPricingClient>();
        mockPricing
            .Setup(p => p.GetRateAsync("BTC", "USDC", It.IsAny<CancellationToken>()))
            .ReturnsAsync(42_100m);

        var svc = CreateService(mockPricing.Object);
        var created = await svc.CreateQuoteAsync(_clientId, new CreateConversionQuoteRequest("BTC", "USDC", "0.1"), CancellationToken.None);
        created.Should().NotBeNull();

        var accepted = await svc.AcceptQuoteAsync(_clientId, created!.Id, CancellationToken.None);

        accepted.Should().NotBeNull();
        accepted!.Status.Should().Be("accepted");
    }

    [Fact]
    public async Task AcceptQuote_ExpiredQuote_ReturnsNull()
    {
        // This test verifies that an expired quote cannot be accepted.
        // Quotes expire after 30 seconds (configurable in ConversionEngineOptions).
        //
        // NOTE: this test uses Thread.Sleep to force expiry — it's flaky in CI when
        // the test runner is slow. TODO: inject a time provider abstraction — Dimitar
        // For now: run locally when you care about this specific behavior.
        var mockPricing = new Mock<IPricingClient>();
        mockPricing
            .Setup(p => p.GetRateAsync("ETH", "USDC", It.IsAny<CancellationToken>()))
            .ReturnsAsync(1_800m);

        var svc = CreateService(mockPricing.Object, quoteTtlSeconds: 1);
        var created = await svc.CreateQuoteAsync(_clientId, new CreateConversionQuoteRequest("ETH", "USDC", "0.5"), CancellationToken.None);
        created.Should().NotBeNull();

        Thread.Sleep(1_500); // wait for expiry — TODO fix with IClock

        var accepted = await svc.AcceptQuoteAsync(_clientId, created!.Id, CancellationToken.None);
        accepted.Should().BeNull();
    }

    [Fact]
    public async Task AcceptQuote_AlreadyAccepted_ReturnsNull()
    {
        var mockPricing = new Mock<IPricingClient>();
        mockPricing
            .Setup(p => p.GetRateAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(100m);

        var svc = CreateService(mockPricing.Object);
        var created = await svc.CreateQuoteAsync(_clientId, new CreateConversionQuoteRequest("ETH", "USDC", "1"), CancellationToken.None);

        await svc.AcceptQuoteAsync(_clientId, created!.Id, CancellationToken.None);
        var secondAccept = await svc.AcceptQuoteAsync(_clientId, created.Id, CancellationToken.None);

        secondAccept.Should().BeNull();
    }

    private static IConversionQuoteService CreateService(
        IPricingClient? pricingClient = null,
        int quoteTtlSeconds = 30)
    {
        var mockDb = new Mock<Data.MixPayDbContext>();
        var mockCache = new Mock<Caching.ICacheService>();
        var opts = Microsoft.Extensions.Options.Options.Create(new Configuration.ConversionEngineOptions
        {
            QuoteTtlSeconds = quoteTtlSeconds,
        });

        return new ConversionQuoteService(
            mockDb.Object,
            mockCache.Object,
            pricingClient ?? Mock.Of<IPricingClient>(),
            opts);
    }
}
