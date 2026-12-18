using Microsoft.EntityFrameworkCore;
using OurSpace.Profiles.Application;

namespace OurSpace.Profiles.Infrastructure;

/// <summary>
/// Applies the artifact retention policy with set-based PostgreSQL statements. Published artifacts are never
/// deleted (publication audits and moderation reviews keep referencing them); after the window their heavy HTML
/// bytes are purged and the row remains as history. Never-published artifacts are deleted, which cascades only to
/// short-lived preview sessions.
/// </summary>
public sealed class EfArtifactRetentionStore(ProfilesDbContext database) : IArtifactRetentionStore
{
    public async Task<ArtifactRetentionResult> CollectAsync(
        ArtifactRetentionPolicy policy, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(policy);
        var utc = now.ToUniversalTime();
        var publishedCutoff = utc.AddDays(-policy.PublishedDays);
        var unpublishedCutoff = utc.AddDays(-policy.UnpublishedDays);
        var auditCutoff = utc.AddDays(-policy.AuditDays);

        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);

        // Keep the newest published versions and everything inside the time window. The current publication,
        // the latest build and artifacts with a live moderation review are always excluded.
        var purged = await database.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE "ProfileArtifacts" AS a
            SET "Html" = '', "PurgedAt" = {utc}
            WHERE a."Id" IN (
                SELECT candidate."Id"
                FROM (
                    SELECT artifact."Id", artifact."ProfileId", artifact."CreatedAt",
                           ROW_NUMBER() OVER (
                               PARTITION BY artifact."ProfileId"
                               ORDER BY artifact."CreatedAt" DESC, artifact."Id" DESC) AS rank
                    FROM "ProfileArtifacts" AS artifact
                    WHERE artifact."PurgedAt" IS NULL
                      AND EXISTS (
                          SELECT 1 FROM "PublicationAudits" AS audit
                          WHERE audit."NewArtifactId" = artifact."Id")
                ) AS candidate
                JOIN "ProfilePublications" AS publication ON publication."ProfileId" = candidate."ProfileId"
                WHERE candidate.rank > {policy.PublishedVersionsToKeep}
                  AND candidate."CreatedAt" < {publishedCutoff}
                  AND (publication."ArtifactId" IS NULL OR publication."ArtifactId" <> candidate."Id")
                  AND NOT EXISTS (
                      SELECT 1 FROM "ModerationReviews" AS review
                      WHERE review."ArtifactId" = candidate."Id"
                        AND review."Status" IN ('pending_ai', 'pending_human'))
                  AND EXISTS (
                      SELECT 1 FROM "ProfileArtifacts" AS newer
                      WHERE newer."ProfileId" = candidate."ProfileId"
                        AND (newer."CreatedAt" > candidate."CreatedAt"
                             OR (newer."CreatedAt" = candidate."CreatedAt" AND newer."Id" > candidate."Id")))
                LIMIT {policy.BatchSize}
            )
            """, cancellationToken);

        // Delete only artifacts that were never published, are not referenced by any review, validation,
        // revocation or publication, and are not the profile's latest build.
        var deleted = await database.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE FROM "ProfileArtifacts" AS a
            WHERE a."Id" IN (
                SELECT candidate."Id"
                FROM "ProfileArtifacts" AS candidate
                WHERE candidate."PurgedAt" IS NULL
                  AND candidate."CreatedAt" < {unpublishedCutoff}
                  AND NOT EXISTS (
                      SELECT 1 FROM "PublicationAudits" AS audit
                      WHERE audit."NewArtifactId" = candidate."Id"
                         OR audit."PreviousArtifactId" = candidate."Id")
                  AND NOT EXISTS (
                      SELECT 1 FROM "ModerationReviews" AS review WHERE review."ArtifactId" = candidate."Id")
                  AND NOT EXISTS (
                      SELECT 1 FROM "PublicationValidations" AS validation
                      WHERE validation."ArtifactId" = candidate."Id")
                  AND NOT EXISTS (
                      SELECT 1 FROM "ArtifactRevocations" AS revocation
                      WHERE revocation."ArtifactId" = candidate."Id")
                  AND NOT EXISTS (
                      SELECT 1 FROM "ProfilePublications" AS publication
                      WHERE publication."ArtifactId" = candidate."Id")
                  AND EXISTS (
                      SELECT 1 FROM "ProfileArtifacts" AS newer
                      WHERE newer."ProfileId" = candidate."ProfileId"
                        AND (newer."CreatedAt" > candidate."CreatedAt"
                             OR (newer."CreatedAt" = candidate."CreatedAt" AND newer."Id" > candidate."Id")))
                LIMIT {policy.BatchSize}
            )
            """, cancellationToken);

        var deletedAudits = policy.AuditDays > 0
            ? await database.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM "PublicationAudits"
                WHERE "Id" IN (
                    SELECT "Id" FROM "PublicationAudits"
                    WHERE "CreatedAt" < {auditCutoff}
                    LIMIT {policy.BatchSize}
                )
                """, cancellationToken)
            : 0;

        await transaction.CommitAsync(cancellationToken);
        return new ArtifactRetentionResult(purged, deleted, deletedAudits);
    }
}
