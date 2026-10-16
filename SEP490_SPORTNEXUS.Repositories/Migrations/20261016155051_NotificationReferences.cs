using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class NotificationReferences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_NotificationLogs_UserId",
                table: "NotificationLogs");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ReadAt",
                table: "NotificationLogs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ReferenceId",
                table: "NotificationLogs",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReferenceType",
                table: "NotificationLogs",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DisabledNotificationTypes",
                table: "Accounts",
                type: "jsonb",
                nullable: false,
                defaultValue: "[]");

            // Chuẩn hóa Type cũ (tự do) về nhóm cố định; thông báo đã đọc lấy CreatedAt làm ReadAt
            migrationBuilder.Sql(@"
                UPDATE ""NotificationLogs"" SET ""Type"" = CASE
                    WHEN upper(""Type"") IN ('BOOKING','LFG','TEAM','TOURNAMENT','REVIEW','COMMUNITY','WALLET','REPORT','SYSTEM') THEN upper(""Type"")
                    WHEN upper(""Type"") LIKE 'BOOKING\_%' THEN 'BOOKING'
                    WHEN upper(""Type"") LIKE 'LFG\_%' THEN 'LFG'
                    WHEN upper(""Type"") LIKE 'TEAM\_%' THEN 'TEAM'
                    WHEN upper(""Type"") LIKE 'TOURNAMENT\_%' THEN 'TOURNAMENT'
                    WHEN upper(""Type"") LIKE 'REVIEW\_%' THEN 'REVIEW'
                    WHEN upper(""Type"") LIKE 'COMMUNITY\_%' THEN 'COMMUNITY'
                    WHEN upper(""Type"") LIKE 'WALLET\_%' THEN 'WALLET'
                    WHEN upper(""Type"") LIKE 'REPORT\_%' THEN 'REPORT'
                    ELSE 'SYSTEM' END;
                UPDATE ""NotificationLogs"" SET ""ReadAt"" = ""CreatedAt"" WHERE ""IsRead"" AND ""ReadAt"" IS NULL;
            ");

            migrationBuilder.CreateIndex(
                name: "IX_NotificationLogs_UserId_IsRead_CreatedAt",
                table: "NotificationLogs",
                columns: new[] { "UserId", "IsRead", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_NotificationLogs_UserId_IsRead_CreatedAt",
                table: "NotificationLogs");

            migrationBuilder.DropColumn(
                name: "ReadAt",
                table: "NotificationLogs");

            migrationBuilder.DropColumn(
                name: "ReferenceId",
                table: "NotificationLogs");

            migrationBuilder.DropColumn(
                name: "ReferenceType",
                table: "NotificationLogs");

            migrationBuilder.DropColumn(
                name: "DisabledNotificationTypes",
                table: "Accounts");

            migrationBuilder.CreateIndex(
                name: "IX_NotificationLogs_UserId",
                table: "NotificationLogs",
                column: "UserId");
        }
    }
}
