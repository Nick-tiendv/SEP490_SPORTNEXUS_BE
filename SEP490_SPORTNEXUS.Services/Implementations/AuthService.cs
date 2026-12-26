using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.IO;
using System.Linq;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using System.Security.Claims;
using System.IdentityModel.Tokens.Jwt;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    public partial class AuthService : IAuthService
    {
        private readonly IUserProfileService _userProfileService;
        private readonly ApplicationDbContext _context;
        private readonly IConfiguration _configuration;
        private readonly ILogger<AuthService> _logger;
        private readonly IFileStorageService _fileStorage;
        private readonly System.Net.Http.IHttpClientFactory _httpClientFactory;
        private readonly IEmailSender _emailSender;
        private readonly IFirebasePhoneVerifier _firebasePhone;

        private const long MaxAvatarBytes = 5 * 1024 * 1024;

        private static string ForgotPasswordSentMessage => $"Nếu thông tin khớp với một tài khoản, mã OTP đặt lại mật khẩu đã được gửi về email (hoặc số điện thoại) của tài khoản đó. Mã có hiệu lực trong {PhoneOtpMinutes} phút.";
        private static int MaxOtpFailedAttempts => RuntimeSettings.Int(SettingKeys.OtpMaxFailedAttempts);
        /// <summary>Hiệu lực mã xác thực SĐT và mã quên mật khẩu</summary>
        private static int PhoneOtpMinutes => RuntimeSettings.Int(SettingKeys.OtpPhoneMinutes);
        private static int EmailOtpMinutes => RuntimeSettings.Int(SettingKeys.OtpEmailMinutes);
        /// <summary>Chờ tối thiểu giữa 2 lần gửi mã (chống spam)</summary>
        private static int OtpResendSeconds => RuntimeSettings.Int(SettingKeys.OtpResendSeconds);

        /// <summary>
        /// Trả mã OTP trong response (devOtp) để test khi chưa có cổng SMS / email. Chỉ bật khi Auth:ExposeDevOtp = true
        /// (appsettings.Development.json đã bật). Không bật trên môi trường thật: ai cũng đọc được OTP của người khác.
        /// </summary>
        private bool ExposeDevOtp => string.Equals(_configuration["Auth:ExposeDevOtp"], "true", StringComparison.OrdinalIgnoreCase);
        /// <summary>
        /// Auth:AllowLegacyOtp (mặc định true): còn nhận luồng OTP cũ (send-otp + otpCode). Luồng này không gửi SMS, chỉ dùng được khi bật
        /// Auth:ExposeDevOtp để test. Khi app đã dùng Firebase Phone Auth thì đặt false: chỉ nhận firebaseIdToken
        /// </summary>
        private bool AllowLegacyOtp => !string.Equals(_configuration["Auth:AllowLegacyOtp"], "false", StringComparison.OrdinalIgnoreCase);
        /// <summary>Auth:RequirePhoneVerification (mặc định true): đăng ký phải kèm firebaseIdToken hoặc otpCode</summary>
        private bool RequirePhoneVerification => !string.Equals(_configuration["Auth:RequirePhoneVerification"], "false", StringComparison.OrdinalIgnoreCase);
        private const string LegacyOtpDisabledMessage = "Hệ thống đã chuyển sang xác thực số điện thoại qua Firebase. Vui lòng cập nhật ứng dụng và xác thực lại (gửi firebaseIdToken).";

        private static readonly string[] AllowedAvatarTypes = { "image/jpeg", "image/png", "image/webp" };

        public AuthService(ApplicationDbContext context, IConfiguration configuration, ILogger<AuthService> logger, IFileStorageService fileStorage, IUserProfileService userProfileService, System.Net.Http.IHttpClientFactory httpClientFactory, IEmailSender emailSender,
            IFirebasePhoneVerifier firebasePhone)
        {
            _firebasePhone = firebasePhone;
            _emailSender = emailSender;
            _httpClientFactory = httpClientFactory;
            _userProfileService = userProfileService;
            _context = context;
            _configuration = configuration;
            _logger = logger;
            _fileStorage = fileStorage;
        }

        public async Task<ApiResponse<object?>> RegisterAsync(RegisterRequest request)
        {
            // 1-4. Định dạng username, số điện thoại, email, họ tên, mật khẩu
            var cleanPhone = StandardizePhone(request.Phone);
            var formatError = AccountRules.ValidateNewAccount(request.Username, cleanPhone, request.Email, request.FullName, request.Password);
            if (formatError != null)
            {
                return new ApiResponse<object?> { StatusCode = 400, Message = formatError, Data = null };
            }

            // 5. Trùng username / số điện thoại / email
            var duplicateError = await AccountRules.FindDuplicateAsync(_context, request.Username, cleanPhone, request.Email);
            if (duplicateError != null)
            {
                return new ApiResponse<object?> { StatusCode = 400, Message = duplicateError, Data = null };
            }

            // 6. Xác thực SĐT (bắt buộc, tắt bằng Auth:RequirePhoneVerification = false): Firebase Phone Auth hoặc mã OTP
            bool isPhoneVerified = false;
            if (RequirePhoneVerification && string.IsNullOrWhiteSpace(request.FirebaseIdToken) && string.IsNullOrWhiteSpace(request.OtpCode))
            {
                return new ApiResponse<object?> { StatusCode = 400, Message = "Vui lòng xác thực số điện thoại trước khi đăng ký.", Data = null };
            }
            if (!string.IsNullOrWhiteSpace(request.FirebaseIdToken))
            {
                var phoneError = await VerifyFirebasePhoneAsync(request.FirebaseIdToken, cleanPhone);
                if (phoneError != null) return new ApiResponse<object?> { StatusCode = 400, Message = phoneError, Data = null };
                isPhoneVerified = true;
            }
            else if (!string.IsNullOrWhiteSpace(request.OtpCode))
            {
                // Mã gửi qua email chỉ dùng được với đúng email đăng ký; mã kiểu cũ (không email) chỉ khi bật Auth:AllowLegacyOtp
                var regEmail = AccountRules.NormalizeEmail(request.Email);
                var allowLegacy = AllowLegacyOtp;
                var otp = await _context.OtpVerifications
                    .Where(o => o.PhoneNumber == cleanPhone && o.Type == "REGISTER" && !o.IsUsed && o.ExpiredAt >= DateTimeOffset.UtcNow
                                && (o.Email == regEmail || (o.Email == null && allowLegacy)))
                    .OrderByDescending(o => o.CreatedAt)
                    .FirstOrDefaultAsync();
                if (otp == null && !allowLegacy) return new ApiResponse<object?> { StatusCode = 400, Message = LegacyOtpDisabledMessage, Data = null };

                if (otp == null || otp.OtpCode != request.OtpCode.Trim())
                {
                    return new ApiResponse<object?>
                    {
                        StatusCode = 400,
                        Message = "Mã OTP xác thực số điện thoại không chính xác hoặc đã hết hạn.",
                        Data = null
                    };
                }
                otp.IsUsed = true;
                isPhoneVerified = true;
            }

            // Môn yêu thích + trình độ tự đánh giá (không bắt buộc)
            var sportsError = await _userProfileService.ValidateSportsAsync(request.Sports);
            if (sportsError != null)
                return new ApiResponse<object?> { StatusCode = 400, Message = sportsError, Data = null };

            Guid targetRoleId = RoleIds.Player;
            if (!string.IsNullOrWhiteSpace(request.Role))
            {
                var roleNormalized = request.Role.Trim().ToLowerInvariant();
                if (roleNormalized == "courtowner" || roleNormalized == "owner")
                {
                    targetRoleId = RoleIds.Owner;
                }
            }

            var assignedRole = await _context.Roles.FirstOrDefaultAsync(r => r.Id == targetRoleId);
            if (assignedRole == null)
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 500,
                    Message = "Vai trò người dùng không hợp lệ hoặc chưa được cấu hình.",
                    Data = null
                };
            }

            var accountId = Guid.NewGuid();
            var newAccount = new Account
            {
                Id = accountId,
                Username = request.Username,
                PasswordHash = HashPassword(request.Password),
                FullName = request.FullName.Trim(),
                Phone = cleanPhone,
                Email = request.Email.Trim().ToLower(),
                RoleId = assignedRole.Id,
                IsActive = true,
                IsPhoneVerified = isPhoneVerified,
                CreateAt = DateTimeOffset.UtcNow
            };
            _context.Accounts.Add(newAccount);
            if (request.Sports != null && request.Sports.Count > 0)
                await _userProfileService.ReplaceSportsAsync(accountId, request.Sports);

            // Tự động tạo Ví cho tài khoản mới
            _context.Wallets.Add(new Wallet
            {
                Id = Guid.NewGuid(),
                UserId = accountId,
                Balance = 0,
                FrozenBalance = 0
            });

            await _context.SaveChangesAsync();

            return new ApiResponse<object?>
            {
                StatusCode = 200,
                Message = isPhoneVerified 
                    ? "Đăng ký tài khoản thành công. Số điện thoại đã được xác thực."
                    : "Đăng ký tài khoản thành công.",
                Data = null
            };
        }

        public async Task<ApiResponse<object?>> RegisterAdminAsync(RegisterRequest request, ClaimsPrincipal currentUser)
        {
            // BẢO MẬT: chỉ Admin đã đăng nhập mới tạo được Admin (controller cũng chặn bằng [Authorize(Roles = "Admin")]).
            // Admin đầu tiên được tạo bằng dữ liệu seed, không còn mở endpoint khi hệ thống chưa có Admin
            var isCallerAdmin = currentUser?.Identity?.IsAuthenticated == true &&
                                (currentUser.IsInRole("Admin") || currentUser.HasClaim(ClaimTypes.Role, "Admin"));
            if (!isCallerAdmin)
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 403,
                    Message = "Bạn không có quyền tạo tài khoản Quản trị viên (Chỉ Admin mới có thể thực hiện thao tác này).",
                    Data = null
                };
            }

            // Cùng luật định dạng và kiểm tra trùng như đăng ký thường
            var cleanPhone = StandardizePhone(request.Phone);
            var formatError = AccountRules.ValidateNewAccount(request.Username, cleanPhone, request.Email, request.FullName, request.Password);
            if (formatError != null)
            {
                return new ApiResponse<object?> { StatusCode = 400, Message = formatError, Data = null };
            }
            var duplicateError = await AccountRules.FindDuplicateAsync(_context, request.Username, cleanPhone, request.Email);
            if (duplicateError != null)
            {
                return new ApiResponse<object?> { StatusCode = 400, Message = duplicateError, Data = null };
            }

            var adminRole = await _context.Roles.FirstOrDefaultAsync(r => r.Id == RoleIds.Admin || r.Name == "Admin");
            if (adminRole == null)
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 500,
                    Message = "Cấu hình vai trò Admin không tồn tại.",
                    Data = null
                };
            }

            var adminId = Guid.NewGuid();
            var acc = new Account
            {
                Id = adminId,
                Username = request.Username,
                PasswordHash = HashPassword(request.Password),
                FullName = request.FullName.Trim(),
                Phone = cleanPhone,
                Email = AccountRules.NormalizeEmail(request.Email),
                RoleId = adminRole.Id,
                IsActive = true,
                IsPhoneVerified = true,
                CreateAt = DateTimeOffset.UtcNow
            };
            _context.Accounts.Add(acc);

            _context.Wallets.Add(new Wallet
            {
                Id = Guid.NewGuid(),
                UserId = adminId,
                Balance = 0,
                FrozenBalance = 0
            });

            await _context.SaveChangesAsync();

            return new ApiResponse<object?>
            {
                StatusCode = 200,
                Message = "Tạo tài khoản Quản trị viên (Admin) thành công.",
                Data = null
            };
        }

        public async Task<ApiResponse<LoginResponse?>> LoginAsync(LoginRequest request)
        {
            var identifier = request.Username.Trim();
            var cleanPhone = StandardizePhone(identifier);

            // Hỗ trợ đăng nhập linh hoạt bằng Username, Email hoặc Số điện thoại
            var account = await _context.Accounts
                .Include(a => a.Role)
                .FirstOrDefaultAsync(a => !a.IsDeleted && (a.Username == identifier ||
                                         a.Email.ToLower() == identifier.ToLower() ||
                                         a.Phone == cleanPhone));

            if (account == null || account.IsDeleted || !PasswordHashing.Verify(request.Password, account.PasswordHash, out var needsRehash))
            {
                return new ApiResponse<LoginResponse?>
                {
                    StatusCode = 401,
                    Message = "Tên đăng nhập, email, số điện thoại hoặc mật khẩu không chính xác.",
                    Data = null
                };
            }

            // BẢO MẬT: Kiểm tra tài khoản có bị khóa không (chủ sân bị khóa vẫn đăng nhập để vận hành đơn đã có)
            if (!AccountRules.CanSignIn(account))
            {
                return new ApiResponse<LoginResponse?>
                {
                    StatusCode = 403,
                    Message = "Tài khoản của bạn đã bị vô hiệu hóa hoặc tạm khóa. Vui lòng liên hệ Quản trị viên để được hỗ trợ.",
                    Data = null
                };
            }

            // Mật khẩu còn băm kiểu cũ (SHA-256 không salt): băm lại bằng PBKDF2, lưu cùng lần SaveChanges bên dưới
            if (needsRehash) account.PasswordHash = HashPassword(request.Password);

            // Mỗi lần đăng nhập là một phiên mới (một máy)
            var (token, expiresInSeconds, refreshTokenString) = IssueTokens(account, Guid.NewGuid());
            await _context.SaveChangesAsync();

            return new ApiResponse<LoginResponse?>
            {
                StatusCode = 200,
                Message = "Đăng nhập thành công.",
                Data = new LoginResponse
                {
                    Token = token,
                    RefreshToken = refreshTokenString,
                    ExpiresIn = expiresInSeconds,
                    UserId = account.Id,
                    Username = account.Username,
                    FullName = account.FullName,
                    Role = account.Role?.Name ?? "Player",
                    Phone = account.Phone,
                    Email = account.Email,
                    IsPhoneVerified = account.IsPhoneVerified,
                    IsEmailVerified = account.IsEmailVerified,
                    NeedsPhone = string.IsNullOrEmpty(account.Phone),
                    NeedsOnboarding = account.RoleId == RoleIds.Player && account.OnboardingCompletedAt == null,
                    HasPassword = account.HasPassword,
                    IsOwnerLocked = AccountRules.IsLockedOwner(account)
                }
            };
        }

        /// <summary>Các loại OTP gửi qua SĐT mà hệ thống đang dùng</summary>
        private static readonly HashSet<string> AllowedPhoneOtpTypes = new() { "REGISTER", "FORGOT_PASSWORD" };

        /// <summary>
        /// Form đăng ký: SĐT đã được dùng chưa (cùng luật trùng như đăng ký: bỏ qua tài khoản đã xóa, tính cả tài khoản bị khóa).
        /// Chỉ trả có / không, không trả thông tin tài khoản
        /// </summary>
        public async Task<ApiResponse<PhoneCheckResponse?>> CheckPhoneAsync(string? phone)
        {
            var cleanPhone = StandardizePhone(phone);
            if (!AccountRules.IsValidPhone(cleanPhone))
                return new ApiResponse<PhoneCheckResponse?> { StatusCode = 400, Message = AccountRules.InvalidPhone, Data = null };

            var exists = await _context.Accounts.AnyAsync(a => a.Phone == cleanPhone && !a.IsDeleted);
            return new ApiResponse<PhoneCheckResponse?>
            {
                StatusCode = 200,
                Message = exists ? "Số điện thoại này đã được sử dụng." : "Số điện thoại có thể dùng để đăng ký.",
                Data = new PhoneCheckResponse { Exists = exists }
            };
        }

        public async Task<ApiResponse<object?>> SendOtpAsync(SendOtpRequest request)
        {
            // Có email: mã xác thực SĐT được gửi qua email (có cổng gửi thật nên không phụ thuộc Auth:AllowLegacyOtp)
            var viaEmail = !string.IsNullOrWhiteSpace(request.Email);
            if (!AllowLegacyOtp && !viaEmail) return new ApiResponse<object?> { StatusCode = 400, Message = LegacyOtpDisabledMessage, Data = null };
            var cleanPhone = StandardizePhone(request.Phone);
            if (string.IsNullOrWhiteSpace(cleanPhone) || !Regex.IsMatch(cleanPhone, @"^0(3|5|7|8|9)[0-9]{8}$"))
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 400,
                    Message = "Số điện thoại không đúng định dạng Việt Nam.",
                    Data = null
                };
            }

            var type = (request.Type ?? "REGISTER").Trim().ToUpperInvariant();
            if (!AllowedPhoneOtpTypes.Contains(type))
                return new ApiResponse<object?> { StatusCode = 400, Message = "type chỉ nhận: REGISTER, FORGOT_PASSWORD.", Data = null };

            string? email = null;
            if (viaEmail)
            {
                if (type != "REGISTER")
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Gửi mã qua email chỉ dùng để xác thực số điện thoại (type REGISTER).", Data = null };
                email = AccountRules.NormalizeEmail(request.Email);
                if (!AccountRules.IsValidEmail(email))
                    return new ApiResponse<object?> { StatusCode = 400, Message = AccountRules.InvalidEmail, Data = null };
                if (!_emailSender.IsConfigured && !ExposeDevOtp)
                    return new ApiResponse<object?> { StatusCode = 503, Message = "Chức năng gửi email chưa được cấu hình, vui lòng thử lại sau.", Data = null };
            }

            if (type == "REGISTER")
            {
                if (await _context.Accounts.AnyAsync(a => a.Phone == cleanPhone && !a.IsDeleted))
                {
                    return new ApiResponse<object?>
                    {
                        StatusCode = 400,
                        Message = "Số điện thoại này đã được sử dụng bởi một tài khoản khác.",
                        Data = null
                    };
                }
            }
            else if (type == "FORGOT_PASSWORD")
            {
                // Không cho biết số điện thoại có tài khoản hay không (chống dò tài khoản)
                var userExists = await _context.Accounts.AnyAsync(a => a.Phone == cleanPhone && !a.IsDeleted);
                if (!userExists) return ForgotPasswordSent(null);
            }

            // Chống spam: Giới hạn thời gian tối thiểu giữa 2 lần gửi OTP
            var recentOtp = await _context.OtpVerifications
                .Where(o => o.PhoneNumber == cleanPhone && o.Type == type && o.CreatedAt >= DateTimeOffset.UtcNow.AddSeconds(-OtpResendSeconds))
                .FirstOrDefaultAsync();

            if (recentOtp != null)
            {
                if (type == "FORGOT_PASSWORD") return ForgotPasswordSent(null);
                return new ApiResponse<object?>
                {
                    StatusCode = 429,
                    Message = $"Vui lòng chờ ít nhất {OtpResendSeconds} giây trước khi yêu cầu mã OTP mới.",
                    Data = null
                };
            }

            // Sinh mã OTP 6 chữ số ngẫu nhiên
            var otpCode = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();

            // Vô hiệu hóa các OTP cũ chưa dùng cho số điện thoại & loại này
            var oldOtps = await _context.OtpVerifications
                .Where(o => o.PhoneNumber == cleanPhone && o.Type == type && !o.IsUsed)
                .ToListAsync();
            foreach (var old in oldOtps)
            {
                old.IsUsed = true;
            }

            var otpEntity = new OtpVerification
            {
                Id = Guid.NewGuid(),
                PhoneNumber = cleanPhone,
                Email = email,
                OtpCode = otpCode,
                Type = type,
                ExpiredAt = DateTimeOffset.UtcNow.AddMinutes(PhoneOtpMinutes),
                IsUsed = false,
                CreatedAt = DateTimeOffset.UtcNow
            };
            _context.OtpVerifications.Add(otpEntity);

            if (email != null)
            {
                if (_emailSender.IsConfigured)
                {
                    try
                    {
                        await _emailSender.SendAsync(email, "Mã xác thực số điện thoại Sport Nexus",
                            $"<p>Mã xác thực số điện thoại {cleanPhone} của bạn là <b style=\"font-size:20px\">{otpCode}</b>.</p><p>Mã có hiệu lực trong {PhoneOtpMinutes} phút. Không chia sẻ mã này cho bất kỳ ai. Nếu bạn không yêu cầu, hãy bỏ qua email này.</p>");
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Send phone verification email failed for {Phone}", cleanPhone);
                        return new ApiResponse<object?> { StatusCode = 502, Message = "Không gửi được email, vui lòng thử lại sau.", Data = null };
                    }
                }
                await _context.SaveChangesAsync();
                return new ApiResponse<object?>
                {
                    StatusCode = 200,
                    Message = $"Mã xác thực số điện thoại đã được gửi đến {MaskEmail(email)}. Mã có hiệu lực trong {PhoneOtpMinutes} phút.",
                    Data = new { phone = cleanPhone, email = MaskEmail(email), type, expiresInSeconds = PhoneOtpMinutes * 60, resendInSeconds = OtpResendSeconds, devOtp = ExposeDevOtp ? otpCode : null }
                };
            }
            await _context.SaveChangesAsync();

            // Chưa có cổng SMS: mã chỉ được ghi log và trả về (devOtp) khi bật Auth:ExposeDevOtp
            if (ExposeDevOtp) _logger.LogInformation("[OTP SERVICE] OTP {OtpCode} for phone {Phone} ({Type})", otpCode, cleanPhone, type);
            else _logger.LogInformation("[OTP SERVICE] OTP created for phone {Phone} ({Type})", cleanPhone, type);

            if (type == "FORGOT_PASSWORD") return ForgotPasswordSent(otpCode);

            return new ApiResponse<object?>
            {
                StatusCode = 200,
                Message = $"Mã OTP đã được gửi đến số điện thoại {cleanPhone}. Mã có hiệu lực trong {PhoneOtpMinutes} phút.",
                Data = new
                {
                    phone = cleanPhone,
                    type = type,
                    expiresInSeconds = PhoneOtpMinutes * 60, resendInSeconds = OtpResendSeconds,
                    devOtp = ExposeDevOtp ? otpCode : null
                }
            };
        }

        /// <summary>Cùng một câu trả lời cho mọi yêu cầu quên mật khẩu, dù tài khoản có tồn tại hay không</summary>
        private ApiResponse<object?> ForgotPasswordSent(string? otpCode) => new()
        {
            StatusCode = 200,
            Message = ForgotPasswordSentMessage,
            Data = new { expiresInSeconds = PhoneOtpMinutes * 60, resendInSeconds = OtpResendSeconds, devOtp = ExposeDevOtp ? otpCode : null }
        };

        public async Task<ApiResponse<VerifyOtpResponse?>> VerifyOtpAsync(VerifyOtpRequest request)
        {
            var type = (request.Type ?? "REGISTER").Trim().ToUpperInvariant();
            if (!AllowedPhoneOtpTypes.Contains(type))
                return new ApiResponse<VerifyOtpResponse?> { StatusCode = 400, Message = "type chỉ nhận: REGISTER, FORGOT_PASSWORD.", Data = null };
            // Quên mật khẩu: trường phone nhận số điện thoại hoặc email đã nhập ở bước quên mật khẩu
            var forgotTarget = type == "FORGOT_PASSWORD" ? await FindByPhoneOrEmailAsync(request.Phone) : null;
            var cleanPhone = forgotTarget?.Phone ?? StandardizePhone(request.Phone);
            var phoneVerified = true; // false khi mã quên mật khẩu được gửi qua email: không chứng minh được SĐT

            if (!string.IsNullOrWhiteSpace(request.FirebaseIdToken))
            {
                var phoneError = await VerifyFirebasePhoneAsync(request.FirebaseIdToken, cleanPhone);
                if (phoneError != null) return new ApiResponse<VerifyOtpResponse?> { StatusCode = 400, Message = phoneError, Data = null };
            }
            else
            {
                OtpVerification? otp;
                if (type == "FORGOT_PASSWORD")
                    otp = await FindForgotPasswordOtpAsync(forgotTarget, cleanPhone);
                else
                {
                    if (!AllowLegacyOtp) return new ApiResponse<VerifyOtpResponse?> { StatusCode = 400, Message = LegacyOtpDisabledMessage, Data = null };
                    otp = await _context.OtpVerifications
                        .Where(o => o.PhoneNumber == cleanPhone && o.Type == type && !o.IsUsed && o.ExpiredAt >= DateTimeOffset.UtcNow)
                        .OrderByDescending(o => o.CreatedAt)
                        .FirstOrDefaultAsync();
                }

                if (!await CheckOtpCodeAsync(otp, request.OtpCode))
                {
                    return new ApiResponse<VerifyOtpResponse?>
                    {
                        StatusCode = 400,
                        Message = "Mã OTP không chính xác hoặc đã hết hạn.",
                        Data = null
                    };
                }

                // Mã quên mật khẩu chỉ được kiểm tra ở đây, còn dùng tiếp ở bước reset-password
                if (type != "FORGOT_PASSWORD") otp!.IsUsed = true;
                phoneVerified = otp!.Email == null;
            }

            // Nếu tài khoản đã tồn tại, đánh dấu đã xác thực SĐT
            var existingAccount = phoneVerified && !string.IsNullOrEmpty(cleanPhone)
                ? await _context.Accounts.FirstOrDefaultAsync(a => a.Phone == cleanPhone && !a.IsDeleted)
                : null;
            if (existingAccount != null)
            {
                existingAccount.IsPhoneVerified = true;
                existingAccount.ModifiedAt = DateTimeOffset.UtcNow;
            }

            await _context.SaveChangesAsync();

            // Sinh Verification Token tạm thời (có giá trị trong 15 phút)
            var verificationToken = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{cleanPhone}:{Guid.NewGuid()}:{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}"));

            return new ApiResponse<VerifyOtpResponse?>
            {
                StatusCode = 200,
                Message = "Xác thực mã OTP thành công.",
                Data = new VerifyOtpResponse
                {
                    Verified = true,
                    Phone = cleanPhone,
                    VerificationToken = verificationToken,
                    Message = "Xác thực mã OTP thành công."
                }
            };
        }

        public async Task<ApiResponse<object?>> ForgotPasswordAsync(ForgotPasswordRequest request)
        {
            var identifier = request.Identifier.Trim();

            var account = await FindByPhoneOrEmailAsync(identifier);
            // Không cho biết số điện thoại / email có tài khoản hay không (chống dò tài khoản)
            if (account == null) return ForgotPasswordSent(null);

            // Ưu tiên gửi mã qua email khi tài khoản có email thật
            if (HasRealEmail(account) && (_emailSender.IsConfigured || ExposeDevOtp))
                return await SendForgotPasswordEmailOtpAsync(account);

            // Không gửi được email: dùng luồng OTP theo SĐT cũ (chưa có cổng SMS)
            if (!AllowLegacyOtp) return new ApiResponse<object?> { StatusCode = 400, Message = LegacyOtpDisabledMessage, Data = null };
            if (string.IsNullOrEmpty(account.Phone)) return ForgotPasswordSent(null);

            return await SendOtpAsync(new SendOtpRequest
            {
                Phone = account.Phone,
                Type = "FORGOT_PASSWORD"
            });
        }

        public async Task<ApiResponse<object?>> ResetPasswordAsync(ResetPasswordRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.NewPassword) || request.NewPassword.Length < 6)
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 400,
                    Message = "Mật khẩu mới phải có ít nhất 6 ký tự.",
                    Data = null
                };
            }

            if (request.NewPassword != request.ConfirmPassword)
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 400,
                    Message = "Xác nhận mật khẩu mới không trùng khớp.",
                    Data = null
                };
            }

            // Trường phone nhận số điện thoại hoặc email đã dùng ở bước quên mật khẩu
            var target = await FindByPhoneOrEmailAsync(request.Phone);
            var cleanPhone = target?.Phone ?? StandardizePhone(request.Phone);
            OtpVerification? otp = null;
            if (!string.IsNullOrWhiteSpace(request.FirebaseIdToken))
            {
                var phoneError = await VerifyFirebasePhoneAsync(request.FirebaseIdToken, cleanPhone);
                if (phoneError != null) return new ApiResponse<object?> { StatusCode = 400, Message = phoneError, Data = null };
            }
            else
            {
                otp = await FindForgotPasswordOtpAsync(target, cleanPhone);
            }

            if (string.IsNullOrWhiteSpace(request.FirebaseIdToken) && !await CheckOtpCodeAsync(otp, request.OtpCode))
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 400,
                    Message = "Mã OTP không chính xác hoặc đã hết hạn.",
                    Data = null
                };
            }

            var account = target ?? await _context.Accounts.FirstOrDefaultAsync(a => a.Phone == cleanPhone && !a.IsDeleted);
            if (account == null)
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 400,
                    Message = "Mã OTP không chính xác hoặc đã hết hạn.",
                    Data = null
                };
            }

            if (otp != null) otp.IsUsed = true;
            account.PasswordHash = HashPassword(request.NewPassword);
            account.HasPassword = true;
            account.TokenRevokedAt = DateTimeOffset.UtcNow; // Thu hồi toàn bộ token cũ
            account.ModifiedAt = DateTimeOffset.UtcNow;

            await _context.DeviceTokens.Where(t => t.AccountId == account.Id).ExecuteDeleteAsync();

            // Thu hồi toàn bộ Refresh Tokens
            var refreshTokens = await _context.RefreshTokens.Where(r => r.AccountId == account.Id && !r.IsRevoked).ToListAsync();
            foreach (var rt in refreshTokens)
            {
                rt.IsRevoked = true;
            }

            await _context.SaveChangesAsync();

            return new ApiResponse<object?>
            {
                StatusCode = 200,
                Message = "Đặt lại mật khẩu thành công. Tất cả các phiên đăng nhập cũ đã được đăng xuất. Bạn có thể đăng nhập bằng mật khẩu mới.",
                Data = null
            };
        }

        public async Task<ApiResponse<object?>> ChangePasswordAsync(Guid userId, ChangePasswordRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.NewPassword) || request.NewPassword.Length < 6)
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 400,
                    Message = "Mật khẩu mới phải có ít nhất 6 ký tự.",
                    Data = null
                };
            }

            if (request.NewPassword != request.ConfirmPassword)
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 400,
                    Message = "Xác nhận mật khẩu mới không khớp.",
                    Data = null
                };
            }

            var account = await _context.Accounts.FindAsync(userId);
            if (account == null)
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 404,
                    Message = "Không tìm thấy thông tin tài khoản.",
                    Data = null
                };
            }

            if (!account.HasPassword)
            {
                return new ApiResponse<object?> { StatusCode = 400, Message = "Tài khoản đăng nhập bằng Google/Facebook chưa có mật khẩu. Vui lòng dùng chức năng đặt mật khẩu.", Data = null };
            }

            if (!PasswordHashing.Verify(request.OldPassword, account.PasswordHash))
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 400,
                    Message = "Mật khẩu hiện tại không chính xác.",
                    Data = null
                };
            }

            if (request.OldPassword == request.NewPassword)
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 400,
                    Message = "Mật khẩu mới không được trùng với mật khẩu cũ.",
                    Data = null
                };
            }

            account.PasswordHash = HashPassword(request.NewPassword);
            account.TokenRevokedAt = DateTimeOffset.UtcNow;
            account.ModifiedAt = DateTimeOffset.UtcNow;

            var tokens = await _context.RefreshTokens.Where(r => r.AccountId == account.Id && !r.IsRevoked).ToListAsync();
            foreach (var rt in tokens)
            {
                rt.IsRevoked = true;
            }

            await _context.SaveChangesAsync();

            return new ApiResponse<object?>
            {
                StatusCode = 200,
                Message = "Đổi mật khẩu thành công. Vui lòng sử dụng mật khẩu mới cho lần đăng nhập tiếp theo.",
                Data = null
            };
        }

        public async Task<ApiResponse<LoginResponse?>> RefreshTokenAsync(RefreshTokenRequest request)
        {
            var storedToken = await _context.RefreshTokens
                .Include(r => r.Account)
                .ThenInclude(a => a.Role)
                .FirstOrDefaultAsync(r => r.Token == request.RefreshToken);

            if (storedToken == null || storedToken.IsRevoked || storedToken.ExpiresAt < DateTimeOffset.UtcNow)
            {
                return new ApiResponse<LoginResponse?>
                {
                    StatusCode = 401,
                    Message = "Refresh Token không hợp lệ hoặc đã hết hạn.",
                    Data = null
                };
            }

            var account = storedToken.Account;
            if (!AccountRules.CanSignIn(account))
            {
                return new ApiResponse<LoginResponse?>
                {
                    StatusCode = 403,
                    Message = "Tài khoản của bạn đã bị khóa hoặc ngừng hoạt động.",
                    Data = null
                };
            }

            // Thu hồi token cũ (Token Rotation)
            storedToken.IsRevoked = true;

            // Cấp Access Token mới và Refresh Token mới, vẫn thuộc phiên (máy) cũ
            var (newToken, expiresInSeconds, newRefreshTokenString) = IssueTokens(account, storedToken.SessionId);

            await _context.SaveChangesAsync();

            return new ApiResponse<LoginResponse?>
            {
                StatusCode = 200,
                Message = "Làm mới mã truy cập thành công.",
                Data = new LoginResponse
                {
                    Token = newToken,
                    RefreshToken = newRefreshTokenString,
                    ExpiresIn = expiresInSeconds,
                    UserId = account.Id,
                    Username = account.Username,
                    FullName = account.FullName,
                    Role = account.Role?.Name ?? "Player",
                    Phone = account.Phone,
                    Email = account.Email,
                    IsPhoneVerified = account.IsPhoneVerified,
                    IsEmailVerified = account.IsEmailVerified,
                    NeedsPhone = string.IsNullOrEmpty(account.Phone),
                    NeedsOnboarding = account.RoleId == RoleIds.Player && account.OnboardingCompletedAt == null,
                    HasPassword = account.HasPassword,
                    IsOwnerLocked = AccountRules.IsLockedOwner(account)
                }
            };
        }

        public async Task<ApiResponse<object?>> LogoutAsync(Guid userId, Guid? sessionId, string? refreshToken, bool allDevices = false)
        {
            if (!allDevices)
            {
                // Chỉ đăng xuất máy hiện tại: phiên lấy từ claim "sid" của access token; token cũ (chưa có sid) thì lấy theo refresh token gửi lên
                if (sessionId == null && !string.IsNullOrWhiteSpace(refreshToken))
                    sessionId = await _context.RefreshTokens.Where(r => r.AccountId == userId && r.Token == refreshToken)
                        .Select(r => (Guid?)r.SessionId).FirstOrDefaultAsync();
                if (sessionId == null)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Không xác định được phiên đăng nhập. Vui lòng gửi refreshToken hoặc dùng đăng xuất khỏi mọi thiết bị (logout-all).", Data = null };

                foreach (var rt in await _context.RefreshTokens.Where(r => r.AccountId == userId && r.SessionId == sessionId && !r.IsRevoked).ToListAsync())
                    rt.IsRevoked = true;
                await _context.SaveChangesAsync();
                return new ApiResponse<object?> { StatusCode = 200, Message = "Đăng xuất thành công.", Data = null };
            }

            var account = await _context.Accounts.FindAsync(userId);
            if (account != null)
            {
                account.TokenRevokedAt = DateTimeOffset.UtcNow;
            }
            // Ngừng gửi push tới mọi thiết bị
            await _context.DeviceTokens.Where(t => t.AccountId == userId).ExecuteDeleteAsync();

            // Thu hồi toàn bộ Refresh Tokens
            var tokens = await _context.RefreshTokens.Where(r => r.AccountId == userId && !r.IsRevoked).ToListAsync();
            foreach (var rt in tokens)
            {
                rt.IsRevoked = true;
            }

            await _context.SaveChangesAsync();

            return new ApiResponse<object?>
            {
                StatusCode = 200,
                Message = "Đã đăng xuất khỏi tất cả thiết bị.",
                Data = null
            };
        }

        public async Task<ApiResponse<UserProfileResponse?>> GetProfileAsync(Guid userId)
        {
            var account = await _context.Accounts
                .Include(a => a.Role)
                .FirstOrDefaultAsync(a => a.Id == userId);

            if (account == null)
            {
                return new ApiResponse<UserProfileResponse?>
                {
                    StatusCode = 404,
                    Message = "Không tìm thấy thông tin tài khoản.",
                    Data = null
                };
            }

            var wallet = await _context.Wallets.FirstOrDefaultAsync(w => w.UserId == userId);
            var stats = await GetPlayStatsAsync(userId);

            return new ApiResponse<UserProfileResponse?>
            {
                StatusCode = 200,
                Message = "Lấy thông tin tài khoản thành công.",
                Data = new UserProfileResponse
                {
                    Id = account.Id,
                    Username = account.Username,
                    FullName = account.FullName,
                    Bio = account.Bio,
                    Phone = account.Phone,
                    Email = account.Email,
                    AvatarUrl = account.AvatarUrl,
                    FairPlayScore = account.FairPlayScore,
                    WalletBalance = wallet?.Balance ?? 0,
                    RoleId = account.RoleId,
                    RoleName = account.Role?.Name ?? "Player",
                    IsActive = account.IsActive,
                    IsPhoneVerified = account.IsPhoneVerified,
                    IsEmailVerified = account.IsEmailVerified,
                    HasPassword = account.HasPassword,
                    HasGoogle = account.GoogleId != null,
                    HasFacebook = account.FacebookId != null,
                    CreatedAt = account.CreateAt,
                    ModifiedAt = account.ModifiedAt,
                    Sports = await _userProfileService.GetSportsListAsync(userId),
                    MatchesPlayed = stats.Played,
                    TournamentMatches = stats.TournamentMatches,
                    TournamentWins = stats.TournamentWins,
                    WinRate = stats.TournamentMatches == 0 ? null : Math.Round(stats.TournamentWins * 100.0 / stats.TournamentMatches, 1),
                    LateCount = stats.Late,
                    NoShowCount = stats.NoShow,
                    OnTimeRate = stats.Played + stats.NoShow == 0 ? null : Math.Round(Math.Max(0, stats.Played - stats.Late) * 100.0 / (stats.Played + stats.NoShow), 1),
                    OwnerVerificationStatus = account.RoleId == RoleIds.Owner ? await _userProfileService.GetVerificationStatusAsync(userId) ?? "NOT_SUBMITTED" : null
                }
            };
        }

        /// <summary>
        /// Thống kê thi đấu cho hồ sơ: số lần check-in, trận giải có kết quả / thắng (cá nhân hoặc đội đang là thành viên),
        /// số lần muộn / vắng theo lịch sử điểm Fair Play
        /// </summary>
        private async Task<(int Played, int TournamentMatches, int TournamentWins, int Late, int NoShow)> GetPlayStatsAsync(Guid userId)
        {
            int played = await _context.CheckInLogs.CountAsync(c => !c.IsDeleted && (
                (c.BookingParticipantId != null && c.BookingParticipant!.UserId == userId)
                || (c.LfgParticipantId != null && c.LfgParticipant!.UserId == userId)
                || (c.TournamentParticipantId != null && c.TournamentParticipant!.UserId == userId)));

            var teamIds = _context.TeamMembers.Where(m => m.AccountId == userId && !m.IsDeleted).Select(m => m.TeamId);
            var mine = await _context.TournamentParticipants.AsNoTracking()
                .Where(p => !p.IsDeleted && (p.UserId == userId || (p.TeamId != null && teamIds.Contains(p.TeamId.Value))))
                .Select(p => p.Id).ToListAsync();
            var finished = _context.BracketMatches.AsNoTracking().Where(m => !m.IsDeleted && m.FinishedAt != null
                && m.Participant1Id != null && m.Participant2Id != null
                && (mine.Contains(m.Participant1Id.Value) || mine.Contains(m.Participant2Id.Value)));
            int matches = mine.Count == 0 ? 0 : await finished.CountAsync();
            int wins = mine.Count == 0 ? 0 : await finished.CountAsync(m => m.WinnerId != null && mine.Contains(m.WinnerId.Value));

            var adjustments = _context.FairPlayAdjustments.AsNoTracking().Where(a => a.UserId == userId && !a.IsDeleted);
            int late = await adjustments.CountAsync(a => a.Source == FairPlayRules.SourceLate);
            int noShow = await adjustments.CountAsync(a => a.Source == FairPlayRules.SourceNoShow);
            return (played, matches, wins, late, noShow);
        }

        public async Task<ApiResponse<UserProfileResponse?>> UpdateProfileAsync(Guid userId, UpdateProfileRequest request)
        {
            var account = await _context.Accounts
                .Include(a => a.Role)
                .FirstOrDefaultAsync(a => a.Id == userId);

            if (account == null)
            {
                return new ApiResponse<UserProfileResponse?>
                {
                    StatusCode = 404,
                    Message = "Không tìm thấy thông tin tài khoản.",
                    Data = null
                };
            }

            var before = new { AccountId = userId, account.FullName, account.Username, account.Bio, account.AvatarUrl };
            if (request.FullName != null && AccountRules.ValidateFullName(request.FullName) is string nameError)
            {
                return new ApiResponse<UserProfileResponse?> { StatusCode = 400, Message = nameError, Data = null };
            }
            if (AccountRules.ValidateAvatarUrl(request.AvatarUrl) is string avatarError)
            {
                return new ApiResponse<UserProfileResponse?> { StatusCode = 400, Message = avatarError, Data = null };
            }
            if (request.Bio != null && request.Bio.Trim().Length > 500)
                return new ApiResponse<UserProfileResponse?> { StatusCode = 400, Message = "Giới thiệu bản thân tối đa 500 ký tự.", Data = null };
            var newUsername = request.Username?.Trim().TrimStart('@');
            bool usernameChanged = !string.IsNullOrEmpty(newUsername) && newUsername != account.Username;
            if (usernameChanged)
            {
                if (!AccountRules.IsValidUsername(newUsername))
                    return new ApiResponse<UserProfileResponse?> { StatusCode = 400, Message = AccountRules.InvalidUsername, Data = null };
                if (await AccountRules.FindDuplicateAsync(_context, newUsername, null, null, userId) is string duplicate)
                    return new ApiResponse<UserProfileResponse?> { StatusCode = 409, Message = duplicate, Data = null };
                account.Username = newUsername!;
            }
            if (request.Bio != null) account.Bio = string.IsNullOrWhiteSpace(request.Bio) ? null : request.Bio.Trim();

            if (request.FullName != null)
            {
                account.FullName = request.FullName.Trim();
            }

            if (request.AvatarUrl != null)
            {
                account.AvatarUrl = string.IsNullOrWhiteSpace(request.AvatarUrl) ? null : request.AvatarUrl.Trim();
            }

            var after = new { AccountId = userId, account.FullName, account.Username, account.Bio, account.AvatarUrl };
            if (!before.Equals(after)) AuditTrail.Add(_context, userId, AuditTrail.UpdateProfile, "Accounts", before, after);
            account.ModifiedAt = DateTimeOffset.UtcNow;
            await _context.SaveChangesAsync();

            var wallet = await _context.Wallets.FirstOrDefaultAsync(w => w.UserId == userId);

            return new ApiResponse<UserProfileResponse?>
            {
                StatusCode = 200,
                Message = usernameChanged
                    ? $"Cập nhật thông tin tài khoản thành công. Từ nay đăng nhập bằng tên đăng nhập mới: {account.Username}."
                    : "Cập nhật thông tin tài khoản thành công.",
                Data = new UserProfileResponse
                {
                    Id = account.Id,
                    Username = account.Username,
                    FullName = account.FullName,
                    Bio = account.Bio,
                    Phone = account.Phone,
                    Email = account.Email,
                    AvatarUrl = account.AvatarUrl,
                    FairPlayScore = account.FairPlayScore,
                    WalletBalance = wallet?.Balance ?? 0,
                    RoleId = account.RoleId,
                    RoleName = account.Role?.Name ?? "Player",
                    IsActive = account.IsActive,
                    IsPhoneVerified = account.IsPhoneVerified,
                    IsEmailVerified = account.IsEmailVerified,
                    HasPassword = account.HasPassword,
                    HasGoogle = account.GoogleId != null,
                    HasFacebook = account.FacebookId != null,
                    CreatedAt = account.CreateAt,
                    ModifiedAt = account.ModifiedAt
                }
            };
        }

        public async Task<ApiResponse<UserProfileResponse?>> UploadAvatarAsync(Guid userId, Stream fileStream, string fileName, string contentType, long length)
        {
            if (length <= 0)
            {
                return new ApiResponse<UserProfileResponse?> { StatusCode = 400, Message = "Vui lòng chọn ảnh để tải lên.", Data = null };
            }

            if (length > MaxAvatarBytes)
            {
                return new ApiResponse<UserProfileResponse?> { StatusCode = 400, Message = "Ảnh đại diện không được vượt quá 5MB.", Data = null };
            }

            if (!AllowedAvatarTypes.Contains(contentType?.ToLowerInvariant()))
            {
                return new ApiResponse<UserProfileResponse?> { StatusCode = 400, Message = "Chỉ hỗ trợ ảnh định dạng JPG, PNG hoặc WEBP.", Data = null };
            }

            var account = await _context.Accounts.FirstOrDefaultAsync(a => a.Id == userId);
            if (account == null)
            {
                return new ApiResponse<UserProfileResponse?> { StatusCode = 404, Message = "Không tìm thấy thông tin tài khoản.", Data = null };
            }

            var oldAvatar = account.AvatarUrl;
            try
            {
                // Dùng cố định publicId theo userId để ảnh mới ghi đè ảnh cũ, tránh rác trên Cloudinary
                account.AvatarUrl = await _fileStorage.UploadImageAsync(fileStream, fileName, "sportnexus/avatars", userId.ToString());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Upload avatar failed for user {UserId}", userId);
                return new ApiResponse<UserProfileResponse?> { StatusCode = 500, Message = "Tải ảnh lên thất bại, vui lòng thử lại sau.", Data = null };
            }

            AuditTrail.Add(_context, userId, AuditTrail.UpdateAvatar, "Accounts",
                new { AccountId = userId, AvatarUrl = oldAvatar }, new { AccountId = userId, account.AvatarUrl });
            account.ModifiedAt = DateTimeOffset.UtcNow;
            await _context.SaveChangesAsync();

            var profile = await GetProfileAsync(userId);
            profile.Message = "Cập nhật ảnh đại diện thành công.";
            return profile;
        }

        public async Task<ApiResponse<object?>> DeleteMyAccountAsync(Guid userId, DeleteMyAccountRequest request)
        {
            var account = await _context.Accounts.FirstOrDefaultAsync(a => a.Id == userId && !a.IsDeleted);
            if (account == null)
            {
                return new ApiResponse<object?> { StatusCode = 404, Message = "Không tìm thấy thông tin tài khoản.", Data = null };
            }

            if (account.RoleId == RoleIds.Admin)
            {
                return new ApiResponse<object?> { StatusCode = 400, Message = "Tài khoản Quản trị viên không thể tự xóa.", Data = null };
            }

            if (account.HasPassword && (string.IsNullOrEmpty(request.Password) || !PasswordHashing.Verify(request.Password, account.PasswordHash)))
            {
                return new ApiResponse<object?> { StatusCode = 400, Message = "Mật khẩu xác nhận không chính xác.", Data = null };
            }

            var now = DateTimeOffset.UtcNow;
            var hasUpcomingBooking = await _context.Bookings.AnyAsync(b =>
                b.HostId == userId && !b.IsDeleted &&
                (b.Status == BookingStatus.PENDING || b.Status == BookingStatus.PAID) &&
                b.CourtSlot.EndTime > now);
            if (hasUpcomingBooking)
            {
                return new ApiResponse<object?> { StatusCode = 400, Message = "Bạn còn lịch đặt sân chưa diễn ra. Vui lòng hủy hoặc hoàn tất trước khi xóa tài khoản.", Data = null };
            }

            var wallet = await _context.Wallets.FirstOrDefaultAsync(w => w.UserId == userId);
            if (wallet != null && (wallet.Balance > 0 || wallet.FrozenBalance > 0))
            {
                return new ApiResponse<object?> { StatusCode = 400, Message = "Ví của bạn vẫn còn số dư. Vui lòng sử dụng hoặc rút hết tiền trước khi xóa tài khoản.", Data = null };
            }

            if (account.RoleId == RoleIds.Owner)
            {
                var ownsFacility = await _context.Facilities.AnyAsync(f => f.OwnerId == userId && !f.IsDeleted);
                if (ownsFacility)
                {
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Bạn đang sở hữu cơ sở thể thao. Vui lòng liên hệ Quản trị viên để xử lý trước khi xóa tài khoản.", Data = null };
                }
            }

            // Xóa mềm: giữ lại lịch sử booking/giao dịch, vô hiệu hóa đăng nhập và thu hồi mọi phiên
            AccountRules.MarkDeleted(account, now);

            var tokens = await _context.RefreshTokens.Where(r => r.AccountId == userId && !r.IsRevoked).ToListAsync();
            foreach (var rt in tokens)
            {
                rt.IsRevoked = true;
            }

            await _context.SaveChangesAsync();
            _logger.LogInformation("Account {UserId} self-deleted. Reason: {Reason}", userId, request.Reason);

            return new ApiResponse<object?> { StatusCode = 200, Message = "Tài khoản của bạn đã được xóa thành công.", Data = null };
        }

        /// <summary>Claim chứa id phiên đăng nhập (dùng để đăng xuất riêng từng máy)</summary>
        public const string SessionClaim = "sid";

        /// <summary>Cấp access token + refresh token mới cho một phiên (chưa SaveChanges)</summary>
        private (string token, int expiresInSeconds, string refreshToken) IssueTokens(Account account, Guid sessionId)
        {
            var refreshDays = int.TryParse(_configuration["Jwt:RefreshTokenDays"], out var rd) && rd > 0 ? rd : 30;
            var refreshTokenString = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
            _context.RefreshTokens.Add(new RefreshToken
            {
                Id = Guid.NewGuid(),
                AccountId = account.Id,
                Token = refreshTokenString,
                SessionId = sessionId,
                ExpiresAt = DateTimeOffset.UtcNow.AddDays(refreshDays),
                IsRevoked = false,
                CreatedAt = DateTimeOffset.UtcNow
            });
            var (token, expiresInSeconds) = GenerateJwtToken(account, sessionId);
            return (token, expiresInSeconds, refreshTokenString);
        }

        private (string token, int expiresInSeconds) GenerateJwtToken(Account account, Guid sessionId)
        {
            var jwtKey = _configuration["Jwt:Key"] ?? throw new InvalidOperationException("Thiếu cấu hình Jwt:Key");
            var jwtIssuer = _configuration["Jwt:Issuer"] ?? "SportNexusAPI";
            var jwtAudience = _configuration["Jwt:Audience"] ?? "SportNexusClients";
            var expireDays = 7;
            if (int.TryParse(_configuration["Jwt:ExpireDays"], out int days))
            {
                expireDays = days;
            }

            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey));
            var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

            var roleName = account.Role?.Name ?? "Player";
            var now = DateTime.UtcNow;
            // Jwt:AccessTokenMinutes (khuyên dùng 15-60 phút, client tự gọi refresh-token khi gặp 401); không cấu hình thì dùng Jwt:ExpireDays như cũ
            var expires = int.TryParse(_configuration["Jwt:AccessTokenMinutes"], out var minutes) && minutes > 0
                ? now.AddMinutes(minutes)
                : now.AddDays(expireDays);
            var expiresInSeconds = (int)(expires - now).TotalSeconds;

            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, account.Id.ToString()),
                new Claim(ClaimTypes.Name, account.Username),
                new Claim(ClaimTypes.Role, roleName),
                new Claim(ClaimTypes.Email, account.Email ?? ""),
                new Claim("fullName", account.FullName ?? ""),
                new Claim("phone", account.Phone ?? ""),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
                new Claim(SessionClaim, sessionId.ToString()),
                new Claim(JwtRegisteredClaimNames.Iat, DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(), ClaimValueTypes.Integer64)
            };

            var token = new JwtSecurityToken(
                issuer: jwtIssuer,
                audience: jwtAudience,
                claims: claims,
                expires: expires,
                signingCredentials: creds
            );

            return (new JwtSecurityTokenHandler().WriteToken(token), expiresInSeconds);
        }

        /// <summary>Kiểm tra Firebase ID token và SĐT trong token trùng SĐT cần xác thực; trả về lỗi hoặc null</summary>
        private async Task<string?> VerifyFirebasePhoneAsync(string idToken, string cleanPhone)
        {
            var result = await _firebasePhone.VerifyAsync(idToken);
            if (!result.Success) return result.Error;
            return result.Phone == cleanPhone ? null : "Số điện thoại đã xác thực qua Firebase không khớp với số điện thoại đã nhập.";
        }

        /// <summary>Băm mật khẩu mới bằng PBKDF2 (xem PasswordHashing); so mật khẩu dùng PasswordHashing.Verify</summary>
        private static string HashPassword(string password) => PasswordHashing.Hash(password);

        private static string StandardizePhone(string? phone) => AccountRules.NormalizePhone(phone);

        private async Task<Account?> FindByPhoneOrEmailAsync(string? identifier)
        {
            if (string.IsNullOrWhiteSpace(identifier)) return null;
            var cleanPhone = StandardizePhone(identifier);
            var email = AccountRules.NormalizeEmail(identifier);
            return await _context.Accounts.FirstOrDefaultAsync(a => !a.IsDeleted && (a.Phone == cleanPhone || a.Email.ToLower() == email));
        }

        private const string EmailOtpType = "EMAIL_VERIFY";

        public async Task<ApiResponse<object?>> SendEmailOtpAsync(Guid userId)
        {
            var account = await _context.Accounts.FirstOrDefaultAsync(a => a.Id == userId && !a.IsDeleted);
            if (account == null) return new ApiResponse<object?> { StatusCode = 404, Message = "Không tìm thấy thông tin tài khoản.", Data = null };
            if (account.IsEmailVerified) return new ApiResponse<object?> { StatusCode = 400, Message = "Email của tài khoản đã được xác thực.", Data = null };
            if (!AccountRules.IsValidEmail(account.Email) || account.Email.EndsWith("@social.sportnexus.local"))
                return new ApiResponse<object?> { StatusCode = 400, Message = "Tài khoản chưa có email hợp lệ để xác thực.", Data = null };
            if (!_emailSender.IsConfigured && !ExposeDevOtp)
                return new ApiResponse<object?> { StatusCode = 503, Message = "Chức năng gửi email chưa được cấu hình, vui lòng thử lại sau.", Data = null };

            var now = DateTimeOffset.UtcNow;
            if (await _context.OtpVerifications.AnyAsync(o => o.Email == account.Email && o.Type == EmailOtpType && o.CreatedAt >= now.AddSeconds(-OtpResendSeconds)))
                return new ApiResponse<object?> { StatusCode = 429, Message = $"Vui lòng chờ ít nhất {OtpResendSeconds} giây trước khi yêu cầu mã OTP mới.", Data = null };

            foreach (var old in await _context.OtpVerifications.Where(o => o.Email == account.Email && o.Type == EmailOtpType && !o.IsUsed).ToListAsync())
                old.IsUsed = true;

            var otpCode = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
            _context.OtpVerifications.Add(new OtpVerification
            {
                Id = Guid.NewGuid(),
                PhoneNumber = account.Phone ?? string.Empty,
                Email = account.Email,
                OtpCode = otpCode,
                Type = EmailOtpType,
                ExpiredAt = now.AddMinutes(EmailOtpMinutes),
                IsUsed = false,
                CreatedAt = now
            });

            if (_emailSender.IsConfigured)
            {
                try
                {
                    await _emailSender.SendAsync(account.Email, "Mã xác thực email Sport Nexus",
                        $"<p>Xin chào {System.Net.WebUtility.HtmlEncode(account.FullName)},</p><p>Mã xác thực email của bạn là <b style=\"font-size:20px\">{otpCode}</b>.</p><p>Mã có hiệu lực trong {EmailOtpMinutes} phút. Nếu bạn không yêu cầu, hãy bỏ qua email này.</p>");
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Send verification email failed for {UserId}", userId);
                    return new ApiResponse<object?> { StatusCode = 502, Message = "Không gửi được email, vui lòng thử lại sau.", Data = null };
                }
            }

            await _context.SaveChangesAsync();
            return new ApiResponse<object?>
            {
                StatusCode = 200,
                Message = $"Mã xác thực đã được gửi đến {MaskEmail(account.Email)}. Mã có hiệu lực trong {EmailOtpMinutes} phút.",
                Data = new { email = MaskEmail(account.Email), expiresInSeconds = EmailOtpMinutes * 60, resendInSeconds = OtpResendSeconds, devOtp = ExposeDevOtp ? otpCode : null }
            };
        }

        public async Task<ApiResponse<object?>> VerifyEmailAsync(Guid userId, VerifyEmailRequest request)
        {
            if (string.IsNullOrWhiteSpace(request?.OtpCode)) return new ApiResponse<object?> { StatusCode = 400, Message = "Vui lòng nhập mã OTP.", Data = null };
            var account = await _context.Accounts.FirstOrDefaultAsync(a => a.Id == userId && !a.IsDeleted);
            if (account == null) return new ApiResponse<object?> { StatusCode = 404, Message = "Không tìm thấy thông tin tài khoản.", Data = null };
            if (account.IsEmailVerified) return new ApiResponse<object?> { StatusCode = 400, Message = "Email của tài khoản đã được xác thực.", Data = null };

            var otp = await _context.OtpVerifications
                .Where(o => o.Email == account.Email && o.Type == EmailOtpType && !o.IsUsed && o.ExpiredAt >= DateTimeOffset.UtcNow)
                .OrderByDescending(o => o.CreatedAt)
                .FirstOrDefaultAsync();
            if (otp == null || otp.OtpCode != request.OtpCode.Trim())
                return new ApiResponse<object?> { StatusCode = 400, Message = "Mã OTP không chính xác hoặc đã hết hạn.", Data = null };

            otp.IsUsed = true;
            account.IsEmailVerified = true;
            account.ModifiedAt = DateTimeOffset.UtcNow;
            await _context.SaveChangesAsync();
            return new ApiResponse<object?> { StatusCode = 200, Message = "Xác thực email thành công.", Data = new { email = account.Email, isEmailVerified = true } };
        }

        private static bool HasRealEmail(Account account) =>
            AccountRules.IsValidEmail(account.Email) && !account.Email.EndsWith("@social.sportnexus.local");

        /// <summary>Gửi mã quên mật khẩu qua email. Lỗi gửi / gửi quá nhanh vẫn trả câu chung để không lộ tài khoản</summary>
        private async Task<ApiResponse<object?>> SendForgotPasswordEmailOtpAsync(Account account)
        {
            var now = DateTimeOffset.UtcNow;
            if (await _context.OtpVerifications.AnyAsync(o => o.Email == account.Email && o.Type == "FORGOT_PASSWORD" && o.CreatedAt >= now.AddSeconds(-OtpResendSeconds)))
                return ForgotPasswordSent(null);

            foreach (var old in await _context.OtpVerifications.Where(o => o.Type == "FORGOT_PASSWORD" && !o.IsUsed
                         && (o.Email == account.Email || (account.Phone != null && o.PhoneNumber == account.Phone))).ToListAsync())
                old.IsUsed = true;

            var otpCode = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
            _context.OtpVerifications.Add(new OtpVerification
            {
                Id = Guid.NewGuid(),
                PhoneNumber = account.Phone ?? string.Empty,
                Email = account.Email,
                OtpCode = otpCode,
                Type = "FORGOT_PASSWORD",
                ExpiredAt = now.AddMinutes(PhoneOtpMinutes),
                IsUsed = false,
                CreatedAt = now
            });

            if (_emailSender.IsConfigured)
            {
                try
                {
                    await _emailSender.SendAsync(account.Email, "Mã đặt lại mật khẩu Sport Nexus",
                        $"<p>Xin chào {System.Net.WebUtility.HtmlEncode(account.FullName)},</p><p>Mã đặt lại mật khẩu của bạn là <b style=\"font-size:20px\">{otpCode}</b>.</p><p>Mã có hiệu lực trong {PhoneOtpMinutes} phút. Không chia sẻ mã này cho bất kỳ ai. Nếu bạn không yêu cầu, hãy bỏ qua email này.</p>");
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Send forgot-password email failed for {UserId}", account.Id);
                    return ForgotPasswordSent(null);
                }
            }

            await _context.SaveChangesAsync();
            return ForgotPasswordSent(otpCode);
        }

        /// <summary>Mã quên mật khẩu còn hiệu lực mới nhất của tài khoản, gửi qua email hoặc SĐT</summary>
        private async Task<OtpVerification?> FindForgotPasswordOtpAsync(Account? target, string? cleanPhone)
        {
            var phone = string.IsNullOrEmpty(cleanPhone) ? null : cleanPhone;
            var email = target?.Email;
            if (phone == null && email == null) return null;
            return await _context.OtpVerifications
                .Where(o => o.Type == "FORGOT_PASSWORD" && !o.IsUsed && o.ExpiredAt >= DateTimeOffset.UtcNow
                            && ((phone != null && o.PhoneNumber == phone) || (email != null && o.Email == email)))
                .OrderByDescending(o => o.CreatedAt)
                .FirstOrDefaultAsync();
        }

        /// <summary>So mã; sai thì tăng bộ đếm, sai đủ MaxOtpFailedAttempts lần thì hủy mã</summary>
        private async Task<bool> CheckOtpCodeAsync(OtpVerification? otp, string? code)
        {
            if (otp == null) return false;
            if (!string.IsNullOrWhiteSpace(code) && otp.OtpCode == code.Trim()) return true;
            otp.FailedAttempts++;
            if (otp.FailedAttempts >= MaxOtpFailedAttempts) otp.IsUsed = true;
            await _context.SaveChangesAsync();
            return false;
        }

        private static string MaskEmail(string email)
        {
            var at = email.IndexOf('@');
            if (at <= 1) return email;
            return email[0] + new string('*', Math.Min(at - 1, 6)) + email[at..];
        }
    }
}

