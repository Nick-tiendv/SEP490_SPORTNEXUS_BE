using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <summary>
    /// Tài khoản kỹ thuật "Hệ thống SportNexus" (Entities.Identities.SystemAccount): đứng tên ticket hệ thống tự tạo.
    /// PasswordHash "!" không khớp với bất kỳ mật khẩu nào, IsActive = false, IsDeleted = true để không đăng nhập được và không hiện trong danh sách
    /// </summary>
    public partial class SeedSystemAccount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                INSERT INTO "Accounts" ("Id", "Username", "Phone", "Email", "PasswordHash", "FullName", "FairPlayScore", "IsActive",
                    "OwnerCancelCount", "IsClaimBanned", "IsPhoneVerified", "IsEmailVerified", "HasPassword", "DisabledNotificationTypes",
                    "RoleId", "CreateAt", "IsDeleted")
                VALUES ('99999999-9999-9999-9999-999999999999', 'sportnexus_system', '0000000000', 'system@sportnexus.local', '!',
                    'Hệ thống SportNexus', 100, FALSE, 0, FALSE, FALSE, FALSE, FALSE, '[]'::jsonb,
                    '33333333-3333-3333-3333-333333333333', TIMESTAMPTZ '2026-11-16 00:00:00+00', TRUE)
                ON CONFLICT ("Id") DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DELETE FROM "Accounts" WHERE "Id" = '99999999-9999-9999-9999-999999999999';""");
        }
    }
}
