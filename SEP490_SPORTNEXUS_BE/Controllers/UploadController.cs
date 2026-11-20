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
        /// Tải 1 ảnh (multipart/form-data, field "file"; JPG / PNG / WEBP, tối đa 5MB).
        /// purpose: report (bằng chứng khiếu nại) | review | tournament | general (mặc định)
        /// </summary>
        [HttpPost("images")]
        [Consumes("multipart/form-data")]
        [RequestSizeLimit(6 * 1024 * 1024)]
        public async Task<IActionResult> UploadImage(IFormFile file, [FromQuery] string? purpose = null)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            purpose = string.IsNullOrWhiteSpace(purpose) ? "general" : purpose.Trim().ToLowerInvariant();
            if (!Purposes.Contains(purpose)) return Bad("purpose chỉ nhận: report, review, tournament, general.");
            if (file == null || file.Length <= 0) return Bad("Vui lòng chọn ảnh để tải lên.");
            if (file.Length > MaxImageBytes) return Bad("Ảnh không được vượt quá 5MB.");
            if (!AllowedTypes.Contains(file.ContentType ?? "")) return Bad("Chỉ hỗ trợ ảnh định dạng JPG, PNG hoặc WEBP.");

            try
            {
                await using var stream = file.OpenReadStream();
                var url = await _storage.UploadImageAsync(stream, file.FileName, $"sportnexus/{purpose}/{userId}", squareCrop: false);
                return StatusCode(201, new ApiResponse<UploadImageResponse?> { StatusCode = 201, Message = "Tải ảnh lên thành công.", Data = new UploadImageResponse { Url = url } });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Upload image ({Purpose}) failed for user {UserId}", purpose, userId);
                return StatusCode(500, new ApiResponse<UploadImageResponse?> { StatusCode = 500, Message = "Tải ảnh lên thất bại, vui lòng thử lại sau.", Data = null });
            }
        }

        private static readonly HashSet<string> DocumentTypes = new(StringComparer.OrdinalIgnoreCase) { "application/pdf", "image/jpeg", "image/png" };

        /// <summary>
        /// Tải 1 file tài liệu (multipart/form-data, field "file"; PDF / JPG / PNG, tối đa 5MB), vd file điều lệ / danh sách nhân sự giải.
        /// Trả về url để gửi vào rulesFileUrl khi tạo / sửa giải
        /// </summary>
        [HttpPost("documents")]
        [Consumes("multipart/form-data")]
        [RequestSizeLimit(6 * 1024 * 1024)]
        public async Task<IActionResult> UploadDocument(IFormFile file)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            if (file == null || file.Length <= 0) return Bad("Vui lòng chọn file để tải lên.");
            if (file.Length > MaxImageBytes) return Bad("File không được vượt quá 5MB.");
            var ext = System.IO.Path.GetExtension(file.FileName ?? "").ToLowerInvariant();
            if (!DocumentTypes.Contains(file.ContentType ?? "") || ext is not (".pdf" or ".jpg" or ".jpeg" or ".png"))
                return Bad("Chỉ hỗ trợ file PDF, JPG hoặc PNG.");

            try
            {
                await using var stream = file.OpenReadStream();
                var folder = $"sportnexus/tournament-docs/{userId}";
                var url = ext == ".pdf"
                    ? await _storage.UploadDocumentAsync(stream, file.FileName!, folder)
                    : await _storage.UploadImageAsync(stream, file.FileName!, folder, squareCrop: false);
                return StatusCode(201, new ApiResponse<UploadImageResponse?> { StatusCode = 201, Message = "Tải file lên thành công.", Data = new UploadImageResponse { Url = url } });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Upload document failed for user {UserId}", userId);
                return StatusCode(500, new ApiResponse<UploadImageResponse?> { StatusCode = 500, Message = "Tải file lên thất bại, vui lòng thử lại sau.", Data = null });
            }
        }

        private BadRequestObjectResult Bad(string message) =>
            BadRequest(new ApiResponse<UploadImageResponse?> { StatusCode = 400, Message = message, Data = null });
    }
}
