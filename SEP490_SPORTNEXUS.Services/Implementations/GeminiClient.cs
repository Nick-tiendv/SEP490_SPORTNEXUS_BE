using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>Lỗi khi gọi Gemini; StatusCode là mã HTTP Gemini trả về (429 = hết lượt gọi)</summary>
    public class GeminiException : Exception
    {
        public int StatusCode { get; }
        public GeminiException(int statusCode, string message) : base(message) { StatusCode = statusCode; }
    }

    public interface IGeminiClient
    {
        bool IsConfigured { get; }
        /// <summary>Gọi generateContent, ép kết quả là JSON theo responseSchema. history: (role "user" | "model", nội dung)</summary>
        Task<string> GenerateJsonAsync(string systemInstruction, IEnumerable<(string Role, string Text)> history, object responseSchema);
    }

    /// <summary>
    /// Gọi Google Gemini (Generative Language API), tự đổi sang model dự phòng khi model đang dùng hết lượt / quá tải.
    /// Cấu hình: Gemini:ApiKey (bắt buộc), Gemini:BaseUrl (mặc định https://generativelanguage.googleapis.com),
    /// Gemini:Models (danh sách model theo thứ tự ưu tiên, cách nhau bởi dấu phẩy hoặc dạng mảng JSON).
    /// Không có Gemini:Models thì dùng Gemini:Model (nếu có) rồi tới danh sách mặc định.
    /// Mỗi model free tier có quota riêng nên model này hết lượt (429) thì model sau vẫn gọi được
    /// </summary>
    public class GeminiClient : IGeminiClient
    {
        private static readonly string[] DefaultModels =
            { "gemini-2.5-flash", "gemini-3.5-flash-lite", "gemini-3.1-flash-lite", "gemini-flash-lite-latest", "gemini-flash-latest" };
        private static readonly TimeSpan DefaultCooldown = TimeSpan.FromMinutes(1);
        private static readonly TimeSpan MaxCooldown = TimeSpan.FromHours(6);
        /// <summary>Thời gian chờ mỗi model (Gemini:ModelTimeoutSeconds) và tổng cho mọi model (Gemini:TotalTimeoutSeconds)</summary>
        private static readonly TimeSpan DefaultModelTimeout = TimeSpan.FromSeconds(20);
        private static readonly TimeSpan DefaultTotalTimeout = TimeSpan.FromSeconds(45);

        /// <summary>Model đang hết lượt / lỗi tạm thời → thời điểm được thử lại (dùng chung cho mọi request trong process)</summary>
        private static readonly ConcurrentDictionary<string, DateTimeOffset> CoolingDown = new(StringComparer.OrdinalIgnoreCase);

        private readonly HttpClient _http;
        private readonly IConfiguration _configuration;
        private readonly ILogger<GeminiClient> _logger;

        public GeminiClient(HttpClient http, IConfiguration configuration, ILogger<GeminiClient> logger)
        {
            _http = http;
            _configuration = configuration;
            _logger = logger;
        }

        private string? ApiKey => _configuration["Gemini:ApiKey"];
        public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey);

        private TimeSpan Seconds(string key, TimeSpan fallback) =>
            double.TryParse(_configuration[key], NumberStyles.Float, CultureInfo.InvariantCulture, out var s) && s > 0 ? TimeSpan.FromSeconds(s) : fallback;

        private List<string> Models()
        {
            var section = _configuration.GetSection("Gemini:Models");
            var list = section.GetChildren().Select(c => c.Value).ToList();
            if (list.Count == 0 && section.Value != null) list = section.Value.Split(',').Select(x => (string?)x).ToList();
            var models = list.Where(m => !string.IsNullOrWhiteSpace(m)).Select(m => m!.Trim()).ToList();
            if (models.Count == 0)
            {
                var single = _configuration["Gemini:Model"];
                if (!string.IsNullOrWhiteSpace(single)) models.Add(single.Trim());
                models.AddRange(DefaultModels);
            }
            return models.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>429 hết lượt, 404 model không tồn tại / đã gỡ, 5xx Gemini quá tải: thử model khác. Lỗi khác (400, 401, 403) đổi model cũng không hết</summary>
        private static bool ShouldTryNextModel(int status) => status == 429 || status == 404 || status >= 500;

        private static bool IsCoolingDown(string model, DateTimeOffset now) => CoolingDown.TryGetValue(model, out var until) && until > now;

        public async Task<string> GenerateJsonAsync(string systemInstruction, IEnumerable<(string Role, string Text)> history, object responseSchema)
        {
            if (!IsConfigured) throw new GeminiException(503, "Chưa cấu hình Gemini:ApiKey");
            var baseUrl = (_configuration["Gemini:BaseUrl"] ?? "https://generativelanguage.googleapis.com").TrimEnd('/');

            var body = JsonSerializer.Serialize(new
            {
                systemInstruction = new { parts = new[] { new { text = systemInstruction } } },
                contents = history.Select(h => new { role = h.Role, parts = new[] { new { text = h.Text } } }).ToArray(),
                generationConfig = new
                {
                    temperature = 0.2,
                    responseMimeType = "application/json",
                    responseSchema
                }
            });

            var now = DateTimeOffset.UtcNow;
            var models = Models();
            // Model đang nghỉ xếp cuối: vẫn thử khi mọi model đều đang nghỉ, phòng trường hợp quota hồi sớm
            var ordered = models.Where(m => !IsCoolingDown(m, now)).Concat(models.Where(m => IsCoolingDown(m, now))).ToList();

            GeminiException? last = null, quota = null;
            var started = DateTimeOffset.UtcNow;
            var modelTimeout = Seconds("Gemini:ModelTimeoutSeconds", DefaultModelTimeout);
            var totalTimeout = Seconds("Gemini:TotalTimeoutSeconds", DefaultTotalTimeout);
            foreach (var model in ordered)
            {
                // Hết thời gian chờ tổng: không thử thêm model (người dùng không phải chờ lâu, request không bị Render cắt)
                var remaining = totalTimeout - (DateTimeOffset.UtcNow - started);
                if (remaining <= TimeSpan.Zero) break;
                using var cts = new System.Threading.CancellationTokenSource(remaining < modelTimeout ? remaining : modelTimeout);
                try
                {
                    var text = await CallAsync(baseUrl, model, body, cts.Token);
                    CoolingDown.TryRemove(model, out _);
                    if (!string.Equals(model, models[0], StringComparison.OrdinalIgnoreCase)) _logger.LogInformation("Gemini dùng model dự phòng {Model}", model);
                    return text;
                }
                catch (GeminiException ex) when (ShouldTryNextModel(ex.StatusCode))
                {
                    last = ex;
                    if (ex.StatusCode == 429) quota = ex;
                    _logger.LogWarning("Gemini model {Model} lỗi {Status}, chuyển model khác: {Message}", model, ex.StatusCode, ex.Message);
                }
                catch (HttpRequestException ex)
                {
                    last = new GeminiException((int)HttpStatusCode.BadGateway, ex.Message);
                    _logger.LogWarning(ex, "Gemini model {Model} lỗi kết nối, chuyển model khác", model);
                }
                catch (TaskCanceledException)
                {
                    // Model trả lời quá lâu (hết thời gian chờ của model hoặc của HttpClient): nghỉ model này 1 phút, thử model khác
                    CoolingDown[model] = DateTimeOffset.UtcNow + DefaultCooldown;
                    last = new GeminiException((int)HttpStatusCode.GatewayTimeout, $"Gemini ({model}) trả lời quá thời gian chờ");
                    _logger.LogWarning("Gemini model {Model} quá thời gian chờ, chuyển model khác", model);
                }
            }
            // Có model hết lượt (429) thì báo hết lượt, dù model thử sau cùng lỗi khác (vd 503 quá tải)
            throw quota ?? last ?? new GeminiException((int)HttpStatusCode.ServiceUnavailable, models.Count == 0 ? "Chưa cấu hình model Gemini nào" : "Gemini trả lời quá thời gian chờ");
        }

        private async Task<string> CallAsync(string baseUrl, string model, string body, System.Threading.CancellationToken ct)
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/v1beta/models/{Uri.EscapeDataString(model)}:generateContent")
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            };
            req.Headers.Add("x-goog-api-key", ApiKey);

            using var res = await _http.SendAsync(req, ct);
            var raw = await res.Content.ReadAsStringAsync(ct);
            if (!res.IsSuccessStatusCode)
            {
                var status = (int)res.StatusCode;
                if (ShouldTryNextModel(status))
                {
                    // 404: model không gọi được, nghỉ lâu; 429: nghỉ đúng retryDelay Gemini gợi ý
                    var wait = status == 404 ? MaxCooldown : status == 429 ? RetryDelay(raw) ?? DefaultCooldown : DefaultCooldown;
                    CoolingDown[model] = DateTimeOffset.UtcNow + (wait > MaxCooldown ? MaxCooldown : wait);
                }
                var brief = string.Join(' ', raw.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
                throw new GeminiException(status, $"Gemini ({model}) trả về {status}: {brief[..Math.Min(brief.Length, 300)]}");
            }

            using var doc = JsonDocument.Parse(raw);
            if (!doc.RootElement.TryGetProperty("candidates", out var candidates) || candidates.GetArrayLength() == 0)
                throw new GeminiException((int)HttpStatusCode.BadGateway, "Gemini không trả về nội dung (có thể bị chặn bởi bộ lọc an toàn)");
            // Candidate bị chặn (finishReason SAFETY / RECITATION / PROHIBITED_CONTENT...) có thể không có content / parts
            var candidate = candidates[0];
            if (!candidate.TryGetProperty("content", out var content) || !content.TryGetProperty("parts", out var parts) || parts.ValueKind != JsonValueKind.Array)
            {
                var reason = candidate.TryGetProperty("finishReason", out var fr) ? fr.GetString() : null;
                throw new GeminiException((int)HttpStatusCode.BadGateway, $"Gemini không trả về nội dung (finishReason: {reason ?? "không rõ"})");
            }
            var text = string.Concat(parts.EnumerateArray().Select(p => p.TryGetProperty("text", out var t) ? t.GetString() : ""));
            if (string.IsNullOrWhiteSpace(text)) throw new GeminiException((int)HttpStatusCode.BadGateway, "Gemini trả về nội dung rỗng");
            return text;
        }

        /// <summary>Đọc error.details[].retryDelay (vd "2765s") trong lỗi 429 của Gemini</summary>
        private static TimeSpan? RetryDelay(string raw)
        {
            try
            {
                using var doc = JsonDocument.Parse(raw);
                if (!doc.RootElement.TryGetProperty("error", out var err) || !err.TryGetProperty("details", out var details)) return null;
                foreach (var d in details.EnumerateArray())
                    if (d.TryGetProperty("retryDelay", out var rd) && rd.GetString() is string s && s.EndsWith("s")
                        && double.TryParse(s[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out var sec))
                        return TimeSpan.FromSeconds(sec);
            }
            catch (JsonException) { }
            return null;
        }
    }
}
