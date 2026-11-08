using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class AddSkillAssessment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_SportRatingHistories_BracketMatches_BracketMatchId",
                table: "SportRatingHistories");

            migrationBuilder.AddColumn<string>(
                name: "FlagReason",
                table: "SportRatings",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "FlaggedAt",
                table: "SportRatings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsAssessmentLocked",
                table: "SportRatings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsFlagged",
                table: "SportRatings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AlterColumn<Guid>(
                name: "BracketMatchId",
                table: "SportRatingHistories",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<string>(
                name: "Reason",
                table: "SportRatingHistories",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Source",
                table: "SportRatingHistories",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "MATCH");

            migrationBuilder.CreateTable(
                name: "SkillAssessments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    SportCategoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    AnswersJson = table.Column<string>(type: "text", nullable: false),
                    Score = table.Column<int>(type: "integer", nullable: false),
                    ComputedRating = table.Column<int>(type: "integer", nullable: false),
                    AssignedRating = table.Column<int>(type: "integer", nullable: false),
                    Flags = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    EvidenceUrls = table.Column<string>(type: "text", nullable: true),
                    EvidenceStatus = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ReviewedById = table.Column<Guid>(type: "uuid", nullable: true),
                    ReviewedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ReviewNote = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SkillAssessments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SkillAssessments_Accounts_UserId",
                        column: x => x.UserId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_SkillAssessments_SportCategories_SportCategoryId",
                        column: x => x.SportCategoryId,
                        principalTable: "SportCategories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SkillFeedbacks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ReviewerId = table.Column<Guid>(type: "uuid", nullable: false),
                    RevieweeId = table.Column<Guid>(type: "uuid", nullable: false),
                    SportCategoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    ContextId = table.Column<Guid>(type: "uuid", nullable: false),
                    Verdict = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    AppliedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SkillFeedbacks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SkillFeedbacks_Accounts_RevieweeId",
                        column: x => x.RevieweeId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_SkillFeedbacks_Accounts_ReviewerId",
                        column: x => x.ReviewerId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SkillAssessments_EvidenceStatus",
                table: "SkillAssessments",
                column: "EvidenceStatus");

            migrationBuilder.CreateIndex(
                name: "IX_SkillAssessments_SportCategoryId",
                table: "SkillAssessments",
                column: "SportCategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_SkillAssessments_UserId_SportCategoryId_CreatedAt",
                table: "SkillAssessments",
                columns: new[] { "UserId", "SportCategoryId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_SkillFeedbacks_RevieweeId_SportCategoryId_AppliedAt",
                table: "SkillFeedbacks",
                columns: new[] { "RevieweeId", "SportCategoryId", "AppliedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_SkillFeedbacks_ReviewerId_RevieweeId_ContextId",
                table: "SkillFeedbacks",
                columns: new[] { "ReviewerId", "RevieweeId", "ContextId" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_SportRatingHistories_BracketMatches_BracketMatchId",
                table: "SportRatingHistories",
                column: "BracketMatchId",
                principalTable: "BracketMatches",
                principalColumn: "Id");

            // Elo Đơn cũ của người chơi trở thành Elo cá nhân của môn (Elo Đôi cũ theo người không dùng nữa)
            migrationBuilder.Sql(@"UPDATE ""SportRatings"" SET ""RatingType"" = 'PERSONAL' WHERE ""OwnerType"" = 'USER' AND ""RatingType"" = 'SINGLES';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"UPDATE ""SportRatings"" SET ""RatingType"" = 'SINGLES' WHERE ""OwnerType"" = 'USER' AND ""RatingType"" = 'PERSONAL';");
            migrationBuilder.Sql(@"DELETE FROM ""SportRatingHistories"" WHERE ""BracketMatchId"" IS NULL;");

            migrationBuilder.DropForeignKey(
                name: "FK_SportRatingHistories_BracketMatches_BracketMatchId",
                table: "SportRatingHistories");

            migrationBuilder.DropTable(
                name: "SkillAssessments");

            migrationBuilder.DropTable(
                name: "SkillFeedbacks");

            migrationBuilder.DropColumn(
                name: "FlagReason",
                table: "SportRatings");

            migrationBuilder.DropColumn(
                name: "FlaggedAt",
                table: "SportRatings");

            migrationBuilder.DropColumn(
                name: "IsAssessmentLocked",
                table: "SportRatings");

            migrationBuilder.DropColumn(
                name: "IsFlagged",
                table: "SportRatings");

            migrationBuilder.DropColumn(
                name: "Reason",
                table: "SportRatingHistories");

            migrationBuilder.DropColumn(
                name: "Source",
                table: "SportRatingHistories");

            migrationBuilder.AlterColumn<Guid>(
                name: "BracketMatchId",
                table: "SportRatingHistories",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AddForeignKey(
                name: "FK_SportRatingHistories_BracketMatches_BracketMatchId",
                table: "SportRatingHistories",
                column: "BracketMatchId",
                principalTable: "BracketMatches",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
