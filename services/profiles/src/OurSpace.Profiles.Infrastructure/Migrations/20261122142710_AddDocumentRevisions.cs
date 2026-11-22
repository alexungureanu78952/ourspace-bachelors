using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OurSpace.Profiles.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddDocumentRevisions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Authoring",
                table: "ProfileRevisions",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "code");

            migrationBuilder.AddColumn<string>(
                name: "DocumentJson",
                table: "ProfileRevisions",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Authoring",
                table: "ProfileRevisions");

            migrationBuilder.DropColumn(
                name: "DocumentJson",
                table: "ProfileRevisions");
        }
    }
}
