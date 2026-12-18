using Microsoft.Extensions.Options;
using OurSpace.Hosting;
using OurSpace.Profiles.Infrastructure;

namespace OurSpace.Profiles.Api;

public sealed class ProfilesAccountLifecycleConsumer(
    IAccountLifecycleQueueConsumer broker,
    IServiceScopeFactory scopes,
    IOptions<BrokerSettings> settings) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await broker.ConsumeAsync(settings.Value.ProfilesQueue, async (lifecycleEvent, cancellationToken) =>
            {
                using var scope = scopes.CreateScope();
                var handler = scope.ServiceProvider.GetRequiredService<ProfilesAccountLifecycleHandler>();
                return await handler.HandleAsync(lifecycleEvent, cancellationToken);
            }, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }
}
