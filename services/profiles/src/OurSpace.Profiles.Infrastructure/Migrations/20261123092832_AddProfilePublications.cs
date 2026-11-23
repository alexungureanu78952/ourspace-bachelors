using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OurSpace.Profiles.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddProfilePublications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ProfilePublications",
                columns: table => new
                {
                    ProfileId = table.Column<Guid>(type: "uuid", nullable: false),
                    ArtifactId = table.Column<Guid>(type: "uuid", nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedBy = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProfilePublications", x => x.ProfileId);
                    table.CheckConstraint("CK_ProfilePublications_Version", "\"Version\" >= 1");
                    table.ForeignKey(
                        name: "FK_ProfilePublications_ProfileArtifacts_ArtifactId",
                        column: x => x.ArtifactId,
                        principalTable: "ProfileArtifacts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProfilePublications_Profiles_ProfileId",
                        column: x => x.ProfileId,
                        principalTable: "Profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PublicationAudits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfileId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    Action = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    PreviousArtifactId = table.Column<Guid>(type: "uuid", nullable: true),
                    NewArtifactId = table.Column<Guid>(type: "uuid", nullable: true),
                    PublicationVersion = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CorrelationId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PublicationAudits", x => x.Id);
                    table.CheckConstraint("CK_PublicationAudits_Action", "\"Action\" IN ('publish', 'unpublish', 'rollback')");
                    table.ForeignKey(
                        name: "FK_PublicationAudits_Profiles_ProfileId",
                        column: x => x.ProfileId,
                        principalTable: "Profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ProfilePublications_ArtifactId",
                table: "ProfilePublications",
                column: "ArtifactId");

            migrationBuilder.CreateIndex(
                name: "IX_PublicationAudits_ProfileId_CreatedAt",
                table: "PublicationAudits",
                columns: new[] { "ProfileId", "CreatedAt" });

            // Existing profiles receive an explicit unpublished version (ADR-003/contract).
            migrationBuilder.Sql("""
                INSERT INTO "ProfilePublications" ("ProfileId", "ArtifactId", "Version", "UpdatedAt", "UpdatedBy")
                SELECT p."Id", NULL, 1, p."CreatedAt", p."OwnerId"
                FROM "Profiles" p
                WHERE NOT EXISTS (
                    SELECT 1 FROM "ProfilePublications" pub WHERE pub."ProfileId" = p."Id"
                );
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ProfilePublications");

            migrationBuilder.DropTable(
                name: "PublicationAudits");
        }
    }
}
