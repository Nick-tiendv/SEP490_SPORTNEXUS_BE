using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class RandomizeQrCodes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Mã QR cũ dạng BOOKING_{bookingId}_{userId} / LFG_{cardId}_{userId} / TOURNAMENT:... suy ra được từ id: sinh lại mã ngẫu nhiên
            migrationBuilder.Sql("UPDATE \"BookingParticipants\" SET \"QrCode\" = 'BK-' || replace(gen_random_uuid()::text, '-', '') WHERE \"QrCode\" IS NOT NULL;");
            migrationBuilder.Sql("UPDATE \"LfgParticipants\" SET \"QrCode\" = 'LFG-' || replace(gen_random_uuid()::text, '-', '') WHERE \"QrCode\" IS NOT NULL;");
            migrationBuilder.Sql("UPDATE \"TournamentParticipants\" SET \"QrCode\" = 'TN-' || replace(gen_random_uuid()::text, '-', '') WHERE \"QrCode\" IS NOT NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
