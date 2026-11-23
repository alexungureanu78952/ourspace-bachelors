using Microsoft.AspNetCore.Identity;
using OurSpace.Identity.Infrastructure;

namespace OurSpace.Identity.Api;

/// <summary>
/// Ensures the <c>admin</c> role exists and grants it to the configured account IDs. Administrators are the only
/// accounts allowed to decide appealed moderation reviews.
/// </summary>
public sealed partial class AdminRoleBootstrap(
    IServiceScopeFactory scopes,
    IConfiguration configuration,
    ILogger<AdminRoleBootstrap> logger) : IHostedService
{
    public const string Role = "admin";

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var ids = configuration.GetSection("Admin:UserIds").GetChildren()
            .Select(item => Guid.TryParse(item.Value, out var id) ? id : Guid.Empty)
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToArray();
        if (ids.Length == 0) return;

        using var scope = scopes.CreateScope();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUserAccount>>();
        if (!await roles.RoleExistsAsync(Role))
        {
            var created = await roles.CreateAsync(new IdentityRole<Guid>(Role));
            if (!created.Succeeded)
            {
                LogRoleCreationFailed(logger, string.Join("; ", created.Errors.Select(error => error.Description)));
                return;
            }
        }

        foreach (var id in ids)
        {
            var user = await users.FindByIdAsync(id.ToString());
            if (user is null)
            {
                LogMissingAccount(logger, id);
                continue;
            }

            if (await users.IsInRoleAsync(user, Role)) continue;
            var granted = await users.AddToRoleAsync(user, Role);
            if (!granted.Succeeded)
            {
                LogGrantFailed(logger, id, string.Join("; ", granted.Errors.Select(error => error.Description)));
                continue;
            }

            // Existing authorizations carry the claims captured at sign-in. Rotate the stamp so the next
            // refresh requires a fresh sign-in that includes the admin role.
            await users.UpdateSecurityStampAsync(user);
            LogGranted(logger, id);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Error, Message = "Could not create the admin role: {Errors}")]
    private static partial void LogRoleCreationFailed(ILogger logger, string errors);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Configured administrator {UserId} does not exist.")]
    private static partial void LogMissingAccount(ILogger logger, Guid userId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Could not grant admin to {UserId}: {Errors}")]
    private static partial void LogGrantFailed(ILogger logger, Guid userId, string errors);

    [LoggerMessage(Level = LogLevel.Information, Message = "Granted the admin role to {UserId}.")]
    private static partial void LogGranted(ILogger logger, Guid userId);
}
