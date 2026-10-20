using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class FairPlayEventsLfgCancelVotes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CancelReason",
                table: "LfgParticipants",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ScoreAfter",
                table: "FairPlayAdjustments",
                type: "numeric(6,2)",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "FairPlayContextSettlements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ContextId = table.Column<Guid>(type: "uuid", nullable: false),
                    ContextType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ReminderSentAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    NoShowProcessedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RatingsSettledAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FairPlayContextSettlements", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "LfgCancelRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    LfgCardId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestedById = table.Column<Guid>(type: "uuid", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ResolvedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false)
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
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false)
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
                name: "IX_FairPlayAdjustments_UserId_CreatedAt",
                table: "FairPlayAdjustments",
                columns: new[] { "UserId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_FairPlayContextSettlements_ContextId",
                table: "FairPlayContextSettlements",
                column: "ContextId",
                unique: true);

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

            // Luật Fair Play mới chỉ áp dụng cho trận kết thúc sau khi cập nhật: đánh dấu các trận cũ đã xử lý (không phạt / chốt điểm ngược)
            migrationBuilder.Sql(@"INSERT INTO ""FairPlayContextSettlements"" (""Id"", ""ContextId"", ""ContextType"", ""ReminderSentAt"", ""NoShowProcessedAt"", ""RatingsSettledAt"", ""IsDeleted"")
                SELECT gen_random_uuid(), c.""Id"", 'LFG', now(), now(), now(), false
                FROM ""LfgCards"" c JOIN ""Bookings"" b ON b.""Id"" = c.""BookingId"" JOIN ""CourtSlots"" s ON s.""Id"" = b.""CourtSlotId""
                WHERE s.""EndTime"" <= now();");
            migrationBuilder.Sql(@"INSERT INTO ""FairPlayContextSettlements"" (""Id"", ""ContextId"", ""ContextType"", ""ReminderSentAt"", ""NoShowProcessedAt"", ""RatingsSettledAt"", ""IsDeleted"")
                SELECT gen_random_uuid(), b.""Id"", 'BOOKING', now(), now(), now(), false
                FROM ""Bookings"" b JOIN ""CourtSlots"" s ON s.""Id"" = b.""CourtSlotId""
                WHERE s.""EndTime"" <= now() AND NOT EXISTS (SELECT 1 FROM ""LfgCards"" c WHERE c.""BookingId"" = b.""Id"");");
            // Mức tối thiểu để chơi LFG theo luật mới: 30 (giữ nguyên nếu Admin đã đặt mức khác 50)
            migrationBuilder.Sql(@"UPDATE ""SystemSettings"" SET ""Value"" = '30' WHERE ""Key"" = 'FairPlayMinClaimScore' AND ""Value"" = '50';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FairPlayContextSettlements");

            migrationBuilder.DropTable(
                name: "LfgCancelVotes");

            migrationBuilder.DropTable(
                name: "LfgCancelRequests");

            migrationBuilder.DropIndex(
                name: "IX_FairPlayAdjustments_UserId_CreatedAt",
                table: "FairPlayAdjustments");

            migrationBuilder.DropColumn(
                name: "CancelReason",
                table: "LfgParticipants");

            migrationBuilder.DropColumn(
                name: "ScoreAfter",
                table: "FairPlayAdjustments");
        }
    }
}
