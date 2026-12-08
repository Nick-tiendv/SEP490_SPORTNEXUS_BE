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
    /// Chi hộ PayOS (https://payos.vn/docs/api, nhóm "Lệnh chi"). Dùng bộ khóa của kênh chuyển tiền, KHÁC kênh thanh toán.
    /// Cấu hình (User Secrets / biến môi trường): PayOS:Payout:ClientId, PayOS:Payout:ApiKey, PayOS:Payout:ChecksumKey,
    /// PayOS:BaseUrl (mặc định https://api-merchant.payos.vn)
    /// </summary>
    public class PayOsPayoutClient : IPayOsPayoutClient
    {
        private readonly HttpClient _http;
        private readonly IConfiguration _configuration;

        public PayOsPayoutClient(HttpClient http, IConfiguration configuration)
        {
            _http = http;
            _configuration = configuration;
        }

        private string? ClientId => _configuration["PayOS:Payout:ClientId"];
        private string? ApiKey => _configuration["PayOS:Payout:ApiKey"];
        private string? ChecksumKey => _configuration["PayOS:Payout:ChecksumKey"];
        private string BaseUrl => (_configuration["PayOS:BaseUrl"] ?? "https://api-merchant.payos.vn").TrimEnd('/');

        public bool IsConfigured => !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ApiKey) && !string.IsNullOrWhiteSpace(ChecksumKey);

        public async Task<PayOsPayoutResult> CreatePayoutAsync(string referenceId, int amount, string description, string toBin, string toAccountNumber)
        {
            if (!IsConfigured) throw new InvalidOperationException("Chưa cấu hình PayOS chi hộ (PayOS:Payout:ClientId, ApiKey, ChecksumKey)");

            var body = new SortedDictionary<string, string>(StringComparer.Ordinal)
            {
                ["amount"] = amount.ToString(), ["description"] = description, ["referenceId"] = referenceId,
                ["toAccountNumber"] = toAccountNumber, ["toBin"] = toBin
            };
            using var req = new HttpRequestMessage(HttpMethod.Post, $"{BaseUrl}/v1/payouts")
            {
                Content = new StringContent(JsonSerializer.Serialize(new { referenceId, amount, description, toBin, toAccountNumber }), Encoding.UTF8, "application/json")
            };
            AddAuth(req);
            req.Headers.Add("x-idempotency-key", referenceId);
            req.Headers.Add("x-signature", Sign(body));

            using var res = await _http.SendAsync(req);
            var json = await res.Content.ReadFromJsonAsync<JsonElement>();
            var code = json.TryGetProperty("code", out var c) ? c.GetString() : null;
            if (code != "00")
            {
                var desc = json.TryGetProperty("desc", out var d) ? d.GetString() : res.StatusCode.ToString();
                // Lệnh với idempotency key này đã có: không phải từ chối, để job tra cứu theo referenceId
                if (desc != null && desc.Contains("Idempotency", StringComparison.OrdinalIgnoreCase) && desc.Contains("tồn tại"))
                    throw new InvalidOperationException("PayOS: " + desc);
                // 5xx / 429: chưa chắc PayOS đã xử lý hay chưa
                if ((int)res.StatusCode >= 500 || (int)res.StatusCode == 429) throw new HttpRequestException("PayOS: " + desc);
                throw new PayOsPayoutRejectedException(desc ?? "PayOS từ chối lệnh chi");
            }
            return Parse(json.GetProperty("data"));
        }

        public async Task<PayOsPayoutResult?> GetByReferenceAsync(string referenceId)
        {
            if (!IsConfigured) throw new InvalidOperationException("Chưa cấu hình PayOS chi hộ");
            using var req = new HttpRequestMessage(HttpMethod.Get, $"{BaseUrl}/v1/payouts?referenceId={Uri.EscapeDataString(referenceId)}&limit=1");
            AddAuth(req);
            using var res = await _http.SendAsync(req);
            res.EnsureSuccessStatusCode();
            var json = await res.Content.ReadFromJsonAsync<JsonElement>();
            if (!json.TryGetProperty("code", out var c) || c.GetString() != "00")
                throw new HttpRequestException("PayOS: " + (json.TryGetProperty("desc", out var d) ? d.GetString() : "lỗi tra cứu lệnh chi"));
            var payouts = Items(json.GetProperty("data").GetProperty("payouts")).ToList();
            return payouts.Count == 0 ? null : Parse(payouts[0]);
        }

        private void AddAuth(HttpRequestMessage req)
        {
            req.Headers.Add("x-client-id", ClientId);
            req.Headers.Add("x-api-key", ApiKey);
        }

        /// <summary>Chữ ký chi hộ: key sắp theo chữ cái, nối key=encodeURIComponent(value)&amp;..., HMAC-SHA256 bằng ChecksumKey kênh chi</summary>
        public string Sign(SortedDictionary<string, string> fields)
        {
            var data = string.Join("&", fields.Select(f => $"{f.Key}={EncodeUriComponent(f.Value)}"));
            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(ChecksumKey ?? ""));
            return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(data))).ToLowerInvariant();
        }

        /// <summary>Giống encodeURIComponent của JavaScript (không mã hóa ! ' ( ) *)</summary>
        public static string EncodeUriComponent(string value) =>
            Uri.EscapeDataString(value).Replace("%21", "!").Replace("%27", "'").Replace("%28", "(").Replace("%29", ")").Replace("%2A", "*");

        /// <summary>PayOS trả danh sách dạng mảng hoặc object đánh số {"0": ...}</summary>
        private static IEnumerable<JsonElement> Items(JsonElement e) => e.ValueKind switch
        {
            JsonValueKind.Array => e.EnumerateArray(),
            JsonValueKind.Object => e.EnumerateObject().Select(p => p.Value),
            _ => Enumerable.Empty<JsonElement>()
        };

        private static readonly string[] FailedStates = { "FAILED", "REJECTED", "CANCELLED", "REVERSED" };
        private static readonly string[] SucceededStates = { "SUCCEEDED", "COMPLETED" };

        public static PayOsPayoutResult Parse(JsonElement data)
        {
            string id = data.TryGetProperty("id", out var i) ? i.GetString() ?? "" : "";
            string? approval = data.TryGetProperty("approvalState", out var a) ? a.GetString()?.ToUpperInvariant() : null;
            var tx = data.TryGetProperty("transactions", out var t) ? Items(t).FirstOrDefault() : default;
            string? txState = tx.ValueKind == JsonValueKind.Object && tx.TryGetProperty("state", out var s) ? s.GetString()?.ToUpperInvariant() : null;
            string? reference = tx.ValueKind == JsonValueKind.Object && tx.TryGetProperty("reference", out var r) && r.ValueKind == JsonValueKind.String ? r.GetString() : null;
            string? error = tx.ValueKind == JsonValueKind.Object && tx.TryGetProperty("errorMessage", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() : null;

            var state = FailedStates.Contains(approval) || FailedStates.Contains(txState) ? PayOsPayoutState.Failed
                : SucceededStates.Contains(approval) && (txState == null || txState == "SUCCEEDED") ? PayOsPayoutState.Succeeded
                : PayOsPayoutState.Processing;
            return new PayOsPayoutResult(id, state, string.IsNullOrWhiteSpace(reference) ? null : reference, error);
        }
    }
}
