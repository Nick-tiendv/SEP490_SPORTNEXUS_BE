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

        private const long MaxAvatarBytes = 5 * 1024 * 1024;
        private static readonly string[] AllowedAvatarTypes = { "image/jpeg", "image/png", "image/webp" };

        public AuthService(ApplicationDbContext context, IConfiguration configuration, ILogger<AuthService> logger, IFileStorageService fileStorage, IUserProfileService userProfileService, System.Net.Http.IHttpClientFactory httpClientFactory)
        {
            _httpClientFactory = httpClientFactory;
            _userProfileService = userProfileService;
            _context = context;
            _configuration = configuration;
            _logger = logger;
            _fileStorage = fileStorage;
        }

        public async Task<ApiResponse<object?>> RegisterAsync(RegisterRequest request)
        {
            // 1. Validate Username (Instagram-like: letters, numbers, '.', '_', no spaces, 3-30 chars)
            if (string.IsNullOrWhiteSpace(request.Username) || !Regex.IsMatch(request.Username, @"^[a-zA-Z0-9._]{3,30}$"))
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 400,
                    Message = "Tên đăng nhập không hợp lệ. Phải viết liền không dấu, từ 3-30 ký tự, chỉ chứa chữ cái, số, dấu chấm (.) hoặc gạch dưới (_).",
                    Data = null
                };
            }

            // 2. Validate Phone (Vietnam phone number: 03x, 05x, 07x, 08x, 09x or +84 / 84)
            var cleanPhone = StandardizePhone(request.Phone);
            if (string.IsNullOrWhiteSpace(cleanPhone) || !Regex.IsMatch(cleanPhone, @"^0(3|5|7|8|9)[0-9]{8}$"))
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 400,
                    Message = "Số điện thoại không đúng định dạng Việt Nam (ví dụ: 0912345678 hoặc +84912345678).",
                    Data = null
                };
            }

            // 3. Validate Email (must have @ and valid domain extension like .com)
            if (string.IsNullOrWhiteSpace(request.Email) || !Regex.IsMatch(request.Email.Trim(), @"^[a-zA-Z0-9._%+-]+@[a-zA-Z0-9.-]+\.[a-zA-Z]{2,}$"))
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 400,
                    Message = "Email không đúng định dạng (phải chứa ký tự '@' và tên miền hợp lệ như .com).",
                    Data = null
                };
            }

            // 4. Validate FullName and Password
            if (string.IsNullOrWhiteSpace(request.FullName))
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 400,
                    Message = "Họ và tên không được để trống.",
                    Data = null
                };
            }

            if (string.IsNullOrWhiteSpace(request.Password) || request.Password.Length < 6)
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 400,
                    Message = "Mật khẩu phải có ít nhất 6 ký tự.",
                    Data = null
                };
            }

            // 5. Check Duplicates (Username, Phone, Email)
            if (await _context.Accounts.AnyAsync(a => a.Username == request.Username))
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 400,
                    Message = "Tên đăng nhập đã tồn tại.",
                    Data = null
                };
            }

            if (await _context.Accounts.AnyAsync(a => a.Phone == cleanPhone))
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 400,
                    Message = "Số điện thoại này đã được sử dụng.",
                    Data = null
                };
            }

            if (await _context.Accounts.AnyAsync(a => a.Email.ToLower() == request.Email.Trim().ToLower()))
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 400,
                    Message = "Email này đã được sử dụng.",
                    Data = null
                };
            }

            // 6. Check Phone OTP if provided
            bool isPhoneVerified = false;
            if (!string.IsNullOrWhiteSpace(request.OtpCode))
            {
                var otp = await _context.OtpVerifications
                    .Where(o => o.PhoneNumber == cleanPhone && o.Type == "REGISTER" && !o.IsUsed && o.ExpiredAt >= DateTimeOffset.UtcNow)
                    .OrderByDescending(o => o.CreatedAt)
                    .FirstOrDefaultAsync();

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
                WalletBalance = 0,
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
            // BẢO MẬT: Kiểm tra xem hệ thống đã có Admin nào chưa
            var hasAdmin = await _context.Accounts.AnyAsync(a => a.RoleId == RoleIds.Admin);
            if (hasAdmin)
            {
                // Nếu hệ thống ĐÃ CÓ Admin, bắt buộc người gọi phải là Admin đã đăng nhập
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
            }

            var cleanPhone = StandardizePhone(request.Phone);
            var exist = await _context.Accounts.FirstOrDefaultAsync(x => x.Username == request.Username || x.Email == request.Email || x.Phone == cleanPhone);
            if (exist != null)
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 400,
                    Message = "Tên đăng nhập, email hoặc số điện thoại đã tồn tại trong hệ thống.",
                    Data = null
                };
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
                FullName = request.FullName,
                Phone = cleanPhone,
                Email = request.Email,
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
                .FirstOrDefaultAsync(a => a.Username == identifier ||
                                         a.Email.ToLower() == identifier.ToLower() ||
                                         a.Phone == cleanPhone);

            if (account == null || account.IsDeleted || account.PasswordHash != HashPassword(request.Password))
            {
                return new ApiResponse<LoginResponse?>
                {
                    StatusCode = 401,
                    Message = "Tên đăng nhập, email, số điện thoại hoặc mật khẩu không chính xác.",
                    Data = null
                };
            }

            // BẢO MẬT: Kiểm tra tài khoản có bị khóa không
            if (!account.IsActive)
            {
                return new ApiResponse<LoginResponse?>
                {
                    StatusCode = 403,
                    Message = "Tài khoản của bạn đã bị vô hiệu hóa hoặc tạm khóa. Vui lòng liên hệ Quản trị viên để được hỗ trợ.",
                    Data = null
                };
            }

            var (token, expiresInSeconds) = GenerateJwtToken(account);

            // Sinh Refresh Token ngẫu nhiên và lưu vào DB
            var refreshTokenString = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
            var refreshToken = new RefreshToken
            {
                Id = Guid.NewGuid(),
                AccountId = account.Id,
                Token = refreshTokenString,
                ExpiresAt = DateTimeOffset.UtcNow.AddDays(7),
                IsRevoked = false,
                CreatedAt = DateTimeOffset.UtcNow
            };
            _context.RefreshTokens.Add(refreshToken);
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
                    NeedsPhone = string.IsNullOrEmpty(account.Phone),
                    HasPassword = account.HasPassword
                }
            };
        }

        public async Task<ApiResponse<object?>> SendOtpAsync(SendOtpRequest request)
        {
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

            if (type == "REGISTER")
            {
                if (await _context.Accounts.AnyAsync(a => a.Phone == cleanPhone))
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
                var userExists = await _context.Accounts.AnyAsync(a => a.Phone == cleanPhone);
                if (!userExists)
                {
                    return new ApiResponse<object?>
                    {
                        StatusCode = 404,
                        Message = "Không tìm thấy tài khoản nào gắn với số điện thoại này.",
                        Data = null
                    };
                }
            }

            // Chống spam: Giới hạn tối thiểu 60 giây giữa 2 lần gửi OTP
            var recentOtp = await _context.OtpVerifications
                .Where(o => o.PhoneNumber == cleanPhone && o.Type == type && o.CreatedAt >= DateTimeOffset.UtcNow.AddSeconds(-60))
                .FirstOrDefaultAsync();

            if (recentOtp != null)
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 429,
                    Message = "Vui lòng chờ ít nhất 60 giây trước khi yêu cầu mã OTP mới.",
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
                OtpCode = otpCode,
                Type = type,
                ExpiredAt = DateTimeOffset.UtcNow.AddMinutes(5),
                IsUsed = false,
                CreatedAt = DateTimeOffset.UtcNow
            };
            _context.OtpVerifications.Add(otpEntity);
            await _context.SaveChangesAsync();

            _logger.LogInformation("[OTP SERVICE] Sent OTP {OtpCode} to phone {Phone} for {Type}", otpCode, cleanPhone, type);

            return new ApiResponse<object?>
            {
                StatusCode = 200,
                Message = $"Mã OTP đã được gửi đến số điện thoại {cleanPhone}. Mã có hiệu lực trong 5 phút.",
                Data = new
                {
                    phone = cleanPhone,
                    type = type,
                    expiresInSeconds = 300,
                    devOtp = otpCode // Cung cấp devOtp để Tester / Frontend test dễ dàng khi chưa có cổng SMS vật lý
                }
            };
        }

        public async Task<ApiResponse<VerifyOtpResponse?>> VerifyOtpAsync(VerifyOtpRequest request)
        {
            var cleanPhone = StandardizePhone(request.Phone);
            var type = (request.Type ?? "REGISTER").Trim().ToUpperInvariant();

            var otp = await _context.OtpVerifications
                .Where(o => o.PhoneNumber == cleanPhone && o.Type == type && !o.IsUsed && o.ExpiredAt >= DateTimeOffset.UtcNow)
                .OrderByDescending(o => o.CreatedAt)
                .FirstOrDefaultAsync();

            if (otp == null || otp.OtpCode != request.OtpCode.Trim())
            {
                return new ApiResponse<VerifyOtpResponse?>
                {
                    StatusCode = 400,
                    Message = "Mã OTP không chính xác hoặc đã hết hạn.",
                    Data = null
                };
            }

            otp.IsUsed = true;

            // Nếu tài khoản đã tồn tại, đánh dấu đã xác thực SĐT
            var existingAccount = await _context.Accounts.FirstOrDefaultAsync(a => a.Phone == cleanPhone);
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
            var cleanPhone = StandardizePhone(identifier);

            var account = await _context.Accounts.FirstOrDefaultAsync(a => a.Phone == cleanPhone || a.Email.ToLower() == identifier.ToLower());
            if (account == null)
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 404,
                    Message = "Không tìm thấy tài khoản nào khớp với số điện thoại hoặc email đã cung cấp.",
                    Data = null
                };
            }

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

            var cleanPhone = StandardizePhone(request.Phone);
            var otp = await _context.OtpVerifications
                .Where(o => o.PhoneNumber == cleanPhone && o.Type == "FORGOT_PASSWORD" && !o.IsUsed && o.ExpiredAt >= DateTimeOffset.UtcNow)
                .OrderByDescending(o => o.CreatedAt)
                .FirstOrDefaultAsync();

            if (otp == null || otp.OtpCode != request.OtpCode.Trim())
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 400,
                    Message = "Mã OTP không chính xác hoặc đã hết hạn.",
                    Data = null
                };
            }

            var account = await _context.Accounts.FirstOrDefaultAsync(a => a.Phone == cleanPhone);
            if (account == null)
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 404,
                    Message = "Không tìm thấy tài khoản để đặt lại mật khẩu.",
                    Data = null
                };
            }

            otp.IsUsed = true;
            account.PasswordHash = HashPassword(request.NewPassword);
            account.HasPassword = true;
            account.TokenRevokedAt = DateTimeOffset.UtcNow; // Thu hồi toàn bộ token cũ
            account.ModifiedAt = DateTimeOffset.UtcNow;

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

            if (account.PasswordHash != HashPassword(request.OldPassword))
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
            if (!account.IsActive)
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

            // Cấp Access Token mới và Refresh Token mới
            var (newToken, expiresInSeconds) = GenerateJwtToken(account);
            var newRefreshTokenString = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));

            _context.RefreshTokens.Add(new RefreshToken
            {
                Id = Guid.NewGuid(),
                AccountId = account.Id,
                Token = newRefreshTokenString,
                ExpiresAt = DateTimeOffset.UtcNow.AddDays(7),
                IsRevoked = false,
                CreatedAt = DateTimeOffset.UtcNow
            });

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
                    NeedsPhone = string.IsNullOrEmpty(account.Phone),
                    HasPassword = account.HasPassword
                }
            };
        }

        public async Task<ApiResponse<object?>> LogoutAsync(Guid userId)
        {
            var account = await _context.Accounts.FindAsync(userId);
            if (account != null)
            {
                account.TokenRevokedAt = DateTimeOffset.UtcNow;
            }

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
                Message = "Đăng xuất thành công. Phiên làm việc đã được hủy.",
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

            return new ApiResponse<UserProfileResponse?>
            {
                StatusCode = 200,
                Message = "Lấy thông tin tài khoản thành công.",
                Data = new UserProfileResponse
                {
                    Id = account.Id,
                    Username = account.Username,
                    FullName = account.FullName,
                    Phone = account.Phone,
                    Email = account.Email,
                    AvatarUrl = account.AvatarUrl,
                    FairPlayScore = account.FairPlayScore,
                    WalletBalance = wallet?.Balance ?? 0,
                    RoleId = account.RoleId,
                    RoleName = account.Role?.Name ?? "Player",
                    IsActive = account.IsActive,
                    IsPhoneVerified = account.IsPhoneVerified,
                    HasPassword = account.HasPassword,
                    HasGoogle = account.GoogleId != null,
                    HasFacebook = account.FacebookId != null,
                    CreatedAt = account.CreateAt,
                    ModifiedAt = account.ModifiedAt,
                    Sports = await _userProfileService.GetSportsListAsync(userId),
                    OwnerVerificationStatus = account.RoleId == RoleIds.Owner ? await _userProfileService.GetVerificationStatusAsync(userId) ?? "NOT_SUBMITTED" : null
                }
            };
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

            if (!string.IsNullOrWhiteSpace(request.FullName))
            {
                account.FullName = request.FullName.Trim();
            }

            if (request.AvatarUrl != null)
            {
                account.AvatarUrl = request.AvatarUrl.Trim();
            }

            account.ModifiedAt = DateTimeOffset.UtcNow;
            await _context.SaveChangesAsync();

            var wallet = await _context.Wallets.FirstOrDefaultAsync(w => w.UserId == userId);

            return new ApiResponse<UserProfileResponse?>
            {
                StatusCode = 200,
                Message = "Cập nhật thông tin tài khoản thành công.",
                Data = new UserProfileResponse
                {
                    Id = account.Id,
                    Username = account.Username,
                    FullName = account.FullName,
                    Phone = account.Phone,
                    Email = account.Email,
                    AvatarUrl = account.AvatarUrl,
                    FairPlayScore = account.FairPlayScore,
                    WalletBalance = wallet?.Balance ?? 0,
                    RoleId = account.RoleId,
                    RoleName = account.Role?.Name ?? "Player",
                    IsActive = account.IsActive,
                    IsPhoneVerified = account.IsPhoneVerified,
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

            if (account.HasPassword && (string.IsNullOrEmpty(request.Password) || account.PasswordHash != HashPassword(request.Password)))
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
            account.IsDeleted = true;
            account.IsActive = false;
            account.TokenRevokedAt = now;
            account.ModifiedAt = now;

            var tokens = await _context.RefreshTokens.Where(r => r.AccountId == userId && !r.IsRevoked).ToListAsync();
            foreach (var rt in tokens)
            {
                rt.IsRevoked = true;
            }

            await _context.SaveChangesAsync();
            _logger.LogInformation("Account {UserId} self-deleted. Reason: {Reason}", userId, request.Reason);

            return new ApiResponse<object?> { StatusCode = 200, Message = "Tài khoản của bạn đã được xóa thành công.", Data = null };
        }

        private (string token, int expiresInSeconds) GenerateJwtToken(Account account)
        {
            var jwtKey = _configuration["Jwt:Key"] ?? "SportNexus_Super_Secret_Key_SEP490_FPTU_2026_Secure_JWT_Key_!@#$%";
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
            var expires = now.AddDays(expireDays);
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

        private string HashPassword(string password)
        {
            using var sha256 = SHA256.Create();
            var hashedBytes = sha256.ComputeHash(Encoding.UTF8.GetBytes(password));
            return BitConverter.ToString(hashedBytes).Replace("-", "").ToLowerInvariant();
        }

        private static string StandardizePhone(string? phone)
        {
            if (string.IsNullOrWhiteSpace(phone)) return string.Empty;
            var clean = phone.Trim().Replace(" ", "").Replace("-", "").Replace(".", "");
            if (clean.StartsWith("+84"))
            {
                clean = "0" + clean.Substring(3);
            }
            else if (clean.StartsWith("84") && clean.Length > 9)
            {
                clean = "0" + clean.Substring(2);
            }
            return clean;
        }
    }
}

