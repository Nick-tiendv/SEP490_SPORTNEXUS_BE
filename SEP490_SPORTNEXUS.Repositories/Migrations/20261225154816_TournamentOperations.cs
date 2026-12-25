using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class TournamentOperations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "AutoRunMatchMinutes",
                table: "Tournaments",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AutoRunMode",
                table: "Tournaments",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<List<Guid>>(
                name: "ClosedCourtIds",
                table: "Tournaments",
                type: "uuid[]",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.AddColumn<string>(
                name: "DrawResultJson",
                table: "Tournaments",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DrawSecret",
                table: "Tournaments",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "FestivalId",
                table: "Tournaments",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Seed",
                table: "TournamentParticipants",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "AutoRunHoldUntil",
                table: "BracketMatches",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CalledAt",
                table: "BracketMatches",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "PlannedStartTime",
                table: "BracketMatches",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "StartedAt",
                table: "BracketMatches",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SuggestedCourtId",
                table: "BracketMatches",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "MatchLiveEvents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BracketMatchId = table.Column<Guid>(type: "uuid", nullable: false),
                    Sequence = table.Column<int>(type: "integer", nullable: false),
                    Type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Side = table.Column<int>(type: "integer", nullable: true),
                    Period = table.Column<int>(type: "integer", nullable: false),
                    Value = table.Column<int>(type: "integer", nullable: false),
                    Minute = table.Column<int>(type: "integer", nullable: true),
                    PlayerId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MatchLiveEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MatchLiveEvents_BracketMatches_BracketMatchId",
                        column: x => x.BracketMatchId,
                        principalTable: "BracketMatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "RefereeRatings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BracketMatchId = table.Column<Guid>(type: "uuid", nullable: false),
                    TournamentStaffId = table.Column<Guid>(type: "uuid", nullable: false),
                    RaterId = table.Column<Guid>(type: "uuid", nullable: false),
                    Score = table.Column<int>(type: "integer", nullable: false),
                    Comment = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SettledAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RefereeRatings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RefereeRatings_BracketMatches_BracketMatchId",
                        column: x => x.BracketMatchId,
                        principalTable: "BracketMatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_RefereeRatings_TournamentStaffs_TournamentStaffId",
                        column: x => x.TournamentStaffId,
                        principalTable: "TournamentStaffs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TournamentFacilities",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TournamentId = table.Column<Guid>(type: "uuid", nullable: false),
                    FacilityId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    RequestNote = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    OwnerNote = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RespondBy = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RespondedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TournamentFacilities", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TournamentFacilities_Facilities_FacilityId",
                        column: x => x.FacilityId,
                        principalTable: "Facilities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TournamentFacilities_Tournaments_TournamentId",
                        column: x => x.TournamentId,
                        principalTable: "Tournaments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TournamentFestivals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    Description = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    ImageUrl = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    OrganizerId = table.Column<Guid>(type: "uuid", nullable: false),
                    StartDate = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    EndDate = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TournamentFestivals", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TournamentFestivals_Accounts_OrganizerId",
                        column: x => x.OrganizerId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TournamentIncidents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TournamentId = table.Column<Guid>(type: "uuid", nullable: false),
                    Type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    BracketMatchId = table.Column<Guid>(type: "uuid", nullable: true),
                    CourtId = table.Column<Guid>(type: "uuid", nullable: true),
                    Message = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ResolvedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TournamentIncidents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TournamentIncidents_BracketMatches_BracketMatchId",
                        column: x => x.BracketMatchId,
                        principalTable: "BracketMatches",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_TournamentIncidents_Tournaments_TournamentId",
                        column: x => x.TournamentId,
                        principalTable: "Tournaments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "FestivalUnitMembers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FestivalId = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    UnitName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FestivalUnitMembers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FestivalUnitMembers_Accounts_AccountId",
                        column: x => x.AccountId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_FestivalUnitMembers_TournamentFestivals_FestivalId",
                        column: x => x.FestivalId,
                        principalTable: "TournamentFestivals",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Tournaments_FestivalId",
                table: "Tournaments",
                column: "FestivalId");

            migrationBuilder.CreateIndex(
                name: "IX_FestivalUnitMembers_AccountId",
                table: "FestivalUnitMembers",
                column: "AccountId");

            migrationBuilder.CreateIndex(
                name: "IX_FestivalUnitMembers_FestivalId_AccountId",
                table: "FestivalUnitMembers",
                columns: new[] { "FestivalId", "AccountId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MatchLiveEvents_BracketMatchId_Sequence",
                table: "MatchLiveEvents",
                columns: new[] { "BracketMatchId", "Sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RefereeRatings_BracketMatchId_TournamentStaffId_RaterId",
                table: "RefereeRatings",
                columns: new[] { "BracketMatchId", "TournamentStaffId", "RaterId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RefereeRatings_TournamentStaffId",
                table: "RefereeRatings",
                column: "TournamentStaffId");

            migrationBuilder.CreateIndex(
                name: "IX_TournamentFacilities_FacilityId",
                table: "TournamentFacilities",
                column: "FacilityId");

            migrationBuilder.CreateIndex(
                name: "IX_TournamentFacilities_TournamentId",
                table: "TournamentFacilities",
                column: "TournamentId");

            migrationBuilder.CreateIndex(
                name: "IX_TournamentFestivals_OrganizerId",
                table: "TournamentFestivals",
                column: "OrganizerId");

            migrationBuilder.CreateIndex(
                name: "IX_TournamentIncidents_BracketMatchId",
                table: "TournamentIncidents",
                column: "BracketMatchId");

            migrationBuilder.CreateIndex(
                name: "IX_TournamentIncidents_TournamentId",
                table: "TournamentIncidents",
                column: "TournamentId");

            migrationBuilder.AddForeignKey(
                name: "FK_Tournaments_TournamentFestivals_FestivalId",
                table: "Tournaments",
                column: "FestivalId",
                principalTable: "TournamentFestivals",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Tournaments_TournamentFestivals_FestivalId",
                table: "Tournaments");

            migrationBuilder.DropTable(
                name: "FestivalUnitMembers");

            migrationBuilder.DropTable(
                name: "MatchLiveEvents");

            migrationBuilder.DropTable(
                name: "RefereeRatings");

            migrationBuilder.DropTable(
                name: "TournamentFacilities");

            migrationBuilder.DropTable(
                name: "TournamentIncidents");

            migrationBuilder.DropTable(
                name: "TournamentFestivals");

            migrationBuilder.DropIndex(
                name: "IX_Tournaments_FestivalId",
                table: "Tournaments");

            migrationBuilder.DropColumn(
                name: "AutoRunMatchMinutes",
                table: "Tournaments");

            migrationBuilder.DropColumn(
                name: "AutoRunMode",
                table: "Tournaments");

            migrationBuilder.DropColumn(
                name: "ClosedCourtIds",
                table: "Tournaments");

            migrationBuilder.DropColumn(
                name: "DrawResultJson",
                table: "Tournaments");

            migrationBuilder.DropColumn(
                name: "DrawSecret",
                table: "Tournaments");

            migrationBuilder.DropColumn(
                name: "FestivalId",
                table: "Tournaments");

            migrationBuilder.DropColumn(
                name: "Seed",
                table: "TournamentParticipants");

            migrationBuilder.DropColumn(
                name: "AutoRunHoldUntil",
                table: "BracketMatches");

            migrationBuilder.DropColumn(
                name: "CalledAt",
                table: "BracketMatches");

            migrationBuilder.DropColumn(
                name: "PlannedStartTime",
                table: "BracketMatches");

            migrationBuilder.DropColumn(
                name: "StartedAt",
                table: "BracketMatches");

            migrationBuilder.DropColumn(
                name: "SuggestedCourtId",
                table: "BracketMatches");
        }
    }
}
