using System;
using System.Collections.Generic;
using SEP490_SPORTNEXUS_BE.Services.Helpers;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    public class TournamentListResponse
    {
        /// <summary>Giải đang được đẩy tin (hiển thị nhãn "Nổi bật")</summary>
        public bool IsPromoted { get; set; }
        public Guid Id { get; set; }
        public string Name { get; set; } = null!;
        public string Status { get; set; } = null!;
        public string Format { get; set; } = "Knockout";
        /// <summary>AMATEUR | SEMI_PRO | PRO</summary>
        public string Tier { get; set; } = null!;
        /// <summary>EXCHANGE | COMMERCIAL | DEVELOPMENT</summary>
        public string Purpose { get; set; } = null!;
        public int? MinRating { get; set; }
        public int? MaxRating { get; set; }
        public int? MinRatedMatches { get; set; }
        public Guid FacilityId { get; set; }
        public string? FacilityName { get; set; }
        public string? FacilityAddress { get; set; }
        public Guid CategoryId { get; set; }
        public string? CategoryName { get; set; }
        /// <summary>Ngày giờ thi đấu, hạn đăng ký (null = giải cũ chưa khai báo)</summary>
        public DateTimeOffset? StartDate { get; set; }
        public DateTimeOffset? EndDate { get; set; }
        public DateTimeOffset? RegistrationDeadline { get; set; }
        /// <summary>Còn nhận đăng ký (đang mở, chưa quá hạn và chưa đủ người)</summary>
        public bool IsRegistrationOpen { get; set; }
        /// <summary>Đã đủ số người / đội tối đa (giải đội tính theo số đội): làm mờ nút đăng ký</summary>
        public bool IsFull { get; set; }
        public string? ImageUrl { get; set; }
    }

    public class TournamentPrizeResponse
    {
        public Guid Id { get; set; }
        public string Position { get; set; } = null!;
        public decimal RewardAmount { get; set; }
    }

    public class TournamentDetailResponse
    {
        /// <summary>Số suất đã đăng ký, cùng cách tính với maxParticipants (giải đội = số đội; currentParticipants đếm từng người)</summary>
        public int RegisteredCount { get; set; }
        public Guid Id { get; set; }
        public string Name { get; set; } = null!;
        public string Status { get; set; } = null!;
        public string Format { get; set; } = "Knockout";
        /// <summary>AMATEUR | SEMI_PRO | PRO</summary>
        public string Tier { get; set; } = null!;
        /// <summary>EXCHANGE | COMMERCIAL | DEVELOPMENT</summary>
        public string Purpose { get; set; } = null!;
        public int? MinRating { get; set; }
        public int? MaxRating { get; set; }
        public int? MinRatedMatches { get; set; }
        public Guid FacilityId { get; set; }
        public string? FacilityName { get; set; }
        public string? FacilityAddress { get; set; }
        public Guid CategoryId { get; set; }
        public string? CategoryName { get; set; }
        public string? SportRulesDescription { get; set; }
        /// <summary>Thể thức thi đấu đã chụp lúc tạo giải (số ván / hiệp, hiệp phụ, bù giờ, điểm danh...), null = giải cũ theo luật mặc định của môn</summary>
        public SportFormatSnapshot? SportFormat { get; set; }
        /// <summary>Giới hạn ô nhập điểm của giải (theo thể thức, giải cũ theo luật môn)</summary>
        public SportScoringLimits? Scoring { get; set; }
        public string CategoryType { get; set; } = null!;
        public string? CategoryTypeName { get; set; }
        public string? RegistrationGuide { get; set; }
        public int MaxParticipants { get; set; }
        /// <summary>Bảng đấu đội: số thành viên tối thiểu / tối đa mỗi đội (đã tính cả cấu hình môn), null = không giới hạn</summary>
        public int? MinTeamSize { get; set; }
        public int? MaxTeamSize { get; set; }
        public int CurrentParticipants { get; set; }
        public int AvailableSlots => Math.Max(0, MaxParticipants - RegisteredCount);
        public decimal EntryFee { get; set; }
        /// <summary>Ngày giờ thi đấu, hạn đăng ký (null = giải cũ chưa khai báo)</summary>
        public DateTimeOffset? StartDate { get; set; }
        public DateTimeOffset? EndDate { get; set; }
        public DateTimeOffset? RegistrationDeadline { get; set; }
        /// <summary>Còn nhận đăng ký (đang mở, chưa quá hạn và chưa đủ người)</summary>
        public bool IsRegistrationOpen { get; set; }
        /// <summary>Đã đủ số người / đội tối đa (giải đội tính theo số đội): làm mờ nút đăng ký</summary>
        public bool IsFull { get; set; }
        public string? ImageUrl { get; set; }
        /// <summary>Điều lệ riêng của giải (luật chung của môn ở sportRulesDescription)</summary>
        public string? Rules { get; set; }
        /// <summary>File điều lệ / nhân sự đầu tiên (giữ cho FE cũ; đủ danh sách ở rulesFileUrls)</summary>
        public string? RulesFileUrl { get; set; }
        /// <summary>Tất cả file điều lệ / nhân sự (PDF / ảnh), theo thứ tự BTC gửi</summary>
        public List<string> RulesFileUrls { get; set; } = new();
        /// <summary>Hợp đồng thuê sân (chỉ trả cho Admin, Ban tổ chức, chủ sân của cơ sở; người khác null)</summary>
        public string? ContractFileUrl { get; set; }
        /// <summary>Hồ sơ theo ô kèm tên file gốc. Người ngoài chỉ thấy RULES; Admin / Ban tổ chức / chủ sân thấy đủ</summary>
        public List<TournamentDocumentResponse> Documents { get; set; } = new();
        /// <summary>Thể thức chốt lúc tạo (null = BTC chọn khi sinh sơ đồ)</summary>
        public string? DefaultBracketFormat { get; set; }
        public Guid OrganizerId { get; set; }
        public string? OrganizerName { get; set; }
        /// <summary>APPROVED | PENDING_ADMIN (chờ Admin duyệt) | REJECTED</summary>
        public string ApprovalStatus { get; set; } = null!;
        public string? ApprovalNote { get; set; }
        /// <summary>Luồng cũ (chủ sân đồng ý trong app), giải mới luôn null</summary>
        public DateTimeOffset? OwnerApprovedAt { get; set; }
        public string? OwnerNote { get; set; }
        /// <summary>Hạn Admin duyệt (24h từ lúc gửi form); quá hạn giải tự bị từ chối, trả ca, hoàn tiền thuê sân</summary>
        public DateTimeOffset? ApprovalDeadline { get; set; }
        /// <summary>Tiền thuê sân Ban tổ chức đang bị tạm giữ (chưa chốt)</summary>
        public decimal CourtRentHeld { get; set; }
        /// <summary>Lịch sân Ban tổ chức yêu cầu</summary>
        public List<RequestedScheduleResponse> RequestedSchedule { get; set; } = new();
        /// <summary>Giải thưởng chỉ để hiển thị, Ban tổ chức tự trao ngoài hệ thống</summary>
        public string PrizeNotice { get; set; } = "Giải thưởng do Ban tổ chức tự trao, SportNexus không giữ quỹ thưởng.";
        public List<TournamentPrizeResponse> Prizes { get; set; } = new();
    }

    /// <summary>1 sân con trong cửa sổ chọn sân khi tạo giải</summary>
    public class CourtAvailabilityResponse
    {
        public Guid CourtId { get; set; }
        public string CourtName { get; set; } = null!;
        /// <summary>true = chọn được (có ca trong buổi và mọi ca đều trống); false = hiện xám</summary>
        public bool Available { get; set; }
        /// <summary>Lý do không chọn được (ca đầu tiên bị vướng)</summary>
        public string? Reason { get; set; }
        public int TotalSlots { get; set; }
        public int FreeSlots { get; set; }
        public List<CourtAvailabilitySlotResponse> Slots { get; set; } = new();
    }

    public class CourtAvailabilitySlotResponse
    {
        public Guid SlotId { get; set; }
        public DateTimeOffset StartTime { get; set; }
        public DateTimeOffset EndTime { get; set; }
        public bool Available { get; set; }
        public string? Reason { get; set; }
    }

    public class RequestedScheduleResponse
    {
        /// <summary>yyyy-MM-dd (giờ Việt Nam)</summary>
        public string Date { get; set; } = null!;
        /// <summary>MORNING | AFTERNOON | EVENING | FULL_DAY</summary>
        public string Session { get; set; } = null!;
        /// <summary>Khung giờ của buổi, vd 06:00 - 12:00</summary>
        public string? StartTime { get; set; }
        public string? EndTime { get; set; }
        public int CourtCount { get; set; }
        /// <summary>Các ca cụ thể Ban tổ chức đã chọn (rỗng = chỉ yêu cầu số sân, chủ sân tự giữ)</summary>
        public List<Guid> CourtSlotIds { get; set; } = new();
    }

    /// <summary>Trận đấu mà người đăng nhập là nhân sự (trọng tài / người nhập điểm) và được nhập tỉ số</summary>
    public class StaffMatchResponse
    {
        public Guid MatchId { get; set; }
        public Guid TournamentId { get; set; }
        public string TournamentName { get; set; } = null!;
        /// <summary>REFEREE | CHECKIN</summary>
        public string StaffRole { get; set; } = null!;
        /// <summary>Được phân công làm trọng tài của chính trận này</summary>
        public bool IsAssignedOfficial { get; set; }
        /// <summary>Tỉ số do trọng tài nhập: đã khóa, không nhập / sửa lại được (chỉ sửa qua khiếu nại)</summary>
        public bool ScoredByReferee { get; set; }
        public string RoundName { get; set; } = null!;
        public string Status { get; set; } = null!;
        public string? Participant1Name { get; set; }
        public string? Participant2Name { get; set; }
        /// <summary>READY | CALLED (đã mời ra sân) | IN_PLAY; null = chưa đủ 2 bên / đã xong</summary>
        public string? LiveState { get; set; }
        public DateTimeOffset? StartTime { get; set; }
        public DateTimeOffset? EndTime { get; set; }
        public string? CourtName { get; set; }
        public string? FacilityName { get; set; }
        /// <summary>Có mặt của từng bên ở trận này: đấu thủ đơn đã điểm danh trận, hoặc ít nhất 1 thành viên đội đã điểm danh trận</summary>
        public bool Participant1CheckedIn { get; set; }
        public bool Participant2CheckedIn { get; set; }
    }

    /// <summary>Khiếu nại kết quả trận cho Ban tổ chức / Admin xử lý</summary>
    public class MatchComplaintResponse
    {
        public Guid Id { get; set; }
        public Guid MatchId { get; set; }
        public Guid TournamentId { get; set; }
        public string? TournamentName { get; set; }
        public string? RoundName { get; set; }
        public string? Participant1Name { get; set; }
        public string? Participant2Name { get; set; }
        public string? WinnerName { get; set; }
        public Guid ReporterId { get; set; }
        public string? ReporterName { get; set; }
        public string Reason { get; set; } = null!;
        public string Description { get; set; } = null!;
        public List<string> EvidenceImageUrls { get; set; } = new();
        public string Status { get; set; } = null!;
        public string? ResolutionNote { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset? ResolvedAt { get; set; }
    }

    public class TournamentParticipantResponse
    {
        public Guid ParticipantId { get; set; }
        public Guid TournamentId { get; set; }
        public Guid? UserId { get; set; }
        public string? FullName { get; set; }
        public string? Username { get; set; }
        public string? Phone { get; set; }
        public string? AvatarUrl { get; set; }
        public Guid? TeamId { get; set; }
        public string? TeamName { get; set; }
        public string PaymentStatus { get; set; } = null!;
        public string QrCode { get; set; } = null!;
        /// <summary>Đã điểm danh trận hiện tại (trận chưa xong sớm nhất đã xếp ca của đấu thủ / đội); điểm danh tính theo từng trận</summary>
        public bool IsCheckedIn { get; set; }
        public List<TeamMemberResponse> TeamMembers { get; set; } = new();
    }

    public class TournamentQrTicketResponse
    {
        public Guid TournamentId { get; set; }
        public string TournamentName { get; set; } = null!;
        public string CategoryType { get; set; } = null!;
        public Guid FacilityId { get; set; }
        public string FacilityName { get; set; } = null!;
        public string? FacilityAddress { get; set; }
        public Guid ParticipantId { get; set; }
        public Guid UserId { get; set; }
        public string FullName { get; set; } = null!;
        public string? TeamName { get; set; }
        /// <summary>Mã của vé (TN-...): quét được cho trận hiện tại. Nên vẽ mã của từng trận trong Matches</summary>
        public string QrCode { get; set; } = null!;
        /// <summary>Đã điểm danh trận hiện tại (trận chưa xong sớm nhất đã xếp ca): làm mờ mã; trận đó xong thì mã dùng lại cho trận sau</summary>
        public bool IsCheckedIn { get; set; }
        public string PaymentStatus { get; set; } = null!;
        public string TournamentStatus { get; set; } = null!;
        /// <summary>Các trận của đấu thủ / đội, mỗi trận 1 mã QR riêng (TM-...) để điểm danh</summary>
        public List<MyTicketMatchResponse> Matches { get; set; } = new();
    }

    public class MyTournamentRegistrationResponse
    {
        public Guid ParticipantId { get; set; }
        public Guid TournamentId { get; set; }
        public string TournamentName { get; set; } = null!;
        public string CategoryType { get; set; } = null!;
        public Guid FacilityId { get; set; }
        public string FacilityName { get; set; } = null!;
        public decimal EntryFee { get; set; }
        public string PaymentStatus { get; set; } = null!;
        public string TournamentStatus { get; set; } = null!;
        public string QrCode { get; set; } = null!;
        /// <summary>Đã điểm danh trận hiện tại (trận chưa xong sớm nhất đã xếp ca): làm mờ mã; trận đó xong thì mã dùng lại cho trận sau</summary>
        public bool IsCheckedIn { get; set; }
        /// <summary>Các trận, mỗi trận 1 mã QR riêng (TM-...); chỉ có ở vé của chính người đăng nhập, rỗng với vé của đồng đội</summary>
        public List<MyTicketMatchResponse> Matches { get; set; } = new();
        public Guid? TeamId { get; set; }
        public string? TeamName { get; set; }
        /// <summary>Ngày giờ thi đấu, hạn đăng ký (null = giải cũ chưa khai báo)</summary>
        public DateTimeOffset? StartDate { get; set; }
        public DateTimeOffset? EndDate { get; set; }
        public DateTimeOffset? RegistrationDeadline { get; set; }
        /// <summary>Còn nhận đăng ký (đang mở, chưa quá hạn và chưa đủ người)</summary>
        public bool IsRegistrationOpen { get; set; }
        /// <summary>Đã đủ số người / đội tối đa (giải đội tính theo số đội): làm mờ nút đăng ký</summary>
        public bool IsFull { get; set; }
        public string? ImageUrl { get; set; }
    }

    public class TournamentInvitationResponse
    {
        public Guid Id { get; set; }
        /// <summary>Giải được mời</summary>
        public Guid TournamentId { get; set; }
        public string TournamentName { get; set; } = null!;
        public string CategoryType { get; set; } = null!;
        public decimal EntryFee { get; set; }
        public DateTimeOffset? StartDate { get; set; }
        public DateTimeOffset? RegistrationDeadline { get; set; }
        public Guid InviteeId { get; set; }
        public string InviteeName { get; set; } = null!;
        public Guid? TeamId { get; set; }
        public string? TeamName { get; set; }
        public Guid InvitedById { get; set; }
        public string InvitedByName { get; set; } = null!;
        public string? Message { get; set; }
        /// <summary>PENDING | ACCEPTED | DECLINED | CANCELLED</summary>
        public string Status { get; set; } = null!;
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset? RespondedAt { get; set; }
    }

    public class MyTournamentOwnerResponse
    {
        /// <summary>Tiền thuê sân Ban tổ chức đang bị tạm giữ cho các ca chưa chốt (chỉ có khi bạn là chủ cơ sở và người khác tổ chức)</summary>
        public decimal CourtRentHeld { get; set; }
        /// <summary>Tiền thuê sân bạn đã nhận từ giải này (đã trừ phí nền tảng)</summary>
        public decimal CourtRentEarned { get; set; }
        public Guid Id { get; set; }
        public string Name { get; set; } = null!;
        /// <summary>Ban tổ chức (người tạo giải)</summary>
        public Guid OrganizerId { get; set; }
        public string? OrganizerName { get; set; }
        /// <summary>true = mình tổ chức; false = giải người khác tổ chức tại cơ sở của mình (chủ sân chỉ xem và giữ sân)</summary>
        public bool IsOrganizer { get; set; }
        /// <summary>EXCHANGE | COMMERCIAL | DEVELOPMENT | INTERNAL (nội bộ: chỉ tham gia qua lời mời)</summary>
        public string Purpose { get; set; } = null!;
        /// <summary>AMATEUR | SEMI_PRO | PRO</summary>
        public string Tier { get; set; } = null!;
        public string Status { get; set; } = null!;
        /// <summary>APPROVED | PENDING (chờ Admin duyệt yêu cầu tổ chức) | REJECTED</summary>
        public string ApprovalStatus { get; set; } = null!;
        /// <summary>Lý do Admin từ chối</summary>
        public string? ApprovalNote { get; set; }
        public Guid FacilityId { get; set; }
        public string FacilityName { get; set; } = null!;
        public Guid CategoryId { get; set; }
        public string? CategoryName { get; set; }
        public string CategoryType { get; set; } = null!;
        public string CategoryTypeName { get; set; } = null!;
        public string RegistrationGuide { get; set; } = null!;
        public string Format { get; set; } = "Knockout";
        public int MaxParticipants { get; set; }
        /// <summary>Giải đấu đội: số thành viên tối thiểu / tối đa mỗi đội, null = theo cấu hình môn</summary>
        public int? MinTeamSize { get; set; }
        public int? MaxTeamSize { get; set; }
        public int TotalParticipants { get; set; }
        public int AvailableSlots => Math.Max(0, MaxParticipants - TotalParticipants);
        public decimal EntryFee { get; set; }
        /// <summary>Ngày giờ thi đấu, hạn đăng ký (null = giải cũ chưa khai báo)</summary>
        public DateTimeOffset? StartDate { get; set; }
        public DateTimeOffset? EndDate { get; set; }
        public DateTimeOffset? RegistrationDeadline { get; set; }
        /// <summary>Còn nhận đăng ký (đang mở, chưa quá hạn và chưa đủ người)</summary>
        public bool IsRegistrationOpen { get; set; }
        /// <summary>Đã đủ số người / đội tối đa (giải đội tính theo số đội): làm mờ nút đăng ký</summary>
        public bool IsFull { get; set; }
        public string? ImageUrl { get; set; }
        public List<TournamentPrizeResponse> Prizes { get; set; } = new();
    }

    /// <summary>Trọng tài được phân công 1 trận</summary>
    public class MatchOfficialResponse
    {
        public Guid StaffId { get; set; }
        public string FullName { get; set; } = null!;
        /// <summary>Tài khoản SportNexus của trọng tài (null = không có tài khoản, không tự ghi điểm được)</summary>
        public Guid? AccountId { get; set; }
    }

    public class MatchDetailResponse
    {
        public Guid Id { get; set; }
        /// <summary>Tỉ số do trọng tài nhập: FE ẩn nút nhập / sửa tỉ số (chỉ sửa qua khiếu nại kết quả)</summary>
        public bool ScoredByReferee { get; set; }
        public Guid TournamentId { get; set; }
        public string TournamentName { get; set; } = null!;
        public string? SportName { get; set; }
        public int MatchIndex { get; set; }
        public string RoundName { get; set; } = null!;
        public string Status { get; set; } = null!;
        public Guid? CourtSlotId { get; set; }
        /// <summary>Giờ thi đấu và sân (khi chủ sân đã xếp sân cho trận)</summary>
        public DateTimeOffset? StartTime { get; set; }
        public DateTimeOffset? EndTime { get; set; }
        public Guid? CourtId { get; set; }
        public string? CourtName { get; set; }
        /// <summary>Cơ sở của sân được xếp (giải nhiều cơ sở); null khi chưa xếp sân</summary>
        public string? FacilityName { get; set; }
        /// <summary>READY (đủ 2 bên, chờ tới lượt) | CALLED (đã gọi ra sân) | IN_PLAY (đang đá); null = chưa đủ 2 bên / đã xong</summary>
        public string? LiveState { get; set; }
        public DateTimeOffset? CalledAt { get; set; }
        public DateTimeOffset? StartedAt { get; set; }
        /// <summary>Giờ dự kiến ban đầu khi trận đã bị gọi sớm / dời; null = StartTime chính là giờ dự kiến</summary>
        public DateTimeOffset? PlannedStartTime { get; set; }

        public Guid? Participant1Id { get; set; }
        public string? Participant1Name { get; set; }
        public string? Participant1Avatar { get; set; }
        public string? Participant1Phone { get; set; }

        public Guid? Participant2Id { get; set; }
        public string? Participant2Name { get; set; }
        public string? Participant2Avatar { get; set; }
        public string? Participant2Phone { get; set; }
        /// <summary>Có mặt của từng bên ở trận này: đấu thủ đơn đã điểm danh trận, hoặc ít nhất 1 thành viên đội đã điểm danh trận</summary>
        public bool Participant1CheckedIn { get; set; }
        public bool Participant2CheckedIn { get; set; }

        public Guid? WinnerId { get; set; }
        public string? WinnerName { get; set; }

        public List<MatchSetScoreResponse> Scores { get; set; } = new();
        /// <summary>Trọng tài được phân công trận (chỉ họ, Ban tổ chức và Admin được ghi điểm)</summary>
        public List<MatchOfficialResponse> Officials { get; set; } = new();
        /// <summary>Người đang xem được ghi điểm trận này (Ban tổ chức / Admin / trọng tài được phân công)</summary>
        public bool CanScore { get; set; }
        /// <summary>Giới hạn nhập tỉ số theo môn của giải (số hiệp tối đa, điểm tối đa mỗi hiệp...)</summary>
        public SportScoringLimits? Scoring { get; set; }
        /// <summary>Elo 2 bên và % thắng dự đoán; null khi chưa đủ 2 đấu thủ hoặc trận xử thua không ra sân</summary>
        public MatchPredictionResponse? Prediction { get; set; }
        /// <summary>Tỉ số 2 bên tự báo đang chờ xử lý (rỗng khi không có); 2 dòng khi 2 bên gửi 2 tỉ số khác nhau</summary>
        public List<MatchScoreReportResponse> ScoreReports { get; set; } = new();
        /// <summary>Người đang xem được gửi tỉ số trận này với tư cách đấu thủ / đội trưởng (POST /matches/{id}/score-report)</summary>
        public bool CanReportScore { get; set; }
        /// <summary>Người đang xem được xác nhận hoặc phản đối tỉ số đối thủ gửi</summary>
        public bool CanRespondScore { get; set; }
    }

    /// <summary>Elo 2 bên và % thắng dự đoán theo Elo của 1 trận (trận đã tính Elo: Elo trước trận)</summary>
    public class MatchPredictionResponse
    {
        public int Participant1Elo { get; set; }
        /// <summary>Số trận giải đã tính Elo tới hiện tại</summary>
        public int Participant1RatedMatches { get; set; }
        public int Participant1WinPercent { get; set; }
        public int Participant2Elo { get; set; }
        public int Participant2RatedMatches { get; set; }
        public int Participant2WinPercent { get; set; }
        /// <summary>Có bên chưa đủ 10 trận tính Elo (Elo tạm tính): FE làm mờ thanh %</summary>
        public bool IsLowConfidence { get; set; }
    }

    /// <summary>Tỉ số do 1 bên tự báo</summary>
    public class MatchScoreReportResponse
    {
        public Guid Id { get; set; }
        /// <summary>Bên gửi (participant1Id hoặc participant2Id của trận)</summary>
        public Guid ParticipantId { get; set; }
        /// <summary>PENDING (chờ đối thủ xác nhận) | EXPIRED (đối thủ không trả lời, chờ Ban tổ chức) | DISPUTED (2 bên không khớp, chờ Ban tổ chức)</summary>
        public string Status { get; set; } = null!;
        public List<MatchSetScoreResponse> Scores { get; set; } = new();
        public DateTimeOffset CreatedAt { get; set; }
        /// <summary>Hết giờ này mà đối thủ không trả lời thì hệ thống tự chốt; null khi không còn PENDING</summary>
        public DateTimeOffset? ConfirmDeadline { get; set; }
        public string? DisputeReason { get; set; }
    }

    /// <summary>Một trận trong lịch thi đấu của tôi</summary>
    public class MyMatchResponse
    {
        public Guid MatchId { get; set; }
        public Guid TournamentId { get; set; }
        public string TournamentName { get; set; } = null!;
        public string RoundName { get; set; } = null!;
        public string Status { get; set; } = null!;
        public DateTimeOffset? StartTime { get; set; }
        public DateTimeOffset? EndTime { get; set; }
        public string? CourtName { get; set; }
        /// <summary>READY | CALLED (đã mời ra sân) | IN_PLAY; null = chưa đủ 2 bên / đã xong</summary>
        public string? LiveState { get; set; }
        public DateTimeOffset? CalledAt { get; set; }
        public Guid FacilityId { get; set; }
        public string? FacilityName { get; set; }
        public string? FacilityAddress { get; set; }
        /// <summary>Bên của tôi / đối thủ (tên VĐV hoặc tên đội); null = chưa xác định</summary>
        public string? MySideName { get; set; }
        public string? OpponentName { get; set; }
        public string? WinnerName { get; set; }
        /// <summary>Mã QR điểm danh trận này trên vé của tôi (TM-...); null khi trận đã xong / giải bị hủy / chưa có vé</summary>
        public string? QrCode { get; set; }
        /// <summary>Tôi đã được điểm danh trận này</summary>
        public bool IsCheckedIn { get; set; }
        /// <summary>Tôi được gửi tỉ số trận này (cùng quy tắc với canReportScore của chi tiết trận)</summary>
        public bool CanReportScore { get; set; }
        /// <summary>Đối thủ đã gửi tỉ số, đang chờ tôi xác nhận hoặc phản đối</summary>
        public bool CanRespondScore { get; set; }
        /// <summary>Nhắc di chuyển khi trận liền trước của tôi trong ngày ở cơ sở khác; null = không phải đi, trận đã xong hoặc cơ sở thiếu tọa độ</summary>
        public MatchTravelResponse? Travel { get; set; }
    }

    /// <summary>Đi từ cơ sở của trận liền trước tới cơ sở của trận này</summary>
    public class MatchTravelResponse
    {
        public Guid FromMatchId { get; set; }
        public string? FromFacilityName { get; set; }
        /// <summary>Quãng đường ước tính</summary>
        public double DistanceKm { get; set; }
        public int TravelMinutes { get; set; }
        /// <summary>Nên xuất phát trước giờ này để có mặt lúc gọi trận ra sân</summary>
        public DateTimeOffset DepartBy { get; set; }
    }

    public class MatchSetScoreResponse
    {
        public int SetNumber { get; set; }
        public int ScoreP1 { get; set; }
        public int ScoreP2 { get; set; }
        /// <summary>true = dòng kết quả loạt sút luân lưu (SetNumber = 99), không phải một hiệp</summary>
        public bool IsTiebreak { get; set; }
    }

    /// <summary>Một ô hồ sơ giải đã nộp</summary>
    public class TournamentDocumentResponse
    {
        /// <summary>RULES | STAFF_LIST | PLAN | CONTRACT</summary>
        public string Type { get; set; } = null!;
        public string Label { get; set; } = null!;
        public string Url { get; set; } = null!;
        /// <summary>Tên file gốc người dùng nộp</summary>
        public string FileName { get; set; } = null!;
    }

    /// <summary>Một ô nộp file khi tạo giải, kèm link tải file mẫu (GET /api/v1/tournaments/document-templates)</summary>
    public class TournamentDocumentTemplateResponse
    {
        public string Type { get; set; } = null!;
        public string Label { get; set; } = null!;
        public string Description { get; set; } = null!;
        public bool Required { get; set; }
        /// <summary>Điều kiện bắt buộc thêm (vd hợp đồng: bắt buộc khi Ban tổ chức không phải chủ sân)</summary>
        public string? RequiredNote { get; set; }
        /// <summary>Đường dẫn tải file mẫu .docx (tương đối, FE ghép với địa chỉ API)</summary>
        public string TemplateUrl { get; set; } = null!;
        public string TemplateFileName { get; set; } = null!;
        /// <summary>Định dạng nhận: .pdf</summary>
        public string Accept { get; set; } = ".pdf";
        public int MaxSizeMb { get; set; }
    }
}
