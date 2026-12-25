using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Controllers
{
    [Route("api/v1/tournaments")]
    [ApiController]
    public class TournamentController : ControllerBase
    {
        private readonly ITournamentService _service;
        private readonly ITournamentCourtService _courtService;
        public TournamentController(ITournamentService service, ITournamentCourtService courtService)
        {
            _service = service;
            _courtService = courtService;
        }

        /// <summary>
        /// Các ô nộp hồ sơ khi tạo giải (điều lệ, nhân sự, kế hoạch, hợp đồng thuê sân) kèm link tải file mẫu .docx.
        /// Người dùng tải mẫu, điền, xuất PDF rồi nộp vào đúng ô (POST /api/v1/uploads/documents → documents[] khi tạo / sửa giải)
        /// </summary>
        [HttpGet("document-templates")]
        [AllowAnonymous]
        public IActionResult GetDocumentTemplates() => Ok(new SEP490_SPORTNEXUS_BE.Services.ResponseModel.ApiResponse<object>
        {
            StatusCode = 200, Message = "Success",
            Data = SEP490_SPORTNEXUS_BE.Services.Helpers.TournamentDocuments.Definitions.Select(d => new SEP490_SPORTNEXUS_BE.Services.ResponseModel.TournamentDocumentTemplateResponse
            {
                Type = d.Type, Label = d.Label, Description = d.Description, Required = d.Required, RequiredNote = d.RequiredNote,
                TemplateUrl = $"/api/v1/tournaments/document-templates/{d.Type}/download", TemplateFileName = d.TemplateDownloadName,
                Accept = ".pdf", MaxSizeMb = SEP490_SPORTNEXUS_BE.Services.Helpers.TournamentDocuments.MaxSizeMb
            }).ToList()
        });

        /// <summary>Tải file mẫu .docx của 1 ô hồ sơ (type = RULES | STAFF_LIST | PLAN | CONTRACT)</summary>
        [HttpGet("document-templates/{type}/download")]
        [AllowAnonymous]
        public IActionResult DownloadDocumentTemplate(string type)
        {
            var def = SEP490_SPORTNEXUS_BE.Services.Helpers.TournamentDocuments.Find(type);
            var path = def == null ? null : System.IO.Path.Combine(AppContext.BaseDirectory, "Templates", "Tournament", def.TemplateFileName);
            if (path == null || !System.IO.File.Exists(path))
                return NotFound(new SEP490_SPORTNEXUS_BE.Services.ResponseModel.ApiResponse<object> { StatusCode = 404, Message = "Không tìm thấy file mẫu." });
            return PhysicalFile(path, "application/vnd.openxmlformats-officedocument.wordprocessingml.document", def!.TemplateDownloadName);
        }

        /// <summary>
        /// Cửa sổ chọn sân trong form tạo giải: sân con cùng môn của cơ sở và trạng thái trong ngày / buổi
        /// (session = MORNING | AFTERNOON | EVENING | FULL_DAY). Sân available = false thì hiện xám
        /// </summary>
        [HttpGet("court-availability")]
        [Authorize]
        public async Task<IActionResult> GetCourtAvailability([FromQuery] Guid facilityId, [FromQuery] Guid categoryId, [FromQuery] DateTime date, [FromQuery] string? session)
        {
            var res = await _service.GetCourtAvailabilityAsync(facilityId, categoryId, date, session);
            return StatusCode(res.StatusCode, res);
        }

        #region CourtOwner Endpoints

        /// <summary>
        /// Tạo giải đấu mới (1 giải 1 thể thức thi đấu, kèm cơ cấu giải thưởng)
        /// </summary>
        [HttpPost]
        [Authorize(Roles = "Owner,Player")]
        public async Task<IActionResult> CreateTournament([FromBody] CreateTournamentRequest request)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid ownerId))
                return Unauthorized();

            var res = await _service.CreateTournamentAsync(ownerId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Lấy danh sách các giải đấu do CourtOwner đang đăng nhập tổ chức
        /// </summary>
        /// <summary>
        /// Giữ khung giờ sân cho giải (vd Sân 1, 8:00 - 10:00 ngày 20/10): các ca trong khung chuyển Reserved, khách không đặt được.
        /// Không cần xếp từng trận vào ca: chủ sân cho người chơi vào sân và nhập điểm. Ca đã có khách đặt được trả về trong conflicts.
        /// Nhập tỷ số chung kết thì các ca chưa dùng tự trả lại. Admin giữ các ca Ban tổ chức đã thỏa thuận với chủ sân trước khi duyệt giải
        /// </summary>
        [HttpPost("{id:guid}/court-blocks")]
        [Authorize(Roles = "Owner,Admin")]
        public async Task<IActionResult> BlockCourts(Guid id, [FromBody] TournamentCourtBlockRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out Guid userId)) return Unauthorized();
            var res = await _courtService.BlockAsync(userId, id, request, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Bỏ giữ khung giờ sân của giải (trả ca cho khách đặt). Bỏ trống bộ lọc = mọi ca chưa tới giờ đang giữ cho giải.
        /// Ca đã xếp cho trận chưa đá vẫn giữ cho trận đó
        /// </summary>
        [HttpPost("{id:guid}/court-blocks/release")]
        [Authorize(Roles = "Owner,Admin")]
        public async Task<IActionResult> ReleaseCourts(Guid id, [FromBody] TournamentCourtReleaseRequest? request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out Guid userId)) return Unauthorized();
            var res = await _courtService.ReleaseAsync(userId, id, request ?? new TournamentCourtReleaseRequest(), User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Lịch sân của giải: các khung giờ đã giữ (gộp theo sân con) và các trận đã xếp sân</summary>
        [HttpGet("{id:guid}/court-schedule")]
        public async Task<IActionResult> GetCourtSchedule(Guid id)
        {
            var res = await _courtService.GetScheduleAsync(id);
            return StatusCode(res.StatusCode, res);
        }

        [HttpGet("my-tournaments")]
        [Authorize(Roles = "Owner,Player")]
        public async Task<IActionResult> GetMyTournaments([FromQuery] string? scope = null)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid ownerId))
                return Unauthorized();

            // scope=facility: giải người khác tổ chức tại cơ sở của tôi (chủ sân); mặc định: giải tôi tổ chức
            var res = await _service.GetMyTournamentsAsync(ownerId, string.Equals(scope, "facility", StringComparison.OrdinalIgnoreCase));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Lấy danh sách giải đấu theo cơ sở thể thao
        /// </summary>
        [HttpGet("/api/v1/facilities/{facilityId:guid}/tournaments")]
        public async Task<IActionResult> GetTournamentsByFacility(Guid facilityId)
        {
            var res = await _service.GetTournamentsAsync(facilityId: facilityId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Bốc thăm ghép cặp ngẫu nhiên cho bảng đấu RANDOM_DOUBLES
        /// </summary>
        [HttpPost("{id:guid}/execute-random-pairing")]
        [Authorize(Roles = "Owner,Player")]
        public async Task<IActionResult> ExecutePairing(Guid id)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid ownerId))
                return Unauthorized();

            var res = await _service.ExecuteRandomPairingAsync(id, ownerId, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Chốt danh sách VĐV, sinh sơ đồ thi đấu và chuyển giải sang IN_PROGRESS.
        /// format: KNOCKOUT (loại trực tiếp, có miễn đấu) | ROUND_ROBIN (vòng tròn, 3-8 đấu thủ) | GROUP_KNOCKOUT (vòng bảng → loại trực tiếp, từ 6).
        /// Bỏ trống: tới 8 đấu thủ dùng KNOCKOUT, từ 9 dùng GROUP_KNOCKOUT. Ao làng bốc thăm ngẫu nhiên, bán chuyên / chuyên nghiệp xếp hạt giống theo Elo
        /// seeding: RANDOM | ELO | MANUAL (theo PUT /tournaments/{id}/seeds); bỏ trống = MANUAL nếu đã xếp tay, không thì theo cấp giải
        /// </summary>
        [HttpPost("{id:guid}/generate-bracket")]
        [Authorize(Roles = "Owner,Player")]
        public async Task<IActionResult> GenerateBracket(Guid id, [FromQuery] string? format, [FromQuery] string? seeding = null)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid ownerId))
                return Unauthorized();

            var res = await _service.GenerateBracketAsync(id, ownerId, User.IsInRole("Admin"), format, seeding);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Giải nội bộ (purpose = INTERNAL): Ban tổ chức mời VĐV (userId / phone) hoặc Đội (teamId) vào bảng đấu.
        /// Không còn thêm thẳng: người được mời chấp nhận mới được đăng ký (kiểm tra và lệ phí như tự đăng ký). Giống POST {id}/invitations
        /// </summary>
        [HttpPost("{id:guid}/participants")]
        [Authorize(Roles = "Owner,Player")]
        public async Task<IActionResult> AddParticipant(Guid id, [FromBody] AddTournamentParticipantRequest request)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid ownerId))
                return Unauthorized();

            var res = await _service.AddParticipantAsync(ownerId, id, request, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Giải nội bộ: Ban tổ chức mời VĐV (userId / phone) hoặc Đội (teamId) vào bảng đấu</summary>
        [HttpPost("{id:guid}/invitations")]
        [Authorize(Roles = "Owner,Player")]
        public async Task<IActionResult> Invite(Guid id, [FromBody] AddTournamentParticipantRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out Guid userId)) return Unauthorized();
            var res = await _service.InviteAsync(userId, id, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Ban tổ chức xem lời mời của 1 bảng đấu</summary>
        [HttpGet("{id:guid}/invitations")]
        [Authorize(Roles = "Owner,Player")]
        public async Task<IActionResult> GetInvitations(Guid id)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out Guid userId)) return Unauthorized();
            var res = await _service.GetInvitationsAsync(userId, id);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Ban tổ chức thu hồi lời mời đang chờ</summary>
        [HttpDelete("invitations/{invitationId:guid}")]
        [Authorize(Roles = "Owner,Player")]
        public async Task<IActionResult> CancelInvitation(Guid invitationId)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out Guid userId)) return Unauthorized();
            var res = await _service.CancelInvitationAsync(userId, invitationId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Lời mời giải đấu tôi nhận được. status: PENDING | ACCEPTED | DECLINED | CANCELLED</summary>
        [HttpGet("my-invitations")]
        [Authorize]
        public async Task<IActionResult> GetMyInvitations([FromQuery] string? status)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out Guid userId)) return Unauthorized();
            var res = await _service.GetMyInvitationsAsync(userId, status);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Chấp nhận (đăng ký + giữ lệ phí như tự đăng ký) hoặc từ chối lời mời</summary>
        [HttpPost("invitations/{invitationId:guid}/respond")]
        [Authorize]
        public async Task<IActionResult> RespondInvitation(Guid invitationId, [FromBody] RespondTournamentInvitationRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out Guid userId)) return Unauthorized();
            var res = await _service.RespondInvitationAsync(userId, invitationId, request?.Accept ?? false);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Ban tổ chức / Chủ sân xóa VĐV hoặc Đội khỏi danh sách bảng đấu (khi giải còn OPEN).
        /// Bắt buộc lý do (body { reason } hoặc ?reason=); hoàn 100% lệ phí về đúng ví đã trả và báo người bị xóa
        /// </summary>
        [HttpDelete("{id:guid}/participants/{participantId:guid}")]
        [Authorize(Roles = "Owner,Player")]
        public async Task<IActionResult> RemoveParticipant(Guid id, Guid participantId,
            [FromBody(EmptyBodyBehavior = Microsoft.AspNetCore.Mvc.ModelBinding.EmptyBodyBehavior.Allow)] ReasonRequest? body, [FromQuery] string? reason)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid ownerId))
                return Unauthorized();

            var res = await _service.RemoveParticipantAsync(ownerId, id, participantId, body?.Reason ?? reason, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Điểm danh VĐV / Đội cho 1 trận (quét mã QR của trận TM-..., hoặc nhập participantId + matchId). Được gọi: Ban tổ chức, Admin, nhân sự điểm danh (CHECKIN) của giải
        /// </summary>
        [HttpPost("{id:guid}/check-in")]
        [Authorize(Roles = "Owner,Player,Admin")]
        public async Task<IActionResult> CheckInParticipant(Guid id, [FromBody] CheckInTournamentRequest request)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid ownerId))
                return Unauthorized();

            var res = await _service.CheckInParticipantAsync(ownerId, id, request, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Kiểm tra mã trước khi điểm danh (cùng body với check-in, không ghi gì). Được gọi: Ban tổ chức, Admin, nhân sự điểm danh (CHECKIN).
        /// Nhận ra vé: 200 kèm chủ vé (fullName, avatarUrl để đối chiếu), trận sẽ điểm danh (matchId, roundName, startTime, courtName) và canCheckIn / reason
        /// </summary>
        [HttpPost("{id:guid}/check-in/preview")]
        [Authorize(Roles = "Owner,Player,Admin")]
        public async Task<IActionResult> PreviewCheckInParticipant(Guid id, [FromBody] CheckInTournamentRequest request)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid userId))
                return Unauthorized();

            var res = await _service.PreviewCheckInParticipantAsync(userId, id, request, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        #endregion

        #region General & Player Endpoints

        /// <summary>
        /// Lấy danh sách giải đấu công khai (hỗ trợ lọc theo facilityId, categoryId, status)
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> GetTournaments(
            [FromQuery] Guid? facilityId,
            [FromQuery] Guid? categoryId,
            [FromQuery] string? status)
        {
            var res = await _service.GetTournamentsAsync(facilityId, categoryId, status);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Tìm giải đấu công khai: keyword (tên giải / tên bảng), facilityId, categoryId, status, registrationOpen=true,
        /// sortBy = upcoming (sắp diễn ra) | deadline (sắp hết hạn đăng ký) | newest. Có phân trang (page, pageSize)
        /// </summary>
        [HttpGet("search")]
        public async Task<IActionResult> SearchTournaments([FromQuery] TournamentSearchRequest request)
        {
            var res = await _service.SearchTournamentsAsync(request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Lịch thi đấu của tôi (cá nhân / đội), sắp theo giờ thi đấu; lọc from / to theo ngày (giờ Việt Nam)
        /// </summary>
        [HttpGet("my-matches")]
        [Authorize]
        public async Task<IActionResult> GetMyMatches([FromQuery] DateTime? from, [FromQuery] DateTime? to)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out Guid userId)) return Unauthorized();
            var res = await _service.GetMyMatchesAsync(userId, from, to);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Chủ sân / Admin sửa thông tin chung của giải (tên, ngày thi đấu, hạn đăng ký, ảnh, điều lệ, lệ phí)
        /// </summary>
        [HttpPut("{id:guid}")]
        [Authorize(Roles = "Owner,Player")]
        public async Task<IActionResult> UpdateTournamentInfo(Guid id, [FromBody] UpdateTournamentInfoRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out Guid userId)) return Unauthorized();
            var res = await _service.UpdateTournamentInfoAsync(userId, id, request, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Lấy danh sách các giải đấu mà Player đang đăng nhập đã đăng ký tham gia
        /// </summary>
        [HttpGet("my-registrations")]
        [Authorize]
        public async Task<IActionResult> GetMyRegistrations()
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid userId))
                return Unauthorized();

            var res = await _service.GetMyRegistrationsAsync(userId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Xem chi tiết giải đấu
        /// </summary>
        [HttpGet("{id:guid}")]
        public async Task<IActionResult> GetTournamentDetail(Guid id)
        {
            Guid? viewerId = Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var uid) ? uid : null;
            var res = await _service.GetTournamentDetailAsync(id, viewerId, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Xem danh sách VĐV đã đăng ký tham gia giải đấu
        /// </summary>
        [HttpGet("{id:guid}/participants")]
        public async Task<IActionResult> GetParticipants(Guid id)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            Guid? currentUserId = Guid.TryParse(userIdStr, out Guid uid) ? uid : null;

            var res = await _service.GetTournamentParticipantsAsync(id, currentUserId, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Lấy mã QR vé tham dự của VĐV để quét điểm danh tại cơ sở thi đấu
        /// </summary>
        [HttpGet("{id:guid}/qr-ticket")]
        [Authorize]
        public async Task<IActionResult> GetQrTicket(Guid id)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid userId))
                return Unauthorized();

            var res = await _service.GetQrTicketAsync(userId, id);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Đăng ký tham gia bảng đấu (khấu trừ lệ phí và đóng băng vào ví)
        /// </summary>
        [HttpPost("{id:guid}/join")]
        [Authorize]
        public async Task<IActionResult> JoinTournament(Guid id, [FromQuery] Guid? teamId)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid userId))
                return Unauthorized();

            var res = await _service.RegisterTournamentAsync(userId, id, teamId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Ban tổ chức rút yêu cầu tổ chức giải đang chờ Admin duyệt: trả các ca đang giữ, hoàn 100% tiền thuê sân</summary>
        [HttpPost("{id:guid}/withdraw-request")]
        [Authorize(Roles = "Owner,Player")]
        public async Task<IActionResult> WithdrawRequest(Guid id)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.WithdrawRequestAsync(userId, id);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Hủy đăng ký / Rút lui khỏi giải đấu và hoàn lại lệ phí về ví (khi giải còn OPEN)
        /// </summary>
        [HttpPost("{id:guid}/cancel")]
        [Authorize]
        public async Task<IActionResult> CancelRegistration(Guid id)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid userId))
                return Unauthorized();

            var res = await _service.CancelRegistrationAsync(userId, id);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Chủ sân / Admin hủy giải: hoàn lệ phí, trả quỹ thưởng chưa dùng, trả ca sân, thông báo người tham gia
        /// </summary>
        [HttpPatch("{id:guid}/cancel-tournament")]
        [Authorize(Roles = "Owner,Player,Admin")]
        public async Task<IActionResult> CancelTournament(Guid id, [FromBody] ReasonRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out Guid userId)) return Unauthorized();
            var res = await _service.CancelTournamentAsync(userId, id, request?.Reason, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Xóa giải khi chưa có ai đăng ký hoặc giải đã bị hủy
        /// </summary>
        [HttpDelete("{id:guid}")]
        [Authorize(Roles = "Owner,Player")]
        public async Task<IActionResult> DeleteTournament(Guid id)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out Guid userId)) return Unauthorized();
            var res = await _service.DeleteTournamentAsync(userId, id, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Xem sơ đồ nhánh đấu trực tiếp
        /// </summary>
        /// <summary>Thêm nhân sự giải (trọng tài / người nhập điểm / khác). Có accountId thì người đó nhập được tỉ số tới khi giải kết thúc</summary>
        [HttpPost("{id:guid}/staff")]
        [Authorize(Roles = "Owner,Player")]
        public async Task<IActionResult> AddStaff(Guid id, [FromBody] AddTournamentStaffRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.AddStaffAsync(userId, id, request, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        [HttpGet("{id:guid}/staff")]
        [Authorize(Roles = "Owner,Player,Admin")]
        public async Task<IActionResult> GetStaff(Guid id)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.GetStaffAsync(userId, id, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Sửa thông tin 1 nhân sự giải (body giống thêm nhân sự, ghi đè toàn bộ)</summary>
        [HttpPut("{id:guid}/staff/{staffId:guid}")]
        [Authorize(Roles = "Owner,Player")]
        public async Task<IActionResult> UpdateStaff(Guid id, Guid staffId, [FromBody] AddTournamentStaffRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.UpdateStaffAsync(userId, id, staffId, request, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        [HttpDelete("{id:guid}/staff/{staffId:guid}")]
        [Authorize(Roles = "Owner,Player")]
        public async Task<IActionResult> RemoveStaff(Guid id, Guid staffId)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.RemoveStaffAsync(userId, id, staffId, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Bảng đấu hết hạn đăng ký mà thiếu người: Ban tổ chức chọn trong 24 giờ.
        /// decision: CANCEL (hủy, hoàn 100%) | EXTEND (gia hạn tới newDeadline) | CONTINUE (vẫn thi đấu, cần ≥ 2)
        /// </summary>
        [HttpPost("{id:guid}/registration-decision")]
        [Authorize(Roles = "Owner,Player")]
        public async Task<IActionResult> DecideRegistration(Guid id, [FromBody] RegistrationDecisionRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.DecideRegistrationAsync(userId, id, request, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Xếp lịch tự động các trận chưa có ca của bảng đấu vào sân của giải, đề xuất trọng tài; BTC sửa lại được.
        /// Body (không bắt buộc): matchMinutes = thời lượng mỗi trận, xếp liên tiếp theo phút trong phần sân đã giữ (bỏ trống = mỗi trận 1 ca);
        /// startFrom = chỉ xếp từ giờ này trở đi; minRestMinutes = nghỉ tối thiểu của mỗi người giữa 2 trận ở mọi giải;
        /// includeLaterRounds = xếp luôn giờ dự kiến cho các vòng sau chưa biết đấu thủ
        /// </summary>
        [HttpPost("{id:guid}/auto-schedule")]
        [Authorize(Roles = "Owner,Player")]
        public async Task<IActionResult> AutoSchedule(Guid id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] AutoScheduleRequest? request = null)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.AutoScheduleAsync(userId, id, User.IsInRole("Admin"), request?.MatchMinutes, request?.StartFrom, request?.BreakMinutes,
                request?.MinRestMinutes, request?.IncludeLaterRounds ?? false);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Trận tôi được nhập tỉ số với tư cách trọng tài / người nhập điểm (nhân sự có tài khoản của giải chưa kết thúc).
        /// Dùng làm lối tắt vào trang nhập điểm; isAssignedOfficial = được phân công trọng tài đúng trận đó
        /// </summary>
        [HttpGet("my-staff-matches")]
        [Authorize]
        public async Task<IActionResult> GetMyStaffMatches()
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.GetMyStaffMatchesAsync(userId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Ban tổ chức / Admin xem khiếu nại kết quả trận của giải. status: OPEN (mặc định, đang mở) | ALL</summary>
        [HttpGet("{id:guid}/match-complaints")]
        [Authorize(Roles = "Owner,Player,Admin")]
        public async Task<IActionResult> GetMatchComplaints(Guid id, [FromQuery] string? status)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.GetMatchComplaintsAsync(userId, id, status, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Ban tổ chức / Admin đóng khiếu nại kết quả trận. action: KEEP_SCORE (giữ tỉ số) | UPDATE_SCORE (sửa theo score, như PUT /matches/{id}/score).
        /// Đóng xong, Elo được tính khi hết hạn khiếu nại (mặc định 15 phút) và không còn khiếu nại đang mở
        /// </summary>
        [HttpPost("/api/v1/match-complaints/{complaintId:guid}/resolve")]
        [Authorize(Roles = "Owner,Player,Admin")]
        public async Task<IActionResult> ResolveMatchComplaint(Guid complaintId, [FromBody] ResolveMatchComplaintRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.ResolveMatchComplaintAsync(userId, complaintId, request, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Bảng xếp hạng vòng bảng / vòng tròn (điểm, thắng, thua, hiệu số, ghi được)</summary>
        [HttpGet("{id:guid}/standings")]
        public async Task<IActionResult> GetStandings(Guid id)
        {
            var res = await _service.GetStandingsAsync(id);
            return StatusCode(res.StatusCode, res);
        }

        [HttpGet("{id:guid}/bracket")]
        public async Task<IActionResult> GetBracket(Guid id)
        {
            var res = await _service.GetBracketAsync(id);
            return StatusCode(res.StatusCode, res);
        }

        #endregion
    }

    [Route("api/v1/matches")]
    [ApiController]
    public class MatchController : ControllerBase
    {
        private readonly ITournamentService _service;
        public MatchController(ITournamentService service)
        {
            _service = service;
        }

        /// <summary>
        /// Xem chi tiết trận đấu (đối thủ, tỉ số các hiệp, sân đấu, người chiến thắng)
        /// </summary>
        [HttpGet("{matchId:guid}")]
        public async Task<IActionResult> GetMatchDetail(Guid matchId)
        {
            Guid? viewerId = Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var vid) ? vid : null;
            var res = await _service.GetMatchDetailAsync(matchId, viewerId, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Nhập điểm trận đấu và tự động tiến đội thắng lên vòng tiếp theo. Được ghi điểm: Ban tổ chức, Admin, trọng tài được phân công đúng trận (người khác 403)
        /// Hỗ trợ cả Request Body (nhiều hiệp/sets) hoặc Query Params (1 hiệp)
        /// Áp dụng bộ thẩm định luật điểm cho từng môn (Cầu lông max 30 theo BWF, Pickleball, Bóng bàn, Tennis,...)
        /// </summary>
        [HttpPut("{matchId:guid}/score")]
        [Authorize(Roles = "Owner,Player,Admin")]
        public async Task<IActionResult> UpdateScore(
            Guid matchId,
            [FromBody] UpdateMatchScoreRequest? body,
            [FromQuery] int? scoreP1,
            [FromQuery] int? scoreP2,
            [FromQuery] Guid? winnerId)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid ownerId))
                return Unauthorized();

            var request = body ?? new UpdateMatchScoreRequest();
            if (scoreP1.HasValue) request.ScoreP1 = scoreP1.Value;
            if (scoreP2.HasValue) request.ScoreP2 = scoreP2.Value;
            if (winnerId.HasValue) request.WinnerId = winnerId.Value;

            var res = await _service.UpdateScoreAndAdvanceAsync(ownerId, matchId, request, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Trận không có trọng tài: đấu thủ / đội trưởng tự báo tỉ số (body như PUT score, chỉ kết quả NORMAL). Cả 2 bên phải đã điểm danh trận.
        /// Đối thủ chưa báo: trận sang PENDING_CONFIRM, quá hạn (mặc định 5 phút) thì tự chốt. Đối thủ đã báo trùng: chốt luôn; khác: chờ Ban tổ chức
        /// </summary>
        [HttpPost("{matchId:guid}/score-report")]
        [Authorize(Roles = "Owner,Player")]
        public async Task<IActionResult> ReportScore(Guid matchId, [FromBody] UpdateMatchScoreRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.ReportScoreAsync(userId, matchId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Xác nhận tỉ số đối thủ đã báo: chốt kết quả trận</summary>
        [HttpPost("{matchId:guid}/score-report/confirm")]
        [Authorize(Roles = "Owner,Player")]
        public async Task<IActionResult> ConfirmScoreReport(Guid matchId)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.ConfirmScoreReportAsync(userId, matchId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Phản đối tỉ số đối thủ đã báo (bắt buộc lý do): Ban tổ chức nhập tỉ số để chốt</summary>
        [HttpPost("{matchId:guid}/score-report/dispute")]
        [Authorize(Roles = "Owner,Player")]
        public async Task<IActionResult> DisputeScoreReport(Guid matchId, [FromBody] DisputeScoreRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.DisputeScoreReportAsync(userId, matchId, request.Reason);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Phân sân đấu và khung giờ cho trận đấu (CourtSlot)
        /// </summary>
        /// <summary>Phân công trọng tài (nhân sự vai trò REFEREE của giải) cho trận; không trùng giờ trận khác</summary>
        [HttpPut("{matchId:guid}/officials")]
        [Authorize(Roles = "Owner,Player")]
        public async Task<IActionResult> SetOfficials(Guid matchId, [FromBody] SetMatchOfficialsRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.SetMatchOfficialsAsync(userId, matchId, request, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        [HttpPut("{matchId:guid}/assign-court")]
        [Authorize(Roles = "Owner,Player")]
        public async Task<IActionResult> AssignCourt(Guid matchId, [FromBody] AssignMatchCourtRequest request)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid ownerId))
                return Unauthorized();

            // Gửi giờ bắt đầu / kết thúc: Ban tổ chức tự đặt giờ trận trên sân con (courtId) trong phần sân đã giữ
            if (request.StartTime.HasValue || request.EndTime.HasValue)
            {
                if (!request.CourtId.HasValue || !request.StartTime.HasValue || !request.EndTime.HasValue)
                    return BadRequest(new ApiResponse<object?> { StatusCode = 400, Message = "Tự đặt giờ trận cần đủ courtId, startTime và endTime." });
                var timed = await _service.ScheduleMatchTimeAsync(ownerId, matchId, request.CourtId.Value, request.StartTime.Value, request.EndTime.Value, User.IsInRole("Admin"));
                return StatusCode(timed.StatusCode, timed);
            }
            if (!request.CourtSlotId.HasValue)
                return BadRequest(new ApiResponse<object?> { StatusCode = 400, Message = "Vui lòng chọn ca sân (courtSlotId) hoặc tự đặt giờ (courtId, startTime, endTime)." });
            var res = await _service.AssignMatchCourtAsync(ownerId, matchId, request.CourtSlotId.Value, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Ban tổ chức sửa giờ 1 trận đã xếp (sau khi tự xếp lịch): gửi startTime mới; endTime bỏ trống = giữ thời lượng cũ,
        /// courtId bỏ trống = giữ sân cũ. Giờ mới phải nằm trong phần sân giải đã giữ / BTC đã đặt, không trùng trận khác trên sân,
        /// đấu thủ và trọng tài không bị trùng giờ
        /// </summary>
        [HttpPut("{matchId:guid}/schedule")]
        [Authorize(Roles = "Owner,Player")]
        public async Task<IActionResult> Reschedule(Guid matchId, [FromBody] RescheduleMatchRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.RescheduleMatchAsync(userId, matchId, request.StartTime, request.EndTime, request.CourtId, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }
    }
}