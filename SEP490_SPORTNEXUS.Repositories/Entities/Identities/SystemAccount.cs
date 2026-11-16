using System;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities
{
    /// <summary>
    /// Tài khoản kỹ thuật "Hệ thống SportNexus" (seed bằng migration SeedSystemAccount): đứng tên các ticket / báo cáo hệ thống tự tạo.
    /// Không đăng nhập được (không có mật khẩu hợp lệ, IsActive = false) và đánh dấu IsDeleted để không hiện trong mọi danh sách tài khoản
    /// </summary>
    public static class SystemAccount
    {
        public static readonly Guid Id = Guid.Parse("99999999-9999-9999-9999-999999999999");
        public const string FullName = "Hệ thống SportNexus";
    }
}
