using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Đăng nhập Google / Facebook: frontend lấy token từ SDK, backend kiểm tra lại token với Google / Facebook,
    /// tìm tài khoản theo Id mạng xã hội rồi tới email (tự liên kết), chưa có thì tạo tài khoản mới (không mật khẩu, chưa có SĐT)
    /// </summary>
    public partial class AuthService
    {
        private const string DefaultGoogleTokenInfoUrl = "https://oauth2.googleapis.com/tokeninfo";
        private const string DefaultFacebookGraphUrl = "https://graph.facebook.com";

        private record SocialProfile(string Provider, string ProviderId, string? Email, string? Name, string? AvatarUrl);

        public async Task<ApiResponse<LoginResponse?>> LoginWithGoogleAsync(SocialLoginRequest request)
        {
            if (string.IsNullOrWhiteSpace(request?.Token)) return SocialFail(400, "Thiếu idToken của Google.");
            var clientIds = (_configuration["Auth:Google:ClientIds"] ?? _configuration["Auth:Google:ClientId"] ?? "")
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (clientIds.Length == 0) return SocialFail(503, "Đăng nhập Google chưa được cấu hình (Auth:Google:ClientIds).");

            JsonElement info;
            try
            {
                var url = (_configuration["Auth:Google:TokenInfoUrl"] ?? DefaultGoogleTokenInfoUrl) + "?id_token=" + Uri.EscapeDataString(request.Token.Trim());
                using var res = await _httpClientFactory.CreateClient("social").GetAsync(url);
                if (!res.IsSuccessStatusCode) return SocialFail(401, "Token Google không hợp lệ hoặc đã hết hạn.");
                info = JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement.Clone();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Google tokeninfo failed");
                return SocialFail(502, "Không kết nối được tới Google, vui lòng thử lại.");
            }

            var aud = Str(info, "aud");
            var iss = Str(info, "iss");
            var sub = Str(info, "sub");
            if (aud == null || !clientIds.Contains(aud) || sub == null || (iss != "accounts.google.com" && iss != "https://accounts.google.com"))
                return SocialFail(401, "Token Google không dành cho ứng dụng này.");
            if (long.TryParse(Str(info, "exp"), out var exp) && DateTimeOffset.FromUnixTimeSeconds(exp) < DateTimeOffset.UtcNow)
                return SocialFail(401, "Token Google đã hết hạn.");
            var emailVerified = Str(info, "email_verified") == "true";

            return await SignInSocialAsync(new SocialProfile("GOOGLE", sub, emailVerified ? Str(info, "email") : null, Str(info, "name"), Str(info, "picture")), request.Role, request.ConfirmCreate);
        }

        public async Task<ApiResponse<LoginResponse?>> LoginWithFacebookAsync(SocialLoginRequest request)
        {
            if (string.IsNullOrWhiteSpace(request?.Token)) return SocialFail(400, "Thiếu accessToken của Facebook.");
            var appId = _configuration["Auth:Facebook:AppId"];
            var appSecret = _configuration["Auth:Facebook:AppSecret"];
            if (string.IsNullOrWhiteSpace(appId) || string.IsNullOrWhiteSpace(appSecret))
                return SocialFail(503, "Đăng nhập Facebook chưa được cấu hình (Auth:Facebook:AppId / AppSecret).");
            var graph = (_configuration["Auth:Facebook:GraphUrl"] ?? DefaultFacebookGraphUrl).TrimEnd('/');
            var token = Uri.EscapeDataString(request.Token.Trim());

            try
            {
                var http = _httpClientFactory.CreateClient("social");
                // 1. Token phải được cấp cho đúng ứng dụng của mình
                using var debugRes = await http.GetAsync($"{graph}/debug_token?input_token={token}&access_token={Uri.EscapeDataString(appId + "|" + appSecret)}");
                if (!debugRes.IsSuccessStatusCode) return SocialFail(401, "Token Facebook không hợp lệ hoặc đã hết hạn.");
                var debug = JsonDocument.Parse(await debugRes.Content.ReadAsStringAsync()).RootElement;
                if (!debug.TryGetProperty("data", out var data)
                    || !data.TryGetProperty("is_valid", out var valid) || valid.ValueKind != JsonValueKind.True
                    || Str(data, "app_id") != appId)
                    return SocialFail(401, "Token Facebook không dành cho ứng dụng này.");

                // 2. Lấy thông tin người dùng
                using var meRes = await http.GetAsync($"{graph}/me?fields=id,name,email,picture.type(large)&access_token={token}");
                if (!meRes.IsSuccessStatusCode) return SocialFail(401, "Không lấy được thông tin tài khoản Facebook.");
                var me = JsonDocument.Parse(await meRes.Content.ReadAsStringAsync()).RootElement;
                var id = Str(me, "id");
                if (id == null || (Str(data, "user_id") is string uid && uid != id)) return SocialFail(401, "Token Facebook không hợp lệ.");
                string? picture = me.TryGetProperty("picture", out var pic) && pic.TryGetProperty("data", out var pd) ? Str(pd, "url") : null;
                return await SignInSocialAsync(new SocialProfile("FACEBOOK", id, Str(me, "email"), Str(me, "name"), picture), request.Role, request.ConfirmCreate);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Facebook graph failed");
                return SocialFail(502, "Không kết nối được tới Facebook, vui lòng thử lại.");
            }
        }

        private async Task<ApiResponse<LoginResponse?>> SignInSocialAsync(SocialProfile p, string? role, bool confirmCreate)
        {
            var isGoogle = p.Provider == "GOOGLE";
            var email = p.Email?.Trim().ToLowerInvariant();
            var account = await _context.Accounts.Include(a => a.Role)
                .FirstOrDefaultAsync(a => !a.IsDeleted && (isGoogle ? a.GoogleId == p.ProviderId : a.FacebookId == p.ProviderId));

            bool isNew = false;
            if (account == null && email != null)
            {
                // Email đã đăng ký thường: chỉ liên kết khi chủ tài khoản đã xác thực email. Nếu không, người khác có thể
                // đăng ký trước bằng email của nạn nhân rồi chờ nạn nhân đăng nhập Google / Facebook để chiếm tài khoản
                account = await _context.Accounts.Include(a => a.Role).FirstOrDefaultAsync(a => a.Email.ToLower() == email && !a.IsDeleted);
                if (account != null && !account.IsEmailVerified)
                    return SocialFail(409, "Email này đã được dùng để đăng ký tài khoản nhưng chưa được xác thực. Vui lòng đăng nhập bằng mật khẩu và xác thực email (POST /api/auth/me/email/send-otp) trước khi liên kết với Google / Facebook.");
                if (account != null)
                {
                    if (isGoogle) account.GoogleId = p.ProviderId; else account.FacebookId = p.ProviderId;
                    if (string.IsNullOrEmpty(account.AvatarUrl)) account.AvatarUrl = p.AvatarUrl;
                    account.ModifiedAt = DateTimeOffset.UtcNow;
                }
            }

            if (account != null && account.IsDeleted) return SocialFail(403, "Tài khoản liên kết đã bị xóa.");
            if (account != null && !AccountRules.CanSignIn(account))
                return SocialFail(403, "Tài khoản của bạn đã bị vô hiệu hóa hoặc tạm khóa. Vui lòng liên hệ Quản trị viên để được hỗ trợ.");

            if (account == null && !confirmCreate)
            {
                // Chưa tạo tài khoản: trả thông tin hồ sơ để FE hỏi người dùng, đồng ý thì gọi lại với confirmCreate = true
                return new ApiResponse<LoginResponse?>
                {
                    StatusCode = 200,
                    Message = "Chưa có tài khoản liên kết. Vui lòng xác nhận để tạo tài khoản mới.",
                    Data = new LoginResponse
                    {
                        NeedsConfirmation = true,
                        Username = string.Empty,
                        FullName = string.IsNullOrWhiteSpace(p.Name) ? "Người dùng SportNexus" : p.Name.Trim(),
                        Role = string.Empty,
                        Email = email,
                        AvatarUrl = p.AvatarUrl,
                        HasPassword = false
                    }
                };
            }

            if (account == null)
            {
                var roleNormalized = role?.Trim().ToLowerInvariant();
                var roleId = roleNormalized == "owner" || roleNormalized == "courtowner" ? RoleIds.Owner : RoleIds.Player;
                var accountId = Guid.NewGuid();
                account = new Account
                {
                    Id = accountId,
                    Username = await GenerateUsernameAsync(email ?? p.Name ?? p.Provider.ToLower()),
                    // Mật khẩu ngẫu nhiên không ai biết: chỉ đăng nhập được qua mạng xã hội tới khi người dùng tự đặt mật khẩu
                    PasswordHash = HashPassword(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))),
                    HasPassword = false,
                    FullName = string.IsNullOrWhiteSpace(p.Name) ? "Người dùng SportNexus" : p.Name.Trim(),
                    Phone = string.Empty,
                    Email = email ?? $"{p.Provider.ToLower()}_{p.ProviderId}@social.sportnexus.local",
                    AvatarUrl = p.AvatarUrl,
                    RoleId = roleId,
                    IsActive = true,
                    IsPhoneVerified = false,
                    // Email do Google (email_verified) / Facebook cung cấp đã được họ xác minh
                    IsEmailVerified = email != null,
                    GoogleId = isGoogle ? p.ProviderId : null,
                    FacebookId = isGoogle ? null : p.ProviderId,
                    CreateAt = DateTimeOffset.UtcNow
                };
                _context.Accounts.Add(account);
                _context.Wallets.Add(new Wallet { Id = Guid.NewGuid(), UserId = accountId, Balance = 0, FrozenBalance = 0 });
                isNew = true;
            }

            var res = await IssueLoginAsync(account, isNew ? "Tạo tài khoản và đăng nhập thành công." : "Đăng nhập thành công.");
            if (res.Data != null) res.Data.IsNewUser = isNew;
            return res;
        }

        /// <summary>Sinh JWT + refresh token cho tài khoản (dùng chung cho đăng nhập mạng xã hội)</summary>
        private async Task<ApiResponse<LoginResponse?>> IssueLoginAsync(Account account, string message)
        {
            var roleName = account.Role?.Name ?? await _context.Roles.Where(r => r.Id == account.RoleId).Select(r => r.Name).FirstOrDefaultAsync() ?? "Player";
            if (account.Role == null) account.Role = await _context.Roles.FirstAsync(r => r.Id == account.RoleId);
            var (token, expiresInSeconds, refreshTokenString) = IssueTokens(account, Guid.NewGuid());
            await _context.SaveChangesAsync();
            return new ApiResponse<LoginResponse?>
            {
                StatusCode = 200,
                Message = message,
                Data = new LoginResponse
                {
                    Token = token,
                    RefreshToken = refreshTokenString,
                    ExpiresIn = expiresInSeconds,
                    UserId = account.Id,
                    Username = account.Username,
                    FullName = account.FullName,
                    Role = roleName,
                    Phone = string.IsNullOrEmpty(account.Phone) ? null : account.Phone,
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

        /// <summary>
        /// Thêm hoặc đổi số điện thoại của tài khoản: bắt buộc xác thực số MỚI (Firebase, hoặc OTP loại REGISTER đã gửi tới số đó).
        /// Đổi số đã xác thực thì số cũ được thay hẳn
        /// </summary>
        public async Task<ApiResponse<object?>> AddPhoneAsync(Guid userId, AddPhoneRequest request)
        {
            var cleanPhone = StandardizePhone(request?.Phone);
            if (string.IsNullOrWhiteSpace(cleanPhone) || !Regex.IsMatch(cleanPhone, @"^0(3|5|7|8|9)[0-9]{8}$"))
                return new ApiResponse<object?> { StatusCode = 400, Message = "Số điện thoại không đúng định dạng Việt Nam." };
            if (string.IsNullOrWhiteSpace(request!.OtpCode) && string.IsNullOrWhiteSpace(request.FirebaseIdToken))
                return new ApiResponse<object?> { StatusCode = 400, Message = "Vui lòng nhập mã OTP hoặc xác thực số điện thoại qua Firebase." };

            var account = await _context.Accounts.FirstOrDefaultAsync(a => a.Id == userId && !a.IsDeleted);
            if (account == null) return new ApiResponse<object?> { StatusCode = 404, Message = "Không tìm thấy thông tin tài khoản." };
            if (account.Phone == cleanPhone && account.IsPhoneVerified)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Đây đã là số điện thoại hiện tại của bạn." };
            bool changing = !string.IsNullOrEmpty(account.Phone) && account.IsPhoneVerified;
            if (await _context.Accounts.AnyAsync(a => a.Phone == cleanPhone && a.Id != userId && !a.IsDeleted))
                return new ApiResponse<object?> { StatusCode = 400, Message = "Số điện thoại này đã được sử dụng." };

            if (!string.IsNullOrWhiteSpace(request.FirebaseIdToken))
            {
                var phoneError = await VerifyFirebasePhoneAsync(request.FirebaseIdToken, cleanPhone);
                if (phoneError != null) return new ApiResponse<object?> { StatusCode = 400, Message = phoneError };
            }
            else
            {
                // Mã gửi qua email chỉ dùng được khi gửi tới email của chính tài khoản; mã kiểu cũ (không email) chỉ khi bật Auth:AllowLegacyOtp
                var accountEmail = AccountRules.NormalizeEmail(account.Email);
                var allowLegacy = AllowLegacyOtp;
                var otp = await _context.OtpVerifications
                    .Where(o => o.PhoneNumber == cleanPhone && o.Type == "REGISTER" && !o.IsUsed && o.ExpiredAt >= DateTimeOffset.UtcNow
                                && (o.Email == accountEmail || (o.Email == null && allowLegacy)))
                    .OrderByDescending(o => o.CreatedAt).FirstOrDefaultAsync();
                if (otp == null && !allowLegacy) return new ApiResponse<object?> { StatusCode = 400, Message = LegacyOtpDisabledMessage };
                if (otp == null || otp.OtpCode != request.OtpCode!.Trim())
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Mã OTP không chính xác hoặc đã hết hạn." };
                otp.IsUsed = true;
            }
            Helpers.AuditTrail.Add(_context, userId, Helpers.AuditTrail.ChangePhone, "Accounts",
                new { AccountId = userId, account.Phone, account.IsPhoneVerified }, new { AccountId = userId, Phone = cleanPhone, IsPhoneVerified = true });
            account.Phone = cleanPhone;
            account.IsPhoneVerified = true;
            account.ModifiedAt = DateTimeOffset.UtcNow;
            await _context.SaveChangesAsync();
            return new ApiResponse<object?> { StatusCode = 200, Message = changing ? "Đã đổi sang số điện thoại mới." : "Đã cập nhật và xác thực số điện thoại.", Data = new { phone = cleanPhone } };
        }

        /// <summary>Tài khoản mạng xã hội tự đặt mật khẩu lần đầu để đăng nhập thường được</summary>
        public async Task<ApiResponse<object?>> SetPasswordAsync(Guid userId, SetPasswordRequest request)
        {
            if (string.IsNullOrWhiteSpace(request?.NewPassword) || request.NewPassword.Length < 6)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Mật khẩu mới phải có ít nhất 6 ký tự." };
            if (request.NewPassword != request.ConfirmPassword)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Xác nhận mật khẩu mới không khớp." };
            var account = await _context.Accounts.FirstOrDefaultAsync(a => a.Id == userId && !a.IsDeleted);
            if (account == null) return new ApiResponse<object?> { StatusCode = 404, Message = "Không tìm thấy thông tin tài khoản." };
            if (account.HasPassword) return new ApiResponse<object?> { StatusCode = 400, Message = "Tài khoản đã có mật khẩu, vui lòng dùng chức năng đổi mật khẩu." };

            account.PasswordHash = HashPassword(request.NewPassword);
            account.HasPassword = true;
            account.ModifiedAt = DateTimeOffset.UtcNow;
            await _context.SaveChangesAsync();
            return new ApiResponse<object?> { StatusCode = 200, Message = "Đặt mật khẩu thành công. Bạn có thể đăng nhập bằng tên đăng nhập / email và mật khẩu." };
        }

        private async Task<string> GenerateUsernameAsync(string seed)
        {
            var baseName = Regex.Replace(seed.Split('@')[0].ToLowerInvariant(), "[^a-z0-9._]", "");
            if (baseName.Length < 3) baseName = "user" + baseName;
            if (baseName.Length > 22) baseName = baseName[..22];
            var candidate = baseName;
            while (await _context.Accounts.AnyAsync(a => a.Username == candidate))
                candidate = baseName + RandomNumberGenerator.GetInt32(1000, 9999999);
            return candidate;
        }

        private static string? Str(JsonElement e, string name) =>
            e.TryGetProperty(name, out var v) ? (v.ValueKind == JsonValueKind.String ? v.GetString() : v.ValueKind is JsonValueKind.True or JsonValueKind.False or JsonValueKind.Number ? v.ToString().ToLowerInvariant() : null) : null;

        private static ApiResponse<LoginResponse?> SocialFail(int code, string message) => new() { StatusCode = code, Message = message };
    }
}
