using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Controllers
{
    /// <summary>Điều hành giải đấu: kiểm tra lịch, sức chứa sân, tự điều phối sân, sự cố, hạt giống, livescore, trọng tài, báo cáo</summary>
    [Route("api/v1/tournaments")]
    [ApiController]
    public class TournamentOpsController : ControllerBase
    {
        private readonly ITournamentService _service;
        public TournamentOpsController(ITournamentService service) { _service = service; }

        /// <summary>
        /// Danh sách xung đột của lịch hiện tại, gọi lại sau mỗi lần sửa giờ. severity ERROR = phải sửa, WARNING = nên sửa.
        /// Trùng giờ / giờ nghỉ tính theo từng người trên mọi giải, kể cả thời gian di chuyển giữa 2 cơ sở
        /// </summary>
        [HttpGet("{id:guid}/schedule-conflicts")]
        [Authorize(Roles = "Owner,Player,Admin")]
        public async Task<IActionResult> GetScheduleConflicts(Guid id)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.GetScheduleConflictsAsync(userId, id, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Số trận cần đá so với giờ sân giải đang giữ (Ban tổ chức, chủ cơ sở, Admin lúc duyệt giải). Các tham số bỏ trống lấy theo giải
        /// </summary>
        [HttpGet("{id:guid}/capacity")]
        [Authorize(Roles = "Owner,Player,Admin")]
        public async Task<IActionResult> GetCapacity(Guid id, [FromQuery] int? competitors, [FromQuery] int? matchMinutes, [FromQuery] string? format)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.GetCapacityAsync(userId, id, competitors, matchMinutes, format, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Tính sức chứa ở màn tạo giải (chưa có giải): heldMinutes = tổng phút các ca sân đang chọn</summary>
        [HttpGet("capacity-estimate")]
        [AllowAnonymous]
        public IActionResult EstimateCapacity([FromQuery] int competitors, [FromQuery] int matchMinutes, [FromQuery] int heldMinutes, [FromQuery] string? format)
        {
            var res = _service.EstimateCapacity(competitors, matchMinutes, heldMinutes, format);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Bật / đổi / tắt tự điều phối sân: AUTO (tự gọi trận khi có sân trống) | SUGGEST (đề xuất, Ban tổ chức bấm gọi) | MANUAL (chỉ dùng bảng điều phối) | OFF</summary>
        [HttpPut("{id:guid}/auto-run")]
        [Authorize(Roles = "Owner,Player,Admin")]
        public async Task<IActionResult> SetAutoRun(Guid id, [FromBody] AutoRunRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.SetAutoRunAsync(userId, id, request.Mode, request.MatchMinutes, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Bảng điều phối: sân nào trống / đang có trận gì, hàng chờ và lý do chưa gọi được, giờ dự kiến từng trận, giờ xong giải</summary>
        [HttpGet("{id:guid}/auto-run")]
        [Authorize(Roles = "Owner,Player,Admin")]
        public async Task<IActionResult> GetAutoRunBoard(Guid id)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.GetAutoRunBoardAsync(userId, id, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Gọi 1 trận ra sân (bắt đầu sau CallLeadMinutes phút); courtId bỏ trống = hệ thống chọn sân trống</summary>
        [HttpPost("/api/v1/matches/{matchId:guid}/call")]
        [Authorize(Roles = "Owner,Player,Admin")]
        public async Task<IActionResult> CallMatch(Guid matchId, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CallMatchRequest? request = null)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.CallMatchAsync(userId, matchId, request?.CourtId, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Thu hồi lượt gọi của trận chưa bắt đầu, đưa trận về hàng chờ</summary>
        [HttpPost("/api/v1/matches/{matchId:guid}/uncall")]
        [Authorize(Roles = "Owner,Player,Admin")]
        public async Task<IActionResult> UncallMatch(Guid matchId, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] UncallMatchRequest? request = null)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.UncallMatchAsync(userId, matchId, request?.HoldMinutes, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Bấm bắt đầu trận (Ban tổ chức / trọng tài của trận)</summary>
        [HttpPost("/api/v1/matches/{matchId:guid}/start")]
        [Authorize]
        public async Task<IActionResult> StartMatch(Guid matchId)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.StartMatchAsync(userId, matchId, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Danh sách đấu thủ kèm Elo, câu lạc bộ để Ban tổ chức xếp hạt giống</summary>
        [HttpGet("{id:guid}/seeds")]
        [Authorize(Roles = "Owner,Player,Admin")]
        public async Task<IActionResult> GetSeeds(Guid id)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.GetSeedsAsync(userId, id, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Xếp hạt giống bằng tay trước khi sinh sơ đồ (thứ tự participantIds = hạt giống 1, 2, 3...); rỗng = bỏ xếp tay</summary>
        [HttpPut("{id:guid}/seeds")]
        [Authorize(Roles = "Owner,Player,Admin")]
        public async Task<IActionResult> SetSeeds(Guid id, [FromBody] SetSeedsRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.SetSeedsAsync(userId, id, request.ParticipantIds, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Biên bản bốc thăm công khai: trước khi bốc có mã cam kết, bốc xong có chuỗi bí mật để ai cũng tính lại được</summary>
        [HttpGet("{id:guid}/draw")]
        [AllowAnonymous]
        public async Task<IActionResult> GetDraw(Guid id)
        {
            var res = await _service.GetDrawAsync(id, Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var viewer) ? viewer : null);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Các trận đang đá / vừa gọi ra sân của các giải công khai, kèm tỉ số trực tiếp</summary>
        [HttpGet("live")]
        [AllowAnonymous]
        public async Task<IActionResult> GetLiveMatches([FromQuery] Guid? tournamentId)
        {
            var res = await _service.GetLiveMatchesAsync(tournamentId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Tỉ số trực tiếp của 1 trận</summary>
        [HttpGet("/api/v1/matches/{matchId:guid}/live")]
        [AllowAnonymous]
        public async Task<IActionResult> GetLiveScore(Guid matchId)
        {
            var res = await _service.GetLiveScoreAsync(matchId, Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var viewer) ? viewer : null);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Ghi 1 sự kiện trực tiếp (điểm, đổi giao cầu, hết hiệp, thẻ): Ban tổ chức / trọng tài của trận</summary>
        [HttpPost("/api/v1/matches/{matchId:guid}/live/events")]
        [Authorize]
        public async Task<IActionResult> AddLiveEvent(Guid matchId, [FromBody] LiveEventRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.AddLiveEventAsync(userId, matchId, request, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Hoàn tác lượt vừa bấm</summary>
        [HttpPost("/api/v1/matches/{matchId:guid}/live/undo")]
        [Authorize]
        public async Task<IActionResult> UndoLiveEvent(Guid matchId)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.UndoLiveEventAsync(userId, matchId, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Chốt trận theo tỉ số trực tiếp (kết quả như PUT /matches/{id}/score)</summary>
        [HttpPost("/api/v1/matches/{matchId:guid}/live/finish")]
        [Authorize]
        public async Task<IActionResult> FinishLive(Guid matchId, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] LiveFinishRequest? request = null)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.FinishLiveAsync(userId, matchId, request, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Sự cố đang mở của giải (tự phát hiện), kèm các nút xử lý nên hiện; includeResolved = xem cả sự cố đã xong</summary>
        [HttpGet("{id:guid}/incidents")]
        [Authorize(Roles = "Owner,Player,Admin")]
        public async Task<IActionResult> GetIncidents(Guid id, [FromQuery] bool includeResolved = false)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.GetIncidentsAsync(userId, id, includeResolved, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Ngưng dùng 1 sân cho giải và chuyển các trận chưa bắt đầu sang sân khác</summary>
        [HttpPost("{id:guid}/courts/{courtId:guid}/close")]
        [Authorize(Roles = "Owner,Player,Admin")]
        public async Task<IActionResult> CloseCourt(Guid id, Guid courtId)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.CloseCourtAsync(userId, id, courtId, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Dùng lại sân đã ngưng</summary>
        [HttpPost("{id:guid}/courts/{courtId:guid}/reopen")]
        [Authorize(Roles = "Owner,Player,Admin")]
        public async Task<IActionResult> ReopenCourt(Guid id, Guid courtId)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.ReopenCourtAsync(userId, id, courtId, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Sân bị trễ: lùi các trận chưa bắt đầu trên sân ra sau resumeAt</summary>
        [HttpPost("{id:guid}/courts/{courtId:guid}/shift")]
        [Authorize(Roles = "Owner,Player,Admin")]
        public async Task<IActionResult> ShiftCourt(Guid id, Guid courtId, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ShiftCourtRequest? request = null)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.ShiftCourtAsync(userId, id, courtId, request?.ResumeAt, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Các cơ sở phụ của giải (Ban tổ chức thấy cả yêu cầu đang chờ / bị từ chối, người khác chỉ thấy cơ sở đã đồng ý)</summary>
        [HttpGet("{id:guid}/facilities")]
        [AllowAnonymous]
        public async Task<IActionResult> GetFacilities(Guid id)
        {
            var res = await _service.GetFacilitiesAsync(id, Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var viewer) ? viewer : null, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Ban tổ chức xin thuê ca ở cơ sở khác cho giải đã duyệt: giữ ca và tiền thuê ngay, chờ chủ cơ sở đồng ý</summary>
        [HttpPost("{id:guid}/facilities")]
        [Authorize(Roles = "Owner,Player")]
        public async Task<IActionResult> RequestFacility(Guid id, [FromBody] RequestFacilityRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.RequestFacilityAsync(userId, id, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Hộp yêu cầu của chủ sân: các giải xin thuê sân ở cơ sở của tôi. status: PENDING | APPROVED | REJECTED | WITHDRAWN | EXPIRED</summary>
        [HttpGet("facility-requests")]
        [Authorize(Roles = "Owner")]
        public async Task<IActionResult> GetFacilityRequests([FromQuery] string? status)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.GetFacilityRequestsAsync(userId, status);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Chủ cơ sở đồng ý / từ chối (từ chối phải có note)</summary>
        [HttpPost("facility-requests/{requestId:guid}/respond")]
        [Authorize(Roles = "Owner")]
        public async Task<IActionResult> RespondFacility(Guid requestId, [FromBody] RespondFacilityRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.RespondFacilityAsync(userId, requestId, request.Approve, request.Note);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Ban tổ chức rút yêu cầu chưa được trả lời, hoàn 100% tiền thuê</summary>
        [HttpPost("facility-requests/{requestId:guid}/withdraw")]
        [Authorize(Roles = "Owner,Player")]
        public async Task<IActionResult> WithdrawFacility(Guid requestId)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.WithdrawFacilityAsync(userId, requestId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Trọng tài của trận và phiếu chấm của tôi</summary>
        [HttpGet("/api/v1/matches/{matchId:guid}/referees")]
        [Authorize(Roles = "Owner,Player,Admin")]
        public async Task<IActionResult> GetMatchReferees(Guid matchId)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.GetMatchRefereesAsync(userId, matchId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Người thi đấu chấm trọng tài của trận, gửi lại = sửa phiếu</summary>
        [HttpPost("/api/v1/matches/{matchId:guid}/referee-ratings")]
        [Authorize(Roles = "Owner,Player")]
        public async Task<IActionResult> RateReferee(Guid matchId, [FromBody] RateRefereeRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.RateRefereeAsync(userId, matchId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Thẻ thành tích của 1 vận động viên trong giải (chia sẻ được với giải công khai)</summary>
        [HttpGet("{id:guid}/athletes/{userId:guid}/card")]
        [AllowAnonymous]
        public async Task<IActionResult> GetAthleteCard(Guid id, Guid userId)
        {
            var res = await _service.GetAthleteCardAsync(id, userId, Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var viewer) ? viewer : null);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Báo cáo vận hành của giải cho Ban tổ chức; chủ cơ sở có giải mượn sân chỉ nhận phần của cơ sở mình</summary>
        [HttpGet("{id:guid}/report")]
        [Authorize(Roles = "Owner,Player,Admin")]
        public async Task<IActionResult> GetOperationsReport(Guid id)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.GetOperationsReportAsync(userId, id, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }
    }
}
