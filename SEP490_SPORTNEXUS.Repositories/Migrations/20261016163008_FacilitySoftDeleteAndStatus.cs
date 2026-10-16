using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class FacilitySoftDeleteAndStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Bookings_CourtSlots_CourtSlotId",
                table: "Bookings");

            migrationBuilder.DropForeignKey(
                name: "FK_Courts_Facilities_FacilityId",
                table: "Courts");

            migrationBuilder.DropForeignKey(
                name: "FK_CourtSlots_Courts_CourtId",
                table: "CourtSlots");

            migrationBuilder.AddForeignKey(
                name: "FK_Bookings_CourtSlots_CourtSlotId",
                table: "Bookings",
                column: "CourtSlotId",
                principalTable: "CourtSlots",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Courts_Facilities_FacilityId",
                table: "Courts",
                column: "FacilityId",
                principalTable: "Facilities",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_CourtSlots_Courts_CourtId",
                table: "CourtSlots",
                column: "CourtId",
                principalTable: "Courts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // Chuẩn hóa trạng thái tự do cũ về bộ giá trị cố định
            migrationBuilder.Sql(@"UPDATE ""Facilities"" SET ""Status"" = CASE WHEN upper(trim(""Status"")) = 'ACTIVE' THEN 'ACTIVE' ELSE 'INACTIVE' END;");
            migrationBuilder.Sql(@"UPDATE ""Courts"" SET ""Status"" = CASE
                WHEN upper(trim(""Status"")) = 'ACTIVE' THEN 'ACTIVE'
                WHEN upper(trim(""Status"")) = 'MAINTENANCE' THEN 'MAINTENANCE'
                ELSE 'INACTIVE' END;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Bookings_CourtSlots_CourtSlotId",
                table: "Bookings");

            migrationBuilder.DropForeignKey(
                name: "FK_Courts_Facilities_FacilityId",
                table: "Courts");

            migrationBuilder.DropForeignKey(
                name: "FK_CourtSlots_Courts_CourtId",
                table: "CourtSlots");

            migrationBuilder.AddForeignKey(
                name: "FK_Bookings_CourtSlots_CourtSlotId",
                table: "Bookings",
                column: "CourtSlotId",
                principalTable: "CourtSlots",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Courts_Facilities_FacilityId",
                table: "Courts",
                column: "FacilityId",
                principalTable: "Facilities",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_CourtSlots_Courts_CourtId",
                table: "CourtSlots",
                column: "CourtId",
                principalTable: "Courts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
