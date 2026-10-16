using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class ExtendLfg : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "AmountPaid",
                table: "LfgParticipants",
                type: "numeric(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "JoinedAt",
                table: "LfgParticipants",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.AddColumn<string>(
                name: "PaymentStatus",
                table: "LfgParticipants",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RespondedAt",
                table: "LfgParticipants",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CancelReason",
                table: "LfgCards",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CancelledAt",
                table: "LfgCards",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CreatedAt",
                table: "LfgCards",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.AddColumn<string>(
                name: "Description",
                table: "LfgCards",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "HostId",
                table: "LfgCards",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<decimal>(
                name: "PricePerPerson",
                table: "LfgCards",
                type: "numeric(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<bool>(
                name: "RequireApproval",
                table: "LfgCards",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "TotalSlots",
                table: "LfgCards",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            // Điền dữ liệu cho kèo cũ (nếu có) trước khi tạo khóa ngoại HostId
            migrationBuilder.Sql(@"
                UPDATE ""LfgCards"" c SET ""HostId"" = b.""HostId"" FROM ""Bookings"" b WHERE b.""Id"" = c.""BookingId"";
                UPDATE ""LfgCards"" c SET ""TotalSlots"" = c.""SlotsNeeded"" + (SELECT COUNT(*) FROM ""LfgParticipants"" p WHERE p.""LfgCardId"" = c.""Id"" AND p.""Status"" = 'ACCEPTED');
                UPDATE ""LfgCards"" SET ""CreatedAt"" = NOW();
                UPDATE ""LfgParticipants"" SET ""JoinedAt"" = NOW(), ""PaymentStatus"" = CASE WHEN ""Status"" = 'ACCEPTED' THEN 'PAID' ELSE 'PENDING' END;
            ");

            migrationBuilder.CreateIndex(
                name: "IX_LfgCards_HostId",
                table: "LfgCards",
                column: "HostId");

            migrationBuilder.AddForeignKey(
                name: "FK_LfgCards_Accounts_HostId",
                table: "LfgCards",
                column: "HostId",
                principalTable: "Accounts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_LfgCards_Accounts_HostId",
                table: "LfgCards");

            migrationBuilder.DropIndex(
                name: "IX_LfgCards_HostId",
                table: "LfgCards");

            migrationBuilder.DropColumn(
                name: "AmountPaid",
                table: "LfgParticipants");

            migrationBuilder.DropColumn(
                name: "JoinedAt",
                table: "LfgParticipants");

            migrationBuilder.DropColumn(
                name: "PaymentStatus",
                table: "LfgParticipants");

            migrationBuilder.DropColumn(
                name: "RespondedAt",
                table: "LfgParticipants");

            migrationBuilder.DropColumn(
                name: "CancelReason",
                table: "LfgCards");

            migrationBuilder.DropColumn(
                name: "CancelledAt",
                table: "LfgCards");

            migrationBuilder.DropColumn(
                name: "CreatedAt",
                table: "LfgCards");

            migrationBuilder.DropColumn(
                name: "Description",
                table: "LfgCards");

            migrationBuilder.DropColumn(
                name: "HostId",
                table: "LfgCards");

            migrationBuilder.DropColumn(
                name: "PricePerPerson",
                table: "LfgCards");

            migrationBuilder.DropColumn(
                name: "RequireApproval",
                table: "LfgCards");

            migrationBuilder.DropColumn(
                name: "TotalSlots",
                table: "LfgCards");
        }
    }
}
