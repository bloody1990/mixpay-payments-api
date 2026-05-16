using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using MixPay.Payments.Api.Models;
using Xunit;

namespace MixPay.Payments.Api.Tests.Integration;

// Integration tests for the payment links endpoints.
// These require a running API instance (WebApplicationFactory) with a test database.
//
// TODO: Set up TestContainers for MSSQL to run these in CI — Jan
// Currently, two tests are commented out because they require a real DB.
// The others use the in-memory seeded data from DevDataSeeder.

public class PaymentLinksIntegrationTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;

    public PaymentLinksIntegrationTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ASPNETCORE_ENVIRONMENT", "Development");
        });
        _client = _factory.CreateClient();
    }

    private async Task<string> GetTestTokenAsync()
    {
        // Use the seeded test API key from DevDataSeeder
        var response = await _client.PostAsJsonAsync("/v1/auth/token", new { apiKey = "test-api-key-seed-001" });
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<TokenResponse>();
        return body!.Token;
    }

    [Fact]
    public async Task GetPaymentLinks_WithoutAuth_Returns401()
    {
        var response = await _client.GetAsync("/v1/payment-links");
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task CreatePaymentLink_ValidRequest_Returns201()
    {
        var token = await GetTestTokenAsync();
        _client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        var request = new
        {
            amount = "100.00",
            currency = "USDC",
            description = "Test payment link",
        };

        var response = await _client.PostAsJsonAsync("/v1/payment-links", request);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        response.Headers.Location.Should().NotBeNull();

        var created = await response.Content.ReadFromJsonAsync<PaymentLinkDto>();
        created.Should().NotBeNull();
        created!.Amount.Should().Be("100.00");
        created.Currency.Should().Be("USDC");
        created.Status.Should().Be("active");
    }

    [Fact]
    public async Task GetPaymentLink_ExistingLink_Returns200()
    {
        var token = await GetTestTokenAsync();
        _client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        // Create one first
        var createResp = await _client.PostAsJsonAsync("/v1/payment-links", new
        {
            amount = "50.00",
            currency = "ETH",
            description = "Integration test link",
        });
        var created = await createResp.Content.ReadFromJsonAsync<PaymentLinkDto>();

        var getResp = await _client.GetAsync($"/v1/payment-links/{created!.Id}");
        getResp.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task GetPaymentLink_NonExistentId_Returns404()
    {
        // Public endpoint — no auth required for GET by ID (payers need to access checkout)
        var response = await _client.GetAsync($"/v1/payment-links/{Guid.NewGuid()}");
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ListPaymentLinks_WithAuth_ReturnsCreatedLinks()
    {
        var token = await GetTestTokenAsync();
        _client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        // Create two links
        await _client.PostAsJsonAsync("/v1/payment-links", new { amount = "10", currency = "USDC" });
        await _client.PostAsJsonAsync("/v1/payment-links", new { amount = "20", currency = "ETH" });

        var response = await _client.GetAsync("/v1/payment-links");
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var links = await response.Content.ReadFromJsonAsync<List<PaymentLinkDto>>();
        links.Should().NotBeNull();
        links!.Count.Should().BeGreaterThanOrEqualTo(2);
    }

    // TODO: set up TestContainers with real MSSQL for these tests — Jan
    // These require actual DB state that WebApplicationFactory + InMemory doesn't support well.
    // The issue is that InMemory EF doesn't enforce FK constraints or support raw SQL.

    // [Fact(Skip = "TODO: needs TestContainers MSSQL — Jan")]
    // public async Task CreatePaymentLink_DuplicateIdempotencyKey_ReturnsSameLink()
    // {
    //     ...
    // }

    // [Fact(Skip = "TODO: needs TestContainers MSSQL — Jan")]
    // public async Task ListPaymentLinks_DoesNotReturnOtherMerchantLinks()
    // {
    //     // Cross-merchant isolation test — critical for security
    //     ...
    // }

    private record TokenResponse(string Token, DateTime ExpiresAt);

    private record PaymentLinkDto(
        Guid Id, string Amount, string Currency, string? Description,
        string Status, string CheckoutUrl, DateTime CreatedAt);
}
