using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace OurSpace.Profiles.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddProfileRevisions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ProfileRevisions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfileId = table.Column<Guid>(type: "uuid", nullable: false),
                    ParentRevisionId = table.Column<Guid>(type: "uuid", nullable: true),
                    Origin = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Sequence = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    SchemaVersion = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    RuntimeVersion = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    PolicyVersion = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    EntryPoint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ProfileTsx = table.Column<string>(type: "text", nullable: false),
                    StylesCss = table.Column<string>(type: "text", nullable: false),
                    SourceDigest = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProfileRevisions", x => x.Id);
                    table.CheckConstraint("CK_ProfileRevisions_Origin", "\"Origin\" IN ('manual', 'ai', 'repair')");
                    table.CheckConstraint("CK_ProfileRevisions_RepairParent", "\"Origin\" <> 'repair' OR \"ParentRevisionId\" IS NOT NULL");
                    table.CheckConstraint("CK_ProfileRevisions_SourceDigest", "\"SourceDigest\" ~ '^[0-9a-f]{64}$'");
                    table.ForeignKey(
                        name: "FK_ProfileRevisions_ProfileRevisions_ParentRevisionId",
                        column: x => x.ParentRevisionId,
                        principalTable: "ProfileRevisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProfileRevisions_Profiles_ProfileId",
                        column: x => x.ProfileId,
                        principalTable: "Profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ProfileRevisions_ParentRevisionId",
                table: "ProfileRevisions",
                column: "ParentRevisionId");

            migrationBuilder.CreateIndex(
                name: "IX_ProfileRevisions_ProfileId_Sequence",
                table: "ProfileRevisions",
                columns: new[] { "ProfileId", "Sequence" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "IX_ProfileRevisions_Sequence",
                table: "ProfileRevisions",
                column: "Sequence",
                unique: true);

            // ADR-003: revisions are immutable. Deletion stays possible for the future account-erasure workflow.
            migrationBuilder.Sql("""
                CREATE FUNCTION profile_revisions_reject_update() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION '% rows are immutable', TG_TABLE_NAME USING ERRCODE = 'integrity_constraint_violation';
                END;
                $$;
                CREATE TRIGGER "TR_ProfileRevisions_Immutable" BEFORE UPDATE ON "ProfileRevisions"
                    FOR EACH ROW EXECUTE FUNCTION profile_revisions_reject_update();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ProfileRevisions");

            migrationBuilder.Sql("DROP FUNCTION profile_revisions_reject_update();");
        }
    }
}
