using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Controllers
{
    /// <summary>Cấu hình toàn bộ quy tắc thời gian và tiền của hệ thống (đặt sân, hủy, LFG, giải đấu, ví, cộng đồng)</summary>
    [ApiController]
    [Route("api/v1/admin/system-settings")]
    [Authorize(Roles = "Admin")]
    public class AdminSystemSettingController : ControllerBase
    {
        private readonly ISystemSettingService _service;

        public AdminSystemSettingController(ISystemSettingService service)
        {
            _service = service;
        }

        // GET: api/v1/admin/system-settings
        // data: [{ group, groupLabel, items: [{ key, label, unit, value, defaultValue, min, max, isInteger, updatedAt, updatedById }] }]
        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            var result = await _service.GetAllAsync();
            return StatusCode(result.StatusCode, result);
        }

        // PUT: api/v1/admin/system-settings   body: { "values": { "BookingCancelPartialRefundPercent": 70, "LfgLockMinutes": 1440 } }
        // Key không gửi giữ nguyên; áp dụng ngay cho mọi thao tác sau đó
        [HttpPut]
        public async Task<IActionResult> Update([FromBody] UpdateSystemSettingsRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var adminId)) return Unauthorized();
            var result = await _service.UpdateAsync(adminId, request);
            return StatusCode(result.StatusCode, result);
        }
    }
}
