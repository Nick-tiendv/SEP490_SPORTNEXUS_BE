using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Controllers
{
    [Route("api/auth")]
    [ApiController]
    public class AuthController : ControllerBase
    {
        private readonly IAuthService _authService;
        private readonly IDeviceTokenService _deviceTokens;

        public AuthController(IAuthService authService, IDeviceTokenService deviceTokens)
        {
            _authService = authService;
            _deviceTokens = deviceTokens;
        }

        /// <summary>
        /// Đăng ký tài khoản mới (Player / CourtOwner)
        /// </summary>
        [HttpPost("register")]
        [EnableRateLimiting(RateLimitPolicies.Auth)]
        [AllowAnonymous]
        public async Task<IActionResult> Register([FromBody] RegisterRequest request)
        {
            var result = await _authService.RegisterAsync(request);
            return StatusCode(result.StatusCode, result);
        }

        /// <summary>
        /// Tạo tài khoản Quản trị viên (Chỉ Admin mới có quyền thực hiện)
        /// </summary>
        [HttpPost("register-admin")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> RegisterAdmin([FromBody] RegisterRequest request)
        {
            var result = await _authService.RegisterAdminAsync(request, User);
            return StatusCode(result.StatusCode, result);
        }

        /// <summary>
        /// Đăng nhập (Hỗ trợ Username / Email / Số điện thoại)
        /// </summary>
        [HttpPost("login")]
        [EnableRateLimiting(RateLimitPolicies.Auth)]
        [AllowAnonymous]
        public async Task<IActionResult> Login([FromBody] LoginRequest request)
        {
            var result = await _authService.LoginAsync(request);
            return StatusCode(result.StatusCode, result);
        }

        /// <summary>
        /// Gửi mã OTP xác thực số điện thoại (cho REGISTER hoặc FORGOT_PASSWORD).
        /// Type REGISTER kèm email: mã được gửi về email đó (dùng khi đăng ký với cùng email, hoặc thêm / đổi SĐT với email của tài khoản)
        /// </summary>
        [HttpPost("send-otp")]
        [EnableRateLimiting(RateLimitPolicies.Otp)]
        [AllowAnonymous]
        public async Task<IActionResult> SendOtp([FromBody] SendOtpRequest request)
        {
            var result = await _authService.SendOtpAsync(request);
            return StatusCode(result.StatusCode, result);
        }

        /// <summary>
        /// Form đăng ký: kiểm tra SĐT đã có tài khoản chưa → { exists }. Không cần đăng nhập, giới hạn 20 lần / phút / IP để hạn chế dò SĐT
        /// </summary>
        [HttpGet("check-phone")]
        [EnableRateLimiting(RateLimitPolicies.Lookup)]
        [AllowAnonymous]
        public async Task<IActionResult> CheckPhone([FromQuery] string? phone)
        {
            var result = await _authService.CheckPhoneAsync(phone);
            return StatusCode(result.StatusCode, result);
        }

        /// <summary>
        /// Kiểm tra và xác thực mã OTP
        /// </summary>
        [HttpPost("verify-otp")]
        [EnableRateLimiting(RateLimitPolicies.Auth)]
        [AllowAnonymous]
        public async Task<IActionResult> VerifyOtp([FromBody] VerifyOtpRequest request)
        {
            var result = await _authService.VerifyOtpAsync(request);
            return StatusCode(result.StatusCode, result);
        }

        /// <summary>
        /// Yêu cầu quên mật khẩu (gửi mã OTP về Số điện thoại / Email)
        /// </summary>
        [HttpPost("forgot-password")]
        [EnableRateLimiting(RateLimitPolicies.Otp)]
        [AllowAnonymous]
        public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordRequest request)
        {
            var result = await _authService.ForgotPasswordAsync(request);
            return StatusCode(result.StatusCode, result);
        }

        /// <summary>
        /// Đặt lại mật khẩu mới bằng mã OTP
        /// </summary>
        [HttpPost("reset-password")]
        [EnableRateLimiting(RateLimitPolicies.Auth)]
        [AllowAnonymous]
        public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequest request)
        {
            var result = await _authService.ResetPasswordAsync(request);
            return StatusCode(result.StatusCode, result);
        }

        /// <summary>
        /// Làm mới Access Token bằng Refresh Token
        /// </summary>
        [HttpPost("refresh-token")]
        [EnableRateLimiting(RateLimitPolicies.Auth)]
        [AllowAnonymous]
        public async Task<IActionResult> RefreshToken([FromBody] RefreshTokenRequest request)
        {
            var result = await _authService.RefreshTokenAsync(request);
            return StatusCode(result.StatusCode, result);
        }

        /// <summary>
        /// Đăng nhập / đăng ký bằng Google: gửi idToken lấy từ Google Sign-In. NeedsPhone = true thì cần bổ sung SĐT
        /// </summary>
        [HttpPost("google")]
        [EnableRateLimiting(RateLimitPolicies.Auth)]
        [AllowAnonymous]
        public async Task<IActionResult> LoginGoogle([FromBody] SocialLoginRequest request)
        {
            var result = await _authService.LoginWithGoogleAsync(request);
            return StatusCode(result.StatusCode, result);
        }

        /// <summary>
        /// Đăng nhập / đăng ký bằng Facebook: gửi accessToken lấy từ Facebook Login
        /// </summary>
        [HttpPost("facebook")]
        [EnableRateLimiting(RateLimitPolicies.Auth)]
        [AllowAnonymous]
        public async Task<IActionResult> LoginFacebook([FromBody] SocialLoginRequest request)
        {
            var result = await _authService.LoginWithFacebookAsync(request);
            return StatusCode(result.StatusCode, result);
        }

        /// <summary>
        /// Thêm hoặc đổi số điện thoại (kể cả số đã xác thực): xác thực số MỚI bằng Firebase (firebaseIdToken) hoặc OTP (send-otp type REGISTER)
        /// </summary>
        [HttpPost("me/phone")]
        [Authorize]
        public async Task<IActionResult> AddPhone([FromBody] AddPhoneRequest request)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();
            var result = await _authService.AddPhoneAsync(userId.Value, request);
            return StatusCode(result.StatusCode, result);
        }

        /// <summary>
        /// Tài khoản Google/Facebook đặt mật khẩu lần đầu (HasPassword = false)
        /// </summary>
        [HttpPost("set-password")]
        [Authorize]
        public async Task<IActionResult> SetPassword([FromBody] SetPasswordRequest request)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();
            var result = await _authService.SetPasswordAsync(userId.Value, request);
            return StatusCode(result.StatusCode, result);
        }

        /// <summary>
        /// Gửi mã OTP xác thực về email của tài khoản đang đăng nhập (hiệu lực 10 phút)
        /// </summary>
        [HttpPost("me/email/send-otp")]
        [Authorize]
        [EnableRateLimiting(RateLimitPolicies.Otp)]
        public async Task<IActionResult> SendEmailOtp()
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();
            var result = await _authService.SendEmailOtpAsync(userId.Value);
            return StatusCode(result.StatusCode, result);
        }

        /// <summary>
        /// Xác thực email bằng mã OTP đã gửi
        /// </summary>
        [HttpPost("me/email/verify")]
        [Authorize]
        [EnableRateLimiting(RateLimitPolicies.Auth)]
        public async Task<IActionResult> VerifyEmail([FromBody] VerifyEmailRequest request)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();
            var result = await _authService.VerifyEmailAsync(userId.Value, request);
            return StatusCode(result.StatusCode, result);
        }

        /// <summary>
        /// Đổi mật khẩu cho người dùng hiện tại đang đăng nhập
        /// </summary>
        [HttpPost("change-password")]
        [Authorize]
        public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var result = await _authService.ChangePasswordAsync(userId.Value, request);
            return StatusCode(result.StatusCode, result);
        }

        /// <summary>
        /// Đăng xuất máy hiện tại: thu hồi phiên đăng nhập của access token đang dùng (các máy khác vẫn đăng nhập).
        /// Body không bắt buộc; token cấp trước bản cập nhật (chưa có claim sid) thì gửi kèm refreshToken
        /// </summary>
        [HttpPost("logout")]
        [Authorize]
        public async Task<IActionResult> Logout([FromBody] LogoutRequest? request)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            Guid? sessionId = Guid.TryParse(User.FindFirst(SEP490_SPORTNEXUS_BE.Services.Implementations.AuthService.SessionClaim)?.Value, out var sid) ? sid : null;
            var result = await _authService.LogoutAsync(userId.Value, sessionId, request?.RefreshToken);
            if (result.StatusCode == 200 && !string.IsNullOrWhiteSpace(request?.DeviceToken))
                await _deviceTokens.UnregisterAsync(userId.Value, request.DeviceToken);
            return StatusCode(result.StatusCode, result);
        }

        /// <summary>
        /// Đăng xuất khỏi tất cả thiết bị: thu hồi mọi phiên đăng nhập của tài khoản
        /// </summary>
        [HttpPost("logout-all")]
        [Authorize]
        public async Task<IActionResult> LogoutAll()
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var result = await _authService.LogoutAsync(userId.Value, null, null, allDevices: true);
            return StatusCode(result.StatusCode, result);
        }

        /// <summary>
        /// Lấy thông tin cá nhân của tài khoản đang đăng nhập
        /// </summary>
        [HttpGet("me")]
        [Authorize]
        public async Task<IActionResult> GetProfile()
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var result = await _authService.GetProfileAsync(userId.Value);
            return StatusCode(result.StatusCode, result);
        }

        /// <summary>
        /// Cập nhật thông tin cá nhân (FullName, AvatarUrl)
        /// </summary>
        [HttpPut("me")]
        [Authorize]
        public async Task<IActionResult> UpdateProfile([FromBody] UpdateProfileRequest request)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var result = await _authService.UpdateProfileAsync(userId.Value, request);
            return StatusCode(result.StatusCode, result);
        }

        /// <summary>
        /// Tải ảnh đại diện lên (multipart/form-data, field "file"; JPG/PNG/WEBP, tối đa 5MB)
        /// </summary>
        [HttpPost("me/avatar")]
        [Authorize]
        [Consumes("multipart/form-data")]
        [RequestSizeLimit(6 * 1024 * 1024)]
        public async Task<IActionResult> UploadAvatar(IFormFile file)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();
            if (file == null) return BadRequest(new ApiResponse<object?> { StatusCode = 400, Message = "Vui lòng chọn ảnh để tải lên.", Data = null });

            await using var stream = file.OpenReadStream();
            var result = await _authService.UploadAvatarAsync(userId.Value, stream, file.FileName, UploadFiles.ContentType(file), file.Length);
            return StatusCode(result.StatusCode, result);
        }

        /// <summary>
        /// Tự xóa tài khoản (xóa mềm). Yêu cầu nhập lại mật khẩu; bị chặn nếu còn booking sắp tới, còn số dư ví hoặc đang sở hữu cơ sở
        /// </summary>
        [HttpDelete("me")]
        [Authorize]
        public async Task<IActionResult> DeleteMyAccount([FromBody] DeleteMyAccountRequest request)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var result = await _authService.DeleteMyAccountAsync(userId.Value, request);
            return StatusCode(result.StatusCode, result);
        }

        private Guid? GetCurrentUserId()
        {
            var idClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            return Guid.TryParse(idClaim, out var id) ? id : null;
        }
    }
}

