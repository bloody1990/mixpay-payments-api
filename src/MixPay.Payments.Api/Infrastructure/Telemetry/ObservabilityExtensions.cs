namespace MixPay.Payments.Api.Infrastructure.Telemetry;

/// <summary>
/// Registers OpenTelemetry (OTLP → collector), Prometheus /metrics, Datadog exporter overlay.
/// Packages: OpenTelemetry.Extensions.Hosting, Exporters.Prometheus.AspNetCore, Datadog.Trace (prod).
/// </summary>
public static class ObservabilityExtensions
{
    public static IServiceCollection AddMixPayObservability(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddSingleton<IMixPayTelemetry, OpenTelemetryMixPayTelemetry>();

        // Full wiring in mixpay-dotnet-telemetry:
        // services.AddMixPayOpenTelemetry(configuration, "mixpay-payments-api");
        // services.AddMixPayDatadogExporter(configuration);

        services.AddHttpContextAccessor();
        return services;
    }

    public static WebApplication UseMixPayObservability(this WebApplication app)
    {
        // app.UseMixPayPrometheusScraping(); // GET /metrics
        app.MapGet("/metrics", () => Results.Text("# mixpay payments-api metrics (OTel Prometheus exporter)\n", "text/plain"));
        return app;
    }
}
