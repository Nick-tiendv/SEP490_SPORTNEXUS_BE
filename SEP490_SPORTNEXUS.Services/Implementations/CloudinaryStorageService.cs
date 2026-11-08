using CloudinaryDotNet;
using CloudinaryDotNet.Actions;
using Microsoft.Extensions.Configuration;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using System;
using System.IO;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    public class CloudinaryStorageService : IFileStorageService
    {
        private readonly IConfiguration _configuration;

        public CloudinaryStorageService(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        public async Task<string> UploadImageAsync(Stream stream, string fileName, string folder, string? publicId = null, bool squareCrop = true)
        {
            var cloudName = _configuration["Cloudinary:CloudName"];
            var apiKey = _configuration["Cloudinary:ApiKey"];
            var apiSecret = _configuration["Cloudinary:ApiSecret"];
            if (string.IsNullOrWhiteSpace(cloudName) || string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(apiSecret))
                throw new InvalidOperationException("Chưa cấu hình Cloudinary (Cloudinary:CloudName, ApiKey, ApiSecret).");

            var cloudinary = new Cloudinary(new CloudinaryDotNet.Account(cloudName, apiKey, apiSecret)) { Api = { Secure = true } };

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

            var result = await cloudinary.UploadAsync(uploadParams);
            if (result.Error != null)
                throw new InvalidOperationException("Upload ảnh thất bại: " + result.Error.Message);

            return result.SecureUrl.ToString();
        }

        private const string PrivatePrefix = "auth:";

        private Cloudinary Client()
        {
            var cloudName = _configuration["Cloudinary:CloudName"];
            var apiKey = _configuration["Cloudinary:ApiKey"];
            var apiSecret = _configuration["Cloudinary:ApiSecret"];
            if (string.IsNullOrWhiteSpace(cloudName) || string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(apiSecret))
                throw new InvalidOperationException("Chưa cấu hình Cloudinary (Cloudinary:CloudName, ApiKey, ApiSecret).");
            return new Cloudinary(new CloudinaryDotNet.Account(cloudName, apiKey, apiSecret)) { Api = { Secure = true } };
        }

        public async Task<string> UploadPrivateImageAsync(Stream stream, string fileName, string folder)
        {
            var result = await Client().UploadAsync(new ImageUploadParams
            {
                File = new FileDescription(fileName, stream),
                Folder = folder,
                // authenticated: không truy cập được bằng link thường, chỉ bằng link có chữ ký
                Type = "authenticated",
                Transformation = new Transformation().Width(1600).Height(1600).Crop("limit").Quality("auto")
            });
            if (result.Error != null)
                throw new InvalidOperationException("Upload ảnh thất bại: " + result.Error.Message);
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
