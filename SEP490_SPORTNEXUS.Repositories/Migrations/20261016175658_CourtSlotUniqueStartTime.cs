using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class CourtSlotUniqueStartTime : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CourtSlots_CourtId",
                table: "CourtSlots");

            migrationBuilder.CreateIndex(
                name: "IX_CourtSlots_CourtId_StartTime",
                table: "CourtSlots",
                columns: new[] { "CourtId", "StartTime" },
                unique: true,
                filter: "\"IsDeleted\" = false");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CourtSlots_CourtId_StartTime",
                table: "CourtSlots");

            migrationBuilder.CreateIndex(
                name: "IX_CourtSlots_CourtId",
                table: "CourtSlots",
                column: "CourtId");
        }
    }
}
