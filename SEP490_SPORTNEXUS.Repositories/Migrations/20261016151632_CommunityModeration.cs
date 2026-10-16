using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class CommunityModeration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "HiddenAt",
                table: "PostComments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "HiddenById",
                table: "PostComments",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "HiddenReason",
                table: "PostComments",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "FacilityId",
                table: "CommunityPosts",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "HiddenAt",
                table: "CommunityPosts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "HiddenById",
                table: "CommunityPosts",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CommunityBanReason",
                table: "Accounts",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CommunityBannedUntil",
                table: "Accounts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_CommunityPosts_FacilityId",
                table: "CommunityPosts",
                column: "FacilityId");

            migrationBuilder.AddForeignKey(
                name: "FK_CommunityPosts_Facilities_FacilityId",
                table: "CommunityPosts",
                column: "FacilityId",
                principalTable: "Facilities",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CommunityPosts_Facilities_FacilityId",
                table: "CommunityPosts");

            migrationBuilder.DropIndex(
                name: "IX_CommunityPosts_FacilityId",
                table: "CommunityPosts");

            migrationBuilder.DropColumn(
                name: "HiddenAt",
                table: "PostComments");

            migrationBuilder.DropColumn(
                name: "HiddenById",
                table: "PostComments");

            migrationBuilder.DropColumn(
                name: "HiddenReason",
                table: "PostComments");

            migrationBuilder.DropColumn(
                name: "FacilityId",
                table: "CommunityPosts");

            migrationBuilder.DropColumn(
                name: "HiddenAt",
                table: "CommunityPosts");

            migrationBuilder.DropColumn(
                name: "HiddenById",
                table: "CommunityPosts");

            migrationBuilder.DropColumn(
                name: "CommunityBanReason",
                table: "Accounts");

            migrationBuilder.DropColumn(
                name: "CommunityBannedUntil",
                table: "Accounts");
        }
    }
}
