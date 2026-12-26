using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Controllers
{
    /// <summary>
    /// Văn bản chính sách (điều khoản dịch vụ, chính sách bảo mật, quy định khác) dạng PDF. Mọi người xem; Admin thêm / sửa / xóa,
    /// mỗi thay đổi tự gửi thông báo tới mọi tài khoản
    /// </summary>
    [ApiController]
    public class PolicyDocumentController : ControllerBase
    {
        private readonly IPolicyDocumentService _service;

        public PolicyDocumentController(IPolicyDocumentService service)
        {
            _service = service;
        }

        private bool TryAdminId(out Guid id) => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out id);

        /// <summary>Danh sách văn bản đang áp dụng, không cần đăng nhập (màn đăng ký lấy type = TERMS và PRIVACY)</summary>
        [HttpGet("api/v1/master-data/policies")]
        public async Task<IActionResult> GetAll()
        {
            var res = await _service.GetAllAsync();
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Thêm văn bản: { type, title, fileUrl, changeNote }. Tải file trước bằng POST /api/v1/uploads/documents. TERMS và PRIVACY mỗi loại chỉ có 1</summary>
        [HttpPost("api/v1/admin/master-data/policies")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Create([FromBody] PolicyDocumentRequest request)
        {
            if (!TryAdminId(out var adminId)) return Unauthorized();
            var res = await _service.CreateAsync(adminId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Đổi tên hoặc thay file mới (gửi đủ title và fileUrl). Không có gì đổi thì không gửi thông báo</summary>
        [HttpPut("api/v1/admin/master-data/policies/{id:guid}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Update(Guid id, [FromBody] PolicyDocumentRequest request)
        {
            if (!TryAdminId(out var adminId)) return Unauthorized();
            var res = await _service.UpdateAsync(adminId, id, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Xóa văn bản loại OTHER. TERMS và PRIVACY không xóa được, chỉ thay bản mới</summary>
        [HttpDelete("api/v1/admin/master-data/policies/{id:guid}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Delete(Guid id)
        {
            if (!TryAdminId(out var adminId)) return Unauthorized();
            var res = await _service.DeleteAsync(adminId, id);
            return StatusCode(res.StatusCode, res);
        }
    }
}
