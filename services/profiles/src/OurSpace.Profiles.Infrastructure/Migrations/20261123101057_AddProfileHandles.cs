using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OurSpace.Profiles.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddProfileHandles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Handle",
                table: "Profiles",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE "Profiles"
                SET "Handle" = coalesce(
                        nullif(trim(both '-' from left(
                            regexp_replace(lower(btrim("DisplayName")), '[^a-z0-9]+', '-', 'g'), 23)), ''),
                        'profile')
                    || '-' || right(replace("Id"::text, '-', ''), 6);
                """);

            migrationBuilder.AlterColumn<string>(
                name: "Handle",
                table: "Profiles",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(30)",
                oldMaxLength: 30,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Profiles_Handle",
                table: "Profiles",
                column: "Handle",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Profiles_Handle",
                table: "Profiles");

            migrationBuilder.DropColumn(
                name: "Handle",
                table: "Profiles");
        }
    }
}
