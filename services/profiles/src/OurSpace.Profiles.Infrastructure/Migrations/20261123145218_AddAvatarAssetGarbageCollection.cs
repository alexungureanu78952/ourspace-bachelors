using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OurSpace.Profiles.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddAvatarAssetGarbageCollection : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AvatarJobs_ProfileAssets_AssetId",
                table: "AvatarJobs");

            migrationBuilder.AddColumn<Guid>(
                name: "AvatarAssetId",
                table: "ProfileArtifacts",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProfileArtifacts_AvatarAssetId",
                table: "ProfileArtifacts",
                column: "AvatarAssetId");

            migrationBuilder.AddForeignKey(
                name: "FK_AvatarJobs_ProfileAssets_AssetId",
                table: "AvatarJobs",
                column: "AssetId",
                principalTable: "ProfileAssets",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_ProfileArtifacts_ProfileAssets_AvatarAssetId",
                table: "ProfileArtifacts",
                column: "AvatarAssetId",
                principalTable: "ProfileAssets",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AvatarJobs_ProfileAssets_AssetId",
                table: "AvatarJobs");

            migrationBuilder.DropForeignKey(
                name: "FK_ProfileArtifacts_ProfileAssets_AvatarAssetId",
                table: "ProfileArtifacts");

            migrationBuilder.DropIndex(
                name: "IX_ProfileArtifacts_AvatarAssetId",
                table: "ProfileArtifacts");

            migrationBuilder.DropColumn(
                name: "AvatarAssetId",
                table: "ProfileArtifacts");

            migrationBuilder.AddForeignKey(
                name: "FK_AvatarJobs_ProfileAssets_AssetId",
                table: "AvatarJobs",
                column: "AssetId",
                principalTable: "ProfileAssets",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
