using Microsoft.Extensions.Configuration;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Gọi PayOS (https://payos.vn) tạo link thanh toán chuyển khoản VietQR và kiểm tra chữ ký webhook.
    /// Cấu hình (User Secrets / biến môi trường, KHÔNG để trong appsettings.json):
    /// PayOS:ClientId, PayOS:ApiKey, PayOS:ChecksumKey, PayOS:ReturnUrl, PayOS:CancelUrl, PayOS:BaseUrl (mặc định https://api-merchant.payos.vn)
    /// </summary>
    public class PayOsClient : IPayOsClient
    {
        private readonly HttpClient _http;
        private readonly IConfiguration _configuration;

        public PayOsClient(HttpClient http, IConfiguration configuration)
        {
            _http = http;
            _configuration = configuration;
        }

        private string? ClientId => _configuration["PayOS:ClientId"];
        private string? ApiKey => _configuration["PayOS:ApiKey"];
        private string? ChecksumKey => _configuration["PayOS:ChecksumKey"];

        public bool IsConfigured => !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ApiKey) && !string.IsNullOrWhiteSpace(ChecksumKey);

        public async Task<PayOsPaymentLink> CreatePaymentLinkAsync(long orderCode, int amount, string description)
        {
            if (!IsConfigured) throw new InvalidOperationException("Chưa cấu hình PayOS (PayOS:ClientId, ApiKey, ChecksumKey)");

            var returnUrl = _configuration["PayOS:ReturnUrl"] ?? "https://sportnexus.vn/wallet/deposit-success";
            var cancelUrl = _configuration["PayOS:CancelUrl"] ?? "https://sportnexus.vn/wallet/deposit-cancel";
            var baseUrl = (_configuration["PayOS:BaseUrl"] ?? "https://api-merchant.payos.vn").TrimEnd('/');

            // Chữ ký tạo link: các trường theo thứ tự chữ cái
            var signature = Sign($"amount={amount}&cancelUrl={cancelUrl}&description={description}&orderCode={orderCode}&returnUrl={returnUrl}");

            using var req = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/v2/payment-requests")
            {
                Content = new StringContent(JsonSerializer.Serialize(new { orderCode, amount, description, returnUrl, cancelUrl, signature }), Encoding.UTF8, "application/json")
            };
            req.Headers.Add("x-client-id", ClientId);
            req.Headers.Add("x-api-key", ApiKey);

            using var res = await _http.SendAsync(req);
            var body = await res.Content.ReadFromJsonAsync<JsonElement>();
            if (!res.IsSuccessStatusCode || body.GetProperty("code").GetString() != "00")
                throw new InvalidOperationException("PayOS từ chối tạo link: " + (body.TryGetProperty("desc", out var d) ? d.GetString() : res.StatusCode.ToString()));

            var data = body.GetProperty("data");
            return new PayOsPaymentLink(
                data.GetProperty("checkoutUrl").GetString()!,
                data.TryGetProperty("qrCode", out var qr) ? qr.GetString() : null,
                data.TryGetProperty("paymentLinkId", out var id) ? id.GetString() : null);
        }

        /// <summary>
        /// Chữ ký webhook = HMAC-SHA256(ChecksumKey, các trường của "data" sắp theo tên, nối dạng key=value&amp;...);
        /// giá trị null ghi là chuỗi rỗng
        /// </summary>
        public bool VerifyWebhook(JsonElement data, string? signature)
        {
            if (!IsConfigured || string.IsNullOrWhiteSpace(signature) || data.ValueKind != JsonValueKind.Object) return false;
            var parts = data.EnumerateObject()
                .OrderBy(p => p.Name, StringComparer.Ordinal)
                .Select(p => $"{p.Name}={ValueOf(p.Value)}");
            var expected = Sign(string.Join("&", parts));
            return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(signature.ToLowerInvariant()));
        }

        public string Sign(string data)
        {
            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(ChecksumKey ?? ""));
            return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(data))).ToLowerInvariant();
        }

        private static string ValueOf(JsonElement v) => v.ValueKind switch
        {
            JsonValueKind.Null or JsonValueKind.Undefined => "",
            JsonValueKind.String => v.GetString() ?? "",
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => v.GetRawText()
        };
    }
}
