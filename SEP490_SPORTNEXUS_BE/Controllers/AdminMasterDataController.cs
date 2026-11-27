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
    /// Admin quản lý danh mục dùng chung: môn thể thao và tiện ích. Xóa là xóa mềm, có thể khôi phục
    /// </summary>
    [Route("api/v1/admin/master-data")]
    [ApiController]
    [Authorize(Roles = "Admin")]
    public class AdminMasterDataController : ControllerBase
    {
        private readonly IAdminMasterDataService _service;

        public AdminMasterDataController(IAdminMasterDataService service)
        {
            _service = service;
        }

        /// <summary>Admin đang thao tác (ghi vào AuditLogs)</summary>
        private Guid? AdminId() => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

        /// <summary>
        /// Chạy 1 lần sau khi đổi thời lượng ca (1 ca = 120 phút): gộp các ca trống sắp tới ngắn hơn thời lượng của môn thành ca đúng
        /// thời lượng (giá = tổng giá các ca gộp). Ca đã có người đặt / đang khóa / giữ cho giải giữ nguyên. Chạy lại không đổi gì thêm.
        /// </summary>
        [HttpPost("court-slots/merge-to-sport-length")]
        public async Task<IActionResult> MergeCourtSlots()
        {
            var res = await _service.MergeCourtSlotsToSportLengthAsync(AdminId());
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Danh sách môn thể thao kèm số sân con / giải đấu đang dùng (includeDeleted = true để xem cả môn đã xóa)</summary>
        [HttpGet("sports")]
        public async Task<IActionResult> GetSports([FromQuery] bool includeDeleted = false)
        {
            var res = await _service.GetSportsAsync(includeDeleted);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Thêm môn thể thao (tên không trùng). scoringRule bỏ trống / AUTO = tự nhận theo tên môn, defaultSlotMinutes bỏ trống = 120</summary>
        [HttpPost("sports")]
        public async Task<IActionResult> CreateSport([FromBody] SportCategoryRequest request)
        {
            var res = await _service.CreateSportAsync(request, AdminId());
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Sửa môn: name, rulesDescription thay theo body; scoringRule / defaultSlotMinutes / minTeamSize / maxTeamSize bỏ trống (null) = giữ nguyên,
        /// scoringRule = "AUTO" (hoặc "") = về tự nhận theo tên. Đổi luật đang áp dụng khi môn còn giải IN_PROGRESS → 400
        /// </summary>
        [HttpPut("sports/{id:guid}")]
        public async Task<IActionResult> UpdateSport(Guid id, [FromBody] SportCategoryRequest request)
        {
            var res = await _service.UpdateSportAsync(id, request, AdminId());
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Xóa môn thể thao; bị chặn nếu còn sân con hoặc giải đấu chưa kết thúc đang dùng</summary>
        [HttpDelete("sports/{id:guid}")]
        public async Task<IActionResult> DeleteSport(Guid id)
        {
            var res = await _service.DeleteSportAsync(id, AdminId());
            return StatusCode(res.StatusCode, res);
        }

        [HttpPatch("sports/{id:guid}/restore")]
        public async Task<IActionResult> RestoreSport(Guid id)
        {
            var res = await _service.RestoreSportAsync(id, AdminId());
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Danh sách tiện ích kèm số cơ sở đang gắn (includeDeleted = true để xem cả tiện ích đã xóa)</summary>
        [HttpGet("amenities")]
        public async Task<IActionResult> GetAmenities([FromQuery] bool includeDeleted = false)
        {
            var res = await _service.GetAmenitiesAsync(includeDeleted);
            return StatusCode(res.StatusCode, res);
        }

        [HttpPost("amenities")]
        public async Task<IActionResult> CreateAmenity([FromBody] AmenityRequest request)
        {
            var res = await _service.CreateAmenityAsync(request, AdminId());
            return StatusCode(res.StatusCode, res);
        }

        [HttpPut("amenities/{id:guid}")]
        public async Task<IActionResult> UpdateAmenity(Guid id, [FromBody] AmenityRequest request)
        {
            var res = await _service.UpdateAmenityAsync(id, request, AdminId());
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Xóa tiện ích và gỡ khỏi các cơ sở đang gắn</summary>
        [HttpDelete("amenities/{id:guid}")]
        public async Task<IActionResult> DeleteAmenity(Guid id)
        {
            var res = await _service.DeleteAmenityAsync(id, AdminId());
            return StatusCode(res.StatusCode, res);
        }

        [HttpPatch("amenities/{id:guid}/restore")]
        public async Task<IActionResult> RestoreAmenity(Guid id)
        {
            var res = await _service.RestoreAmenityAsync(id, AdminId());
            return StatusCode(res.StatusCode, res);
        }
    }
}
