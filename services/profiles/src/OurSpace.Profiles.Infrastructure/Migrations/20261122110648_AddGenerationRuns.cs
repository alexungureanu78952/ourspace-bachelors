using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OurSpace.Profiles.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddGenerationRuns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "GenerationRuns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfileId = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Prompt = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    BaseRevisionId = table.Column<Guid>(type: "uuid", nullable: true),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    MaxModelCalls = table.Column<int>(type: "integer", nullable: false),
                    ModelCalls = table.Column<int>(type: "integer", nullable: false),
                    ProviderRetries = table.Column<int>(type: "integer", nullable: false),
                    MaxTokens = table.Column<int>(type: "integer", nullable: false),
                    TokensUsed = table.Column<int>(type: "integer", nullable: false),
                    FencingToken = table.Column<long>(type: "bigint", nullable: false),
                    LeaseExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CancellationRequested = table.Column<bool>(type: "boolean", nullable: false),
                    CurrentRevisionId = table.Column<Guid>(type: "uuid", nullable: true),
                    CurrentBuildJobId = table.Column<Guid>(type: "uuid", nullable: true),
                    ResultArtifactId = table.Column<Guid>(type: "uuid", nullable: true),
                    Feedback = table.Column<string>(type: "jsonb", nullable: false),
                    Diagnostics = table.Column<string>(type: "jsonb", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GenerationRuns", x => x.Id);
                    table.CheckConstraint("CK_GenerationRuns_Budget", "\"ModelCalls\" BETWEEN 0 AND \"MaxModelCalls\" AND \"TokensUsed\" >= 0");
                    table.CheckConstraint("CK_GenerationRuns_Lease", "(\"Status\" = 'generating') = (\"LeaseExpiresAt\" IS NOT NULL)");
                    table.CheckConstraint("CK_GenerationRuns_Result", "(\"Status\" = 'succeeded') = (\"ResultArtifactId\" IS NOT NULL)");
                    table.CheckConstraint("CK_GenerationRuns_Status", "\"Status\" IN ('queued', 'generating', 'building', 'succeeded', 'failed', 'exhausted', 'cancelled')");
                    table.ForeignKey(
                        name: "FK_GenerationRuns_Profiles_ProfileId",
                        column: x => x.ProfileId,
                        principalTable: "Profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "GenerationSteps",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RunId = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    FencingToken = table.Column<long>(type: "bigint", nullable: false),
                    WorkerId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Outcome = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    Provider = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Model = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    PromptVersion = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    InputTokens = table.Column<int>(type: "integer", nullable: false),
                    OutputTokens = table.Column<int>(type: "integer", nullable: false),
                    LatencyMs = table.Column<int>(type: "integer", nullable: false),
                    RevisionId = table.Column<Guid>(type: "uuid", nullable: true),
                    BuildJobId = table.Column<Guid>(type: "uuid", nullable: true),
                    BuildOutcome = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    Diagnostics = table.Column<string>(type: "jsonb", nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    FinishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GenerationSteps", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GenerationSteps_GenerationRuns_RunId",
                        column: x => x.RunId,
                        principalTable: "GenerationRuns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_GenerationRuns_CurrentBuildJobId",
                table: "GenerationRuns",
                column: "CurrentBuildJobId");

            migrationBuilder.CreateIndex(
                name: "IX_GenerationRuns_OwnerId_CreatedAt",
                table: "GenerationRuns",
                columns: new[] { "OwnerId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_GenerationRuns_ProfileId_Active",
                table: "GenerationRuns",
                column: "ProfileId",
                unique: true,
                filter: "\"Status\" IN ('queued', 'generating', 'building')");

            migrationBuilder.CreateIndex(
                name: "IX_GenerationRuns_Status_CreatedAt",
                table: "GenerationRuns",
                columns: new[] { "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_GenerationSteps_RunId_Number",
                table: "GenerationSteps",
                columns: new[] { "RunId", "Number" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "GenerationSteps");

            migrationBuilder.DropTable(
                name: "GenerationRuns");
        }
    }
}
