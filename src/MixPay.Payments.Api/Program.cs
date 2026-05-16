using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using MixPay.Payments.Api.Configuration;
using MixPay.Payments.Api.Infrastructure.Messaging;
using MixPay.Payments.Api.Infrastructure.Telemetry;
using MixPay.Payments.Api.Caching;
using MixPay.Payments.Api.Clients;
using MixPay.Payments.Api.Data;
using MixPay.Payments.Api.Models;
using MixPay.Payments.Api.Seeding;
using MixPay.Payments.Api.Services;
using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddMixPayObservability(builder.Configuration);
builder.Services.AddMixPayMessaging();

builder.Services.AddDbContext<MixPayDbContext>(opt =>
    opt.UseSqlServer(builder.Configuration.GetConnectionString("MixPayDb")));

builder.Services.AddSingleton<IConnectionMultiplexer>(_ =>
    ConnectionMultiplexer.Connect(builder.Configuration.GetConnectionString("Redis") ?? "localhost:6379"));

builder.Services.AddSingleton<ICacheService, RedisCacheService>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.Configure<FeeEngineOptions>(builder.Configuration.GetSection(FeeEngineOptions.SectionName));
builder.Services.Configure<ConversionEngineOptions>(builder.Configuration.GetSection(ConversionEngineOptions.SectionName));
builder.Services.Configure<TokenCatalogOptions>(builder.Configuration.GetSection(TokenCatalogOptions.SectionName));
builder.Services.AddScoped<ITokenCatalogService, TokenCatalogService>();
builder.Services.AddScoped<IFeeCalculationService, FeeCalculationService>();
builder.Services.AddScoped<IConversionQuoteService, ConversionQuoteService>();
builder.Services.AddScoped<IPaymentLinkService, PaymentLinkService>();
builder.Services.AddScoped<ICheckoutSessionService, CheckoutSessionService>();
builder.Services.AddScoped<ITransferService, TransferService>();
builder.Services.AddHttpClient<IExchangeClient, ExchangeClient>();
builder.Services.AddHttpClient<IWalletClient, WalletClient>();
builder.Services.AddHttpClient<IDataExportsClient, DataExportsClient>();
builder.Services.AddScoped<IReconciliationService, ReconciliationService>();
builder.Services.AddScoped<IInternalOpsService, InternalOpsService>();
builder.Services.AddHttpClient<ILedgerClient, LedgerClient>();
builder.Services.AddHttpClient<INotificationsClient, NotificationsClient>();
builder.Services.AddHttpClient<IComplianceClient, ComplianceClient>();
builder.Services.AddHttpClient<IPricingClient, PricingClient>();
builder.Services.AddHttpClient<IOnchainResolutionClient, OnchainResolutionClient>();

var jwtKey = builder.Configuration["Jwt:SigningKey"]!;
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidAudience = builder.Configuration["Jwt:Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ClockSkew = TimeSpan.FromMinutes(1),
        };
    });

builder.Services.AddAuthorization();

var app = builder.Build();
app.UseMixPayObservability();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
    await DevDataSeeder.SeedAsync(app.Services);
}

app.UseMiddleware<ServiceKeyMiddleware>();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "healthy", service = "mixpay-payments-api" }));

app.MapPost("/v1/auth/token", async (TokenRequest request, IAuthService auth, CancellationToken ct) =>
{
    var token = await auth.IssueTokenAsync(request.ApiKey, ct);
    return token is null ? Results.Unauthorized() : Results.Ok(token);
});

var merchant = app.MapGroup("/v1").RequireAuthorization();

merchant.MapPost("/payment-links", async (
    CreatePaymentLinkRequest request,
    ClaimsPrincipal user,
    IPaymentLinkService service,
    CancellationToken ct) =>
{
    var clientId = Guid.Parse(user.FindFirstValue(MixPayClaims.ClientId)!);
    var link = await service.CreateAsync(clientId, request, ct);
    return Results.Created($"/v1/payment-links/{link.Id}", link);
});

merchant.MapGet("/payment-links", async (
    ClaimsPrincipal user,
    IPaymentLinkService service,
    CancellationToken ct) =>
{
    var clientId = Guid.Parse(user.FindFirstValue(MixPayClaims.ClientId)!);
    return Results.Ok(await service.ListAsync(clientId, ct));
});

app.MapGet("/v1/payment-links/{linkId:guid}", async (
    Guid linkId,
    IPaymentLinkService service,
    CancellationToken ct) =>
{
    var link = await service.GetAsync(linkId, ct);
    return link is null ? Results.NotFound() : Results.Ok(link);
});

var checkoutInternal = app.MapGroup("/internal/v1/checkout");

checkoutInternal.MapPost("/sessions", async (CreateCheckoutSessionBody body, ICheckoutSessionService svc, CancellationToken ct) =>
{
    var created = await svc.CreateAsync(new CreateCheckoutSessionRequest(
        body.Id, body.PaymentLinkId, body.ClientId, body.PayerAmount, body.PayerCurrency, body.Status), ct);
    return Results.Created($"/internal/v1/checkout/sessions/{created.Id}", ToSessionJson(created));
});

checkoutInternal.MapGet("/sessions/{sessionId:guid}", async (Guid sessionId, ICheckoutSessionService svc, CancellationToken ct) =>
{
    var s = await svc.GetAsync(sessionId, ct);
    return s is null ? Results.NotFound() : Results.Ok(ToSessionJson(s));
});

checkoutInternal.MapPatch("/sessions/{sessionId:guid}", async (
    Guid sessionId, PatchCheckoutSessionBody body, ICheckoutSessionService svc, CancellationToken ct) =>
{
    var s = await svc.PatchAsync(sessionId, new PatchCheckoutSessionRequest(
        body.Status, body.SelectedIntegration, body.IntegrationType, body.AuthStateJson, body.ProxyRouteId, body.TransferId), ct);
    return s is null ? Results.NotFound() : Results.Ok(ToSessionJson(s));
});

checkoutInternal.MapPost("/sessions/{sessionId:guid}/execute-transfer", async (
    Guid sessionId,
    ExecuteCheckoutTransferBody body,
    ICheckoutSessionService checkout,
    ITransferService transfers,
    CancellationToken ct) =>
{
    var id = await checkout.ExecuteTransferAsync(sessionId,
        new ExecuteCheckoutTransferRequest(body.TransferId, body.IntegrationId, body.Amount, body.Asset, body.DestinationAddress),
        transfers, ct);
    return id is null ? Results.BadRequest(new { error = "transfer failed" }) : Results.Accepted($"/v1/transfers/{id}", new { transferId = id });
});

static object ToSessionJson(CheckoutSessionDto s) => new
{
    id = s.Id,
    paymentLinkId = s.PaymentLinkId,
    clientId = s.ClientId,
    payerAmount = s.PayerAmount,
    payerCurrency = s.PayerCurrency,
    status = s.Status,
    selectedIntegration = s.SelectedIntegration,
    integrationType = s.IntegrationType,
    authState = s.AuthState,
    proxyRouteId = s.ProxyRouteId,
    transferId = s.TransferId,
};

merchant.MapPost("/transfers", async (
    CreateTransferRequest request,
    ClaimsPrincipal user,
    HttpContext ctx,
    ITransferService service,
    CancellationToken ct) =>
{
    var clientId = Guid.Parse(user.FindFirstValue(MixPayClaims.ClientId)!);
    var requestId = ctx.Request.Headers["X-MixPay-Request-Id"].FirstOrDefault() ?? Guid.NewGuid().ToString();
    var result = await service.InitiateAsync(clientId, requestId, request, ct);
    return Results.Accepted($"/v1/transfers/{result.Id}", result);
});

merchant.MapGet("/connections", async (
    ClaimsPrincipal user,
    ITransferService service,
    CancellationToken ct) =>
{
    var clientId = Guid.Parse(user.FindFirstValue(MixPayClaims.ClientId)!);
    return Results.Ok(await service.ListConnectionsAsync(clientId, ct));
});

merchant.MapGet("/tokens", async (int? blockchainId, bool? stablecoinOnly, ITokenCatalogService svc, CancellationToken ct) =>
    Results.Ok(await svc.ListAsync(blockchainId, stablecoinOnly, ct)));

merchant.MapGet("/tokens/{tokenId:guid}", async (Guid tokenId, ITokenCatalogService svc, CancellationToken ct) =>
{
    var t = await svc.GetAsync(tokenId, ct);
    return t is null ? Results.NotFound() : Results.Ok(t);
});

merchant.MapGet("/clients/me/supported-tokens", async (ClaimsPrincipal user, IConversionQuoteService svc, CancellationToken ct) =>
    Results.Ok(await svc.ListSupportedTokensAsync(Guid.Parse(user.FindFirstValue(MixPayClaims.ClientId)!), ct)));

merchant.MapGet("/clients/me/payer-tokens", async (ClaimsPrincipal user, IConversionQuoteService svc, CancellationToken ct) =>
    Results.Ok(await svc.ListPayerTokensAsync(Guid.Parse(user.FindFirstValue(MixPayClaims.ClientId)!), ct)));

merchant.MapPost("/conversion/quotes", async (CreateConversionQuoteRequest req, ClaimsPrincipal user, IConversionQuoteService svc, CancellationToken ct) =>
{
    var quote = await svc.CreateQuoteAsync(Guid.Parse(user.FindFirstValue(MixPayClaims.ClientId)!), req, ct);
    return quote is null ? Results.BadRequest(new { error = "Invalid conversion pair or unsupported token" }) : Results.Created($"/v1/conversion/quotes/{quote.Id}", quote);
});

merchant.MapPost("/conversion/quotes/{quoteId:guid}/accept", async (Guid quoteId, ClaimsPrincipal user, IConversionQuoteService svc, CancellationToken ct) =>
{
    var quote = await svc.AcceptQuoteAsync(Guid.Parse(user.FindFirstValue(MixPayClaims.ClientId)!), quoteId, ct);
    return quote is null ? Results.NotFound() : Results.Ok(quote);
});

merchant.MapPost("/fees/estimate", async (FeeEstimateRequest req, ClaimsPrincipal user, IFeeCalculationService fees, CancellationToken ct) =>
{
    var notional = decimal.TryParse(req.Amount, out var a) ? a : 0m;
    return Results.Ok(await fees.CalculateAsync(Guid.Parse(user.FindFirstValue(MixPayClaims.ClientId)!), req.TokenId, notional, req.FeeType ?? "payment", ct));
});

merchant.MapGet("/clients/me/conversion-config", async (ClaimsPrincipal user, IConversionQuoteService svc, CancellationToken ct) =>
{
    var cfg = await svc.GetConfigAsync(Guid.Parse(user.FindFirstValue(MixPayClaims.ClientId)!), ct);
    return cfg is null ? Results.NotFound() : Results.Ok(cfg);
});

merchant.MapPatch("/clients/me/conversion-config", async (PatchConversionConfigRequest patch, ClaimsPrincipal user, IConversionQuoteService svc, CancellationToken ct) =>
    Results.Ok(await svc.PatchConfigAsync(Guid.Parse(user.FindFirstValue(MixPayClaims.ClientId)!), patch, ct)));

// --- dead routes (monolith port, not registered) ---
// app.MapPost("/api/v1/invoices", ... LegacyInvoiceService);
// app.MapPost("/api/checkout/sessions", ... JWT checkout);
// app.UseMiddleware<HmacAuthMiddleware>(); // pre-Oct 2025

var internalGroup = app.MapGroup("/internal/v1");

internalGroup.MapGet("/transfers/{transferId:guid}", async (Guid transferId, IInternalOpsService ops, CancellationToken ct) =>
{
    var t = await ops.GetTransferAsync(transferId, ct);
    return t is null ? Results.NotFound() : Results.Ok(t);
});

internalGroup.MapGet("/clients/{clientId:guid}/transfers", async (Guid clientId, IInternalOpsService ops, CancellationToken ct) =>
    Results.Ok(await ops.ListTransfersForClientAsync(clientId, 100, ct)));

internalGroup.MapGet("/payment-links/{linkId:guid}", async (Guid linkId, IInternalOpsService ops, CancellationToken ct) =>
{
    var link = await ops.GetPaymentLinkInternalAsync(linkId, ct);
    return link is null ? Results.NotFound() : Results.Ok(link);
});

internalGroup.MapGet("/reconciliation/unsettled", async (IReconciliationService recon, CancellationToken ct) =>
    Results.Ok(await recon.UnsettledTransfersAsync(ct)));

internalGroup.MapPost("/transfers/{transferId:guid}/notify", async (
    Guid transferId, IInternalOpsService ops, INotificationsClient notify, CancellationToken ct) =>
{
    var t = await ops.GetTransferAsync(transferId, ct);
    if (t is null) return Results.NotFound();
    await notify.DispatchAsync(t.ClientId.ToString(), "transfer.updated", new { transferId, t.Status }, ct);
    return Results.Accepted();
});

internalGroup.MapPost("/transfers/{transferId:guid}/ledger-settle", async (
    Guid transferId, IInternalOpsService ops, ILedgerClient ledger, CancellationToken ct) =>
{
    var t = await ops.GetTransferAsync(transferId, ct);
    if (t is null) return Results.NotFound();
    await ledger.PostSettlementEntryAsync(t.ClientId, transferId, 1m, ct);
    return Results.Accepted();
});

internalGroup.MapPost("/transfers/{transferId:guid}/connector-callback", async (
    Guid transferId,
    ConnectorCallbackRequest body,
    ITransferService service,
    CancellationToken ct) =>
{
    await service.OnConnectorStatusAsync(transferId, body.Status, body.ExternalRef, ct);
    return Results.Accepted();
});

internalGroup.MapPost("/transfers/{transferId:guid}/retry-forward", async (
    Guid transferId,
    ITransferService service,
    CancellationToken ct) =>
{
    var result = await service.RetryAsync(transferId, ct);
    return result is null ? Results.NotFound() : Results.Accepted($"/v1/transfers/{transferId}", result);
});

// --- dead routes (monolith port, not registered) ---
// app.MapPost("/api/v1/invoices", ... LegacyInvoiceService);
// app.MapPost("/api/checkout/sessions", ... JWT checkout);
// app.UseMiddleware<HmacAuthMiddleware>(); // pre-Oct 2025

app.Run();
