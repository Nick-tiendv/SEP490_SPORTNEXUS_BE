using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Xác thực số điện thoại bằng Firebase Phone Auth: app tự gửi / nhập mã SMS qua Firebase, rồi gửi Firebase ID token lên BE.
    /// BE kiểm tra chữ ký (khóa công khai của Google), iss / aud theo Firebase project, hạn token, thời điểm xác thực,
    /// và lấy số điện thoại đã xác thực (claim phone_number).
    /// Cấu hình: Firebase:ProjectId (không có thì lấy project_id trong Firebase:ServiceAccountJson)
    /// </summary>
    public class FirebasePhoneVerifier : IFirebasePhoneVerifier
    {
        private const string CertsUrl = "https://www.googleapis.com/robot/v1/metadata/x509/securetoken@system.gserviceaccount.com";
        /// <summary>Chỉ nhận token vừa xác thực SMS gần đây (chống dùng lại token cũ)</summary>
        private static readonly TimeSpan MaxAuthAge = TimeSpan.FromMinutes(10);

        private static readonly SemaphoreSlim KeysLock = new(1, 1);
        private static Dictionary<string, SecurityKey> _keys = new();
        private static DateTimeOffset _keysExpire;

        private readonly HttpClient _http;
        private readonly ILogger<FirebasePhoneVerifier> _logger;
        private readonly string? _projectId;

        public FirebasePhoneVerifier(HttpClient http, IConfiguration configuration, ILogger<FirebasePhoneVerifier> logger)
        {
            _http = http;
            _logger = logger;
            _projectId = configuration["Firebase:ProjectId"];
            if (string.IsNullOrWhiteSpace(_projectId) && !string.IsNullOrWhiteSpace(configuration["Firebase:ServiceAccountJson"]))
            {
                try
                {
                    using var doc = JsonDocument.Parse(configuration["Firebase:ServiceAccountJson"]!);
                    _projectId = doc.RootElement.GetProperty("project_id").GetString();
                }
                catch (Exception ex) { _logger.LogError(ex, "Cannot read project_id from Firebase:ServiceAccountJson"); }
            }
        }

        public bool IsConfigured => !string.IsNullOrWhiteSpace(_projectId);

        public async Task<FirebasePhoneResult> VerifyAsync(string? idToken)
        {
            if (!IsConfigured) return FirebasePhoneResult.Fail("Xác thực số điện thoại qua Firebase chưa được cấu hình (Firebase:ProjectId).");
            if (string.IsNullOrWhiteSpace(idToken)) return FirebasePhoneResult.Fail("Thiếu Firebase ID token.");

            try
            {
                var keys = await GetKeysAsync();
                var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
                var principal = handler.ValidateToken(idToken.Trim(), new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = $"https://securetoken.google.com/{_projectId}",
                    ValidateAudience = true,
                    ValidAudience = _projectId,
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromMinutes(1),
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKeyResolver = (_, _, kid, _) => kid != null && keys.TryGetValue(kid, out var k) ? new[] { k } : keys.Values,
                    ValidAlgorithms = new[] { SecurityAlgorithms.RsaSha256 }
                }, out _);

                if (string.IsNullOrEmpty(principal.FindFirst("sub")?.Value)) return FirebasePhoneResult.Fail("Firebase ID token không hợp lệ.");
                if (long.TryParse(principal.FindFirst("auth_time")?.Value, out var authTime)
                    && DateTimeOffset.UtcNow - DateTimeOffset.FromUnixTimeSeconds(authTime) > MaxAuthAge)
                    return FirebasePhoneResult.Fail("Phiên xác thực số điện thoại đã quá hạn, vui lòng xác thực lại.");

                var phone = principal.FindFirst("phone_number")?.Value;
                if (string.IsNullOrEmpty(phone)) return FirebasePhoneResult.Fail("Firebase ID token không chứa số điện thoại đã xác thực.");
                return FirebasePhoneResult.Ok(AccountRules.NormalizePhone(phone));
            }
            catch (Exception ex) when (ex is SecurityTokenException or ArgumentException)
            {
                _logger.LogInformation("Invalid Firebase ID token: {Message}", ex.Message);
                return FirebasePhoneResult.Fail("Firebase ID token không hợp lệ hoặc đã hết hạn.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Verify Firebase ID token failed");
                return FirebasePhoneResult.Fail("Không xác thực được số điện thoại lúc này, vui lòng thử lại.");
            }
        }

        /// <summary>Khóa công khai của Google (cache theo Cache-Control max-age)</summary>
        private async Task<Dictionary<string, SecurityKey>> GetKeysAsync()
        {
            if (_keys.Count > 0 && _keysExpire > DateTimeOffset.UtcNow) return _keys;
            await KeysLock.WaitAsync();
            try
            {
                if (_keys.Count > 0 && _keysExpire > DateTimeOffset.UtcNow) return _keys;
                using var res = await _http.GetAsync(CertsUrl);
                res.EnsureSuccessStatusCode();
                var certs = await res.Content.ReadFromJsonAsync<Dictionary<string, string>>() ?? new();
                _keys = certs.ToDictionary(c => c.Key, c => (SecurityKey)new X509SecurityKey(X509Certificate2.CreateFromPem(c.Value), c.Key));
                var maxAge = res.Headers.CacheControl?.MaxAge ?? TimeSpan.FromHours(1);
                _keysExpire = DateTimeOffset.UtcNow.Add(maxAge);
                return _keys;
            }
            finally { KeysLock.Release(); }
        }
    }
}
