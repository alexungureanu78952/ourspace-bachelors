using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OurSpace.Profiles.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ArtifactReplay : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ReplayArtifactId",
                table: "BuildJobs",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_BuildJobs_ReplayArtifactId",
                table: "BuildJobs",
                column: "ReplayArtifactId");

            // A cold artifact may be materialized once from its saved recipe. Its identity, provenance and
            // creation time stay immutable; only the derived HTML rendition fields may change.
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION profile_artifacts_guard_update() RETURNS trigger AS $$
                BEGIN
                    IF OLD."PurgedAt" IS NULL AND NEW."PurgedAt" IS NOT NULL AND NEW."Html" = ''
                       AND (to_jsonb(OLD) - 'Html' - 'PurgedAt') = (to_jsonb(NEW) - 'Html' - 'PurgedAt')
                    THEN
                        RETURN NEW;
                    END IF;
                    IF OLD."PurgedAt" IS NOT NULL AND NEW."PurgedAt" IS NULL AND NEW."Html" <> ''
                       AND NEW."Id" = OLD."Id" AND NEW."ProfileId" = OLD."ProfileId"
                       AND NEW."RevisionId" = OLD."RevisionId" AND NEW."BuildJobId" = OLD."BuildJobId"
                       AND NEW."BuildAttemptId" = OLD."BuildAttemptId"
                       AND NEW."ContentVersion" = OLD."ContentVersion"
                       AND NEW."SourceDigest" = OLD."SourceDigest" AND NEW."CreatedAt" = OLD."CreatedAt"
                       AND NEW."AvatarAssetId" IS NOT DISTINCT FROM OLD."AvatarAssetId"
                    THEN
                        RETURN NEW;
                    END IF;
                    RAISE EXCEPTION '% rows are immutable', TG_TABLE_NAME
                        USING ERRCODE = 'integrity_constraint_violation';
                END;
                $$ LANGUAGE plpgsql;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION profile_artifacts_guard_update() RETURNS trigger AS $$
                BEGIN
                    IF OLD."PurgedAt" IS NULL AND NEW."PurgedAt" IS NOT NULL AND NEW."Html" = ''
                       AND (to_jsonb(OLD) - 'Html' - 'PurgedAt') = (to_jsonb(NEW) - 'Html' - 'PurgedAt')
                    THEN
                        RETURN NEW;
                    END IF;
                    RAISE EXCEPTION '% rows are immutable', TG_TABLE_NAME
                        USING ERRCODE = 'integrity_constraint_violation';
                END;
                $$ LANGUAGE plpgsql;
                """);

            migrationBuilder.DropIndex(
                name: "IX_BuildJobs_ReplayArtifactId",
                table: "BuildJobs");

            migrationBuilder.DropColumn(
                name: "ReplayArtifactId",
                table: "BuildJobs");
        }
    }
}
