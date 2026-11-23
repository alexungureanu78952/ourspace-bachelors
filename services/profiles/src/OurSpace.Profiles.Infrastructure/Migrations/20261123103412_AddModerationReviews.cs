using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OurSpace.Profiles.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddModerationReviews : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ModerationReviewId",
                table: "PublicationAudits",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ModerationReviews",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfileId = table.Column<Guid>(type: "uuid", nullable: false),
                    ArtifactId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    AiAttemptCount = table.Column<int>(type: "integer", nullable: false),
                    FencingToken = table.Column<long>(type: "bigint", nullable: false),
                    LeaseExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AiProvider = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    AiModel = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    AiCategories = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    AiReason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    HumanReviewerId = table.Column<Guid>(type: "uuid", nullable: true),
                    HumanNotes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ModerationReviews", x => x.Id);
                    table.CheckConstraint("CK_ModerationReviews_Status", "\"Status\" IN ('pending_ai', 'pending_human', 'approved', 'rejected')");
                    table.ForeignKey(
                        name: "FK_ModerationReviews_ProfileArtifacts_ArtifactId",
                        column: x => x.ArtifactId,
                        principalTable: "ProfileArtifacts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ModerationReviews_Profiles_ProfileId",
                        column: x => x.ProfileId,
                        principalTable: "Profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PublicationAudits_ModerationReviewId",
                table: "PublicationAudits",
                column: "ModerationReviewId");

            migrationBuilder.CreateIndex(
                name: "IX_ModerationReviews_ArtifactId",
                table: "ModerationReviews",
                column: "ArtifactId");

            migrationBuilder.CreateIndex(
                name: "IX_ModerationReviews_LeaseExpiresAt",
                table: "ModerationReviews",
                column: "LeaseExpiresAt");

            migrationBuilder.CreateIndex(
                name: "IX_ModerationReviews_ProfileId_ArtifactId",
                table: "ModerationReviews",
                columns: new[] { "ProfileId", "ArtifactId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ModerationReviews_Status_CreatedAt",
                table: "ModerationReviews",
                columns: new[] { "Status", "CreatedAt" });

            migrationBuilder.AddForeignKey(
                name: "FK_PublicationAudits_ModerationReviews_ModerationReviewId",
                table: "PublicationAudits",
                column: "ModerationReviewId",
                principalTable: "ModerationReviews",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_PublicationAudits_ModerationReviews_ModerationReviewId",
                table: "PublicationAudits");

            migrationBuilder.DropTable(
                name: "ModerationReviews");

            migrationBuilder.DropIndex(
                name: "IX_PublicationAudits_ModerationReviewId",
                table: "PublicationAudits");

            migrationBuilder.DropColumn(
                name: "ModerationReviewId",
                table: "PublicationAudits");
        }
    }
}
