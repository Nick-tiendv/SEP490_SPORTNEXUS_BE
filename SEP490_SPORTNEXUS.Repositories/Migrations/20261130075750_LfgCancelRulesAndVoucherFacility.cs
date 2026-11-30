using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class LfgCancelRulesAndVoucherFacility : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LfgCancelVotes");

            migrationBuilder.DropTable(
                name: "LfgCancelRequests");

            migrationBuilder.AddColumn<Guid>(
                name: "FacilityId",
                table: "Vouchers",
                type: "uuid",
                nullable: true);

            // Mã đền bù chủ sân hủy đã cấp trước đây: gắn với cơ sở của đơn bị hủy
            migrationBuilder.Sql(@"UPDATE ""Vouchers"" v SET ""FacilityId"" = c.""FacilityId""
                FROM ""Bookings"" b JOIN ""CourtSlots"" s ON s.""Id"" = b.""CourtSlotId"" JOIN ""Courts"" c ON c.""Id"" = s.""CourtId""
                WHERE v.""Source"" = 'OWNER_CANCEL' AND v.""SourceBookingId"" = b.""Id"";");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FacilityId",
                table: "Vouchers");

            migrationBuilder.CreateTable(
                name: "LfgCancelRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    LfgCardId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestedById = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    ResolvedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LfgCancelRequests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LfgCancelRequests_Accounts_RequestedById",
                        column: x => x.RequestedById,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LfgCancelRequests_LfgCards_LfgCardId",
                        column: x => x.LfgCardId,
                        principalTable: "LfgCards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "LfgCancelVotes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Approve = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LfgCancelVotes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LfgCancelVotes_Accounts_UserId",
                        column: x => x.UserId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LfgCancelVotes_LfgCancelRequests_RequestId",
                        column: x => x.RequestId,
                        principalTable: "LfgCancelRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LfgCancelRequests_LfgCardId_Status",
                table: "LfgCancelRequests",
                columns: new[] { "LfgCardId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_LfgCancelRequests_RequestedById",
                table: "LfgCancelRequests",
                column: "RequestedById");

            migrationBuilder.CreateIndex(
                name: "IX_LfgCancelVotes_RequestId_UserId",
                table: "LfgCancelVotes",
                columns: new[] { "RequestId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LfgCancelVotes_UserId",
                table: "LfgCancelVotes",
                column: "UserId");
        }
    }
}
