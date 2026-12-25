using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    /// <summary>1 xung đột trong lịch thi đấu của giải</summary>
    public class TournamentConflictResponse
    {
        /// <summary>
        /// PLAYER_OVERLAP (1 người 2 trận cùng giờ, tính cả giải khác) | SHORT_REST (nghỉ / di chuyển không đủ) | COURT_OVERLAP | COURT_NOT_HELD (sân không còn giữ cho giải / ngưng hoạt động)
        /// | ROUND_ORDER (vòng sau đá trước khi vòng trước xong) | REFEREE_OVERLAP | REFEREE_CONFLICT (trọng tài cùng đội / đang thi đấu với 1 bên)
        /// </summary>
        public string Type { get; set; } = null!;
        /// <summary>ERROR (phải sửa) | WARNING (nên sửa)</summary>
        public string Severity { get; set; } = null!;
        public Guid MatchId { get; set; }
        public string RoundName { get; set; } = null!;
        /// <summary>Trận còn lại của xung đột (có thể thuộc giải khác); null khi xung đột chỉ do 1 trận</summary>
        public Guid? RelatedMatchId { get; set; }
        public string Message { get; set; } = null!;
    }

    /// <summary>Số trận cần đá so với giờ sân đang giữ</summary>
    public class TournamentCapacityResponse
    {
        public int Competitors { get; set; }
        public string Format { get; set; } = null!;
        public int MatchCount { get; set; }
        public int MatchMinutes { get; set; }
        public int RequiredMinutes { get; set; }
        public int HeldMinutes { get; set; }
        public bool Enough { get; set; }
        public int MissingMinutes { get; set; }
        /// <summary>Vd "Cần 31 trận × 30 phút = 15,5 giờ sân. Bạn đang giữ 12 giờ, thiếu 3,5 giờ."</summary>
        public string Message { get; set; } = null!;
        /// <summary>Các thể thức khác dùng được với số đấu thủ này, ít giờ sân nhất trước</summary>
        public List<TournamentCapacityOption> Alternatives { get; set; } = new();
    }

    public class TournamentCapacityOption
    {
        public string Format { get; set; } = null!;
        public int MatchCount { get; set; }
        public int RequiredMinutes { get; set; }
        public bool Enough { get; set; }
    }

    /// <summary>Bảng điều phối sân lúc giải đang chạy</summary>
    public class AutoRunBoardResponse
    {
        /// <summary>AUTO | SUGGEST | MANUAL | OFF</summary>
        public string Mode { get; set; } = null!;
        public int MatchMinutes { get; set; }
        public int CallLeadMinutes { get; set; }
        public int EarlyMinutes { get; set; }
        public int MinRestMinutes { get; set; }
        public DateTimeOffset ServerTime { get; set; }
        public List<AutoRunCourtItem> Courts { get; set; } = new();
        /// <summary>Các trận đủ 2 bên chưa gọi, theo thứ tự sẽ được gọi</summary>
        public List<AutoRunMatchItem> Queue { get; set; } = new();
        public int RemainingMatches { get; set; }
        /// <summary>Giờ xong các trận đã sinh theo lịch ban đầu / theo ước tính hiện tại</summary>
        public DateTimeOffset? PlannedFinish { get; set; }
        public DateTimeOffset? PredictedFinish { get; set; }
        /// <summary>Số phút trễ (âm = sớm) của giờ xong dự kiến so với lịch ban đầu</summary>
        public int? DelayMinutes { get; set; }
        /// <summary>Số trận chưa xong không còn đủ giờ sân đã giữ để đá: cần giữ thêm ca</summary>
        public int UnplacedMatches { get; set; }
    }

    public class AutoRunCourtItem
    {
        public Guid CourtId { get; set; }
        public string CourtName { get; set; } = null!;
        public Guid FacilityId { get; set; }
        /// <summary>FREE | BUSY | CLOSED (không còn đủ giờ sân đã giữ / giải khác đang dùng)</summary>
        public string State { get; set; } = null!;
        public string? Reason { get; set; }
        public AutoRunMatchItem? Match { get; set; }
        public DateTimeOffset? ExpectedFreeAt { get; set; }
        /// <summary>Trận đang được đề xuất cho sân này (chế độ SUGGEST)</summary>
        public Guid? SuggestedMatchId { get; set; }
    }

    public class AutoRunMatchItem
    {
        public Guid MatchId { get; set; }
        public string RoundName { get; set; } = null!;
        public string? Player1 { get; set; }
        public string? Player2 { get; set; }
        public string? LiveState { get; set; }
        /// <summary>Sân dự kiến của trận chưa gọi</summary>
        public string? CourtName { get; set; }
        public DateTimeOffset? PlannedStart { get; set; }
        public DateTimeOffset? PredictedStart { get; set; }
        public int? DelayMinutes { get; set; }
        public DateTimeOffset? CalledAt { get; set; }
        public DateTimeOffset? StartedAt { get; set; }
        /// <summary>Gọi được ngay; false thì Reason nói vì sao, ReadyAt = lúc sẵn sàng (nếu biết)</summary>
        public bool Ready { get; set; }
        public string? Reason { get; set; }
        public DateTimeOffset? ReadyAt { get; set; }
        public Guid? SuggestedCourtId { get; set; }
        public string? SuggestedCourtName { get; set; }
    }

    /// <summary>Tỉ số trực tiếp của 1 trận (cũng là nội dung sự kiện realtime liveScore)</summary>
    public class LiveScoreResponse
    {
        public Guid MatchId { get; set; }
        public Guid TournamentId { get; set; }
        public string TournamentName { get; set; } = null!;
        public string RoundName { get; set; } = null!;
        public string Status { get; set; } = null!;
        public string? LiveState { get; set; }
        public string? CourtName { get; set; }
        public DateTimeOffset? StartTime { get; set; }
        public DateTimeOffset? StartedAt { get; set; }
        public DateTimeOffset? FinishedAt { get; set; }
        public string? Player1 { get; set; }
        public string? Player2 { get; set; }
        /// <summary>SETS (Score1 / Score2 = số ván thắng) | TOTAL_SCORE (Score1 / Score2 = tổng điểm / bàn)</summary>
        public string ScoringMode { get; set; } = null!;
        public string PeriodLabel { get; set; } = null!;
        public int CurrentPeriod { get; set; }
        /// <summary>Điểm từng hiệp / ván, phần tử cuối là hiệp đang đấu</summary>
        public List<MatchSetScoreResponse> Periods { get; set; } = new();
        public int Score1 { get; set; }
        public int Score2 { get; set; }
        /// <summary>Bên đang giao cầu (1 | 2), null = không áp dụng / chưa chọn</summary>
        public int? Server { get; set; }
        /// <summary>Đã đủ ván để kết thúc, không nhận thêm điểm</summary>
        public bool MatchOver { get; set; }
        /// <summary>Tỉ số hiện tại chốt được theo luật của môn: FE bật nút chốt kết quả</summary>
        public bool CanFinish { get; set; }
        /// <summary>Đang hòa mà phải có bên thắng: FE hiện ô nhập luân lưu khi chốt</summary>
        public bool NeedsTiebreak { get; set; }
        /// <summary>Bên thắng khi trận đã chốt; null = chưa chốt / hòa</summary>
        public int? WinnerSide { get; set; }
        /// <summary>Gửi lại ở lần bấm sau để phát hiện 2 máy cùng ghi điểm</summary>
        public int LastSequence { get; set; }
        public List<LiveTimelineItem> Timeline { get; set; } = new();
    }

    public class LiveTimelineItem
    {
        /// <summary>POINT | YELLOW_CARD | RED_CARD</summary>
        public string Type { get; set; } = null!;
        public int? Side { get; set; }
        public int Period { get; set; }
        public int? Minute { get; set; }
        public int Value { get; set; }
        public Guid? PlayerId { get; set; }
        public string? PlayerName { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
    }

    /// <summary>Đấu thủ trong màn xếp hạt giống</summary>
    public class TournamentSeedItem
    {
        public Guid ParticipantId { get; set; }
        public string Name { get; set; } = null!;
        public string? AvatarUrl { get; set; }
        public int Elo { get; set; }
        public int? Seed { get; set; }
        /// <summary>Câu lạc bộ / đơn vị: 2 người chung 1 tên được tránh gặp nhau ở vòng 1 nếu có thể</summary>
        public List<string> Clubs { get; set; } = new();
    }

    /// <summary>Biên bản bốc thăm</summary>
    public class TournamentDrawResult
    {
        /// <summary>RANDOM | ELO | MANUAL</summary>
        public string Seeding { get; set; } = null!;
        public string Format { get; set; } = null!;
        public int SeededCount { get; set; }
        public DateTimeOffset DrawnAt { get; set; }
        /// <summary>Thứ tự bốc được, trước khi đổi chỗ</summary>
        public List<TournamentDrawEntry> Order { get; set; } = new();
        /// <summary>Các lượt đổi chỗ để tránh cùng câu lạc bộ / đơn vị gặp nhau sớm, theo thứ tự thực hiện</summary>
        public List<TournamentDrawSwap> Swaps { get; set; } = new();
        /// <summary>Các cặp cùng câu lạc bộ / đơn vị vẫn gặp nhau sớm vì không còn cách tránh</summary>
        public List<string> Unavoidable { get; set; } = new();
        public List<string> FinalOrder { get; set; } = new();
    }

    public class TournamentDrawEntry
    {
        public int Position { get; set; }
        public Guid ParticipantId { get; set; }
        public string CompetitorKey { get; set; } = null!;
        public string Name { get; set; } = null!;
        public int? Elo { get; set; }
        public int? Seed { get; set; }
        public string Hash { get; set; } = null!;
    }

    public class TournamentDrawSwap
    {
        public int PositionA { get; set; }
        public string NameA { get; set; } = null!;
        public int PositionB { get; set; }
        public string NameB { get; set; } = null!;
    }

    public class TournamentIncidentResponse
    {
        public Guid Id { get; set; }
        /// <summary>LATE_CHECKIN | COURT_LOST | OVERRUN | SCORE_DISPUTE | COMPLAINT</summary>
        public string Type { get; set; } = null!;
        public string Message { get; set; } = null!;
        public Guid? MatchId { get; set; }
        public string? RoundName { get; set; }
        public Guid? CourtId { get; set; }
        public string? CourtName { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset? ResolvedAt { get; set; }
        /// <summary>Nút xử lý FE nên hiện: WALKOVER | UNCALL | RESCHEDULE | CLOSE_COURT | SHIFT_COURT | ENTER_SCORE | RESOLVE_COMPLAINT</summary>
        public List<string> Actions { get; set; } = new();
    }

    /// <summary>Yêu cầu thuê sân ở cơ sở phụ của giải</summary>
    public class TournamentFacilityResponse
    {
        public Guid Id { get; set; }
        public Guid TournamentId { get; set; }
        public string TournamentName { get; set; } = null!;
        public string? OrganizerName { get; set; }
        public Guid FacilityId { get; set; }
        public string FacilityName { get; set; } = null!;
        public string? FacilityAddress { get; set; }
        /// <summary>PENDING | APPROVED | REJECTED | WITHDRAWN | EXPIRED</summary>
        public string Status { get; set; } = null!;
        public string? RequestNote { get; set; }
        public string? OwnerNote { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        /// <summary>Quá giờ này mà chưa trả lời thì yêu cầu tự hủy, hoàn 100%</summary>
        public DateTimeOffset RespondBy { get; set; }
        public DateTimeOffset? RespondedAt { get; set; }
        /// <summary>Các ca đang giữ cho giải tại cơ sở (chỉ khi PENDING / APPROVED)</summary>
        public List<TournamentFacilitySlotItem> Slots { get; set; } = new();
    }

    /// <summary>Ca sân giải giữ ở cơ sở phụ</summary>
    public class TournamentFacilitySlotItem
    {
        public Guid CourtSlotId { get; set; }
        public Guid CourtId { get; set; }
        public string CourtName { get; set; } = null!;
        public DateTimeOffset StartTime { get; set; }
        public DateTimeOffset EndTime { get; set; }
        /// <summary>Chỉ Ban tổ chức / chủ cơ sở thấy</summary>
        public decimal? Price { get; set; }
    }

    /// <summary>Thẻ thành tích của 1 vận động viên trong giải</summary>
    public class AthleteCardResponse
    {
        public Guid TournamentId { get; set; }
        public string TournamentName { get; set; } = null!;
        public string TournamentStatus { get; set; } = null!;
        public Guid UserId { get; set; }
        public string FullName { get; set; } = null!;
        public string? AvatarUrl { get; set; }
        public string? TeamName { get; set; }
        /// <summary>1 vô địch, 2 á quân, 3 hạng ba; null = ngoài top 3 hoặc giải chưa xong</summary>
        public int? Rank { get; set; }
        public string? Achievement { get; set; }
        public int Played { get; set; }
        public int Won { get; set; }
        public int Drawn { get; set; }
        public int Lost { get; set; }
        public int? EloBefore { get; set; }
        public int? EloAfter { get; set; }
        /// <summary>Còn trận chưa tính Elo (chờ hết hạn khiếu nại)</summary>
        public bool EloPending { get; set; }
        /// <summary>Trận thắng đối thủ Elo cao hơn nhiều nhất</summary>
        public AthleteMatchItem? BestUpset { get; set; }
        public List<AthleteMatchItem> Matches { get; set; } = new();
    }

    /// <summary>1 trận trong thẻ thành tích</summary>
    public class AthleteMatchItem
    {
        public Guid MatchId { get; set; }
        public string RoundName { get; set; } = null!;
        public string? OpponentName { get; set; }
        public DateTimeOffset? FinishedAt { get; set; }
        /// <summary>WIN | LOSS | DRAW</summary>
        public string Result { get; set; } = null!;
        public string ResultType { get; set; } = null!;
        /// <summary>Số ván thắng (môn tính ván) hoặc tổng điểm / bàn</summary>
        public int MyScore { get; set; }
        public int OpponentScore { get; set; }
        /// <summary>Elo đối thủ trừ Elo của mình trước trận</summary>
        public int? OpponentEloGap { get; set; }
        public int? EloChange { get; set; }
    }

    /// <summary>Báo cáo vận hành của giải. Chủ cơ sở xem: chỉ Summary, Facilities, Courts, tính riêng phần cơ sở của họ (Competitors vẫn là của cả giải)</summary>
    public class OperationsReportResponse
    {
        public ReportSummary Summary { get; set; } = null!;
        /// <summary>Giải cùng môn liền trước của Ban tổ chức, null = chưa có</summary>
        public ReportSummary? Previous { get; set; }
        public List<ReportFacilityItem> Facilities { get; set; } = new();
        public List<ReportCourtItem> Courts { get; set; } = new();
        public List<ReportIncidentItem> Incidents { get; set; } = new();
        public List<ReportRefereeItem> Referees { get; set; } = new();
    }

    /// <summary>Số liệu chung của 1 giải</summary>
    public class ReportSummary
    {
        public Guid TournamentId { get; set; }
        public string TournamentName { get; set; } = null!;
        public DateTimeOffset? StartDate { get; set; }
        public int Competitors { get; set; }
        public int TotalMatches { get; set; }
        public int PlayedMatches { get; set; }
        public int Walkovers { get; set; }
        public double? AverageMatchMinutes { get; set; }
        /// <summary>Giờ bắt đầu thật so với lịch ban đầu; null = không trận nào bấm bắt đầu</summary>
        public double? AverageDelayMinutes { get; set; }
        public double? MaxDelayMinutes { get; set; }
        public double CourtUsePercent { get; set; }
        /// <summary>Tiền thuê sân đã trả hoặc đang giữ, đã trừ phần hoàn</summary>
        public decimal RentPaid { get; set; }
        public int Complaints { get; set; }
    }

    /// <summary>Hiệu suất 1 sân</summary>
    public class ReportCourtItem
    {
        public Guid CourtId { get; set; }
        public string CourtName { get; set; } = null!;
        public Guid FacilityId { get; set; }
        public string FacilityName { get; set; } = null!;
        public int HeldMinutes { get; set; }
        public int UsedMinutes { get; set; }
        public int Matches { get; set; }
        public double UsePercent { get; set; }
    }

    /// <summary>Hiệu suất và tiền thuê theo cơ sở</summary>
    public class ReportFacilityItem
    {
        public Guid FacilityId { get; set; }
        public string FacilityName { get; set; } = null!;
        public int HeldMinutes { get; set; }
        public int UsedMinutes { get; set; }
        public int Matches { get; set; }
        public double UsePercent { get; set; }
        public decimal RentPaid { get; set; }
        /// <summary>Tiền thuê đã về ví chủ cơ sở (sau phí nền tảng); chỉ có khi chủ cơ sở xem</summary>
        public decimal? RentReceived { get; set; }
    }

    /// <summary>Số sự cố theo loại</summary>
    public class ReportIncidentItem
    {
        public string Type { get; set; } = null!;
        public int Count { get; set; }
        public int Open { get; set; }
        public double? AverageMinutesToResolve { get; set; }
    }

    /// <summary>Trọng tài: số trận và điểm được chấm</summary>
    public class ReportRefereeItem
    {
        public Guid StaffId { get; set; }
        public string FullName { get; set; } = null!;
        public int Matches { get; set; }
        public int Ratings { get; set; }
        public double? AverageScore { get; set; }
    }

    /// <summary>Trang ngày hội thể thao đa môn</summary>
    public class FestivalResponse
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = null!;
        public string? Description { get; set; }
        public string? ImageUrl { get; set; }
        public DateTimeOffset? StartDate { get; set; }
        public DateTimeOffset? EndDate { get; set; }
        public Guid OrganizerId { get; set; }
        public string OrganizerName { get; set; } = null!;
        public bool CanManage { get; set; }
        public int Athletes { get; set; }
        public List<FestivalTournamentItem> Tournaments { get; set; } = new();
        /// <summary>Tổng sắp huy chương: nhiều vàng hơn xếp trên, rồi bạc, đồng</summary>
        public List<FestivalMedalRow> Medals { get; set; } = new();
        /// <summary>Người thi đấu từ 2 giải trở lên</summary>
        public List<FestivalAthleteItem> MultiSportAthletes { get; set; } = new();
    }

    /// <summary>Giải trong ngày hội</summary>
    public class FestivalTournamentItem
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = null!;
        public string? SportName { get; set; }
        public string Status { get; set; } = null!;
        public string ApprovalStatus { get; set; } = null!;
        public DateTimeOffset? StartDate { get; set; }
        public DateTimeOffset? EndDate { get; set; }
        public int Competitors { get; set; }
    }

    /// <summary>1 đơn vị trong bảng tổng sắp</summary>
    public class FestivalMedalRow
    {
        public int Rank { get; set; }
        public string UnitName { get; set; } = null!;
        public int Gold { get; set; }
        public int Silver { get; set; }
        public int Bronze { get; set; }
        public List<FestivalMedalItem> Details { get; set; } = new();
    }

    /// <summary>1 huy chương</summary>
    public class FestivalMedalItem
    {
        public Guid TournamentId { get; set; }
        public string TournamentName { get; set; } = null!;
        /// <summary>1 vàng, 2 bạc, 3 đồng</summary>
        public int Rank { get; set; }
        public string? WinnerName { get; set; }
    }

    /// <summary>Vận động viên đa môn</summary>
    public class FestivalAthleteItem
    {
        public Guid UserId { get; set; }
        public string FullName { get; set; } = null!;
        public string? AvatarUrl { get; set; }
        public string? UnitName { get; set; }
        public int Tournaments { get; set; }
        public int Medals { get; set; }
    }
}
