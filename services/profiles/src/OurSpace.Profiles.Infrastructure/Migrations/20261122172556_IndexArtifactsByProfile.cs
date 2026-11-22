using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OurSpace.Profiles.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class IndexArtifactsByProfile : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_ProfileArtifacts_ProfileId_CreatedAt",
                table: "ProfileArtifacts",
                columns: new[] { "ProfileId", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ProfileArtifacts_ProfileId_CreatedAt",
                table: "ProfileArtifacts");
        }
    }
}
