using System;
using System.Collections.Generic;
using System.Text;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    public class LoginResponse
    {
        public string Token { get; set; } = null!;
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
        public bool HasPassword { get; set; } = true;
    }
}
