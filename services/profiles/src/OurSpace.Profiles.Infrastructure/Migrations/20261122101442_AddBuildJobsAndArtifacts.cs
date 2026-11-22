using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OurSpace.Profiles.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddBuildJobsAndArtifacts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "BuildJobs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfileId = table.Column<Guid>(type: "uuid", nullable: false),
                    RevisionId = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    RuntimeVersion = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    PolicyVersion = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    DataSnapshot = table.Column<string>(type: "jsonb", nullable: false),
                    AttemptCount = table.Column<int>(type: "integer", nullable: false),
                    MaxAttempts = table.Column<int>(type: "integer", nullable: false),
                    FencingToken = table.Column<long>(type: "bigint", nullable: false),
                    LeaseExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CancellationRequested = table.Column<bool>(type: "boolean", nullable: false),
                    ArtifactId = table.Column<Guid>(type: "uuid", nullable: true),
                    Diagnostics = table.Column<string>(type: "jsonb", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BuildJobs", x => x.Id);
                    table.CheckConstraint("CK_BuildJobs_Artifact", "(\"Status\" = 'succeeded') = (\"ArtifactId\" IS NOT NULL)");
                    table.CheckConstraint("CK_BuildJobs_Attempts", "\"AttemptCount\" BETWEEN 0 AND \"MaxAttempts\"");
                    table.CheckConstraint("CK_BuildJobs_Lease", "(\"Status\" = 'running') = (\"LeaseExpiresAt\" IS NOT NULL)");
                    table.CheckConstraint("CK_BuildJobs_Status", "\"Status\" IN ('queued', 'running', 'succeeded', 'failed', 'rejected', 'cancelled')");
                    table.ForeignKey(
                        name: "FK_BuildJobs_ProfileRevisions_RevisionId",
                        column: x => x.RevisionId,
                        principalTable: "ProfileRevisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "BuildAttempts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    JobId = table.Column<Guid>(type: "uuid", nullable: false),
                    AttemptNumber = table.Column<int>(type: "integer", nullable: false),
                    FencingToken = table.Column<long>(type: "bigint", nullable: false),
                    WorkerId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    FinishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Outcome = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    Diagnostics = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BuildAttempts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BuildAttempts_BuildJobs_JobId",
                        column: x => x.JobId,
                        principalTable: "BuildJobs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ProfileArtifacts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfileId = table.Column<Guid>(type: "uuid", nullable: false),
                    RevisionId = table.Column<Guid>(type: "uuid", nullable: false),
                    BuildJobId = table.Column<Guid>(type: "uuid", nullable: false),
                    BuildAttemptId = table.Column<Guid>(type: "uuid", nullable: false),
                    ArtifactFormatVersion = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    RuntimeVersion = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    PolicyVersion = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SourceDigest = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                    RuntimeDigest = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                    HtmlDigest = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                    HeadersDigest = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                    Html = table.Column<string>(type: "text", nullable: false),
                    Headers = table.Column<string>(type: "jsonb", nullable: false),
                    Metadata = table.Column<string>(type: "jsonb", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProfileArtifacts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProfileArtifacts_BuildAttempts_BuildAttemptId",
                        column: x => x.BuildAttemptId,
                        principalTable: "BuildAttempts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProfileArtifacts_ProfileRevisions_RevisionId",
                        column: x => x.RevisionId,
                        principalTable: "ProfileRevisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PreviewSessions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ArtifactId = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    TokenHash = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PreviewSessions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PreviewSessions_ProfileArtifacts_ArtifactId",
                        column: x => x.ArtifactId,
                        principalTable: "ProfileArtifacts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BuildAttempts_JobId_AttemptNumber",
                table: "BuildAttempts",
                columns: new[] { "JobId", "AttemptNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BuildJobs_OwnerId",
                table: "BuildJobs",
                column: "OwnerId");

            migrationBuilder.CreateIndex(
                name: "IX_BuildJobs_RevisionId",
                table: "BuildJobs",
                column: "RevisionId");

            migrationBuilder.CreateIndex(
                name: "IX_BuildJobs_Status_CreatedAt",
                table: "BuildJobs",
                columns: new[] { "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_PreviewSessions_ArtifactId",
                table: "PreviewSessions",
                column: "ArtifactId");

            migrationBuilder.CreateIndex(
                name: "IX_PreviewSessions_ExpiresAt",
                table: "PreviewSessions",
                column: "ExpiresAt");

            migrationBuilder.CreateIndex(
                name: "IX_PreviewSessions_TokenHash",
                table: "PreviewSessions",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProfileArtifacts_BuildAttemptId",
                table: "ProfileArtifacts",
                column: "BuildAttemptId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProfileArtifacts_RevisionId",
                table: "ProfileArtifacts",
                column: "RevisionId");

            // ADR-003: artifacts are immutable, like revisions.
            migrationBuilder.Sql("""
                CREATE TRIGGER "TR_ProfileArtifacts_Immutable" BEFORE UPDATE ON "ProfileArtifacts"
                    FOR EACH ROW EXECUTE FUNCTION profile_revisions_reject_update();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PreviewSessions");

            migrationBuilder.DropTable(
                name: "ProfileArtifacts");

            migrationBuilder.DropTable(
                name: "BuildAttempts");

            migrationBuilder.DropTable(
                name: "BuildJobs");
        }
    }
}
