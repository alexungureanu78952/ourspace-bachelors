using System.Collections.Concurrent;
using OurSpace.Hosting;

namespace OurSpace.Backend.IntegrationTests;

internal sealed class TestAccountLifecyclePublisher : IAccountLifecyclePublisher
{
    public ConcurrentQueue<AccountLifecycleEvent> Events { get; } = new();
    public Exception? Failure { get; set; }
    public bool ThrowAfterPublish { get; set; }
    public int Calls { get; private set; }

    public Task PublishAsync(AccountLifecycleEvent lifecycleEvent, CancellationToken cancellationToken)
    {
        Calls++;
        if (Failure is not null && !ThrowAfterPublish) return Task.FromException(Failure);
        Events.Enqueue(lifecycleEvent);
        if (Failure is not null && ThrowAfterPublish) return Task.FromException(Failure);
        return Task.CompletedTask;
    }
}

// Production hosts require the real RabbitMQ consumer; test hosts explicitly replace the port with this idle fake.
internal sealed class TestAccountLifecycleQueueConsumer : IAccountLifecycleQueueConsumer
{
    public async Task ConsumeAsync(
        string queueName, AccountLifecycleMessageHandler handler, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }
}

internal static class TestBrokerConfiguration
{
    public static readonly IReadOnlyDictionary<string, string?> Settings = new Dictionary<string, string?>
    {
        ["Broker:Host"] = "127.0.0.1",
        ["Broker:Port"] = "5672",
        ["Broker:VirtualHost"] = "/",
        ["Broker:Username"] = "test-only-broker-user",
        ["Broker:Password"] = "test-only-broker-password",
        ["Broker:Tls"] = "false",
        ["Broker:CaCertificatePath"] = "",
        ["Broker:MaxRetries"] = "2",
        ["Broker:RetryDelayMilliseconds"] = "50",
        ["Broker:PrefetchCount"] = "10",
    };
}
