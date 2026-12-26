using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Controllers
{
    [Route("api/v1/facilities")]
    [ApiController]
    public class FacilityController : ControllerBase
    {
        private readonly IFacilityService _service;
        private readonly ICourtSlotService _slotService;
        private readonly ILogger<FacilityController> _logger;
        public FacilityController(IFacilityService service, ICourtSlotService slotService, ILogger<FacilityController> logger)
        {
            _service = service;
            _slotService = slotService;
            _logger = logger;
        }

        [HttpGet]
        public async Task<IActionResult> Search([FromQuery] double? lat, [FromQuery] double? lng, [FromQuery] double? radius, [FromQuery] Guid? categoryId, [FromQuery] Guid? amenityId, [FromQuery] string? status)
        {
            var res = await _service.SearchFacilitiesAsync(lat, lng, radius, categoryId, amenityId, status);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Tìm kiếm / lọc sân: từ khóa (tên, khu vực), môn, tiện ích, khoảng giá, điểm đánh giá, "gần tôi" (lat/lng + radiusKm).
        /// sortBy: distance | price_asc | price_desc | rating | newest. Có phân trang.
        /// </summary>
        [HttpGet("search")]
        public async Task<IActionResult> SearchAdvanced([FromQuery] FacilitySearchRequest request)
        {
            var res = await _service.SearchFacilitiesAdvancedAsync(request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Các tỉnh / thành đang có cơ sở hoạt động, kèm quận / huyện (dùng cho bộ lọc khu vực)</summary>
        [HttpGet("locations")]
        public async Task<IActionResult> GetLocations()
        {
            var res = await _service.GetLocationsAsync();
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Xem danh sách đánh giá của sân (kèm điểm trung bình và phân bố số sao). Lọc theo số sao bằng ?rating=1..5
        /// </summary>
        [HttpGet("{facilityId:guid}/reviews")]
        public async Task<IActionResult> GetReviews(Guid facilityId, [FromQuery] int? rating, [FromQuery] int page = 1, [FromQuery] int pageSize = 10)
        {
            var res = await _service.GetFacilityReviewsAsync(facilityId, rating, page, pageSize);
            return StatusCode(res.StatusCode, res);
        }

        [HttpGet("my-facilities")]
        [Authorize(Roles = "Owner")]
        public async Task<IActionResult> GetMyFacilities()
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid ownerId)) return Unauthorized();

            var res = await _service.GetMyFacilitiesAsync(ownerId);
            return StatusCode(res.StatusCode, res);
        }

        [HttpGet("{id:guid}")]
        public async Task<IActionResult> GetDetails(Guid id)
        {
            // Không bắt buộc đăng nhập; nếu có token thì chủ sân / Admin xem được cả cơ sở đang chờ duyệt hoặc bị khóa
            Guid? viewerId = Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var uid) ? uid : null;
            var res = await _service.GetFacilityDetailsAsync(id, viewerId, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        [HttpGet("{facilityId:guid}/bookings")]
        [Authorize(Roles = "Owner,Admin")]
        public async Task<IActionResult> GetFacilityBookings(Guid facilityId, [FromQuery] DateTime? date, [FromQuery] string? status)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid ownerId)) return Unauthorized();

            var res = await _service.GetFacilityBookingsAsync(facilityId, ownerId, date, status, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        [HttpPost]
        [Authorize(Roles = "Owner")]
        public async Task<IActionResult> Create([FromBody] CreateFacilityRequest request)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid ownerId)) return Unauthorized();

            var res = await _service.CreateFacilityAsync(ownerId, request);
            return StatusCode(res.StatusCode, res);
        }

        [HttpPut("{id:guid}")]
        [Authorize(Roles = "Owner,Admin")]
        public async Task<IActionResult> Update(Guid id, [FromBody] UpdateFacilityRequest request)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid ownerId)) return Unauthorized();

            var res = await _service.UpdateFacilityAsync(id, ownerId, request, User.IsInRole("Admin"));
            // Bật lại cơ sở / bật tự sinh ca: sinh ngay ca cho các ngày còn trống, không chờ job định kỳ
            if (res.StatusCode == 200 && (string.Equals(request?.Status?.Trim(), "ACTIVE", StringComparison.OrdinalIgnoreCase) || request?.AutoGenerateSlots == true))
            {
                try
                {
                    await _slotService.AutoGenerateUpcomingSlotsAsync(DateTimeOffset.UtcNow, SEP490_SPORTNEXUS_BE.Services.Implementations.CourtSlotService.AutoGenerateDays, HttpContext.RequestAborted, facilityId: id);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Generate slots for facility {FacilityId} failed", id);
                }
            }
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Chủ sân đóng (xóa mềm) cơ sở. Bị chặn khi còn đơn đặt sắp tới hoặc giải đấu chưa kết thúc.
        /// Sân con và các ca tương lai chưa đặt bị xóa theo; lịch sử đặt sân, đánh giá được giữ lại
        /// </summary>
        [HttpDelete("{id:guid}")]
        [Authorize(Roles = "Owner")]
        public async Task<IActionResult> Close(Guid id)
        {
            if (!TryGetUserId(out var ownerId)) return Unauthorized();
            var res = await _service.CloseFacilityAsync(id, ownerId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Tải ảnh cơ sở lên (multipart/form-data, field "files", nhiều ảnh; JPG/PNG/WEBP, mỗi ảnh tối đa 5MB, tối đa 10 ảnh / cơ sở).
        /// Cơ sở chưa có ảnh đại diện thì ảnh đầu tiên được chọn làm ảnh đại diện
        /// </summary>
        [HttpPost("{id:guid}/images")]
        [Authorize(Roles = "Owner")]
        [Consumes("multipart/form-data")]
        [RequestSizeLimit(55 * 1024 * 1024)]
        public async Task<IActionResult> UploadImages(Guid id, [FromForm] List<IFormFile> files)
        {
            if (!TryGetUserId(out var ownerId)) return Unauthorized();
            var streams = new List<Stream>();
            try
            {
                var uploads = new List<UploadFileRequest>();
                foreach (var file in UploadFiles.Collect(Request, null, files))
                {
                    var stream = file.OpenReadStream();
                    streams.Add(stream);
                    uploads.Add(new UploadFileRequest(stream, file.FileName, UploadFiles.ContentType(file), file.Length));
                }
                var res = await _service.UploadImagesAsync(id, ownerId, uploads);
                return StatusCode(res.StatusCode, res);
            }
            finally
            {
                foreach (var s in streams) await s.DisposeAsync();
            }
        }

        /// <summary>Xóa 1 ảnh của cơ sở (xóa ảnh đại diện thì ảnh kế tiếp được chọn làm ảnh đại diện)</summary>
        [HttpDelete("{id:guid}/images/{imageId:guid}")]
        [Authorize(Roles = "Owner")]
        public async Task<IActionResult> DeleteImage(Guid id, Guid imageId)
        {
            if (!TryGetUserId(out var ownerId)) return Unauthorized();
            var res = await _service.DeleteImageAsync(id, ownerId, imageId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Đặt ảnh đại diện cho cơ sở</summary>
        [HttpPatch("{id:guid}/images/{imageId:guid}/thumbnail")]
        [Authorize(Roles = "Owner")]
        public async Task<IActionResult> SetThumbnail(Guid id, Guid imageId)
        {
            if (!TryGetUserId(out var ownerId)) return Unauthorized();
            var res = await _service.SetThumbnailAsync(id, ownerId, imageId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Cập nhật danh sách tiện ích của cơ sở (thay thế toàn bộ)</summary>
        [HttpPut("{id:guid}/amenities")]
        [Authorize(Roles = "Owner")]
        public async Task<IActionResult> UpdateAmenities(Guid id, [FromBody] UpdateFacilityAmenitiesRequest request)
        {
            if (!TryGetUserId(out var ownerId)) return Unauthorized();
            var res = await _service.UpdateAmenitiesAsync(id, ownerId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Lịch trong ngày của toàn bộ sân con thuộc cơ sở (ngày theo giờ Việt Nam, mặc định hôm nay),
        /// kèm thông tin đơn / khách của từng ca đã đặt
        /// </summary>
        [HttpGet("{id:guid}/slots")]
        [Authorize(Roles = "Owner,Admin")]
        public async Task<IActionResult> GetCalendar(Guid id, [FromQuery] DateTime? date)
        {
            if (!TryGetUserId(out var userId)) return Unauthorized();
            var res = await _slotService.GetFacilityCalendarAsync(id, userId, date ?? default, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Lịch nhiều ngày (dạng tuần) của cơ sở: from / to theo giờ Việt Nam, mặc định 7 ngày từ hôm nay, tối đa 31 ngày</summary>
        [HttpGet("{id:guid}/slots/range")]
        [Authorize(Roles = "Owner,Admin")]
        public async Task<IActionResult> GetCalendarRange(Guid id, [FromQuery] DateTime? from, [FromQuery] DateTime? to)
        {
            if (!TryGetUserId(out var userId)) return Unauthorized();
            var res = await _slotService.GetFacilityCalendarRangeAsync(id, userId, from ?? default, to ?? default, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Lịch trống của mọi sân con trong cơ sở theo ngày (giờ Việt Nam, mặc định hôm nay) để người chơi chọn sân.
        /// Lọc môn bằng categoryId. Mỗi ca có isBookable = đặt được ngay
        /// </summary>
        [HttpGet("{id:guid}/availability")]
        public async Task<IActionResult> GetAvailability(Guid id, [FromQuery] DateTime? date, [FromQuery] Guid? categoryId)
        {
            var res = await _slotService.GetFacilityAvailabilityAsync(id, date ?? default, categoryId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Sinh ca cho nhiều sân con cùng lúc (courtIds bỏ trống = mọi sân con đang dùng). Tham số giống sinh ca 1 sân;
        /// Price bỏ trống = giá mặc định của từng sân con. Trả kết quả theo từng sân con
        /// </summary>
        [HttpPost("{id:guid}/slots/generate")]
        [Authorize(Roles = "Owner")]
        public async Task<IActionResult> GenerateSlots(Guid id, [FromBody] GenerateFacilitySlotsRequest request)
        {
            if (!TryGetUserId(out var ownerId)) return Unauthorized();
            var res = await _slotService.GenerateFacilitySlotsAsync(id, ownerId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Thao tác hàng loạt trên ca chưa bắt đầu: action = LOCK (khóa ca trống, vd nghỉ lễ / bảo trì),
        /// UNLOCK (mở lại ca đã khóa), SET_PRICE (đổi giá ca chưa đặt, vd giờ vàng / cuối tuần).
        /// Lọc theo courtIds (bỏ trống = mọi sân con), khoảng ngày, khung giờ, thứ. Ca đã có khách đặt luôn được giữ nguyên
        /// </summary>
        [HttpPut("{id:guid}/slots/bulk")]
        [Authorize(Roles = "Owner")]
        public async Task<IActionResult> BulkUpdateSlots(Guid id, [FromBody] BulkUpdateSlotsRequest request)
        {
            if (!TryGetUserId(out var ownerId)) return Unauthorized();
            var res = await _slotService.BulkUpdateSlotsAsync(id, ownerId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Xóa hàng loạt các ca chưa bắt đầu và chưa có người đặt (vd sinh nhầm). Bộ lọc giống bulk</summary>
        [HttpPost("{id:guid}/slots/bulk-delete")]
        [Authorize(Roles = "Owner")]
        public async Task<IActionResult> BulkDeleteSlots(Guid id, [FromBody] BulkSlotFilterRequest request)
        {
            if (!TryGetUserId(out var ownerId)) return Unauthorized();
            var res = await _slotService.BulkDeleteSlotsAsync(id, ownerId, request);
            return StatusCode(res.StatusCode, res);
        }

        private bool TryGetUserId(out Guid userId) =>
            Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out userId);
    }
}
