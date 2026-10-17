using Microsoft.Extensions.Configuration;
using System;
using System.Collections.Generic;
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
    /// Gọi Google Gemini (Generative Language API).
    /// Cấu hình: Gemini:ApiKey (bắt buộc), Gemini:Model (mặc định gemini-2.5-flash),
    /// Gemini:BaseUrl (mặc định https://generativelanguage.googleapis.com)
    /// </summary>
    public class GeminiClient : IGeminiClient
    {
        private readonly HttpClient _http;
        private readonly IConfiguration _configuration;

        public GeminiClient(HttpClient http, IConfiguration configuration)
        {
            _http = http;
            _configuration = configuration;
        }

        private string? ApiKey => _configuration["Gemini:ApiKey"];
        public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey);

        public async Task<string> GenerateJsonAsync(string systemInstruction, IEnumerable<(string Role, string Text)> history, object responseSchema)
        {
            if (!IsConfigured) throw new GeminiException(503, "Chưa cấu hình Gemini:ApiKey");
            var model = _configuration["Gemini:Model"] ?? "gemini-2.5-flash";
            var baseUrl = (_configuration["Gemini:BaseUrl"] ?? "https://generativelanguage.googleapis.com").TrimEnd('/');

            var body = new
            {
                systemInstruction = new { parts = new[] { new { text = systemInstruction } } },
                contents = history.Select(h => new { role = h.Role, parts = new[] { new { text = h.Text } } }).ToArray(),
                generationConfig = new
                {
                    temperature = 0.2,
                    responseMimeType = "application/json",
                    responseSchema
                }
            };

            using var req = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/v1beta/models/{model}:generateContent")
            {
                Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json")
            };
            req.Headers.Add("x-goog-api-key", ApiKey);

            using var res = await _http.SendAsync(req);
            var raw = await res.Content.ReadAsStringAsync();
            if (!res.IsSuccessStatusCode)
                throw new GeminiException((int)res.StatusCode, $"Gemini trả về {(int)res.StatusCode}: {raw[..Math.Min(raw.Length, 300)]}");

            using var doc = JsonDocument.Parse(raw);
            if (!doc.RootElement.TryGetProperty("candidates", out var candidates) || candidates.GetArrayLength() == 0)
                throw new GeminiException((int)HttpStatusCode.BadGateway, "Gemini không trả về nội dung (có thể bị chặn bởi bộ lọc an toàn)");
            var parts = candidates[0].GetProperty("content").GetProperty("parts");
            var text = string.Concat(parts.EnumerateArray().Select(p => p.TryGetProperty("text", out var t) ? t.GetString() : ""));
            if (string.IsNullOrWhiteSpace(text)) throw new GeminiException((int)HttpStatusCode.BadGateway, "Gemini trả về nội dung rỗng");
            return text;
        }
    }
}
