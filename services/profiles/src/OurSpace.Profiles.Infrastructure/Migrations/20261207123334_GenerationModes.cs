using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OurSpace.Profiles.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class GenerationModes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Mode",
                table: "GenerationRuns",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "document");

            migrationBuilder.AddColumn<string>(
                name: "TemplateId",
                table: "GenerationRuns",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_GenerationRuns_Mode",
                table: "GenerationRuns",
                sql: "\"Mode\" IN ('document', 'plan', 'theme', 'ranked', 'repair')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_GenerationRuns_Template",
                table: "GenerationRuns",
                sql: "(\"Mode\" = 'theme') = (\"TemplateId\" IS NOT NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_GenerationRuns_Mode",
                table: "GenerationRuns");

            migrationBuilder.DropCheckConstraint(
                name: "CK_GenerationRuns_Template",
                table: "GenerationRuns");

            migrationBuilder.DropColumn(
                name: "Mode",
                table: "GenerationRuns");

            migrationBuilder.DropColumn(
                name: "TemplateId",
                table: "GenerationRuns");
        }
    }
}
