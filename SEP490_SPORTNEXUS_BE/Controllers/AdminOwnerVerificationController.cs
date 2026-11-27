using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Controllers
{
    /// <summary>Admin duyệt hồ sơ xác minh danh tính (eKYC) của chủ sân</summary>
    [Route("api/v1/admin/owner-verifications")]
    [ApiController]
    [Authorize(Roles = "Admin")]
    public class AdminOwnerVerificationController : ControllerBase
    {
        private readonly IUserProfileService _service;
        public AdminOwnerVerificationController(IUserProfileService service) { _service = service; }

        /// <summary>Danh sách hồ sơ (chờ duyệt lên trước; CCCD chỉ hiện 4 số cuối). Lọc: status, keyword</summary>
        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] string? status, [FromQuery] string? keyword, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
        {
            var res = await _service.GetVerificationsAsync(status, keyword, page, pageSize);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Chi tiết hồ sơ kèm ảnh CCCD, ảnh chân dung</summary>
        [HttpGet("{id:guid}")]
        public async Task<IActionResult> GetDetail(Guid id)
        {
            Guid.TryParse(User.FindFirstValue(System.Security.Claims.ClaimTypes.NameIdentifier), out var adminId);
            var res = await _service.GetVerificationDetailAsync(id, adminId == Guid.Empty ? null : adminId);
            return StatusCode(res.StatusCode, res);
        }

        [HttpPatch("{id:guid}/approve")]
        public async Task<IActionResult> Approve(Guid id)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var adminId)) return Unauthorized();
            var res = await _service.ReviewVerificationAsync(adminId, id, true, null);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Từ chối kèm lý do; chủ sân sửa và gửi lại hồ sơ</summary>
        [HttpPatch("{id:guid}/reject")]
        public async Task<IActionResult> Reject(Guid id, [FromBody] RejectOwnerVerificationRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var adminId)) return Unauthorized();
            var res = await _service.ReviewVerificationAsync(adminId, id, false, request?.Reason);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Thu hồi xác minh đã duyệt (APPROVED → REVOKED) kèm lý do; người dùng gửi lại hồ sơ mới được</summary>
        [HttpPatch("{id:guid}/revoke")]
        public async Task<IActionResult> Revoke(Guid id, [FromBody] RejectOwnerVerificationRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var adminId)) return Unauthorized();
            var res = await _service.RevokeVerificationAsync(adminId, id, request?.Reason);
            return StatusCode(res.StatusCode, res);
        }
    }
}
