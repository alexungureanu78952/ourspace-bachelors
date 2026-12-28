using OurSpace.SocialGraph.Domain;

namespace OurSpace.SocialGraph.Application;

/// <summary>
/// Read-only authoritative relationship/block decisions for trusted services. Account eligibility is checked
/// separately by the caller through Identity; this use case owns only social-graph state.
/// </summary>
public sealed class GraphAuthorizationOperations(IGraphStore store)
{
    public const int MaxAuthorizationBatchSize = 200;

    public async Task<RelationshipAuthorizationResponse> EvaluateRelationshipsAsync(
        Guid viewerId, IReadOnlyCollection<Guid> targetIds, CancellationToken cancellationToken)
    {
        if (viewerId == Guid.Empty) throw new GraphValidationException("Viewer ID is required.");
        if (targetIds.Count > MaxAuthorizationBatchSize)
            throw new GraphValidationException($"At most {MaxAuthorizationBatchSize} target IDs can be evaluated at once.");
        if (targetIds.Any(id => id == Guid.Empty))
            throw new GraphValidationException("Target IDs must be nonempty.");

        var ids = targetIds.Distinct().ToArray();
        if (ids.Length == 0) return new RelationshipAuthorizationResponse(viewerId, []);
        var items = await store.EvaluateRelationshipsAsync(viewerId, ids, cancellationToken);
        return new RelationshipAuthorizationResponse(viewerId, items);
    }
}
