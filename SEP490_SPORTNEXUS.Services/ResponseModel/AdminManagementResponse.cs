using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    public class FairPlayUserItemResponse
    {
        public Guid UserId { get; set; }
        public string FullName { get; set; } = null!;
        public string Username { get; set; } = null!;
        public string? AvatarUrl { get; set; }
        public string? Role { get; set; }
        public decimal FairPlayScore { get; set; }
        public int RatingCount { get; set; }
        public int LowRatingCount { get; set; }
        /// <summary>Đang không nhận được suất Flash Claim (điểm dưới ngưỡng hoặc bị cấm)</summary>
        public bool IsClaimBlocked { get; set; }
        public bool IsClaimBanned { get; set; }
        public string? ClaimBanReason { get; set; }
        public DateTimeOffset? ClaimBannedUntil { get; set; }
        public bool IsActive { get; set; }
    }

    public class FairPlayRatingItemResponse
    {
        public Guid Id { get; set; }
        public Guid ReviewerId { get; set; }
        public string? ReviewerName { get; set; }
        public Guid RevieweeId { get; set; }
        public string? RevieweeName { get; set; }
        public Guid ContextId { get; set; }
        public int Score { get; set; }
        public string? Comment { get; set; }
        /// <summary>Lý do của đánh giá 1-2 sao</summary>
        public int? ReasonId { get; set; }
        public bool IsHidden { get; set; }
        public string? HiddenReason { get; set; }
        public DateTimeOffset? HiddenAt { get; set; }
        public string? HiddenByName { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        /// <summary>
        /// Chỉ có ở kết quả ẩn / hiện: trận (ContextId) đã chốt điểm Fair Play nên ẩn / hiện không tự đổi điểm.
        /// FE mở hộp điều chỉnh điểm (POST /admin/fair-play/users/{RevieweeId}/adjust) cho người bị đánh giá
        /// </summary>
        public bool? ContextSettled { get; set; }
    }

    public class FairPlayAdjustmentItemResponse
    {
        public Guid Id { get; set; }
        public decimal Delta { get; set; }
        public string Reason { get; set; } = null!;
        public string Source { get; set; } = null!;
        public Guid? ReferenceId { get; set; }
        public Guid? CreatedById { get; set; }
        public string? CreatedByName { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
    }

    public class FairPlayUserDetailResponse : FairPlayUserItemResponse
    {
        /// <summary>Trung bình sao (1-5) các đánh giá chưa bị ẩn</summary>
        public decimal? AverageRating { get; set; }
        /// <summary>Phần điểm từ đánh giá (thang 100)</summary>
        public decimal RatingScore { get; set; }
        public decimal TotalAdjustment { get; set; }
        public decimal MinClaimScore { get; set; }
        public int RatingsGiven { get; set; }
        public List<FairPlayRatingItemResponse> Ratings { get; set; } = new();
        public List<FairPlayAdjustmentItemResponse> Adjustments { get; set; } = new();
    }

    public class FairPlayStatisticsResponse
    {
        public decimal MinClaimScore { get; set; }
        public decimal AverageScore { get; set; }
        public int TotalUsers { get; set; }
        public int BelowThresholdUsers { get; set; }
        public int ClaimBannedUsers { get; set; }
        public int TotalRatings { get; set; }
        public int HiddenRatings { get; set; }
        public int RatingsLast30Days { get; set; }
        /// <summary>Số người theo khoảng điểm: 0-49, 50-69, 70-89, 90-100</summary>
        public Dictionary<string, int> ScoreDistribution { get; set; } = new();
    }

    public class AdminTournamentItemResponse
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = null!;
        public string Status { get; set; } = null!;
        public string Format { get; set; } = null!;
        public string CategoryType { get; set; } = null!;
        public Guid FacilityId { get; set; }
        public string? FacilityName { get; set; }
        public Guid OwnerId { get; set; }
        public string? OwnerName { get; set; }
        /// <summary>Ban tổ chức (chủ sân, hoặc người chơi gửi yêu cầu tổ chức)</summary>
        public Guid OrganizerId { get; set; }
        public string? OrganizerName { get; set; }
        /// <summary>APPROVED | PENDING_ADMIN (chờ Admin duyệt) | REJECTED</summary>
        public string ApprovalStatus { get; set; } = null!;
        public string? ApprovalNote { get; set; }
        /// <summary>Chủ sân đã đồng ý cho tổ chức tại cơ sở (null = chưa / chủ sân tự tổ chức)</summary>
        public DateTimeOffset? OwnerApprovedAt { get; set; }
        public string? OwnerNote { get; set; }
        /// <summary>Hợp đồng thuê sân Ban tổ chức nộp (null khi chủ sân tự tổ chức)</summary>
        public string? ContractFileUrl { get; set; }
        /// <summary>Hồ sơ Ban tổ chức nộp theo ô (điều lệ, nhân sự, kế hoạch, hợp đồng) kèm tên file gốc</summary>
        public List<TournamentDocumentResponse> Documents { get; set; } = new();
        public DateTimeOffset? StartDate { get; set; }
        public DateTimeOffset? EndDate { get; set; }
        public Guid CategoryId { get; set; }
        public string? CategoryName { get; set; }
        public int ParticipantCount { get; set; }
        public decimal PrizeFundAmount { get; set; }
        public decimal PrizePaidAmount { get; set; }
        public bool IsLocked { get; set; }
        public string? LockReason { get; set; }
        public DateTimeOffset? CancelledAt { get; set; }
        public string? CancelReason { get; set; }
        public DateTimeOffset? SettledAt { get; set; }
        /// <summary>Hạn Admin duyệt (24h từ lúc gửi); quá hạn giải tự bị từ chối</summary>
        public DateTimeOffset? ApprovalDeadline { get; set; }
        /// <summary>Khác null: giải quá ngày kết thúc 48h chưa có kết quả, chờ Admin chốt lệ phí (settle-overdue)</summary>
        public DateTimeOffset? AwaitingAdminSettlementAt { get; set; }
        /// <summary>Chỉ có khi Admin vừa duyệt giải: kết quả khóa các ca Ban tổ chức đã chọn (null nếu không duyệt)</summary>
        public TournamentCourtBlockResultResponse? CourtReservation { get; set; }
    }

    public class AdminTournamentStatisticsResponse
    {
        public int TotalTournaments { get; set; }
        /// <summary>Giải OPEN đã được duyệt công khai (không gồm giải chờ duyệt / bị từ chối)</summary>
        public int Open { get; set; }
        public int InProgress { get; set; }
        public int Finished { get; set; }
        public int Cancelled { get; set; }
        public int Locked { get; set; }
        /// <summary>Yêu cầu tổ chức giải đang chờ Admin duyệt (PENDING_ADMIN)</summary>
        public int PendingAdminApproval { get; set; }
        /// <summary>Yêu cầu đang chờ chủ sân đồng ý (PENDING_OWNER)</summary>
        public int PendingOwnerApproval { get; set; }
        public int Rejected { get; set; }
        /// <summary>Giải quá hạn chưa có kết quả, chờ Admin chốt (awaitingAdminSettlementAt != null)</summary>
        public int AwaitingSettlement { get; set; }
        public int TotalParticipants { get; set; }
        public decimal EntryFeesToOwners { get; set; }
        public decimal EntryFeesRefunded { get; set; }
        public decimal PrizeFundsHeld { get; set; }
        public decimal PrizesPaid { get; set; }
        public List<AdminTournamentTopFacility> TopFacilities { get; set; } = new();
    }

    public class AdminTournamentTopFacility
    {
        public Guid FacilityId { get; set; }
        public string? FacilityName { get; set; }
        public int TournamentCount { get; set; }
    }

    public class AdminDashboardResponse
    {
        public DateTime From { get; set; }
        public DateTime To { get; set; }
        public DashboardUsers Users { get; set; } = new();
        public DashboardFacilities Facilities { get; set; } = new();
        public DashboardBookings Bookings { get; set; } = new();
        public DashboardRevenue Revenue { get; set; } = new();
        public DashboardTournaments Tournaments { get; set; } = new();
        public DashboardLfg Lfg { get; set; } = new();
        public DashboardPending Pending { get; set; } = new();
        public List<AdminDashboardDayItem> ByDay { get; set; } = new();
    }

    public class DashboardUsers
    {
        public int Total { get; set; }
        public int Players { get; set; }
        public int Owners { get; set; }
        public int Admins { get; set; }
        public int Locked { get; set; }
        public int NewInRange { get; set; }
        public int ClaimBanned { get; set; }
        public int BelowFairPlayThreshold { get; set; }
    }

    public class DashboardFacilities
    {
        public int Total { get; set; }
        public int Approved { get; set; }
        public int Pending { get; set; }
        public int Rejected { get; set; }
        public int Courts { get; set; }
    }

    public class DashboardBookings
    {
        public int InRange { get; set; }
        public int Paid { get; set; }
        public int CheckedIn { get; set; }
        public int Cancelled { get; set; }
        public int Pending { get; set; }
        /// <summary>% đơn bị hủy trong kỳ</summary>
        public decimal CancelRate { get; set; }
    }

    public class DashboardRevenue
    {
        public decimal BookingGrossValue { get; set; }
        public decimal PlatformRevenue { get; set; }
        public decimal BookingCommissionRevenue { get; set; }
        public decimal TournamentCommissionRevenue { get; set; }
        public decimal PromotionRevenue { get; set; }
        public decimal OwnerBookingEarnings { get; set; }
        public decimal TotalDeposits { get; set; }
        public decimal WithdrawalsCompleted { get; set; }
        public decimal TotalWalletBalance { get; set; }
        public decimal TotalFrozenBalance { get; set; }
        public decimal CurrentBookingFeePercent { get; set; }
    }

    public class DashboardTournaments
    {
        public int Total { get; set; }
        public int Open { get; set; }
        public int InProgress { get; set; }
        public int Finished { get; set; }
        public int Cancelled { get; set; }
        public int Locked { get; set; }
    }

    public class DashboardLfg
    {
        public int CreatedInRange { get; set; }
        public int Open { get; set; }
        public int Filled { get; set; }
        public int Cancelled { get; set; }
    }

    public class DashboardPending
    {
        public int FacilityApprovals { get; set; }
        /// <summary>Yêu cầu tổ chức giải chờ Admin duyệt (PENDING_ADMIN)</summary>
        public int TournamentApprovals { get; set; }
        /// <summary>Giải quá hạn chờ Admin chốt</summary>
        public int TournamentSettlements { get; set; }
        /// <summary>Bằng chứng thành tích khảo sát Elo chờ duyệt</summary>
        public int SkillEvidence { get; set; }
        /// <summary>Hồ sơ Elo bị gắn cờ nghi khai sai trình độ</summary>
        public int FlaggedRatings { get; set; }
        public int OwnerVerifications { get; set; }
        public int Withdrawals { get; set; }
        public decimal WithdrawalAmount { get; set; }
        public int OpenReports { get; set; }
    }

    public class AdminDashboardDayItem
    {
        public DateTime Date { get; set; }
        public int NewUsers { get; set; }
        public int Bookings { get; set; }
        public decimal BookingGrossValue { get; set; }
    }
}
