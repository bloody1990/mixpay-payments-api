namespace MixPay.Payments.Api.Infrastructure.Telemetry;

/// <summary>
/// Local facade — implementation delegates to mixpay-dotnet-telemetry package in CI.
/// Abstractions live in MixPay.Platform.Telemetry.Abstractions (separate repo).
/// </summary>
public interface IMixPayTelemetry
{
    IDisposable StartSpan(string name, params (string Key, string Value)[] tags);
    void RecordTransfer(string provider, string status, TimeSpan duration);
    void IncrementCounter(string name, params (string Key, string Value)[] labels);
}

public sealed class OpenTelemetryMixPayTelemetry : IMixPayTelemetry
{
    public IDisposable StartSpan(string name, params (string Key, string Value)[] tags)
    {
        // OpenTelemetry ActivitySource "MixPay.Payments" — wired in ObservabilityExtensions
        return new SpanScope(name, tags);
    }

    public void RecordTransfer(string provider, string status, TimeSpan duration)
    {
        IncrementCounter("mixpay_transfer_total", ("provider", provider), ("status", status));
        // histogram mixpay_transfer_duration_seconds recorded via OTel Meter
    }

    public void IncrementCounter(string name, params (string Key, string Value)[] labels) { }

    private sealed class SpanScope : IDisposable
    {
        public SpanScope(string name, (string Key, string Value)[] tags) { }
        public void Dispose() { }
    }
}
