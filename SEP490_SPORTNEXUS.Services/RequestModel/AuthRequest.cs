using System.ComponentModel.DataAnnotations;

namespace SEP490_SPORTNEXUS_BE.Services.RequestModel
{
    public class SendOtpRequest
    {
        [Required(ErrorMessage = "Số điện thoại là bắt buộc.")]
        public string Phone { get; set; } = null!;

        /// <summary>
        /// Loại xác thực: "REGISTER", "FORGOT_PASSWORD", "CHANGE_PHONE"
        /// </summary>
        [Required(ErrorMessage = "Loại yêu cầu OTP là bắt buộc.")]
        public string Type { get; set; } = "REGISTER";

        /// <summary>
        /// Có giá trị (chỉ với type REGISTER): mã xác thực SĐT được gửi về email này thay cho SMS.
        /// Khi đăng ký phải dùng đúng email này; khi thêm / đổi SĐT phải là email của tài khoản đang đăng nhập
        /// </summary>
        public string? Email { get; set; }
    }

    public class VerifyOtpRequest
    {
        [Required(ErrorMessage = "Số điện thoại là bắt buộc.")]
        public string Phone { get; set; } = null!;

        /// <summary>Mã OTP (bỏ trống khi dùng firebaseIdToken)</summary>
        public string? OtpCode { get; set; }

        /// <summary>Thay cho otpCode: Firebase ID token sau khi app xác thực SĐT bằng Firebase Phone Auth (SĐT trong token phải trùng phone)</summary>
        public string? FirebaseIdToken { get; set; }

        [Required(ErrorMessage = "Loại OTP là bắt buộc.")]
        public string Type { get; set; } = "REGISTER";
    }

    public class ForgotPasswordRequest
    {
        [Required(ErrorMessage = "Số điện thoại hoặc Email là bắt buộc.")]
        public string Identifier { get; set; } = null!;
    }

    public class ResetPasswordRequest
    {
        [Required(ErrorMessage = "Số điện thoại là bắt buộc.")]
        public string Phone { get; set; } = null!;

        /// <summary>Mã OTP (bỏ trống khi dùng firebaseIdToken)</summary>
        public string? OtpCode { get; set; }

        /// <summary>Thay cho otpCode: Firebase ID token sau khi app xác thực SĐT bằng Firebase Phone Auth (SĐT trong token phải trùng phone)</summary>
        public string? FirebaseIdToken { get; set; }

        [Required(ErrorMessage = "Mật khẩu mới là bắt buộc.")]
        [MinLength(6, ErrorMessage = "Mật khẩu mới phải có ít nhất 6 ký tự.")]
        [MaxLength(64, ErrorMessage = "Mật khẩu mới tối đa 64 ký tự.")]
        public string NewPassword { get; set; } = null!;

        [Required(ErrorMessage = "Xác nhận mật khẩu là bắt buộc.")]
        public string ConfirmPassword { get; set; } = null!;
    }

    public class ChangePasswordRequest
    {
        [Required(ErrorMessage = "Mật khẩu hiện tại là bắt buộc.")]
        public string OldPassword { get; set; } = null!;

        [Required(ErrorMessage = "Mật khẩu mới là bắt buộc.")]
        [MinLength(6, ErrorMessage = "Mật khẩu mới phải có ít nhất 6 ký tự.")]
        [MaxLength(64, ErrorMessage = "Mật khẩu mới tối đa 64 ký tự.")]
        public string NewPassword { get; set; } = null!;

        [Required(ErrorMessage = "Xác nhận mật khẩu là bắt buộc.")]
        public string ConfirmPassword { get; set; } = null!;
    }

    public class LogoutRequest
    {
        /// <summary>Không bắt buộc: chỉ cần khi access token chưa có claim "sid" (cấp trước bản cập nhật)</summary>
        public string? RefreshToken { get; set; }
        /// <summary>Token FCM của máy đang đăng xuất: ngừng gửi push tới máy này</summary>
        public string? DeviceToken { get; set; }
    }

    public class RegisterDeviceTokenRequest
    {
        /// <summary>Token Firebase Cloud Messaging của thiết bị</summary>
        public string Token { get; set; } = null!;
        /// <summary>ANDROID | IOS | WEB</summary>
        public string? Platform { get; set; }
    }

    public class UnregisterDeviceTokenRequest
    {
        public string Token { get; set; } = null!;
    }

    public class RefreshTokenRequest
    {
        [Required(ErrorMessage = "Refresh Token là bắt buộc.")]
        public string RefreshToken { get; set; } = null!;
    }

    public class UpdateProfileRequest
    {
        public string? FullName { get; set; }
        public string? AvatarUrl { get; set; }
        /// <summary>Đổi tên đăng nhập / tên định danh (3-30 ký tự: chữ, số, dấu chấm, gạch dưới; không trùng). Sau khi đổi đăng nhập bằng tên mới</summary>
        public string? Username { get; set; }
        /// <summary>Giới thiệu bản thân (tối đa 500 ký tự; chuỗi rỗng = xóa)</summary>
        public string? Bio { get; set; }
    }

    public class DeleteMyAccountRequest
    {
        /// <summary>Bắt buộc với tài khoản có mật khẩu; tài khoản Google/Facebook chưa đặt mật khẩu thì bỏ trống</summary>
        public string? Password { get; set; }

        [MaxLength(500)]
        public string? Reason { get; set; }
    }

    /// <summary>Token = idToken (Google) hoặc accessToken (Facebook) lấy từ SDK phía frontend; Role = Owner khi đăng ký mới làm chủ sân</summary>
    public class SocialLoginRequest
    {
        public string Token { get; set; } = null!;
        public string? Role { get; set; }
        /// <summary>true = người dùng đã đồng ý tạo tài khoản mới (gọi lại sau khi nhận NeedsConfirmation = true)</summary>
        public bool ConfirmCreate { get; set; }
    }

    public class AddPhoneRequest
    {
        public string Phone { get; set; } = null!;
        /// <summary>Mã OTP (bỏ trống khi dùng firebaseIdToken)</summary>
        public string? OtpCode { get; set; }

        /// <summary>Thay cho otpCode: Firebase ID token sau khi app xác thực SĐT bằng Firebase Phone Auth (SĐT trong token phải trùng phone)</summary>
        public string? FirebaseIdToken { get; set; }
    }

    public class SetPasswordRequest
    {
        public string NewPassword { get; set; } = null!;
        public string ConfirmPassword { get; set; } = null!;
    }

    public class VerifyEmailRequest
    {
        [Required(ErrorMessage = "Vui lòng nhập mã OTP.")]
        public string OtpCode { get; set; } = null!;
    }
}

