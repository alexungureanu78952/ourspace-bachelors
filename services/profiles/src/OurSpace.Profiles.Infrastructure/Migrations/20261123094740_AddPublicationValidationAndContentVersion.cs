using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OurSpace.Profiles.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPublicationValidationAndContentVersion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ValidationId",
                table: "PublicationAudits",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ContentVersion",
                table: "ProfileArtifacts",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "ContentVersion",
                table: "BuildJobs",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "PublicationValidations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfileId = table.Column<Guid>(type: "uuid", nullable: false),
                    ArtifactId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Report = table.Column<string>(type: "jsonb", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PublicationValidations", x => x.Id);
                    table.CheckConstraint("CK_PublicationValidations_Status", "\"Status\" IN ('accepted')");
                    table.ForeignKey(
                        name: "FK_PublicationValidations_ProfileArtifacts_ArtifactId",
                        column: x => x.ArtifactId,
                        principalTable: "ProfileArtifacts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PublicationValidations_Profiles_ProfileId",
                        column: x => x.ProfileId,
                        principalTable: "Profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PublicationAudits_ValidationId",
                table: "PublicationAudits",
                column: "ValidationId");

            migrationBuilder.CreateIndex(
                name: "IX_PublicationValidations_ArtifactId",
                table: "PublicationValidations",
                column: "ArtifactId");

            migrationBuilder.CreateIndex(
                name: "IX_PublicationValidations_ProfileId_CreatedAt",
                table: "PublicationValidations",
                columns: new[] { "ProfileId", "CreatedAt" });

            migrationBuilder.AddForeignKey(
                name: "FK_PublicationAudits_PublicationValidations_ValidationId",
                table: "PublicationAudits",
                column: "ValidationId",
                principalTable: "PublicationValidations",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_PublicationAudits_PublicationValidations_ValidationId",
                table: "PublicationAudits");

            migrationBuilder.DropTable(
                name: "PublicationValidations");

            migrationBuilder.DropIndex(
                name: "IX_PublicationAudits_ValidationId",
                table: "PublicationAudits");

            migrationBuilder.DropColumn(
                name: "ValidationId",
                table: "PublicationAudits");

            migrationBuilder.DropColumn(
                name: "ContentVersion",
                table: "ProfileArtifacts");

            migrationBuilder.DropColumn(
                name: "ContentVersion",
                table: "BuildJobs");
        }
    }
}
