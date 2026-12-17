using System.Text.Json;
using Microsoft.Extensions.Options;
using OurSpace.Hosting;
using OurSpace.SocialGraph.Application;

namespace OurSpace.SocialGraph.Infrastructure;

public sealed class SocialGraphBrokerSettings : IRabbitMqConnectionSettings
{
    public string Host { get; set; } = "rabbitmq";
    public int Port { get; set; } = 5671;
    public string VirtualHost { get; set; } = "/";
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public bool Tls { get; set; } = true;
    public string CaCertificatePath { get; set; } = string.Empty;
    public string Exchange { get; set; } = SocialGraphEventTypes.Exchange;
}

public interface ISocialGraphEventPublisher
{
    Task PublishAsync(GraphOutboxEvent graphEvent, CancellationToken cancellationToken);
}

public sealed record SocialGraphEventEnvelope(
    Guid EventId, string EventType, int SchemaVersion, string Producer, Guid AggregateId, long AggregateVersion,
    DateTimeOffset OccurredAt, string CorrelationId, string? CausationId, JsonElement Payload);

public sealed class RabbitMqSocialGraphEventPublisher : ISocialGraphEventPublisher, IAsyncDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly RabbitMqEventPublisher publisher;

    public RabbitMqSocialGraphEventPublisher(IOptions<SocialGraphBrokerSettings> settings)
    {
        var value = settings.Value;
        publisher = new RabbitMqEventPublisher(
            value, value.Exchange, "ourspace-social-graph-outbox", SocialGraphEventTypes.Producer);
    }

    public async Task PublishAsync(GraphOutboxEvent graphEvent, CancellationToken cancellationToken)
    {
        using var payload = JsonDocument.Parse(graphEvent.PayloadJson);
        var envelope = new SocialGraphEventEnvelope(
            graphEvent.EventId, graphEvent.EventType, SocialGraphEventTypes.SchemaVersion,
            SocialGraphEventTypes.Producer, graphEvent.AggregateId, graphEvent.AggregateVersion,
            graphEvent.OccurredAt, graphEvent.CorrelationId, graphEvent.CausationId, payload.RootElement.Clone());
        var body = JsonSerializer.SerializeToUtf8Bytes(envelope, Json);
        await publisher.PublishAsync(
            graphEvent.EventType, graphEvent.EventId, graphEvent.EventType, graphEvent.CorrelationId,
            graphEvent.OccurredAt, body, cancellationToken);
    }

    public ValueTask DisposeAsync() => publisher.DisposeAsync();
}
