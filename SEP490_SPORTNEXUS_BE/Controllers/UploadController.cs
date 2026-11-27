using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Controllers
{
    /// <summary>
    /// Tải ảnh dùng chung (ảnh bằng chứng khiếu nại, ảnh đánh giá, ảnh bìa giải đấu...): trả về url để gửi kèm các API khác
    /// (vd evidenceImageUrls khi tạo khiếu nại, imageUrl khi tạo giải)
    /// </summary>
    [Route("api/v1/uploads")]
    [ApiController]
    [Authorize]
    public class UploadController : ControllerBase
    {
        private const long MaxImageBytes = 5 * 1024 * 1024;
        private const int MaxFiles = 10;
        private static readonly HashSet<string> AllowedTypes = new(StringComparer.OrdinalIgnoreCase) { "image/jpeg", "image/png", "image/webp" };
        private static readonly HashSet<string> Purposes = new(StringComparer.OrdinalIgnoreCase) { "report", "review", "tournament", "general" };

        private readonly IFileStorageService _storage;
        private readonly ILogger<UploadController> _logger;

        public UploadController(IFileStorageService storage, ILogger<UploadController> logger)
        {
            _storage = storage;
            _logger = logger;
        }

        /// <summary>
        /// Tải ảnh (multipart/form-data; JPG / PNG / WEBP, mỗi ảnh tối đa 5MB): field "file" (1 ảnh) và / hoặc "files" (nhiều ảnh, tối đa 10).
        /// purpose: report (bằng chứng khiếu nại) | review | tournament | general (mặc định).
        /// Trả về url (ảnh đầu tiên) và urls (tất cả ảnh theo thứ tự gửi)
        /// </summary>
        [HttpPost("images")]
        [Consumes("multipart/form-data")]
        [RequestSizeLimit(55 * 1024 * 1024)]
        public async Task<IActionResult> UploadImage(IFormFile? file, [FromForm] List<IFormFile>? files, [FromQuery] string? purpose = null)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            purpose = string.IsNullOrWhiteSpace(purpose) ? "general" : purpose.Trim().ToLowerInvariant();
            if (!Purposes.Contains(purpose)) return Bad("purpose chỉ nhận: report, review, tournament, general.");
            var all = UploadFiles.Collect(Request, file, files);
            if (all.Count == 0) return Bad("Vui lòng chọn ảnh để tải lên.");
            if (all.Count > MaxFiles) return Bad($"Mỗi lần tải tối đa {MaxFiles} ảnh.");
            foreach (var f in all)
            {
                var label = all.Count > 1 ? $"Ảnh \"{f.FileName}\"" : "Ảnh";
                if (f.Length <= 0) return Bad(all.Count > 1 ? $"{label} bị rỗng." : "Vui lòng chọn ảnh để tải lên.");
                if (f.Length > MaxImageBytes) return Bad($"{label} không được vượt quá 5MB.");
                if (!AllowedTypes.Contains(UploadFiles.ContentType(f))) return Bad("Chỉ hỗ trợ ảnh định dạng JPG, PNG hoặc WEBP.");
            }

            try
            {
                var urls = new List<string>();
                foreach (var f in all)
                {
                    await using var stream = f.OpenReadStream();
                    urls.Add(await _storage.UploadImageAsync(stream, f.FileName, $"sportnexus/{purpose}/{userId}", squareCrop: false));
                }
                return Uploaded("Tải ảnh lên thành công.", urls);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Upload image ({Purpose}) failed for user {UserId}", purpose, userId);
                return StatusCode(500, new ApiResponse<UploadImageResponse?> { StatusCode = 500, Message = "Tải ảnh lên thất bại, vui lòng thử lại sau.", Data = null });
            }
        }

        private static readonly HashSet<string> DocumentTypes = new(StringComparer.OrdinalIgnoreCase) { "application/pdf", "image/jpeg", "image/png" };

        /// <summary>
        /// Tải file tài liệu (multipart/form-data; PDF / JPG / PNG, mỗi file tối đa 5MB): field "file" (1 file) và / hoặc "files" (nhiều file, tối đa 10),
        /// vd file điều lệ / danh sách nhân sự giải. Trả về url (file đầu tiên) và urls (tất cả file theo thứ tự gửi,
        /// gửi vào rulesFileUrls khi tạo / sửa giải)
        /// </summary>
        [HttpPost("documents")]
        [Consumes("multipart/form-data")]
        [RequestSizeLimit(55 * 1024 * 1024)]
        public async Task<IActionResult> UploadDocument(IFormFile? file, [FromForm] List<IFormFile>? files)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var all = UploadFiles.Collect(Request, file, files);
            if (all.Count == 0) return Bad("Vui lòng chọn file để tải lên.");
            if (all.Count > MaxFiles) return Bad($"Mỗi lần tải tối đa {MaxFiles} file.");
            foreach (var f in all)
            {
                var label = all.Count > 1 ? $"File \"{f.FileName}\"" : "File";
                if (f.Length <= 0) return Bad(all.Count > 1 ? $"{label} bị rỗng." : "Vui lòng chọn file để tải lên.");
                if (f.Length > MaxImageBytes) return Bad($"{label} không được vượt quá 5MB.");
                var ext = System.IO.Path.GetExtension(f.FileName ?? "").ToLowerInvariant();
                if (!DocumentTypes.Contains(UploadFiles.ContentType(f)) || ext is not (".pdf" or ".jpg" or ".jpeg" or ".png"))
                    return Bad("Chỉ hỗ trợ file PDF, JPG hoặc PNG.");
            }

            try
            {
                var folder = $"sportnexus/tournament-docs/{userId}";
                var urls = new List<string>();
                var uploaded = new List<UploadedFileResponse>();
                foreach (var f in all)
                {
                    await using var stream = f.OpenReadStream();
                    var url = System.IO.Path.GetExtension(f.FileName!).ToLowerInvariant() == ".pdf"
                        ? await _storage.UploadDocumentAsync(stream, f.FileName!, folder)
                        : await _storage.UploadImageAsync(stream, f.FileName!, folder, squareCrop: false);
                    urls.Add(url);
                    uploaded.Add(new UploadedFileResponse { Url = url, FileName = System.IO.Path.GetFileName(f.FileName!), Size = f.Length, ContentType = UploadFiles.ContentType(f) });
                }
                return Uploaded("Tải file lên thành công.", urls, uploaded);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Upload document failed for user {UserId}", userId);
                return StatusCode(500, new ApiResponse<UploadImageResponse?> { StatusCode = 500, Message = "Tải file lên thất bại, vui lòng thử lại sau.", Data = null });
            }
        }

        private ObjectResult Uploaded(string message, List<string> urls, List<UploadedFileResponse>? files = null) =>
            StatusCode(201, new ApiResponse<UploadImageResponse?> { StatusCode = 201, Message = message, Data = new UploadImageResponse { Url = urls[0], Urls = urls, Files = files } });

        private BadRequestObjectResult Bad(string message) =>
            BadRequest(new ApiResponse<UploadImageResponse?> { StatusCode = 400, Message = message, Data = null });
    }
}
