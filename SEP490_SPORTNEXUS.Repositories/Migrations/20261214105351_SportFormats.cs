using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class SportFormats : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "SportFormatId",
                table: "Tournaments",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SportFormatJson",
                table: "Tournaments",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "SportFormats",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SportCategoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    IsDefault = table.Column<bool>(type: "boolean", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    DisplayOrder = table.Column<int>(type: "integer", nullable: false),
                    PlayersPerSide = table.Column<int>(type: "integer", nullable: true),
                    SetsToWin = table.Column<int>(type: "integer", nullable: true),
                    PointsToWin = table.Column<int>(type: "integer", nullable: true),
                    DecidingSetPoints = table.Column<int>(type: "integer", nullable: true),
                    WinByTwo = table.Column<bool>(type: "boolean", nullable: false),
                    PointCap = table.Column<int>(type: "integer", nullable: true),
                    RegularPeriods = table.Column<int>(type: "integer", nullable: true),
                    ExtraTimePeriods = table.Column<int>(type: "integer", nullable: false),
                    ExtraTimeMinutes = table.Column<int>(type: "integer", nullable: true),
                    PenaltyShootout = table.Column<bool>(type: "boolean", nullable: false),
                    AllowDrawInGroupStage = table.Column<bool>(type: "boolean", nullable: false),
                    MaxPointsPerPeriod = table.Column<int>(type: "integer", nullable: true),
                    WinPoints = table.Column<int>(type: "integer", nullable: false),
                    DrawPoints = table.Column<int>(type: "integer", nullable: false),
                    PeriodMinutes = table.Column<int>(type: "integer", nullable: true),
                    BreakBetweenPeriodsMinutes = table.Column<int>(type: "integer", nullable: false),
                    MaxStoppageMinutes = table.Column<int>(type: "integer", nullable: false),
                    MinPlayersPresent = table.Column<int>(type: "integer", nullable: true),
                    CheckInOpenBeforeMinutes = table.Column<int>(type: "integer", nullable: true),
                    NoShowWaitMinutes = table.Column<int>(type: "integer", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SportFormats", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SportFormats_SportCategories_SportCategoryId",
                        column: x => x.SportCategoryId,
                        principalTable: "SportCategories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SportFormats_SportCategoryId",
                table: "SportFormats",
                column: "SportCategoryId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SportFormats");

            migrationBuilder.DropColumn(
                name: "SportFormatId",
                table: "Tournaments");

            migrationBuilder.DropColumn(
                name: "SportFormatJson",
                table: "Tournaments");
        }
    }
}
