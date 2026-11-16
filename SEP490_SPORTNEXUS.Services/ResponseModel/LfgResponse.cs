using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    /// <summary>Yêu cầu hủy kèo đã chốt và kết quả bỏ phiếu</summary>
    public class LfgCancelRequestResponse
    {
        public Guid Id { get; set; }
        public Guid LfgCardId { get; set; }
        public string Reason { get; set; } = null!;
        /// <summary>PENDING | APPROVED | REJECTED | EXPIRED</summary>
        public string Status { get; set; } = null!;
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset ExpiresAt { get; set; }
        public DateTimeOffset? ResolvedAt { get; set; }
        public int TotalVoters { get; set; }
        public int ApprovedCount { get; set; }
        public int RejectedCount { get; set; }
        /// <summary>Phiếu của tôi: true đồng ý, false không đồng ý, null chưa bỏ phiếu</summary>
        public bool? MyVote { get; set; }
        public bool CanVote { get; set; }
        public List<LfgCancelVoteResponse> Votes { get; set; } = new();
    }

    public class LfgCancelVoteResponse
    {
        public Guid UserId { get; set; }
        public string FullName { get; set; } = null!;
        public bool Approve { get; set; }
        public string? Note { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
    }

    /// <summary>Kèo được gợi ý cho người chơi: điểm phù hợp 0 - 100 và lý do</summary>
    public class LfgRecommendationResponse
    {
        public LfgCardSummaryResponse Card { get; set; } = null!;
        public int Score { get; set; }
        public List<string> Reasons { get; set; } = new();
    }

    public class LfgCardSummaryResponse
    {
        public Guid Id { get; set; }
        public Guid BookingId { get; set; }
        public Guid HostId { get; set; }
        public string HostName { get; set; } = null!;
        public string? HostAvatarUrl { get; set; }
        public decimal HostFairPlayScore { get; set; }
        public Guid FacilityId { get; set; }
        public string FacilityName { get; set; } = null!;
        public string? FacilityAddress { get; set; }
        public double? Latitude { get; set; }
        public double? Longitude { get; set; }
        /// <summary>Khoảng cách tới người dùng (km), chỉ có khi truyền lat/lng</summary>
        public double? DistanceKm { get; set; }
        public Guid CourtId { get; set; }
        public string CourtName { get; set; } = null!;
        public Guid SportCategoryId { get; set; }
        public string SportName { get; set; } = null!;
        public DateTimeOffset StartTime { get; set; }
        public DateTimeOffset EndTime { get; set; }
        public string? SkillLevelTag { get; set; }
        public string? Description { get; set; }
        public int TotalSlots { get; set; }
        public int RemainingSlots { get; set; }
        /// <summary>Kèo đối kháng: số người mỗi bên (null = ghép lẻ)</summary>
        public int? SideSize { get; set; }
        /// <summary>Thể thức hiển thị, vd "5v5"</summary>
        public string? Format { get; set; }
        /// <summary>Kèo đội (Team vs Team): đội chủ kèo; null = kèo thường</summary>
        public Guid? HostTeamId { get; set; }
        public string? HostTeamName { get; set; }
        /// <summary>Kèo đội: đội thách đấu đã nhận kèo (null = chưa có)</summary>
        public Guid? ChallengerTeamId { get; set; }
        public string? ChallengerTeamName { get; set; }
        public decimal PricePerPerson { get; set; }
        public bool RequireApproval { get; set; }
        /// <summary>PENDING (đang mở) | FILLED (đủ người) | CANCELLED</summary>
        public string Status { get; set; } = null!;
        /// <summary>Đã qua giờ bắt đầu chơi</summary>
        public bool IsStarted { get; set; }
        /// <summary>Mốc chốt kèo (48 giờ trước giờ chơi): phải đủ người trước mốc này; sau mốc này hủy theo luật kèo đã chốt</summary>
        public DateTimeOffset LockAt { get; set; }
        public bool IsLocked { get; set; }
        /// <summary>Chủ kèo tự hủy được tới mốc này (trước giờ chơi 24 giờ); sau đó phải gửi yêu cầu hủy để mọi người bỏ phiếu</summary>
        public DateTimeOffset HostCancelUntil { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
    }

    public class LfgParticipantResponse
    {
        public Guid UserId { get; set; }
        public string FullName { get; set; } = null!;
        public string? AvatarUrl { get; set; }
        public decimal FairPlayScore { get; set; }
        /// <summary>PENDING | ACCEPTED | REJECTED | LEFT | REMOVED | CANCELLED</summary>
        public string Status { get; set; } = null!;
        /// <summary>PENDING | HELD (đang tạm giữ trong ví người chơi) | RELEASED (đã chuyển cho chủ kèo) | REFUNDED</summary>
        public string PaymentStatus { get; set; } = null!;
        public decimal AmountPaid { get; set; }
        /// <summary>Thời điểm tiền tạm giữ được chuyển cho chủ kèo hoặc hoàn lại</summary>
        public DateTimeOffset? SettledAt { get; set; }
        public bool IsCheckedIn { get; set; }
        public DateTimeOffset JoinedAt { get; set; }
        /// <summary>Kèo đối kháng: phe A (phe chủ kèo) hoặc B</summary>
        public string? Side { get; set; }
        public Guid? InvitedById { get; set; }
        public string? InvitedByName { get; set; }
        /// <summary>Người trả hộ suất này (null = tự trả)</summary>
        public Guid? PaidById { get; set; }
        public string? PaidByName { get; set; }
        /// <summary>Hạn xác nhận khi Status = INVITED</summary>
        public DateTimeOffset? InviteExpiresAt { get; set; }
    }

    public class LfgCardDetailResponse : LfgCardSummaryResponse
    {
        public decimal BookingTotalAmount { get; set; }
        public int AcceptedCount { get; set; }
        public int PendingCount { get; set; }
        public DateTimeOffset? CancelledAt { get; set; }
        public string? CancelReason { get; set; }
        /// <summary>Người xem có phải chủ kèo không</summary>
        public bool IsHost { get; set; }
        /// <summary>Trạng thái của người xem trong kèo (null nếu chưa tham gia)</summary>
        public string? MyStatus { get; set; }
        /// <summary>Công khai: người đã vào kèo. Chủ kèo: tất cả (kể cả đang chờ duyệt / đã rời)</summary>
        public List<LfgParticipantResponse> Participants { get; set; } = new();
        /// <summary>Số người đang được giữ chỗ chờ tự xác nhận (INVITED)</summary>
        public int InvitedCount { get; set; }
        /// <summary>Kèo đối kháng: số chỗ còn trống của phe A / phe B (đã tính chủ kèo vào phe A)</summary>
        public int? RemainingSideA { get; set; }
        public int? RemainingSideB { get; set; }
    }

    public class AdminLfgListItemResponse : LfgCardSummaryResponse
    {
        public string? HostPhone { get; set; }
        public int AcceptedCount { get; set; }
        public int PendingCount { get; set; }
        /// <summary>Tổng tiền thu từ người tham gia chưa hoàn = HeldAmount + ReleasedAmount</summary>
        public decimal TotalCollected { get; set; }
        /// <summary>Tiền đang tạm giữ trong ví người chơi, chưa chuyển cho chủ kèo</summary>
        public decimal HeldAmount { get; set; }
        /// <summary>Tiền đã chuyển cho chủ kèo</summary>
        public decimal ReleasedAmount { get; set; }
        public string BookingStatus { get; set; } = null!;
        /// <summary>Đang mở nhưng đã qua giờ chơi mà chưa đủ người</summary>
        public bool IsExpired { get; set; }
        public DateTimeOffset? CancelledAt { get; set; }
        public string? CancelReason { get; set; }
    }

    public class AdminLfgTransactionResponse
    {
        public Guid Id { get; set; }
        public Guid UserId { get; set; }
        public string UserName { get; set; } = null!;
        public string Type { get; set; } = null!;
        public decimal Amount { get; set; }
        public string Status { get; set; } = null!;
        /// <summary>BOOKING = giao dịch của đơn đặt sân, LFG = giao dịch của kèo</summary>
        public string Source { get; set; } = null!;
        public DateTimeOffset CreatedAt { get; set; }
    }

    public class AdminLfgDetailResponse : AdminLfgListItemResponse
    {
        public string? HostEmail { get; set; }
        public decimal BookingTotalAmount { get; set; }
        public List<LfgParticipantResponse> Participants { get; set; } = new();
        public List<AdminLfgTransactionResponse> Transactions { get; set; } = new();
    }

    public class LfgSportStatisticsItem
    {
        public Guid SportCategoryId { get; set; }
        public string SportName { get; set; } = null!;
        public int CardCount { get; set; }
        public int FilledCount { get; set; }
    }

    public class AdminLfgStatisticsResponse
    {
        public int TotalCards { get; set; }
        public int OpenCards { get; set; }
        public int FilledCards { get; set; }
        public int CancelledCards { get; set; }
        public int ExpiredCards { get; set; }
        /// <summary>% kèo đủ người trên số kèo không bị hủy</summary>
        public double FillRate { get; set; }
        /// <summary>% suất đã có người trên tổng suất của các kèo không bị hủy</summary>
        public double SlotFillRate { get; set; }
        public int ActiveParticipants { get; set; }
        /// <summary>Tổng tiền thu từ người tham gia chưa hoàn = TotalHeld + TotalReleased</summary>
        public decimal TotalCollected { get; set; }
        /// <summary>Tiền đang tạm giữ trong ví người chơi, chưa chuyển cho chủ kèo</summary>
        public decimal TotalHeld { get; set; }
        /// <summary>Tiền đã chuyển cho chủ kèo</summary>
        public decimal TotalReleased { get; set; }
        /// <summary>Kèo tạo trong tháng hiện tại (giờ Việt Nam)</summary>
        public int NewCardsThisMonth { get; set; }
        public List<LfgSportStatisticsItem> TopSports { get; set; } = new();
    }

    public class LfgJoinedCardResponse : LfgCardSummaryResponse
    {
        public string MyStatus { get; set; } = null!;
        /// <summary>PENDING | HELD | RELEASED | REFUNDED</summary>
        public string MyPaymentStatus { get; set; } = null!;
        public decimal MyAmountPaid { get; set; }
        public DateTimeOffset? MySettledAt { get; set; }
        public bool MyIsCheckedIn { get; set; }
        /// <summary>Thời điểm tôi nhận suất / được mời vào kèo</summary>
        public DateTimeOffset MyJoinedAt { get; set; }
    }

    public class LfgQrTicketResponse
    {
        public Guid LfgCardId { get; set; }
        public string QrCode { get; set; } = null!;
        public string FacilityName { get; set; } = null!;
        public string CourtName { get; set; } = null!;
        public DateTimeOffset StartTime { get; set; }
        public DateTimeOffset EndTime { get; set; }
        public bool IsCheckedIn { get; set; }
    }
}
