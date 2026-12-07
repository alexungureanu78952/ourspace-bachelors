using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OurSpace.Profiles.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ArtifactRetention : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "PurgedAt",
                table: "ProfileArtifacts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProfileArtifacts_PurgedAt",
                table: "ProfileArtifacts",
                column: "PurgedAt");

            // ADR-003 keeps artifacts immutable, but retention must be able to clear the heavy HTML bytes exactly
            // once. Every other column (and any second update) still fails.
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

                DROP TRIGGER IF EXISTS "TR_ProfileArtifacts_Immutable" ON "ProfileArtifacts";
                CREATE TRIGGER "TR_ProfileArtifacts_Immutable" BEFORE UPDATE ON "ProfileArtifacts"
                    FOR EACH ROW EXECUTE FUNCTION profile_artifacts_guard_update();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS "TR_ProfileArtifacts_Immutable" ON "ProfileArtifacts";
                CREATE TRIGGER "TR_ProfileArtifacts_Immutable" BEFORE UPDATE ON "ProfileArtifacts"
                    FOR EACH ROW EXECUTE FUNCTION profile_revisions_reject_update();
                DROP FUNCTION IF EXISTS profile_artifacts_guard_update();
                """);

            migrationBuilder.DropIndex(
                name: "IX_ProfileArtifacts_PurgedAt",
                table: "ProfileArtifacts");

            migrationBuilder.DropColumn(
                name: "PurgedAt",
                table: "ProfileArtifacts");
        }
    }
}
