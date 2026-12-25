using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.RequestModel
{
    public class CreateTournamentRequest
    {
        public Guid FacilityId { get; set; }
        public Guid CategoryId { get; set; }
        public string Name { get; set; } = null!;
        /// <summary>Ngày giờ bắt đầu thi đấu (nên truyền; bắt buộc nếu truyền endDate / registrationDeadline)</summary>
        public DateTimeOffset? StartDate { get; set; }
        /// <summary>Ngày giờ kết thúc (không trước startDate). Bỏ trống = bằng startDate</summary>
        public DateTimeOffset? EndDate { get; set; }
        /// <summary>Hạn chót đăng ký (không sau startDate). Bỏ trống = Tournament:RegistrationLeadMinutes (mặc định 48 giờ) trước startDate</summary>
        public DateTimeOffset? RegistrationDeadline { get; set; }
        /// <summary>Ảnh bìa (link http/https)</summary>
        public string? ImageUrl { get; set; }
        /// <summary>Điều lệ riêng của giải (tối đa 8000 ký tự)</summary>
        public string? Rules { get; set; }
        /// <summary>Cách cũ cho 1 file điều lệ / nhân sự (link từ POST /api/v1/uploads/documents): được gộp vào đầu rulesFileUrls</summary>
        public string? RulesFileUrl { get; set; }
        /// <summary>Các file điều lệ / nhân sự (PDF / ảnh, tối đa 10): urls trả về từ POST /api/v1/uploads/documents</summary>
        public List<string>? RulesFileUrls { get; set; }
        /// <summary>Hợp đồng thuê sân đã ký với chủ sân (PDF / ảnh, link từ POST /api/v1/uploads/documents). Bắt buộc khi người tạo không phải chủ sân của cơ sở</summary>
        public string? ContractFileUrl { get; set; }
        /// <summary>
        /// Hồ sơ theo từng ô (mỗi ô 1 file PDF, điền theo mẫu GET /api/v1/tournaments/document-templates): RULES (bắt buộc), STAFF_LIST, PLAN, CONTRACT.
        /// Gửi trường này thì BE bỏ qua rulesFileUrl / rulesFileUrls / contractFileUrl (tự điền lại từ RULES / CONTRACT)
        /// </summary>
        public List<TournamentDocumentRequest>? Documents { get; set; }
        /// <summary>Thể thức cố định của giải: KNOCKOUT | ROUND_ROBIN | GROUP_KNOCKOUT. Bỏ trống = chọn khi sinh sơ đồ</summary>
        public string? DefaultBracketFormat { get; set; }
        /// <summary>Lịch sân yêu cầu cho từng ngày thi đấu (trong khoảng startDate - endDate)</summary>
        public List<RequestedScheduleItem>? RequestedSchedule { get; set; }
        /// <summary>AMATEUR (mặc định, ao làng: không xét Elo) | SEMI_PRO (mặc định Elo ≥ 1200, ≥ 3 trận giải) | PRO (mặc định Elo ≥ 1500, ≥ 10 trận giải)</summary>
        public string? Tier { get; set; }
        /// <summary>EXCHANGE (giao lưu, mặc định) | COMMERCIAL (thương mại) | DEVELOPMENT (phát triển chuyên môn, phải từ SEMI_PRO)</summary>
        public string? Purpose { get; set; }
        /// <summary>Ghi đè điều kiện Elo mặc định của cấp độ (không áp dụng cho AMATEUR)</summary>
        public int? MinRating { get; set; }
        public int? MaxRating { get; set; }
        public int? MinRatedMatches { get; set; }
        /// <summary>SINGLES (đơn) | PREMADE_TEAMS (đội / đôi cố định) | RANDOM_DOUBLES (đôi bốc thăm)</summary>
        public TournamentCategoryType CategoryType { get; set; }
        public int MaxParticipants { get; set; }
        /// <summary>Số đấu thủ / đội tối thiểu để thi đấu (mặc định 2, không quá MaxParticipants)</summary>
        public int? MinParticipants { get; set; }
        public decimal EntryFee { get; set; }
        public List<PrizeDto> Prizes { get; set; } = new List<PrizeDto>();
        /// <summary>Chỉ dùng cho giải đấu đội (categoryType = 1): số thành viên tối thiểu / tối đa mỗi đội. Bỏ trống = theo cấu hình môn</summary>
        public int? MinTeamSize { get; set; }
        public int? MaxTeamSize { get; set; }
        /// <summary>
        /// Thể thức thi đấu do Admin cấu hình cho môn (GET /api/v1/master-data/sports/{id}/formats). Bỏ trống = thể thức mặc định của môn
        /// phù hợp loại giải (đơn / đôi / số người mỗi đội); môn chưa có thể thức thì dùng luật tính điểm mặc định
        /// </summary>
        public Guid? SportFormatId { get; set; }
        /// <summary>
        /// Nhân sự giải nhập ngay trong form (cùng dạng POST /tournaments/{id}/staff). Nhân sự điểm danh (role CHECKIN) bắt buộc có tài khoản,
        /// tối đa số sân × 2 (số sân nhiều nhất trong 1 buổi của requestedSchedule; không có lịch sân thì số sân con cùng môn của cơ sở)
        /// </summary>
        public List<AddTournamentStaffRequest>? Staffs { get; set; }
    }

    /// <summary>Chủ sân sửa thông tin chung của giải. Trường bỏ trống = giữ nguyên</summary>
    public class UpdateTournamentInfoRequest
    {
        public string? Name { get; set; }
        /// <summary>Chỉ sửa được ngày khi giải còn đang mở đăng ký</summary>
        public DateTimeOffset? StartDate { get; set; }
        public DateTimeOffset? EndDate { get; set; }
        /// <summary>Chỉ được rút ngắn: không muộn hơn hạn đăng ký hiện tại</summary>
        public DateTimeOffset? RegistrationDeadline { get; set; }
        /// <summary>Chuỗi rỗng = xóa ảnh</summary>
        public string? ImageUrl { get; set; }
        /// <summary>Chuỗi rỗng = xóa điều lệ riêng. Khóa sau khi giải đã sinh sơ đồ</summary>
        public string? Rules { get; set; }
        /// <summary>Cách cũ cho 1 file: thay toàn bộ file điều lệ bằng file này, chuỗi rỗng = xóa hết. Khóa sau khi giải đã sinh sơ đồ</summary>
        public string? RulesFileUrl { get; set; }
        /// <summary>Thay toàn bộ danh sách file điều lệ (tối đa 10), mảng rỗng = xóa hết. Gửi kèm rulesFileUrl thì file đó được gộp vào đầu. Khóa sau khi giải đã sinh sơ đồ</summary>
        public List<string>? RulesFileUrls { get; set; }
        /// <summary>Thay file hợp đồng thuê sân: chỉ khi giải đang chờ Admin duyệt (vd Admin yêu cầu bổ sung). Ban tổ chức không phải chủ sân không được xóa</summary>
        public string? ContractFileUrl { get; set; }
        /// <summary>Lệ phí: không được đổi sau khi tạo giải (gửi đúng lệ phí hiện tại thì bỏ qua, khác thì 400)</summary>
        public decimal? EntryFee { get; set; }
        /// <summary>
        /// Thay toàn bộ hồ sơ theo ô (null = giữ nguyên). Phải có RULES. Đổi điều lệ / kế hoạch / nhân sự khóa sau khi giải đã sinh sơ đồ;
        /// đổi hợp đồng thuê sân chỉ khi giải đang chờ Admin duyệt. Gửi trường này thì BE bỏ qua rulesFileUrl / rulesFileUrls / contractFileUrl
        /// </summary>
        public List<TournamentDocumentRequest>? Documents { get; set; }
    }

    /// <summary>Một ô hồ sơ giải: type = RULES | STAFF_LIST | PLAN | CONTRACT; url + fileName lấy từ POST /api/v1/uploads/documents</summary>
    public class TournamentDocumentRequest
    {
        public string Type { get; set; } = null!;
        public string Url { get; set; } = null!;
        /// <summary>Tên file gốc người dùng chọn (vd "Dieu_le_giai_cau_long.pdf"), phải là .pdf. Bỏ trống = lấy theo link</summary>
        public string? FileName { get; set; }
    }

    public class TournamentSearchRequest
    {
        /// <summary>Tìm theo tên giải</summary>
        public string? Keyword { get; set; }
        public Guid? FacilityId { get; set; }
        public Guid? CategoryId { get; set; }
        /// <summary>OPEN | IN_PROGRESS | FINISHED | CANCELLED ...</summary>
        public string? Status { get; set; }
        /// <summary>true = chỉ giải còn hạn đăng ký</summary>
        public bool? RegistrationOpen { get; set; }
        /// <summary>upcoming (sắp diễn ra trước) | deadline (sắp hết hạn đăng ký) | newest (mặc định)</summary>
        public string? SortBy { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 10;
    }

    /// <summary>1 ngày thi đấu Ban tổ chức yêu cầu sân</summary>
    public class RequestedScheduleItem
    {
        /// <summary>Ngày thi đấu (giờ Việt Nam), trong khoảng ngày bắt đầu - kết thúc của giải</summary>
        public DateTime Date { get; set; }
        /// <summary>MORNING (06:00-12:00) | AFTERNOON (12:00-18:00) | EVENING (18:00-22:00) | FULL_DAY (06:00-22:00)</summary>
        public string Session { get; set; } = null!;
        /// <summary>Số sân con cần trong ngày (không quá số sân con cùng môn đang hoạt động của cơ sở)</summary>
        public int CourtCount { get; set; }
        /// <summary>
        /// Các ca cụ thể (CourtSlot.Id) Ban tổ chức chọn trong ngày / buổi này; phải đang trống. Có chọn thì CourtCount tự tính = số sân con có ca được chọn.
        /// Các ca được giữ ngay khi gửi form (Reserved, khách không đặt được); quá 24h chưa duyệt / bị từ chối thì tự trả
        /// </summary>
        public List<Guid>? CourtSlotIds { get; set; }
        /// <summary>
        /// Các sân con Ban tổ chức chọn cho buổi này (lấy từ GET /api/v1/tournaments/court-availability): BE tự gom mọi ca của các sân này
        /// trong ngày / buổi rồi giữ ngay khi gửi form như CourtSlotIds. Sân nào có ca đã có khách đặt / đang được giữ thì báo lỗi
        /// </summary>
        public List<Guid>? CourtIds { get; set; }
    }


    /// <summary>BTC / Admin xử lý khiếu nại kết quả trận</summary>
    public class ResolveMatchComplaintRequest
    {
        /// <summary>KEEP_SCORE (giữ tỉ số, bác khiếu nại) | UPDATE_SCORE (sửa tỉ số theo Score rồi đóng khiếu nại)</summary>
        public string Action { get; set; } = null!;
        /// <summary>Tỉ số mới, bắt buộc khi UPDATE_SCORE</summary>
        public UpdateMatchScoreRequest? Score { get; set; }
        /// <summary>Ghi chú gửi người khiếu nại (tối đa 2000 ký tự)</summary>
        public string? Note { get; set; }
    }

    public class RegistrationDecisionRequest
    {
        /// <summary>CANCEL (hủy, hoàn 100% lệ phí) | EXTEND (gia hạn đăng ký tới NewDeadline) | CONTINUE (vẫn thi đấu với số người hiện có, cần ≥ 2)</summary>
        public string Decision { get; set; } = null!;
        public DateTimeOffset? NewDeadline { get; set; }
        public string? Reason { get; set; }
    }

    public class PrizeDto
    {
        public string Position { get; set; } = null!;
        public decimal RewardAmount { get; set; }
    }

    public class UpdateMatchScoreRequest
    {
        /// <summary>
        /// Danh sách tỉ số từng hiệp (Set 1, Set 2, Set 3,...). 
        /// Hỗ trợ cả thể thức 1 set (BO1) hoặc nhiều set (BO3, BO5).
        /// </summary>
        public List<MatchSetScoreDto>? Sets { get; set; }

        /// <summary>
        /// Shortcut cho trận đấu 1 hiệp đơn giản
        /// </summary>
        public int? ScoreP1 { get; set; }
        public int? ScoreP2 { get; set; }

        /// <summary>
        /// ID đấu thủ chiến thắng (Tùy chọn: nếu để null hệ thống sẽ tự động tính dựa trên tổng tỉ số các hiệp)
        /// </summary>
        public Guid? WinnerId { get; set; }

        /// <summary>
        /// Loạt sút luân lưu (chỉ môn bóng đá / futsal, chỉ khi tổng tỉ số các hiệp hòa). Vd 5 - 4
        /// </summary>
        public int? TiebreakP1 { get; set; }
        public int? TiebreakP2 { get; set; }

        /// <summary>
        /// NORMAL (mặc định) | WALKOVER (bên thua không ra sân: không cần tỉ số) | RETIRED (bỏ cuộc giữa trận: tỉ số dở dang, không kiểm tra luật).
        /// WALKOVER / RETIRED bắt buộc truyền WinnerId
        /// </summary>
        public string? ResultType { get; set; }
    }

    /// <summary>Phản đối tỉ số đối thủ tự báo</summary>
    public class DisputeScoreRequest
    {
        /// <summary>Bắt buộc, tối đa 500 ký tự</summary>
        public string? Reason { get; set; }
    }

    public class MatchSetScoreDto
    {
        public int SetNumber { get; set; } = 1;
        public int ScoreP1 { get; set; }
        public int ScoreP2 { get; set; }
    }

    /// <summary>
    /// Phân sân cho trận, 2 cách: gửi courtSlotId = trận chiếm trọn 1 ca (như cũ);
    /// hoặc gửi courtId + startTime + endTime = Ban tổ chức tự đặt giờ trận trong phần sân đã giữ (giờ tự do, không cần khớp giờ ca)
    /// </summary>
    public class AssignMatchCourtRequest
    {
        public Guid? CourtSlotId { get; set; }
        public Guid? CourtId { get; set; }
        public DateTimeOffset? StartTime { get; set; }
        public DateTimeOffset? EndTime { get; set; }
    }

    /// <summary>Tự điều phối sân. mode: AUTO | SUGGEST | MANUAL | OFF; matchMinutes = thời lượng 1 trận (bỏ trống = giữ số cũ / theo thể thức)</summary>
    public class AutoRunRequest
    {
        public string? Mode { get; set; }
        public int? MatchMinutes { get; set; }
    }

    /// <summary>Gọi trận: courtId bỏ trống = hệ thống chọn sân trống</summary>
    public class CallMatchRequest { public Guid? CourtId { get; set; } }

    /// <summary>Thu hồi lượt gọi: Auto-Run không gọi lại trong holdMinutes phút (mặc định 15)</summary>
    public class UncallMatchRequest { public int? HoldMinutes { get; set; } }

    /// <summary>Hạt giống theo thứ tự: phần tử đầu là hạt giống số 1; rỗng = bỏ xếp tay</summary>
    public class SetSeedsRequest { public List<Guid>? ParticipantIds { get; set; } }

    /// <summary>1 lần bấm của người ghi điểm trực tiếp</summary>
    public class LiveEventRequest
    {
        /// <summary>POINT | SERVE | PERIOD_END | YELLOW_CARD | RED_CARD</summary>
        public string? Type { get; set; }
        /// <summary>1 | 2 (không cần với PERIOD_END)</summary>
        public int? Side { get; set; }
        /// <summary>Số điểm của lần ghi (POINT): mặc định 1; bóng rổ 1 - 3</summary>
        public int? Value { get; set; }
        public int? Minute { get; set; }
        /// <summary>Tài khoản người ghi bàn / nhận thẻ (bắt buộc với RED_CARD)</summary>
        public Guid? PlayerId { get; set; }
        /// <summary>lastSequence máy ghi điểm đang thấy; khác máy chủ thì trả 409 kèm tỉ số mới</summary>
        public int? LastSequence { get; set; }
    }

    /// <summary>Chốt trận theo tỉ số trực tiếp; bóng đá hòa thì kèm kết quả luân lưu</summary>
    public class LiveFinishRequest
    {
        public int? TiebreakP1 { get; set; }
        public int? TiebreakP2 { get; set; }
    }

    /// <summary>Lùi lịch trên 1 sân: resumeAt = giờ sân dùng lại được (bỏ trống = khi trận đang đá xong)</summary>
    public class ShiftCourtRequest { public DateTimeOffset? ResumeAt { get; set; } }

    /// <summary>Xin thuê ca ở cơ sở phụ</summary>
    public class RequestFacilityRequest
    {
        public Guid FacilityId { get; set; }
        public List<Guid>? CourtSlotIds { get; set; }
        public string? Note { get; set; }
    }

    /// <summary>Chủ cơ sở trả lời yêu cầu; từ chối phải có lý do (note)</summary>
    public class RespondFacilityRequest
    {
        public bool Approve { get; set; }
        public string? Note { get; set; }
    }

    /// <summary>Chấm trọng tài của trận: score 1 - 5; 1 - 2 sao phải có comment</summary>
    public class RateRefereeRequest
    {
        public Guid StaffId { get; set; }
        public int Score { get; set; }
        public string? Comment { get; set; }
    }

    public class FestivalRequest
    {
        public string? Name { get; set; }
        public string? Description { get; set; }
        public string? ImageUrl { get; set; }
        public DateTimeOffset? StartDate { get; set; }
        public DateTimeOffset? EndDate { get; set; }
    }

    /// <summary>Đơn vị của 1 vận động viên trong ngày hội; unitName trống = bỏ đơn vị</summary>
    public class FestivalUnitItem
    {
        public Guid AccountId { get; set; }
        public string? UnitName { get; set; }
    }

    /// <summary>Tự xếp lịch: matchMinutes = thời lượng mỗi trận (bỏ trống = mỗi trận 1 ca); startFrom = chỉ xếp từ giờ này trở đi</summary>
    public class AutoScheduleRequest
    {
        public int? MatchMinutes { get; set; }
        public DateTimeOffset? StartFrom { get; set; }
        /// <summary>Giờ nghỉ giữa 2 trận liền nhau trên cùng sân (phút, cần matchMinutes)</summary>
        public int? BreakMinutes { get; set; }
        /// <summary>Nghỉ tối thiểu của mỗi người giữa 2 trận, tính trên mọi giải (phút); bỏ trống = theo cấu hình của Admin</summary>
        public int? MinRestMinutes { get; set; }
        /// <summary>true = xếp luôn giờ dự kiến cho các vòng sau chưa biết đấu thủ</summary>
        public bool IncludeLaterRounds { get; set; }
    }

    /// <summary>
    /// Ban tổ chức sửa giờ 1 trận đã xếp (vd dời chung kết 14:00 sang 16:00): startTime bắt buộc;
    /// endTime bỏ trống = giữ nguyên thời lượng hiện tại của trận; courtId bỏ trống = giữ sân hiện tại
    /// </summary>
    public class RescheduleMatchRequest
    {
        public DateTimeOffset StartTime { get; set; }
        public DateTimeOffset? EndTime { get; set; }
        public Guid? CourtId { get; set; }
    }

    /// <summary>Mời vào giải nội bộ: giải cá nhân gửi userId hoặc phone; giải đội gửi teamId (đội trưởng nhận lời mời)</summary>
    public class AddTournamentParticipantRequest
    {
        public Guid? UserId { get; set; }
        public string? Phone { get; set; }
        public Guid? TeamId { get; set; }
        /// <summary>Lời nhắn kèm lời mời (tối đa 500 ký tự)</summary>
        public string? Message { get; set; }
    }

    public class RespondTournamentInvitationRequest
    {
        public bool Accept { get; set; }
    }

    /// <summary>Admin chốt giải quá hạn chưa kết thúc</summary>
    public class SettleOverdueTournamentRequest
    {
        /// <summary>PAY_ORGANIZER | REFUND_PLAYERS</summary>
        public string Action { get; set; } = null!;
        public string? Note { get; set; }
    }

    public class CheckInTournamentRequest
    {
        public Guid? ParticipantId { get; set; }
        /// <summary>Mã QR của trận trên vé (TM-...). Mã vé cũ (TN-..., TICKETT_...) / participantId: điểm danh trận chưa xong sớm nhất đã xếp ca</summary>
        public string? QrCode { get; set; }
        /// <summary>Trận cần điểm danh khi nhập tay participantId (bỏ trống = trận chưa xong sớm nhất đã xếp ca)</summary>
        public Guid? MatchId { get; set; }
    }
}

