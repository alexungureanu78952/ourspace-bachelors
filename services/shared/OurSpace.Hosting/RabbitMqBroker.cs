using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using RabbitMQ.Client.Exceptions;

namespace OurSpace.Hosting;

public interface IRabbitMqConnectionSettings
{
    string Host { get; set; }
    int Port { get; set; }
    string VirtualHost { get; set; }
    string Username { get; set; }
    string Password { get; set; }
    bool Tls { get; set; }
    string CaCertificatePath { get; set; }
}

public sealed class BrokerSettings : IRabbitMqConnectionSettings
{
    public string Host { get; set; } = "rabbitmq";
    public int Port { get; set; } = 5671;
    public string VirtualHost { get; set; } = "/";
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public bool Tls { get; set; } = true;
    public string CaCertificatePath { get; set; } = string.Empty;
    public string Exchange { get; set; } = AccountLifecycleProtocol.Exchange;
    public string RoutingKey { get; set; } = AccountLifecycleProtocol.RoutingKey;
    public string ProfilesQueue { get; set; } = AccountLifecycleProtocol.ProfilesQueue;
    public string BffQueue { get; set; } = AccountLifecycleProtocol.BffQueue;
    public int MaxRetries { get; set; } = 5;
    public int RetryDelayMilliseconds { get; set; } = 1000;
    public int PrefetchCount { get; set; } = 10;
}

public static class BrokerSettingsValidation
{
    public const string Description =
        "Broker requires a host, port 1-65535, virtual host, username, password, exchange/routing key, " +
        "queue names, 0-100 retries, retry delay 10-60000 ms, prefetch 1-1000, and TLS with a CA certificate " +
        "outside the Testing environment.";

    public static bool IsValidConnection(IRabbitMqConnectionSettings settings, bool requireTls = true) =>
        !string.IsNullOrWhiteSpace(settings.Host) &&
        settings.Port is >= 1 and <= 65535 &&
        !string.IsNullOrWhiteSpace(settings.VirtualHost) &&
        !string.IsNullOrWhiteSpace(settings.Username) &&
        !string.IsNullOrWhiteSpace(settings.Password) &&
        (!requireTls || settings.Tls) &&
        (!settings.Tls || !string.IsNullOrWhiteSpace(settings.CaCertificatePath));

    public static bool IsValid(BrokerSettings settings, bool requireTls = true) =>
        IsValidConnection(settings, requireTls) &&
        !string.IsNullOrWhiteSpace(settings.Exchange) &&
        !string.IsNullOrWhiteSpace(settings.RoutingKey) &&
        !string.IsNullOrWhiteSpace(settings.ProfilesQueue) &&
        !string.IsNullOrWhiteSpace(settings.BffQueue) &&
        settings.MaxRetries is >= 0 and <= 100 &&
        settings.RetryDelayMilliseconds is >= 10 and <= 60000 &&
        settings.PrefetchCount is >= 1 and <= 1000;
}

public static class RabbitMqConnections
{
    public static ConnectionFactory CreateFactory(IRabbitMqConnectionSettings settings, string clientName)
    {
        var factory = new ConnectionFactory
        {
            HostName = settings.Host,
            Port = settings.Port,
            VirtualHost = settings.VirtualHost,
            UserName = settings.Username,
            Password = settings.Password,
            ClientProvidedName = clientName,
            AutomaticRecoveryEnabled = false,
            TopologyRecoveryEnabled = false,
            RequestedConnectionTimeout = TimeSpan.FromSeconds(5),
            HandshakeContinuationTimeout = TimeSpan.FromSeconds(10),
            ContinuationTimeout = TimeSpan.FromSeconds(10),
        };
        factory.Ssl = new SslOption
        {
            Enabled = settings.Tls,
            ServerName = settings.Tls ? settings.Host : string.Empty,
            CertPath = settings.Tls ? settings.CaCertificatePath : string.Empty,
            // The generated local CA has no CRL endpoint; CA-chain and hostname validation remain enabled.
            CheckCertificateRevocation = false,
        };
        return factory;
    }

    public static async Task<IConnection> ConnectAsync(
        IRabbitMqConnectionSettings settings, string clientName, CancellationToken cancellationToken)
    {
        var factory = CreateFactory(settings, clientName);
        return await factory.CreateConnectionAsync(clientName, cancellationToken);
    }
}

public static class RabbitMqTopology
{
    public static async Task ProvisionAccountLifecycleAsync(IChannel channel, BrokerSettings settings, CancellationToken cancellationToken)
    {
        await channel.ExchangeDeclareAsync(settings.Exchange, ExchangeType.Topic, durable: true, autoDelete: false,
            arguments: null, passive: false, noWait: false, cancellationToken: cancellationToken);
        foreach (var queue in new[] { settings.ProfilesQueue, settings.BffQueue })
        {
            await channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false,
                arguments: null, passive: false, noWait: false, cancellationToken: cancellationToken);
            await channel.QueueBindAsync(queue, settings.Exchange, settings.RoutingKey,
                arguments: null, noWait: false, cancellationToken: cancellationToken);
            var retryArguments = new Dictionary<string, object?>
            {
                ["x-dead-letter-exchange"] = string.Empty,
                ["x-dead-letter-routing-key"] = queue,
            };
            await channel.QueueDeclareAsync(queue + AccountLifecycleProtocol.RetrySuffix, durable: true,
                exclusive: false, autoDelete: false, arguments: retryArguments, passive: false, noWait: false,
                cancellationToken: cancellationToken);
            await channel.QueueDeclareAsync(queue + AccountLifecycleProtocol.DeadLetterSuffix, durable: true,
                exclusive: false, autoDelete: false, arguments: null, passive: false, noWait: false,
                cancellationToken: cancellationToken);
        }
    }

    public static async Task ProvisionSocialGraphAsync(IChannel channel, string exchange, CancellationToken cancellationToken)
    {
        await channel.ExchangeDeclareAsync(exchange, ExchangeType.Topic, durable: true, autoDelete: false,
            arguments: null, passive: false, noWait: false, cancellationToken: cancellationToken);
    }

    public static async Task DeleteAccountLifecycleAsync(IChannel channel, BrokerSettings settings, CancellationToken cancellationToken)
    {
        foreach (var queue in new[] { settings.ProfilesQueue, settings.BffQueue })
        {
            foreach (var name in new[]
                     {
                         queue + AccountLifecycleProtocol.DeadLetterSuffix,
                         queue + AccountLifecycleProtocol.RetrySuffix,
                         queue,
                     })
            {
                await channel.QueueDeleteAsync(name, ifUnused: false, ifEmpty: false, noWait: false,
                    cancellationToken: cancellationToken);
            }
        }

        await channel.ExchangeDeleteAsync(settings.Exchange, ifUnused: false, noWait: false, cancellationToken: cancellationToken);
    }
}

public interface IAccountLifecyclePublisher
{
    Task PublishAsync(AccountLifecycleEvent lifecycleEvent, CancellationToken cancellationToken);
}

public sealed class RabbitMqAccountLifecyclePublisher : IAccountLifecyclePublisher, IAsyncDisposable
{
    private readonly BrokerSettings settings;
    private readonly SemaphoreSlim gate = new(1, 1);
    private IConnection? connection;
    private IChannel? channel;

    public RabbitMqAccountLifecyclePublisher(IOptions<BrokerSettings> settings)
    {
        this.settings = settings.Value;
    }

    public async Task PublishAsync(AccountLifecycleEvent lifecycleEvent, CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            var current = await EnsureChannelAsync(cancellationToken);
            using var activity = new System.Diagnostics.Activity("publish-account-lifecycle");
            var properties = new BasicProperties
            {
                ContentType = "application/json",
                DeliveryMode = DeliveryModes.Persistent,
                MessageId = lifecycleEvent.EventId.ToString("D"),
                CorrelationId = lifecycleEvent.CorrelationId,
                Type = lifecycleEvent.EventType,
                AppId = lifecycleEvent.Producer,
                Timestamp = new AmqpTimestamp(lifecycleEvent.OccurredAt.ToUnixTimeSeconds()),
            };
            try
            {
                await current.BasicPublishAsync(
                    settings.Exchange,
                    settings.RoutingKey,
                    mandatory: true,
                    basicProperties: properties,
                    body: AccountLifecycleEventCodec.Serialize(lifecycleEvent),
                    cancellationToken: cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                await ResetAsync();
                throw;
            }
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<IChannel> EnsureChannelAsync(CancellationToken cancellationToken)
    {
        if (connection is { IsOpen: true } && channel is { IsOpen: true }) return channel;
        await ResetAsync();
        connection = await RabbitMqConnections.ConnectAsync(settings, "ourspace-identity-outbox", cancellationToken);
        channel = await connection.CreateChannelAsync(new CreateChannelOptions(
            publisherConfirmationsEnabled: true,
            publisherConfirmationTrackingEnabled: true), cancellationToken);
        return channel;
    }

    private async Task ResetAsync()
    {
        if (channel is not null)
        {
            try { await channel.DisposeAsync(); }
            catch (Exception) when (!System.Diagnostics.Debugger.IsAttached) { }
            channel = null;
        }

        if (connection is not null)
        {
            try { await connection.DisposeAsync(); }
            catch (Exception) when (!System.Diagnostics.Debugger.IsAttached) { }
            connection = null;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await gate.WaitAsync();
        try
        {
            await ResetAsync();
        }
        finally
        {
            gate.Release();
            gate.Dispose();
        }
    }
}

/// <summary>Generic publisher-confirm JSON event publisher for service-owned exchanges.</summary>
public sealed class RabbitMqEventPublisher : IAsyncDisposable
{
    private readonly IRabbitMqConnectionSettings settings;
    private readonly string exchange;
    private readonly string clientName;
    private readonly string appId;
    private readonly SemaphoreSlim gate = new(1, 1);
    private IConnection? connection;
    private IChannel? channel;

    public RabbitMqEventPublisher(IRabbitMqConnectionSettings settings, string exchange, string clientName, string appId)
    {
        this.settings = settings;
        this.exchange = exchange;
        this.clientName = clientName;
        this.appId = appId;
    }

    public async Task PublishAsync(
        string routingKey, Guid messageId, string eventType, string correlationId, DateTimeOffset occurredAt,
        ReadOnlyMemory<byte> body, CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            var current = await EnsureChannelAsync(cancellationToken);
            var properties = new BasicProperties
            {
                ContentType = "application/json",
                DeliveryMode = DeliveryModes.Persistent,
                MessageId = messageId.ToString("D"),
                CorrelationId = correlationId,
                Type = eventType,
                AppId = appId,
                Timestamp = new AmqpTimestamp(occurredAt.ToUnixTimeSeconds()),
            };
            try
            {
                // Consumers bind later for this service exchange; an unroutable publish is still a confirmed
                // exchange-level event and must not poison the publisher channel before queues exist.
                await current.BasicPublishAsync(
                    exchange, routingKey, mandatory: false, basicProperties: properties, body: body,
                    cancellationToken: cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                await ResetAsync();
                throw;
            }
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<IChannel> EnsureChannelAsync(CancellationToken cancellationToken)
    {
        if (connection is { IsOpen: true } && channel is { IsOpen: true }) return channel;
        await ResetAsync();
        connection = await RabbitMqConnections.ConnectAsync(settings, clientName, cancellationToken);
        channel = await connection.CreateChannelAsync(new CreateChannelOptions(
            publisherConfirmationsEnabled: true,
            publisherConfirmationTrackingEnabled: true), cancellationToken);
        return channel;
    }

    private async Task ResetAsync()
    {
        if (channel is not null)
        {
            try { await channel.DisposeAsync(); }
            catch (Exception) when (!System.Diagnostics.Debugger.IsAttached) { }
            channel = null;
        }

        if (connection is not null)
        {
            try { await connection.DisposeAsync(); }
            catch (Exception) when (!System.Diagnostics.Debugger.IsAttached) { }
            connection = null;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await gate.WaitAsync();
        try
        {
            await ResetAsync();
        }
        finally
        {
            gate.Release();
            gate.Dispose();
        }
    }
}

public enum AccountLifecycleHandleResult
{
    Ack,
    Retry,
    DeadLetter,
}

public delegate Task<AccountLifecycleHandleResult> AccountLifecycleMessageHandler(
    AccountLifecycleEvent lifecycleEvent, CancellationToken cancellationToken);

public interface IAccountLifecycleQueueConsumer
{
    Task ConsumeAsync(string queueName, AccountLifecycleMessageHandler handler, CancellationToken cancellationToken);
}

public sealed partial class RabbitMqAccountLifecycleQueueConsumer(
    IOptions<BrokerSettings> settings, ILogger<RabbitMqAccountLifecycleQueueConsumer> logger) : IAccountLifecycleQueueConsumer
{
    private readonly BrokerSettings broker = settings.Value;

    public async Task ConsumeAsync(string queueName, AccountLifecycleMessageHandler handler, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            IConnection? connection = null;
            IChannel? channel = null;
            try
            {
                connection = await RabbitMqConnections.ConnectAsync(broker, "ourspace-lifecycle-consumer", cancellationToken);
                channel = await connection.CreateChannelAsync(new CreateChannelOptions(
                    publisherConfirmationsEnabled: true,
                    publisherConfirmationTrackingEnabled: true), cancellationToken);
                await channel.BasicQosAsync(0, (ushort)broker.PrefetchCount, false, cancellationToken);
                var consumer = new AsyncEventingBasicConsumer(channel);
                consumer.ReceivedAsync += async (_, delivery) =>
                {
                    try
                    {
                        await HandleDeliveryAsync(channel, queueName, delivery, handler, cancellationToken);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                    }
                    catch (Exception exception)
                    {
                        LogDeliveryFailed(logger, queueName, exception);
                    }
                };
                await channel.BasicConsumeAsync(queueName, autoAck: false, consumer: consumer, cancellationToken: cancellationToken);
                LogConsuming(logger, queueName);
                var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                channel.ChannelShutdownAsync += (_, args) =>
                {
                    LogShutdown(logger, queueName, args.ReplyCode, args.ReplyText);
                    closed.TrySetResult();
                    return Task.CompletedTask;
                };
                connection.ConnectionShutdownAsync += (_, args) =>
                {
                    closed.TrySetResult();
                    return Task.CompletedTask;
                };
                using var registration = cancellationToken.Register(() => closed.TrySetCanceled(cancellationToken));
                await closed.Task;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogReconnect(logger, queueName, exception);
            }
            finally
            {
                if (channel is not null)
                {
                    try { await channel.DisposeAsync(); }
                    catch (Exception) when (!System.Diagnostics.Debugger.IsAttached) { }
                }

                if (connection is not null)
                {
                    try { await connection.DisposeAsync(); }
                    catch (Exception) when (!System.Diagnostics.Debugger.IsAttached) { }
                }
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    private async Task HandleDeliveryAsync(
        IChannel channel, string queueName, BasicDeliverEventArgs delivery, AccountLifecycleMessageHandler handler,
        CancellationToken cancellationToken)
    {
        var retryCount = ReadRetryCount(delivery.BasicProperties);
        AccountLifecycleHandleResult result;
        string? error = null;
        if (!AccountLifecycleEventCodec.TryParse(delivery.Body.Span, out var lifecycleEvent, out var parseError))
        {
            result = AccountLifecycleHandleResult.DeadLetter;
            error = parseError;
        }
        else
        {
            try
            {
                result = await handler(lifecycleEvent!, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                result = AccountLifecycleHandleResult.Retry;
                error = exception.Message;
            }
        }

        try
        {
            switch (result)
            {
                case AccountLifecycleHandleResult.Ack:
                    await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, cancellationToken);
                    break;
                case AccountLifecycleHandleResult.Retry when retryCount < broker.MaxRetries:
                    await RepublishAsync(channel, delivery, queueName + AccountLifecycleProtocol.RetrySuffix,
                        retryCount + 1, error, broker.RetryDelayMilliseconds.ToString(CultureInfo.InvariantCulture),
                        cancellationToken);
                    await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, cancellationToken);
                    break;
                default:
                    await RepublishAsync(channel, delivery, queueName + AccountLifecycleProtocol.DeadLetterSuffix,
                        retryCount, error, expiration: null, cancellationToken);
                    await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, cancellationToken);
                    LogDeadLettered(logger, queueName, error);
                    break;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            LogDeliveryFailed(logger, queueName, exception);
            try
            {
                await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: true, cancellationToken);
            }
            catch (Exception) when (!System.Diagnostics.Debugger.IsAttached)
            {
            }
        }
    }

    private static async Task RepublishAsync(
        IChannel channel, BasicDeliverEventArgs delivery, string routingKey, int retryCount, string? error,
        string? expiration, CancellationToken cancellationToken)
    {
        var headers = delivery.BasicProperties.Headers is null
            ? new Dictionary<string, object?>()
            : new Dictionary<string, object?>(delivery.BasicProperties.Headers);
        headers["x-retry-count"] = retryCount;
        if (!string.IsNullOrEmpty(error))
        {
            var truncated = error.Length <= 500 ? error : error[..500];
            headers["x-error"] = Encoding.UTF8.GetBytes(truncated);
        }

        var properties = new BasicProperties
        {
            ContentType = delivery.BasicProperties.ContentType ?? "application/json",
            DeliveryMode = DeliveryModes.Persistent,
            MessageId = delivery.BasicProperties.MessageId,
            CorrelationId = delivery.BasicProperties.CorrelationId,
            Type = delivery.BasicProperties.Type,
            AppId = delivery.BasicProperties.AppId,
            Expiration = expiration,
            Headers = headers,
        };
        await channel.BasicPublishAsync(
            exchange: string.Empty,
            routingKey: routingKey,
            mandatory: true,
            basicProperties: properties,
            body: delivery.Body,
            cancellationToken: cancellationToken);
    }

    private static int ReadRetryCount(IReadOnlyBasicProperties properties)
    {
        if (properties.Headers is null || !properties.Headers.TryGetValue("x-retry-count", out var value) || value is null)
            return 0;
        return value switch
        {
            byte unsignedByte => unsignedByte,
            sbyte signedByte => signedByte,
            short int16 => int16,
            ushort uint16 => uint16,
            int int32 => int32,
            uint uint32 when uint32 <= int.MaxValue => (int)uint32,
            long int64 when int64 is >= 0 and <= int.MaxValue => (int)int64,
            byte[] bytes when int.TryParse(Encoding.ASCII.GetString(bytes), NumberStyles.None,
                CultureInfo.InvariantCulture, out var parsed) => parsed,
            _ => 0,
        };
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Consuming account lifecycle events from {Queue}.")]
    private static partial void LogConsuming(ILogger logger, string queue);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Account lifecycle consumer for {Queue} disconnected; reconnecting.")]
    private static partial void LogReconnect(ILogger logger, string queue, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Account lifecycle delivery failed for {Queue}.")]
    private static partial void LogDeliveryFailed(ILogger logger, string queue, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Account lifecycle channel shut down for {Queue}: {ReplyCode} {ReplyText}.")]
    private static partial void LogShutdown(ILogger logger, string queue, ushort replyCode, string replyText);

    [LoggerMessage(Level = LogLevel.Error, Message = "Account lifecycle message dead-lettered from {Queue}: {Error}.")]
    private static partial void LogDeadLettered(ILogger logger, string queue, string? error);
}
