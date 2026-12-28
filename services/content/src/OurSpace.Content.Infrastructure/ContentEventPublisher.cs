using System.Text.Json;
using Microsoft.Extensions.Options;
using OurSpace.Content.Application;
using OurSpace.Hosting;

namespace OurSpace.Content.Infrastructure;

public sealed class ContentBrokerSettings : IRabbitMqConnectionSettings
{
    public string Host { get; set; } = "rabbitmq";
    public int Port { get; set; } = 5671;
    public string VirtualHost { get; set; } = "/";
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public bool Tls { get; set; } = true;
    public string CaCertificatePath { get; set; } = string.Empty;
    public string Exchange { get; set; } = ContentEventTypes.Exchange;
}

public interface IContentEventPublisher
{
    Task PublishAsync(ContentOutboxEvent contentEvent, CancellationToken cancellationToken);
}

public sealed record ContentEventEnvelope(
    Guid EventId, string EventType, int SchemaVersion, string Producer, Guid AggregateId, long AggregateVersion,
    DateTimeOffset OccurredAt, string CorrelationId, string? CausationId, JsonElement Payload);

public sealed class RabbitMqContentEventPublisher : IContentEventPublisher, IAsyncDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly RabbitMqEventPublisher publisher;

    public RabbitMqContentEventPublisher(IOptions<ContentBrokerSettings> settings)
    {
        var value = settings.Value;
        publisher = new RabbitMqEventPublisher(
            value, value.Exchange, "ourspace-content-outbox", ContentEventTypes.Producer);
    }

    public async Task PublishAsync(ContentOutboxEvent contentEvent, CancellationToken cancellationToken)
    {
        using var payload = JsonDocument.Parse(contentEvent.PayloadJson);
        var envelope = new ContentEventEnvelope(
            contentEvent.EventId, contentEvent.EventType, ContentEventTypes.SchemaVersion,
            ContentEventTypes.Producer, contentEvent.AggregateId, contentEvent.AggregateVersion,
            contentEvent.OccurredAt, contentEvent.CorrelationId, contentEvent.CausationId,
            payload.RootElement.Clone());
        var body = JsonSerializer.SerializeToUtf8Bytes(envelope, Json);
        await publisher.PublishAsync(
            contentEvent.EventType, contentEvent.EventId, contentEvent.EventType, contentEvent.CorrelationId,
            contentEvent.OccurredAt, body, cancellationToken);
    }

    public ValueTask DisposeAsync() => publisher.DisposeAsync();
}
