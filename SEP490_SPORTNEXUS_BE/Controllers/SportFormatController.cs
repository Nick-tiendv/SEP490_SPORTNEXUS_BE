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
    /// Thể thức thi đấu theo môn (số ván / hiệp, hiệp phụ, bù giờ, điểm danh...). Admin cấu hình; mọi người xem;
    /// Ban tổ chức chọn 1 thể thức (sportFormatId) khi tạo giải
    /// </summary>
    [ApiController]
    public class SportFormatController : ControllerBase
    {
        private readonly ISportFormatService _service;

        public SportFormatController(ISportFormatService service)
        {
            _service = service;
        }

        private Guid? AdminId() => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

        /// <summary>Thể thức đang dùng của môn (mặc định đứng đầu), dùng cho form tạo giải và hiển thị luật</summary>
        [HttpGet("api/v1/master-data/sports/{sportId:guid}/formats")]
        public async Task<IActionResult> GetFormats(Guid sportId)
        {
            var res = await _service.GetFormatsAsync(sportId, includeInactive: false);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Admin: mọi thể thức của môn, kể cả đang ẩn hoặc lỗi (configError)</summary>
        [HttpGet("api/v1/admin/master-data/sports/{sportId:guid}/formats")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> GetFormatsForAdmin(Guid sportId)
        {
            var res = await _service.GetFormatsAsync(sportId, includeInactive: true);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Admin thêm thể thức. Môn tính theo ván nhập nhóm "ván", môn tính tổng điểm nhập nhóm "hiệp"</summary>
        [HttpPost("api/v1/admin/master-data/sports/{sportId:guid}/formats")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Create(Guid sportId, [FromBody] SportFormatRequest request)
        {
            var res = await _service.CreateAsync(sportId, request, AdminId());
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Admin sửa thể thức (gửi đủ các trường). Giải đã tạo giữ luật lúc tạo</summary>
        [HttpPut("api/v1/admin/master-data/sports/{sportId:guid}/formats/{formatId:guid}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Update(Guid sportId, Guid formatId, [FromBody] SportFormatRequest request)
        {
            var res = await _service.UpdateAsync(sportId, formatId, request, AdminId());
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Admin xóa thể thức (xóa mềm). Không xóa được thể thức mặc định khi môn còn thể thức khác</summary>
        [HttpDelete("api/v1/admin/master-data/sports/{sportId:guid}/formats/{formatId:guid}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Delete(Guid sportId, Guid formatId)
        {
            var res = await _service.DeleteAsync(sportId, formatId, AdminId());
            return StatusCode(res.StatusCode, res);
        }
    }
}
