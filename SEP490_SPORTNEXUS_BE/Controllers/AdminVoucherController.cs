using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Controllers
{
    [ApiController]
    [Route("api/v1/admin/vouchers")]
    [Authorize(Roles = "Admin")]
    public class AdminVoucherController : ControllerBase
    {
        private readonly IVoucherService _voucherService;

        public AdminVoucherController(IVoucherService voucherService)
        {
            _voucherService = voucherService;
        }

        // GET: api/v1/admin/vouchers?status=ACTIVE&keyword=&userId=&source=ADMIN&page=1&pageSize=20
        // data.summary: số mã ACTIVE / USED / EXPIRED theo keyword / userId / source (không phụ thuộc status và trang)
        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] string? status, [FromQuery] string? keyword, [FromQuery] Guid? userId, [FromQuery] string? source,
            [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
        {
            var result = await _voucherService.GetAllAsync(status, page, pageSize, keyword, userId, source);
            return StatusCode(result.StatusCode, result);
        }

        // GET: api/v1/admin/vouchers/{id}
        [HttpGet("{id:guid}")]
        public async Task<IActionResult> GetById(Guid id)
        {
            var result = await _voucherService.GetByIdAsync(id);
            return StatusCode(result.StatusCode, result);
        }

        // POST: api/v1/admin/vouchers
        [HttpPost]
        public async Task<IActionResult> Create(
            [FromBody] AdminCreateVoucherRequest request)
        {
            Guid? adminId = Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
            var result = await _voucherService.CreateAsync(request, adminId);
            return StatusCode(result.StatusCode, result);
        }

        // PUT: api/v1/admin/vouchers/{id}
        [HttpPut("{id:guid}")]
        public async Task<IActionResult> Update(
            Guid id,
            [FromBody] AdminUpdateVoucherRequest request)
        {
            var result = await _voucherService.UpdateAsync(id, request);
            return StatusCode(result.StatusCode, result);
        }

        // GET: api/v1/admin/vouchers/settings
        // % voucher hệ thống tự tặng: chủ sân hủy ca (mặc định 10%), bất khả kháng (5%), chủ kèo LFG hủy kèo (5%)
        [HttpGet("settings")]
        public async Task<IActionResult> GetSettings()
        {
            var result = await _voucherService.GetSettingsAsync();
            return StatusCode(result.StatusCode, result);
        }

        // PUT: api/v1/admin/vouchers/settings  (mỗi mức 1 - 100, bỏ trống = giữ nguyên; chỉ áp cho mã cấp từ bây giờ)
        [HttpPut("settings")]
        public async Task<IActionResult> UpdateSettings([FromBody] VoucherSettingsRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var adminId)) return Unauthorized();
            var result = await _voucherService.UpdateSettingsAsync(adminId, request);
            return StatusCode(result.StatusCode, result);
        }

        // DELETE: api/v1/admin/vouchers/{id}
        [HttpDelete("{id:guid}")]
        public async Task<IActionResult> Delete(Guid id)
        {
            var result = await _voucherService.DeleteAsync(id);
            return StatusCode(result.StatusCode, result);
        }
    }
}