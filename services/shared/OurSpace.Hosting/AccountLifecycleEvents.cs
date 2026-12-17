using System.Text.Json;

namespace OurSpace.Hosting;

public static class AccountLifecycleProtocol
{
    public const string Exchange = "ourspace.account-lifecycle";
    public const string RoutingKey = "account.status-changed";
    public const string EventType = "identity.account-status-changed.v1";
    public const int SchemaVersion = 1;
    public const string Producer = "identity";
    public const string ProfilesQueue = "ourspace.profiles.account-lifecycle";
    public const string BffQueue = "ourspace.bff.account-lifecycle";
    public const string RetrySuffix = ".retry";
    public const string DeadLetterSuffix = ".dead";
    public static readonly string[] Statuses = ["Active", "Suspended", "DeletionRequested"];
}

public sealed record AccountLifecycleEvent(
    Guid EventId,
    string EventType,
    int SchemaVersion,
    string Producer,
    Guid AccountId,
    long AccountVersion,
    DateTimeOffset OccurredAt,
    string CorrelationId,
    string? CausationId,
    string Status);

public static class AccountLifecycleEventCodec
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static byte[] Serialize(AccountLifecycleEvent lifecycleEvent) =>
        JsonSerializer.SerializeToUtf8Bytes(lifecycleEvent, Json);

    public static bool TryParse(ReadOnlySpan<byte> body, out AccountLifecycleEvent? lifecycleEvent, out string error)
    {
        lifecycleEvent = null;
        error = string.Empty;
        AccountLifecycleEvent? candidate;
        try
        {
            candidate = JsonSerializer.Deserialize<AccountLifecycleEvent>(body, Json);
        }
        catch (JsonException exception)
        {
            error = "Malformed event JSON: " + exception.Message;
            return false;
        }

        if (candidate is null)
        {
            error = "Empty event payload.";
            return false;
        }

        if (!string.Equals(candidate.EventType, AccountLifecycleProtocol.EventType, StringComparison.Ordinal) ||
            candidate.SchemaVersion != AccountLifecycleProtocol.SchemaVersion)
        {
            error = "Unsupported event type or schema version.";
            return false;
        }

        if (candidate.EventId == Guid.Empty || candidate.AccountId == Guid.Empty || candidate.AccountVersion < 1 ||
            string.IsNullOrWhiteSpace(candidate.Producer) || string.IsNullOrWhiteSpace(candidate.CorrelationId) ||
            candidate.OccurredAt == default ||
            !AccountLifecycleProtocol.Statuses.Contains(candidate.Status, StringComparer.Ordinal))
        {
            error = "Invalid account lifecycle event envelope.";
            return false;
        }

        lifecycleEvent = candidate;
        return true;
    }
}
