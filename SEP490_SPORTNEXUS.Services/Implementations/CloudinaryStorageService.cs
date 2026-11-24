using CloudinaryDotNet;
using CloudinaryDotNet.Actions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using System;
using System.IO;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    public class CloudinaryStorageService : IFileStorageService
    {
        private readonly IConfiguration _configuration;
        private readonly ILogger<CloudinaryStorageService>? _logger;

        public CloudinaryStorageService(IConfiguration configuration, ILogger<CloudinaryStorageService>? logger = null)
        {
            _configuration = configuration;
            _logger = logger;
        }

        public async Task<string> UploadImageAsync(Stream stream, string fileName, string folder, string? publicId = null, bool squareCrop = true)
        {
            var uploadParams = new ImageUploadParams
            {
                File = new FileDescription(fileName, stream),
                Folder = folder,
                PublicId = publicId,
                Overwrite = publicId != null,
                // Avatar / logo: cắt vuông 512x512, ưu tiên khuôn mặt. Ảnh bài viết: giữ tỉ lệ, cạnh dài tối đa 1600px
                Transformation = squareCrop
                    ? new Transformation().Width(512).Height(512).Crop("fill").Gravity("face").Quality("auto").FetchFormat("auto")
                    : new Transformation().Width(1600).Height(1600).Crop("limit").Quality("auto").FetchFormat("auto")
            };

            var result = await UploadAsync(uploadParams, stream);
            return result.SecureUrl.ToString();
        }

        public async Task<string> UploadDocumentAsync(Stream stream, string fileName, string folder)
        {
            // Tài liệu (PDF) tải lên dạng raw: giữ nguyên file, không biến đổi như ảnh
            byte[] bytes;
            using (var buffer = new MemoryStream()) { await stream.CopyToAsync(buffer); bytes = buffer.ToArray(); }
            RawUploadParams Params() => new() { File = new FileDescription(fileName, new MemoryStream(bytes)), Folder = folder, UseFilename = true, UniqueFilename = true };

            var algorithm = ConfiguredAlgorithm();
            var result = await Client(algorithm).UploadAsync(Params(), "raw");
            if (result.Error != null && IsInvalidSignature(result.Error.Message) && algorithm == SignatureAlgorithm.SHA1)
                result = await Client(SignatureAlgorithm.SHA256).UploadAsync(Params(), "raw");
            if (result.Error != null)
                throw new InvalidOperationException("Upload tài liệu thất bại: " + result.Error.Message);
            return result.SecureUrl.ToString();
        }

        /// <summary>
        /// Upload và kiểm tra lỗi. Cloudinary báo "Invalid Signature" khi khóa đúng nhưng tài khoản chỉ nhận chữ ký SHA-256
        /// (SDK mặc định SHA-1): tự thử lại 1 lần bằng SHA-256 và ghi log để cấu hình Cloudinary:SignatureAlgorithm = SHA256.
        /// Log chỉ ghi dấu nhận dạng khóa (4 ký tự cuối API key, độ dài secret), không ghi secret.
        /// </summary>
        private async Task<ImageUploadResult> UploadAsync(ImageUploadParams uploadParams, Stream stream)
        {
            // SDK đóng luồng sau mỗi lần gửi: giữ nội dung file trong bộ nhớ để thử lại được
            byte[] bytes;
            using (var buffer = new MemoryStream()) { await stream.CopyToAsync(buffer); bytes = buffer.ToArray(); }
            var fileName = uploadParams.File.FileName;
            uploadParams.File = new FileDescription(fileName, new MemoryStream(bytes));

            var algorithm = ConfiguredAlgorithm();
            var result = await Client(algorithm).UploadAsync(uploadParams);
            if (result.Error != null && IsInvalidSignature(result.Error.Message) && algorithm == SignatureAlgorithm.SHA1)
            {
                _logger?.LogWarning("Cloudinary từ chối chữ ký SHA-1 ({Key}), thử lại bằng SHA-256", KeyFingerprint());
                uploadParams.File = new FileDescription(fileName, new MemoryStream(bytes));
                result = await Client(SignatureAlgorithm.SHA256).UploadAsync(uploadParams);
                if (result.Error == null)
                    _logger?.LogWarning("Upload Cloudinary thành công bằng SHA-256: hãy đặt biến Cloudinary__SignatureAlgorithm = SHA256");
            }
            if (result.Error != null)
            {
                if (IsInvalidSignature(result.Error.Message))
                    _logger?.LogError("Cloudinary báo sai chữ ký. Khóa đang dùng: {Key}. Kiểm tra API Key / API Secret cùng 1 cặp và đúng Cloud name", KeyFingerprint());
                throw new InvalidOperationException("Upload ảnh thất bại: " + result.Error.Message);
            }
            return result;
        }

        private static bool IsInvalidSignature(string? message) =>
            message != null && message.Contains("Invalid Signature", StringComparison.OrdinalIgnoreCase);

        private SignatureAlgorithm ConfiguredAlgorithm() =>
            string.Equals(_configuration["Cloudinary:SignatureAlgorithm"]?.Trim(), "SHA256", StringComparison.OrdinalIgnoreCase)
                ? SignatureAlgorithm.SHA256 : SignatureAlgorithm.SHA1;

        /// <summary>Đọc cấu hình, bỏ khoảng trắng / xuống dòng / ngoặc kép thừa khi dán vào biến môi trường</summary>
        private string? Setting(string key) => _configuration[key]?.Trim().Trim('"', '\'').Trim();

        private string KeyFingerprint()
        {
            var apiKey = Setting("Cloudinary:ApiKey") ?? "";
            var secret = Setting("Cloudinary:ApiSecret") ?? "";
            var rawSecret = _configuration["Cloudinary:ApiSecret"] ?? "";
            return $"cloud={Setting("Cloudinary:CloudName")}, apiKey=...{(apiKey.Length > 4 ? apiKey[^4..] : apiKey)}, secretLength={secret.Length}"
                + (rawSecret.Length != secret.Length ? " (đã bỏ khoảng trắng / ký tự thừa)" : "");
        }

        private const string PrivatePrefix = "auth:";

        private Cloudinary Client(SignatureAlgorithm? algorithm = null)
        {
            var cloudName = Setting("Cloudinary:CloudName");
            var apiKey = Setting("Cloudinary:ApiKey");
            var apiSecret = Setting("Cloudinary:ApiSecret");
            if (string.IsNullOrWhiteSpace(cloudName) || string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(apiSecret))
                throw new InvalidOperationException("Chưa cấu hình Cloudinary (Cloudinary:CloudName, ApiKey, ApiSecret).");
            var client = new Cloudinary(new CloudinaryDotNet.Account(cloudName, apiKey, apiSecret)) { Api = { Secure = true } };
            client.Api.SignatureAlgorithm = algorithm ?? ConfiguredAlgorithm();
            return client;
        }

        public async Task<string> UploadPrivateImageAsync(Stream stream, string fileName, string folder)
        {
            var result = await UploadAsync(new ImageUploadParams
            {
                File = new FileDescription(fileName, stream),
                Folder = folder,
                // authenticated: không truy cập được bằng link thường, chỉ bằng link có chữ ký
                Type = "authenticated",
                Transformation = new Transformation().Width(1600).Height(1600).Crop("limit").Quality("auto")
            }, stream);
            return $"{PrivatePrefix}{result.PublicId}.{result.Format}";
        }

        /// <summary>Link xem ảnh riêng tư hết hạn sau khoảng này (link tải có chữ ký qua API Cloudinary, có expires_at)</summary>
        public static readonly TimeSpan PrivateUrlLifetime = TimeSpan.FromMinutes(10);

        public string ResolveUrl(string stored)
        {
            if (string.IsNullOrEmpty(stored) || !stored.StartsWith(PrivatePrefix, StringComparison.Ordinal)) return stored;
            var asset = stored[PrivatePrefix.Length..];
            int dot = asset.LastIndexOf('.');
            var (publicId, format) = dot > 0 ? (asset[..dot], asset[(dot + 1)..]) : (asset, "");
            long expiresAt = DateTimeOffset.UtcNow.Add(PrivateUrlLifetime).ToUnixTimeSeconds();
            return Client().DownloadPrivate(publicId, attachment: false, format: format, type: "authenticated", expiresAt: expiresAt);
        }
    }
}
