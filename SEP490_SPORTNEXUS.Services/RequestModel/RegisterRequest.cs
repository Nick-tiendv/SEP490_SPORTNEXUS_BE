using System;
using System.Collections.Generic;
using System.Text;

namespace SEP490_SPORTNEXUS_BE.Services.RequestModel
{
    public class RegisterRequest
    {
        public string Username { get; set; } = null!;
        public string Password { get; set; } = null!;
        public string FullName { get; set; } = null!;
        public string Phone { get; set; } = null!;
        public string Email { get; set; } = null!;
        public string? Role { get; set; }
        public string? OtpCode { get; set; }
        /// <summary>Thay cho otpCode: Firebase ID token sau khi app xác thực SĐT bằng Firebase Phone Auth (SĐT trong token phải trùng phone)</summary>
        public string? FirebaseIdToken { get; set; }
        /// <summary>Môn yêu thích + trình độ tự đánh giá (không bắt buộc, tối đa 10)</summary>
        public System.Collections.Generic.List<SportProfileItem>? Sports { get; set; }
    }
}
