using System.Net.Http.Json;
using Microsoft.Extensions.Configuration;
using SEP490_SPORTNEXUS_BE.Services.IServices;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Gửi email qua Brevo HTTP API (cổng 443) cho máy chủ chặn cổng SMTP (Render gói Free). Cấu hình:
    /// Email:BrevoApiKey, Email:FromAddress (người gửi đã xác minh trên Brevo), Email:FromName (mặc định "Sport Nexus").
    /// Brevo không hỗ trợ ảnh nhúng cid: nên ảnh được gửi thành tệp đính kèm {ContentId}.png
    /// </summary>
    public class BrevoEmailSender : IEmailSender
    {
        private const string Endpoint = "https://api.brevo.com/v3/smtp/email";
        private readonly HttpClient _http;
        private readonly IConfiguration _configuration;

        public BrevoEmailSender(HttpClient http, IConfiguration configuration)
        {
            _http = http;
            _configuration = configuration;
        }

        public bool IsConfigured =>
            !string.IsNullOrWhiteSpace(_configuration["Email:BrevoApiKey"]) && !string.IsNullOrWhiteSpace(_configuration["Email:FromAddress"]);

        public bool SupportsInlineImages => false;

        public async Task SendAsync(string toAddress, string subject, string htmlBody, IReadOnlyList<EmailInlineImage>? inlineImages = null)
        {
            if (!IsConfigured) throw new InvalidOperationException("Chưa cấu hình gửi email (Email:BrevoApiKey, Email:FromAddress)");

            var payload = new Dictionary<string, object>
            {
                ["sender"] = new { name = _configuration["Email:FromName"] ?? "Sport Nexus", email = _configuration["Email:FromAddress"] },
                ["to"] = new[] { new { email = toAddress } },
                ["subject"] = subject,
                ["htmlContent"] = htmlBody
            };
            if (inlineImages is { Count: > 0 })
                payload["attachment"] = inlineImages.Select(i => new { name = $"{i.ContentId}.png", content = Convert.ToBase64String(i.Png) }).ToArray();

            using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint) { Content = JsonContent.Create(payload) };
            request.Headers.Add("api-key", _configuration["Email:BrevoApiKey"]);
            request.Headers.Add("accept", "application/json");
            using var response = await _http.SendAsync(request);
            if (!response.IsSuccessStatusCode)
                throw new HttpRequestException($"Brevo gửi email thất bại ({(int)response.StatusCode}): {await response.Content.ReadAsStringAsync()}");
        }
    }
}
