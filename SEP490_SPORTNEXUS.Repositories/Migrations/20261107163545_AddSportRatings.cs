using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class AddSportRatings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SportRatings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerType = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    SportCategoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    RatingType = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Rating = table.Column<int>(type: "integer", nullable: false),
                    RatedMatches = table.Column<int>(type: "integer", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SportRatings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SportRatings_SportCategories_SportCategoryId",
                        column: x => x.SportCategoryId,
                        principalTable: "SportCategories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SportRatingHistories",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SportRatingId = table.Column<Guid>(type: "uuid", nullable: false),
                    BracketMatchId = table.Column<Guid>(type: "uuid", nullable: false),
                    RatingBefore = table.Column<int>(type: "integer", nullable: false),
                    RatingAfter = table.Column<int>(type: "integer", nullable: false),
                    Delta = table.Column<int>(type: "integer", nullable: false),
                    K = table.Column<int>(type: "integer", nullable: false),
                    IsReverted = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SportRatingHistories", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SportRatingHistories_BracketMatches_BracketMatchId",
                        column: x => x.BracketMatchId,
                        principalTable: "BracketMatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_SportRatingHistories_SportRatings_SportRatingId",
                        column: x => x.SportRatingId,
                        principalTable: "SportRatings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SportRatingHistories_BracketMatchId",
                table: "SportRatingHistories",
                column: "BracketMatchId");

            migrationBuilder.CreateIndex(
                name: "IX_SportRatingHistories_SportRatingId",
                table: "SportRatingHistories",
                column: "SportRatingId");

            migrationBuilder.CreateIndex(
                name: "IX_SportRatings_OwnerType_OwnerId_SportCategoryId_RatingType",
                table: "SportRatings",
                columns: new[] { "OwnerType", "OwnerId", "SportCategoryId", "RatingType" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SportRatings_SportCategoryId_RatingType_Rating",
                table: "SportRatings",
                columns: new[] { "SportCategoryId", "RatingType", "Rating" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SportRatingHistories");

            migrationBuilder.DropTable(
                name: "SportRatings");
        }
    }
}
