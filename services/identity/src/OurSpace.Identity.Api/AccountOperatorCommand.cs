using Microsoft.EntityFrameworkCore;
using OurSpace.Identity.Infrastructure;

namespace OurSpace.Identity.Api;

/// <summary>
/// Identity-owned operator commands for account suspension and reactivation. These are explicit local commands,
/// never unauthenticated HTTP administration endpoints, and use the same versioned lifecycle service as the API.
/// </summary>
public static class AccountOperatorCommand
{
    private const string Usage =
        "Usage: --suspend-account <account-guid> --expected-version <version> [--correlation-id <id>] " +
        "or --reactivate-account <account-guid> --expected-version <version> [--correlation-id <id>]";

    public static bool IsRequested(IReadOnlyList<string> args) =>
        args.Any(argument => argument is "--suspend-account" or "--reactivate-account");

    public static async Task<int> TryRunAsync(
        IReadOnlyList<string> args,
        IServiceProvider services,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken)
    {
        if (!TryParse(args, out var accountId, out var expectedVersion, out var target, out var correlationId, out var parseError))
        {
            error.WriteLine(parseError);
            error.WriteLine(Usage);
            return 2;
        }

        await using var scope = services.CreateAsyncScope();
        var lifecycle = scope.ServiceProvider.GetRequiredService<AccountLifecycleService>();
        try
        {
            var transition = await lifecycle.TransitionAsync(
                accountId, expectedVersion, target, correlationId, null, cancellationToken);
            output.WriteLine(
                $"Account {accountId:D} status={transition.Status} version={transition.Version} " +
                $"changed={(transition.Changed ? "true" : "false")}");
            return 0;
        }
        catch (AccountLifecycleConflictException exception)
        {
            error.WriteLine(exception.Message);
            return 1;
        }
        catch (AccountTransitionException exception)
        {
            error.WriteLine(exception.Message);
            return 1;
        }
        catch (DbUpdateException exception)
        {
            error.WriteLine("The account transition could not be saved: " + exception.Message);
            return 1;
        }
    }

    private static bool TryParse(
        IReadOnlyList<string> args,
        out Guid accountId,
        out long expectedVersion,
        out AccountStatus target,
        out string? correlationId,
        out string error)
    {
        accountId = Guid.Empty;
        expectedVersion = 0;
        target = AccountStatus.Active;
        correlationId = null;
        error = string.Empty;
        var hasTarget = false;
        var hasVersion = false;
        for (var index = 0; index < args.Count; index += 2)
        {
            var flag = args[index];
            if (flag is not ("--suspend-account" or "--reactivate-account" or "--expected-version" or "--correlation-id"))
            {
                error = "Unknown or unexpected operator argument: " + flag;
                return false;
            }

            if (index + 1 >= args.Count)
            {
                error = "Missing value for " + flag + ".";
                return false;
            }

            var value = args[index + 1];
            if (flag is "--suspend-account" or "--reactivate-account")
            {
                if (hasTarget)
                {
                    error = "Specify exactly one of --suspend-account or --reactivate-account.";
                    return false;
                }

                if (!Guid.TryParse(value, out accountId) || accountId == Guid.Empty)
                {
                    error = "The account ID must be a nonempty GUID.";
                    return false;
                }

                target = flag == "--suspend-account" ? AccountStatus.Suspended : AccountStatus.Active;
                hasTarget = true;
            }
            else if (flag == "--expected-version")
            {
                if (hasVersion)
                {
                    error = "Specify --expected-version once.";
                    return false;
                }

                if (!long.TryParse(value, System.Globalization.NumberStyles.None,
                        System.Globalization.CultureInfo.InvariantCulture, out expectedVersion) ||
                    expectedVersion < 1)
                {
                    error = "Expected version must be a positive integer.";
                    return false;
                }

                hasVersion = true;
            }
            else
            {
                if (correlationId is not null)
                {
                    error = "Specify --correlation-id once.";
                    return false;
                }

                if (string.IsNullOrWhiteSpace(value) || value.Length > 100 || value.Any(char.IsControl))
                {
                    error = "Correlation ID must be 1-100 printable characters.";
                    return false;
                }

                correlationId = value;
            }
        }

        if (!hasTarget || !hasVersion)
        {
            error = "Both an account action and --expected-version are required.";
            return false;
        }

        return true;
    }
}
