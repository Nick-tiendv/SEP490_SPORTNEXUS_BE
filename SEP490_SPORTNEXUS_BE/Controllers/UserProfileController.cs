using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Controllers
{
    /// <summary>Môn yêu thích + trình độ tự đánh giá của người dùng</summary>
    [Route("api/auth/me/sports")]
    [ApiController]
    [Authorize]
    public class UserSportController : ControllerBase
    {
        private readonly IUserProfileService _service;
        public UserSportController(IUserProfileService service) { _service = service; }

        [HttpGet]
        public async Task<IActionResult> Get()
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.GetSportsAsync(userId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Thay toàn bộ môn yêu thích (tối đa 10). skillLevel: BEGINNER | INTERMEDIATE | ADVANCED | PROFESSIONAL</summary>
        [HttpPut]
        public async Task<IActionResult> Update([FromBody] UpdateUserSportsRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.UpdateSportsAsync(userId, request);
            return StatusCode(res.StatusCode, res);
        }
    }

    /// <summary>
    /// Khảo sát người chơi hiện ở lần đăng nhập đầu (LoginResponse.NeedsOnboarding = true), sửa lại được trong hồ sơ.
    /// Bắt buộc hoàn thành trước khi tạo / nhận kèo LFG và đăng ký giải
    /// </summary>
    [Route("api/auth/me/onboarding")]
    [ApiController]
    [Authorize(Roles = "Player")]
    public class OnboardingController : ControllerBase
    {
        private readonly IUserProfileService _service;
        public OnboardingController(IUserProfileService service) { _service = service; }

        [HttpGet]
        public async Task<IActionResult> Get()
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.GetOnboardingAsync(userId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Lưu (thay toàn bộ) khảo sát: giới tính, môn + trình độ + nội dung hay chơi, khung giờ rảnh (thứ 0-6, HH:mm),
        /// khu vực + bán kính, mức giá, mục tiêu (EXCHANGE | TRAINING | COMPETITION), tần suất (RARELY | WEEKLY_1_2 | WEEKLY_3_PLUS)
        /// </summary>
        [HttpPut]
        public async Task<IActionResult> Save([FromBody] OnboardingRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.SaveOnboardingAsync(userId, request);
            return StatusCode(res.StatusCode, res);
        }
    }

    /// <summary>
    /// Gửi hồ sơ xác minh danh tính (eKYC): ảnh CCCD 2 mặt, ảnh chân dung cầm CCCD.
    /// Chủ sân: phải được Admin duyệt mới tạo được cơ sở. Người chơi: phải được duyệt mới tổ chức được giải tại cơ sở khác / rút tiền.
    /// Dùng chung cho cả 2 vai trò: /api/v1/me/verification (khuyên dùng) hoặc /api/v1/owner/verification (giữ cho FE cũ)
    /// </summary>
    [Route("api/v1/me/verification")]
    [Route("api/v1/owner/verification")]
    [ApiController]
    [Authorize(Roles = "Owner,Player")]
    public class OwnerVerificationController : ControllerBase
    {
        private readonly IUserProfileService _service;
        public OwnerVerificationController(IUserProfileService service) { _service = service; }

        /// <summary>Hồ sơ xác minh gần nhất (null = chưa gửi)</summary>
        [HttpGet]
        public async Task<IActionResult> GetMine()
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.GetMyVerificationAsync(userId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Tải ảnh hồ sơ lên (multipart/form-data; JPG/PNG/WEBP, mỗi ảnh tối đa 5MB): field "file" (1 ảnh) và / hoặc "files" (nhiều ảnh, tối đa 4).
        /// Trả về url (ảnh đầu tiên) và urls (tất cả ảnh theo thứ tự gửi, khi gửi nhiều ảnh)
        /// </summary>
        [HttpPost("images")]
        [Consumes("multipart/form-data")]
        [RequestSizeLimit(22 * 1024 * 1024)]
        public async Task<IActionResult> UploadImage(IFormFile? file, [FromForm] List<IFormFile>? files)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var all = new List<IFormFile>();
            if (file != null) all.Add(file);
            if (files != null) all.AddRange(files);
            if (all.Count == 0) return BadRequest(new { statusCode = 400, message = "Vui lòng chọn ảnh" });
            var streams = new List<Stream>();
            try
            {
                var uploads = new List<UploadFileRequest>();
                foreach (var f in all)
                {
                    var stream = f.OpenReadStream();
                    streams.Add(stream);
                    uploads.Add(new UploadFileRequest(stream, f.FileName, f.ContentType, f.Length));
                }
                var res = await _service.UploadVerificationImagesAsync(userId, uploads);
                return StatusCode(res.StatusCode, res);
            }
            finally
            {
                foreach (var s in streams) await s.DisposeAsync();
            }
        }

        /// <summary>Gửi hồ sơ xác minh (gửi lại được khi bị từ chối)</summary>
        [HttpPost]
        public async Task<IActionResult> Submit([FromBody] SubmitOwnerVerificationRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.SubmitVerificationAsync(userId, request);
            return StatusCode(res.StatusCode, res);
        }
    }
}
