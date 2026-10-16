using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class LfgEscrowPayment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SettledAt",
                table: "LfgParticipants",
                type: "timestamp with time zone",
                nullable: true);

            // Dữ liệu cũ: tiền của người tham gia PAID đã được chuyển thẳng vào ví chủ kèo -> coi như đã RELEASED
            migrationBuilder.Sql(@"
UPDATE ""LfgParticipants""
SET ""PaymentStatus"" = 'RELEASED',
    ""SettledAt"" = COALESCE(""RespondedAt"", ""JoinedAt"")
WHERE ""PaymentStatus"" = 'PAID';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Chỉ đảo được phần RELEASED về PAID; người chơi đang HELD vẫn còn tiền trong FrozenBalance, cần xử lý tay trước khi rollback
            migrationBuilder.Sql(@"UPDATE ""LfgParticipants"" SET ""PaymentStatus"" = 'PAID' WHERE ""PaymentStatus"" = 'RELEASED';");

            migrationBuilder.DropColumn(
                name: "SettledAt",
                table: "LfgParticipants");
        }
    }
}
