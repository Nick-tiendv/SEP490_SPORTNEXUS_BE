using System;
using System.Collections.Generic;
using System.Text;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    public class LoginResponse
    {
        /// <summary>null khi NeedsConfirmation = true (chưa đăng nhập)</summary>
        public string? Token { get; set; }
        public string? RefreshToken { get; set; }
        public int ExpiresIn { get; set; } // seconds
        public Guid UserId { get; set; }
        public string Username { get; set; } = null!;
        public string FullName { get; set; } = null!;
        public string Role { get; set; } = null!;
        public string? Phone { get; set; }
        public string? Email { get; set; }
        public bool IsPhoneVerified { get; set; }
        public bool IsEmailVerified { get; set; }
        /// <summary>Tài khoản vừa được tạo qua Google/Facebook</summary>
        public bool IsNewUser { get; set; }
        /// <summary>Chưa có số điện thoại (tài khoản mạng xã hội): cần gọi POST /api/auth/me/phone trước khi đặt sân</summary>
        public bool NeedsPhone { get; set; }
        /// <summary>Người chơi chưa làm khảo sát (môn, trình độ, lịch rảnh): FE hiện màn khảo sát, gọi PUT /api/auth/me/onboarding</summary>
        public bool NeedsOnboarding { get; set; }
        public bool HasPassword { get; set; } = true;
        /// <summary>Chủ sân đang bị Admin khóa: vẫn đăng nhập để vận hành đơn đã có; FE hiện banner cảnh báo (message trong OwnerLockedMessage)</summary>
        public bool IsOwnerLocked { get; set; }
        /// <summary>Đăng nhập mạng xã hội lần đầu, chưa có tài khoản: chưa tạo gì, FE hỏi người dùng rồi gọi lại với confirmCreate = true</summary>
        public bool NeedsConfirmation { get; set; }
        public string? AvatarUrl { get; set; }
    }
}
