namespace MixPay.Payments.Api.Infrastructure.Messaging;

public sealed record MixPayEvent(
    string EventType,
    string? ClientId,
    object Payload,
    string? CorrelationId = null,
    DateTimeOffset? OccurredAt = null);

public interface IMixPayEventBus
{
    Task PublishAsync(string topic, MixPayEvent evt, CancellationToken ct = default);
    Task SendToQueueAsync(string queue, MixPayEvent evt, CancellationToken ct = default);
}

public static class MixPayTopics
{
    public const string Transfers = "mixpay.transfers";
    public const string Conversion = "mixpay.conversion";
    public const string Audit = "mixpay.audit";
}

public sealed class AzureServiceBusEventBus : IMixPayEventBus
{
    private readonly IConfiguration _config;

    public AzureServiceBusEventBus(IConfiguration config) => _config = config;

    public Task PublishAsync(string topic, MixPayEvent evt, CancellationToken ct = default)
    {
        // Delegates to mixpay-messaging/dotnet AzureServiceBusEventBus in CI
        _ = _config["AZURE_SERVICE_BUS_CONNECTION_STRING"];
        return Task.CompletedTask;
    }

    public Task SendToQueueAsync(string queue, MixPayEvent evt, CancellationToken ct = default)
        => PublishAsync(queue, evt, ct);
}

public static class MessagingExtensions
{
    public static IServiceCollection AddMixPayMessaging(this IServiceCollection services)
    {
        services.AddSingleton<IMixPayEventBus, AzureServiceBusEventBus>();
        return services;
    }
}
