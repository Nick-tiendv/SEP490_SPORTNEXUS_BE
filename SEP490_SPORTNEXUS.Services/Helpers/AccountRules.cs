using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>Luật dùng chung cho thông tin tài khoản: đăng ký, Admin tạo / sửa tài khoản, cập nhật hồ sơ</summary>
    public static class AccountRules
    {
        public const int MinPasswordLength = 6;
        public const int MaxPasswordLength = 64;
        public const int MinFullNameLength = 2;
        public const int MaxFullNameLength = 100;
        public const int MaxEmailLength = 254;

        private static readonly Regex UsernameRegex = new(@"^[a-zA-Z0-9._]{3,30}$");
        private static readonly Regex PhoneRegex = new(@"^0(3|5|7|8|9)[0-9]{8}$");
        private static readonly Regex EmailRegex = new(@"^[a-zA-Z0-9._%+-]+@[a-zA-Z0-9.-]+\.[a-zA-Z]{2,}$");

        public const string InvalidUsername = "Tên đăng nhập không hợp lệ. Phải viết liền không dấu, từ 3-30 ký tự, chỉ chứa chữ cái, số, dấu chấm (.) hoặc gạch dưới (_).";
        public const string InvalidPhone = "Số điện thoại không đúng định dạng Việt Nam (ví dụ: 0912345678 hoặc +84912345678).";
        public const string InvalidEmail = "Email không đúng định dạng (phải chứa ký tự '@' và tên miền hợp lệ như .com).";
        public const string EmptyFullName = "Họ và tên không được để trống.";
        public const string ShortPassword = "Mật khẩu phải có ít nhất 6 ký tự.";
        public const string LongPassword = "Mật khẩu tối đa 64 ký tự.";

        /// <summary>Chuẩn hóa số điện thoại Việt Nam: bỏ dấu cách / - / ., đổi +84 / 84 thành 0</summary>
        public static string NormalizePhone(string? phone)
        {
            if (string.IsNullOrWhiteSpace(phone)) return string.Empty;
            var clean = phone.Trim().Replace(" ", "").Replace("-", "").Replace(".", "");
            if (clean.StartsWith("+84")) clean = "0" + clean.Substring(3);
            else if (clean.StartsWith("84") && clean.Length > 9) clean = "0" + clean.Substring(2);
            return clean;
        }

        public static string NormalizeEmail(string? email) => (email ?? string.Empty).Trim().ToLowerInvariant();

        public static bool IsValidUsername(string? username) => !string.IsNullOrWhiteSpace(username) && UsernameRegex.IsMatch(username);
        public static bool IsValidPhone(string? cleanPhone) => !string.IsNullOrWhiteSpace(cleanPhone) && PhoneRegex.IsMatch(cleanPhone);
        public static bool IsValidEmail(string? email) => !string.IsNullOrWhiteSpace(email) && email.Trim().Length <= MaxEmailLength && EmailRegex.IsMatch(email.Trim());

        public static string? ValidateFullName(string? fullName)
        {
            if (string.IsNullOrWhiteSpace(fullName)) return EmptyFullName;
            if (fullName.Trim().Length < MinFullNameLength) return $"Họ và tên phải có ít nhất {MinFullNameLength} ký tự.";
            if (fullName.Trim().Length > MaxFullNameLength) return $"Họ và tên tối đa {MaxFullNameLength} ký tự.";
            return null;
        }

        public static string? ValidatePassword(string? password) =>
            string.IsNullOrWhiteSpace(password) || password.Length < MinPasswordLength ? ShortPassword
            : password.Length > MaxPasswordLength ? LongPassword
            : null;

        /// <summary>Kiểm tra định dạng thông tin tài khoản mới (phone đã chuẩn hóa); trả lỗi đầu tiên hoặc null</summary>
        public static string? ValidateNewAccount(string? username, string cleanPhone, string? email, string? fullName, string? password)
        {
            if (!IsValidUsername(username)) return InvalidUsername;
            if (!IsValidPhone(cleanPhone)) return InvalidPhone;
            if (!IsValidEmail(email)) return InvalidEmail;
            return ValidateFullName(fullName) ?? ValidatePassword(password);
        }

        /// <summary>Kiểm tra trùng username / số điện thoại / email (email không phân biệt hoa thường), bỏ qua tài khoản exceptId</summary>
        public static async Task<string?> FindDuplicateAsync(ApplicationDbContext context, string? username, string? cleanPhone, string? email, Guid? exceptId = null)
        {
            var accounts = context.Accounts.Where(a => exceptId == null || a.Id != exceptId);
            if (username != null && await accounts.AnyAsync(a => a.Username == username)) return "Tên đăng nhập đã tồn tại.";
            if (!string.IsNullOrEmpty(cleanPhone) && await accounts.AnyAsync(a => a.Phone == cleanPhone && !a.IsDeleted)) return "Số điện thoại này đã được sử dụng.";
            if (email != null)
            {
                var normalized = NormalizeEmail(email);
                if (await accounts.AnyAsync(a => a.Email.ToLower() == normalized && !a.IsDeleted)) return "Email này đã được sử dụng.";
            }
            return null;
        }

        /// <summary>
        /// Xóa mềm tài khoản: giữ lịch sử, khóa đăng nhập. SĐT / email được nhả ra (các kiểm tra trùng bỏ qua tài khoản đã xóa)
        /// để đăng ký lại được; bỏ liên kết Google / Facebook vì 2 cột này có ràng buộc duy nhất
        /// </summary>
        public static void MarkDeleted(SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities.Account account, DateTimeOffset now)
        {
            account.IsDeleted = true;
            account.IsActive = false;
            account.TokenRevokedAt = now;
            account.ModifiedAt = now;
            account.GoogleId = null;
            account.FacebookId = null;
        }

        /// <summary>
        /// Được đăng nhập / giữ phiên: tài khoản chưa xóa và đang hoạt động. Riêng chủ sân bị Admin khóa vẫn đăng nhập được
        /// để vận hành đơn đã có (quét QR, điểm danh, kết thúc ca); cơ sở của họ ngừng nhận đặt sân mới (FacilityRules)
        /// </summary>
        public static bool CanSignIn(SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities.Account account) =>
            !account.IsDeleted && (account.IsActive || account.RoleId == SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities.RoleIds.Owner);

        /// <summary>Chủ sân đang bị Admin khóa</summary>
        public static bool IsLockedOwner(SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities.Account account) =>
            !account.IsDeleted && !account.IsActive && account.RoleId == SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities.RoleIds.Owner;

        public const string OwnerLockedMessage =
            "Tài khoản chủ sân đang bị Quản trị viên khóa: các cơ sở tạm ngừng nhận đặt sân mới, không tạo được cơ sở / giải đấu mới và không rút tiền được. Bạn vẫn vận hành được các đơn đã có (quét QR, điểm danh, kết thúc ca).";

        /// <summary>Link ảnh đại diện: bỏ trống hoặc link http/https tối đa 1000 ký tự</summary>
        public static string? ValidateAvatarUrl(string? url)
        {
            if (string.IsNullOrWhiteSpace(url)) return null;
            if (url.Length > 1000 || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                return "Link ảnh đại diện không hợp lệ (phải là link http/https).";
            return null;
        }
    }
}
