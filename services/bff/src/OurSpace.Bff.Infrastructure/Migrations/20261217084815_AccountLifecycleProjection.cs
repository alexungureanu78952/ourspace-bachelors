using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OurSpace.Bff.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AccountLifecycleProjection : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "AccountId",
                table: "BffSessions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "AccountVersion",
                table: "BffSessions",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "AccountLifecycleInboxMessages",
                columns: table => new
                {
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountVersion = table.Column<long>(type: "bigint", nullable: false),
                    ProcessedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AccountLifecycleInboxMessages", x => x.EventId);
                });

            migrationBuilder.CreateTable(
                name: "AccountStatusProjections",
                columns: table => new
                {
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AccountStatusProjections", x => x.AccountId);
                    table.CheckConstraint("CK_AccountStatusProjections_Status", "\"Status\" IN ('Active','Suspended','DeletionRequested')");
                });

            migrationBuilder.CreateIndex(
                name: "IX_BffSessions_AccountId_AccountVersion",
                table: "BffSessions",
                columns: new[] { "AccountId", "AccountVersion" });

            migrationBuilder.CreateIndex(
                name: "IX_AccountLifecycleInboxMessages_AccountId",
                table: "AccountLifecycleInboxMessages",
                column: "AccountId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AccountLifecycleInboxMessages");

            migrationBuilder.DropTable(
                name: "AccountStatusProjections");

            migrationBuilder.DropIndex(
                name: "IX_BffSessions_AccountId_AccountVersion",
                table: "BffSessions");

            migrationBuilder.DropColumn(
                name: "AccountId",
                table: "BffSessions");

            migrationBuilder.DropColumn(
                name: "AccountVersion",
                table: "BffSessions");
        }
    }
}
