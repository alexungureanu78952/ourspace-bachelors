using Microsoft.Extensions.Options;
using OurSpace.Bff.Infrastructure;
using OurSpace.Hosting;

namespace OurSpace.Bff.Api;

public sealed class BffAccountLifecycleConsumer(
    IAccountLifecycleQueueConsumer broker,
    IServiceScopeFactory scopes,
    IOptions<BrokerSettings> settings) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await broker.ConsumeAsync(settings.Value.BffQueue, async (lifecycleEvent, cancellationToken) =>
            {
                using var scope = scopes.CreateScope();
                var handler = scope.ServiceProvider.GetRequiredService<BffAccountLifecycleHandler>();
                return await handler.HandleAsync(lifecycleEvent, cancellationToken);
            }, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }
}
