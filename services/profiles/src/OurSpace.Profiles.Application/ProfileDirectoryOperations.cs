using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Application;

/// <summary>
/// Authenticated profile lookup for trusted application surfaces such as friend search and relationship lists.
/// Only minimal display metadata is returned; unpublished profile content and account identifiers beyond the
/// public owner key are never exposed here.
/// </summary>
public sealed class ProfileDirectoryOperations(
    IProfileDirectoryStore directory, IProfileStore profiles, ICurrentUser currentUser,
    IAccountEligibilityService eligibility)
{
    public const int MinQueryLength = 2;
    public const int MaxQueryLength = 100;
    public const int MaxResults = 10;
    public const int MaxSummaries = 100;
    private const int CandidateLimit = 50;

    private readonly ProfileAccess access = new(currentUser, profiles, eligibility);

    public async Task<IReadOnlyList<ProfileSummary>> SearchAsync(
        string? query, CancellationToken cancellationToken)
    {
        var userId = await access.RequireUserAsync(cancellationToken);
        var normalized = NormalizeQuery(query);
        if (normalized.Length > MaxQueryLength)
            throw new ProfileValidationException($"Search query must be at most {MaxQueryLength} characters.");
        if (normalized.Length < MinQueryLength) return [];

        var candidates = await directory.SearchAsync(
            normalized, userId, CandidateLimit, cancellationToken);
        return candidates
            .OrderBy(profile => Rank(profile, normalized))
            .ThenBy(profile => profile.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(profile => profile.Handle, StringComparer.OrdinalIgnoreCase)
            .Take(MaxResults)
            .Select(ToSummary)
            .ToList();
    }

    public async Task<IReadOnlyList<ProfileSummary>> GetSummariesAsync(
        IReadOnlyCollection<Guid> ownerIds, CancellationToken cancellationToken)
    {
        await access.RequireUserAsync(cancellationToken);
        var ids = ownerIds.Distinct().ToArray();
        if (ids.Length == 0) return [];
        if (ids.Length > MaxSummaries)
            throw new ProfileValidationException($"At most {MaxSummaries} profile summaries can be requested.");
        if (ids.Any(id => id == Guid.Empty))
            throw new ProfileValidationException("Account IDs must be nonempty.");
        return (await directory.FindByOwnersAsync(ids, cancellationToken))
            .Select(ToSummary)
            .ToList();
    }

    private static string NormalizeQuery(string? query)
    {
        var trimmed = (query ?? string.Empty).Trim();
        if (trimmed.StartsWith('@')) trimmed = trimmed[1..].TrimStart();
        return trimmed;
    }

    private static int Rank(Profile profile, string query)
    {
        if (profile.Handle.Equals(query, StringComparison.OrdinalIgnoreCase)) return 0;
        if (profile.Handle.StartsWith(query, StringComparison.OrdinalIgnoreCase)) return 1;
        if (profile.DisplayName.Equals(query, StringComparison.OrdinalIgnoreCase)) return 2;
        if (profile.DisplayName.StartsWith(query, StringComparison.OrdinalIgnoreCase)) return 3;
        if (profile.Handle.Contains(query, StringComparison.OrdinalIgnoreCase)) return 4;
        return 5;
    }

    private static ProfileSummary ToSummary(Profile profile) => new(
        profile.OwnerId,
        profile.Handle,
        profile.DisplayName,
        profile.GetContent().Avatar?.AssetId);
}
