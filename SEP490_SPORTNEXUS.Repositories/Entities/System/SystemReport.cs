using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Bookings;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.System
{
    public class SystemReport : Entity<Guid>
    {
        public Guid ReporterId { get; set; }
        [ForeignKey(nameof(ReporterId))]
        public Account Reporter { get; set; } = null!;

        public ReportTargetType TargetType { get; set; }

        public Guid? BookingId { get; set; }
        [ForeignKey(nameof(BookingId))]
        public Booking? Booking { get; set; }

        public Guid? FacilityId { get; set; }
        [ForeignKey(nameof(FacilityId))]
        public Facility? Facility { get; set; }

        public Guid? TargetUserId { get; set; }
        [ForeignKey(nameof(TargetUserId))]
        public Account? TargetUser { get; set; }

        /// <summary>
        /// Optional ID of other target entities (e.g., CommunityPost.Id, LfgCard.Id)
        /// </summary>
        public Guid? TargetObjectId { get; set; }

        [MaxLength(100)]
        public string Reason { get; set; } = null!;

        [MaxLength(2000)]
        public string Description { get; set; } = null!;

        /// <summary>
        /// JSON-serialized list of image URLs submitted by the reporter as evidence
        /// </summary>
        public string? EvidenceImageUrls { get; set; }

        /// <summary>
        /// Requested refund percentage (0 - 100) when TargetType == BOOKING
        /// </summary>
        public int? RequestedRefundPercentage { get; set; }

        public ReportStatus Status { get; set; } = ReportStatus.PENDING;

        // --- CourtOwner Explanation (Part 2) ---
        [MaxLength(2000)]
        public string? OwnerResponse { get; set; }

        /// <summary>
        /// JSON-serialized list of evidence image URLs submitted by the CourtOwner
        /// </summary>
        public string? OwnerEvidenceUrls { get; set; }

        public DateTimeOffset? OwnerRespondedAt { get; set; }

        // --- Admin Resolution (Part 3) ---
        [MaxLength(2000)]
        public string? AdminNote { get; set; }

        public Guid? ResolvedByAdminId { get; set; }
        [ForeignKey(nameof(ResolvedByAdminId))]
        public Account? ResolvedByAdmin { get; set; }

        public DateTimeOffset? ResolvedAt { get; set; }

        public int? AppliedRefundPercentage { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal? RefundedAmount { get; set; }

        /// <summary>
        /// Ticket hệ thống tự tạo khi 1 người bị rớt quá nhiều điểm Fair Play trong 1 trận (nghi review bombing): số điểm đang treo,
        /// chưa trừ. Admin xử lý RESOLVE_NO_REFUND thì trừ, REJECT thì bỏ. TargetObjectId = trận (BookingId / LfgCardId)
        /// </summary>
        [Column(TypeName = "decimal(18,2)")]
        public decimal? PendingFairPlayDelta { get; set; }

        // --- Khiếu nại trận giải đấu (TargetType == MATCH) ---
        /// <summary>Biên bản của trọng tài được phân công cho trận (xác nhận sự việc / thẻ phạt)</summary>
        [MaxLength(2000)]
        public string? RefereeNote { get; set; }
        public DateTimeOffset? RefereeSubmittedAt { get; set; }
        public Guid? RefereeUserId { get; set; }

        /// <summary>Quyết định của Ban tổ chức: lý do / kết luận; trạng thái đơn chuyển RESOLVED_NO_REFUND (chấp nhận) hoặc REJECTED (bác)</summary>
        [MaxLength(2000)]
        public string? OrganizerDecisionNote { get; set; }
        public DateTimeOffset? OrganizerDecidedAt { get; set; }

        /// <summary>Người khiếu nại không đồng ý quyết định của Ban tổ chức (hoặc Ban tổ chức không xử lý quá 24 giờ) nên chuyển Admin phân xử</summary>
        public bool IsEscalatedToAdmin { get; set; } = false;
        [MaxLength(1000)]
        public string? EscalatedReason { get; set; }
        public DateTimeOffset? EscalatedAt { get; set; }
        /// <summary>Admin đã đóng yêu cầu phân xử (lúc đó Elo của trận mới được tính)</summary>
        public DateTimeOffset? EscalationClosedAt { get; set; }

        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
        public DateTimeOffset? UpdatedAt { get; set; }
    }
}

