using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Gửi push qua Firebase Cloud Messaging HTTP v1. Cấu hình Firebase:ServiceAccountJson = nội dung file JSON service account
    /// (biến môi trường Firebase__ServiceAccountJson, KHÔNG để trong appsettings.json). Không cấu hình thì không gửi push.
    /// Access token OAuth2 (ký JWT RS256 bằng private key của service account) được dùng lại tới gần hết hạn
    /// </summary>
    public class FcmClient : IFcmClient
    {
        private const string Scope = "https://www.googleapis.com/auth/firebase.messaging";
        private const string TokenUrl = "https://oauth2.googleapis.com/token";

        private readonly HttpClient _http;
        private readonly ILogger<FcmClient> _logger;
        private readonly (string ProjectId, string ClientEmail, string PrivateKey)? _account;

        private static readonly SemaphoreSlim TokenLock = new(1, 1);
        private static string? _accessToken;
        private static DateTimeOffset _accessTokenExpires;

        public FcmClient(HttpClient http, IConfiguration configuration, ILogger<FcmClient> logger)
        {
            _http = http;
            _logger = logger;
            var json = configuration["Firebase:ServiceAccountJson"];
            if (!string.IsNullOrWhiteSpace(json))
            {
                try
                {
                    using var doc = JsonDocument.Parse(json);
                    var root = doc.RootElement;
                    _account = (root.GetProperty("project_id").GetString()!, root.GetProperty("client_email").GetString()!, root.GetProperty("private_key").GetString()!);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Firebase:ServiceAccountJson is invalid, push notifications are disabled");
                }
            }
        }

        public bool IsConfigured => _account.HasValue;

        public async Task<FcmSendResult> SendAsync(string deviceToken, string title, string body, IReadOnlyDictionary<string, string>? data = null)
        {
            if (!_account.HasValue) return FcmSendResult.Failed;
            try
            {
                var accessToken = await GetAccessTokenAsync();
                using var req = new HttpRequestMessage(HttpMethod.Post, $"https://fcm.googleapis.com/v1/projects/{_account.Value.ProjectId}/messages:send")
                {
                    Content = JsonContent.Create(new
                    {
                        message = new
                        {
                            token = deviceToken,
                            notification = new { title, body },
                            data = data ?? new Dictionary<string, string>(),
                            android = new { priority = "high" },
                            apns = new { payload = new { aps = new { sound = "default" } } }
                        }
                    })
                };
                req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
                using var res = await _http.SendAsync(req);
                if (res.IsSuccessStatusCode) return FcmSendResult.Sent;

                var error = await res.Content.ReadAsStringAsync();
                // Token không còn dùng được (gỡ app, đăng xuất, token cũ): xóa khỏi hệ thống
                if (res.StatusCode == HttpStatusCode.NotFound || error.Contains("UNREGISTERED") || error.Contains("INVALID_ARGUMENT"))
                    return FcmSendResult.InvalidToken;
                _logger.LogWarning("FCM send failed ({Status}): {Error}", (int)res.StatusCode, error);
                return FcmSendResult.Failed;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "FCM send failed");
                return FcmSendResult.Failed;
            }
        }

        private async Task<string> GetAccessTokenAsync()
        {
            if (_accessToken != null && _accessTokenExpires > DateTimeOffset.UtcNow.AddMinutes(5)) return _accessToken;
            await TokenLock.WaitAsync();
            try
            {
                if (_accessToken != null && _accessTokenExpires > DateTimeOffset.UtcNow.AddMinutes(5)) return _accessToken;

                var (_, email, privateKey) = _account!.Value;
                using var rsa = RSA.Create();
                rsa.ImportFromPem(privateKey);
                var now = DateTimeOffset.UtcNow;
                var jwt = new JwtSecurityToken(
                    issuer: email,
                    audience: TokenUrl,
                    claims: new[] { new Claim("scope", Scope), new Claim(JwtRegisteredClaimNames.Iat, now.ToUnixTimeSeconds().ToString(), ClaimValueTypes.Integer64) },
                    notBefore: now.UtcDateTime,
                    expires: now.AddHours(1).UtcDateTime,
                    signingCredentials: new SigningCredentials(new RsaSecurityKey(rsa), SecurityAlgorithms.RsaSha256));
                var assertion = new JwtSecurityTokenHandler().WriteToken(jwt);

                using var res = await _http.PostAsync(TokenUrl, new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["grant_type"] = "urn:ietf:params:oauth:grant-type:jwt-bearer",
                    ["assertion"] = assertion
                }));
                res.EnsureSuccessStatusCode();
                var body = await res.Content.ReadFromJsonAsync<JsonElement>();
                _accessToken = body.GetProperty("access_token").GetString();
                _accessTokenExpires = now.AddSeconds(body.TryGetProperty("expires_in", out var e) ? e.GetInt32() : 3600);
                return _accessToken!;
            }
            finally
            {
                TokenLock.Release();
            }
        }
    }
}
