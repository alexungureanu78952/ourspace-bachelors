using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OurSpace.Hosting;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace OurSpace.Backend.IntegrationTests;

internal sealed class RabbitMqTestBroker : IAsyncDisposable
{
    private readonly IConnection connection;
    private readonly IChannel channel;

    private RabbitMqTestBroker(BrokerSettings settings, IConnection connection, IChannel channel)
    {
        Settings = settings;
        this.connection = connection;
        this.channel = channel;
    }

    public BrokerSettings Settings { get; }
    public static string ContainerName => Environment.GetEnvironmentVariable("OURSPACE_TEST_RABBITMQ_CONTAINER") ?? string.Empty;

    public static async Task<RabbitMqTestBroker> CreateAsync(Action<BrokerSettings>? configure = null)
    {
        var uriText = Environment.GetEnvironmentVariable("OURSPACE_TEST_RABBITMQ")
            ?? throw new InvalidOperationException(
                "Set OURSPACE_TEST_RABBITMQ to a disposable RabbitMQ AMQP URI. scripts/test-backend-local.ps1 and CI provide it.");
        var uri = new Uri(uriText);
        if (uri.Scheme != "amqp")
            throw new InvalidOperationException("The test RabbitMQ URI must use plain amqp for the disposable test broker.");
        var credentials = uri.UserInfo.Split(':', 2);
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var settings = new BrokerSettings
        {
            Host = uri.Host,
            Port = uri.Port > 0 ? uri.Port : 5672,
            VirtualHost = string.IsNullOrEmpty(uri.AbsolutePath.Trim('/'))
                ? "/"
                : "/" + Uri.UnescapeDataString(uri.AbsolutePath.Trim('/')),
            Username = Uri.UnescapeDataString(credentials[0]),
            Password = credentials.Length > 1 ? Uri.UnescapeDataString(credentials[1]) : string.Empty,
            Tls = false,
            CaCertificatePath = string.Empty,
            Exchange = "ourspace.test." + suffix + ".exchange",
            RoutingKey = "account.status-changed",
            ProfilesQueue = "ourspace.test." + suffix + ".profiles",
            BffQueue = "ourspace.test." + suffix + ".bff",
            MaxRetries = 2,
            RetryDelayMilliseconds = 50,
            PrefetchCount = 1,
        };
        configure?.Invoke(settings);
        var connection = await ConnectWithRetryAsync(settings, "ourspace-test-admin");
        var channel = await connection.CreateChannelAsync();
        await RabbitMqTopology.ProvisionAccountLifecycleAsync(channel, settings, CancellationToken.None);
        return new RabbitMqTestBroker(settings, connection, channel);
    }

    public static async Task<IConnection> ConnectWithRetryAsync(
        BrokerSettings settings, string clientName, CancellationToken cancellationToken = default)
    {
        Exception? last = null;
        for (var attempt = 0; attempt < 30; attempt++)
        {
            try
            {
                return await RabbitMqConnections.ConnectAsync(settings, clientName, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                last = exception;
                await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken);
            }
        }

        throw new InvalidOperationException("Could not connect to the disposable RabbitMQ test broker.", last);
    }

    public RabbitMqAccountLifecyclePublisher CreatePublisher() =>
        new(Options.Create(Settings));

    public RabbitMqAccountLifecycleQueueConsumer CreateConsumer() =>
        new(Options.Create(Settings), NullLogger<RabbitMqAccountLifecycleQueueConsumer>.Instance);

    public async Task PublishRawAsync(
        byte[] body, string? routingKey = null, IDictionary<string, object?>? headers = null,
        string? expiration = null, CancellationToken cancellationToken = default)
    {
        await using var publishChannel = await connection.CreateChannelAsync(new CreateChannelOptions(
            publisherConfirmationsEnabled: true,
            publisherConfirmationTrackingEnabled: true), cancellationToken);
        var properties = new BasicProperties
        {
            ContentType = "application/json",
            DeliveryMode = DeliveryModes.Persistent,
            Headers = headers ?? new Dictionary<string, object?>(),
            Expiration = expiration,
        };
        await publishChannel.BasicPublishAsync(
            Settings.Exchange,
            routingKey ?? Settings.RoutingKey,
            mandatory: true,
            basicProperties: properties,
            body: body,
            cancellationToken: cancellationToken);
    }

    public async Task<(byte[] Body, IReadOnlyBasicProperties Properties)?> TryGetAsync(
        string queue, CancellationToken cancellationToken = default)
    {
        var result = await channel.BasicGetAsync(queue, autoAck: true, cancellationToken);
        return result is null ? null : (result.Body.ToArray(), result.BasicProperties);
    }

    public async Task<IReadOnlyList<(byte[] Body, IReadOnlyBasicProperties Properties)>> DrainAsync(
        string queue, CancellationToken cancellationToken = default)
    {
        var messages = new List<(byte[] Body, IReadOnlyBasicProperties Properties)>();
        while (await TryGetAsync(queue, cancellationToken) is { } message)
        {
            messages.Add(message);
        }

        return messages;
    }

    public static async Task<Exception?> RestartContainerAsync()
    {
        if (string.IsNullOrEmpty(ContainerName))
            throw new InvalidOperationException("Set OURSPACE_TEST_RABBITMQ_CONTAINER so the broker restart test can restart it.");
        var start = new ProcessStartInfo("docker") { RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add("restart");
        start.ArgumentList.Add(ContainerName);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("docker restart could not start.");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        var errorTask = process.StandardError.ReadToEndAsync(timeout.Token);
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw;
        }
        var error = await errorTask;
        return process.ExitCode == 0 ? null : new InvalidOperationException("docker restart failed: " + error);
    }

    public static async Task WaitUntilAsync(Func<Task<bool>> condition, string description, int timeoutSeconds = 30)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(timeoutSeconds);
        while (DateTimeOffset.UtcNow < deadline)
        {
            if (await condition()) return;
            await Task.Delay(TimeSpan.FromMilliseconds(50));
        }

        throw new TimeoutException("Timed out waiting for " + description + ".");
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            await RabbitMqTopology.DeleteAccountLifecycleAsync(channel, Settings, CancellationToken.None);
        }
        catch (Exception)
        {
            // Best-effort cleanup of uniquely named test topology.
        }

        await channel.DisposeAsync();
        await connection.DisposeAsync();
    }
}
