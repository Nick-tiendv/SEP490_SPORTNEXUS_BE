using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    public class ReportReasonOptionResponse
    {
        public string Code { get; set; } = null!;
        public string TargetType { get; set; } = null!;
        public string Title { get; set; } = null!;
        public string Description { get; set; } = null!;
        public int? SuggestedRefundPercentage { get; set; }
    }

    public class ReportSummaryResponse
    {
        public Guid Id { get; set; }
        public Guid ReporterId { get; set; }
        public string ReporterName { get; set; } = null!;
        public string TargetType { get; set; } = null!;
        public Guid? BookingId { get; set; }
        public Guid? FacilityId { get; set; }
        public string? FacilityName { get; set; }
        public string? CourtName { get; set; }
        public DateTimeOffset? BookingStartTime { get; set; }
        public DateTimeOffset? BookingEndTime { get; set; }
        public decimal? BookingTotalAmount { get; set; }
        public Guid? TargetUserId { get; set; }
        public string? TargetUserName { get; set; }
        public Guid? TargetObjectId { get; set; }
        public string Reason { get; set; } = null!;
        public string Description { get; set; } = null!;
        public List<string> EvidenceImageUrls { get; set; } = new();
        public int? RequestedRefundPercentage { get; set; }
        public string Status { get; set; } = null!;
        public bool HasOwnerResponded { get; set; }
        public int? AppliedRefundPercentage { get; set; }
        public decimal? RefundedAmount { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset? UpdatedAt { get; set; }
        /// <summary>Hạn chủ sân phản hồi (CreatedAt + 48 giờ); chỉ có với khiếu nại BOOKING / FACILITY</summary>
        public DateTimeOffset? OwnerResponseDeadline { get; set; }
        /// <summary>Đơn còn mở, chủ sân chưa phản hồi và đã quá hạn phản hồi</summary>
        public bool IsOwnerResponseOverdue { get; set; }
        /// <summary>Đơn đặt sân vãng lai trả tiền tại quầy: không hoàn tiền qua ví được</summary>
        public bool IsWalkInBooking { get; set; }
    }

    public class ReportDetailResponse : ReportSummaryResponse
    {
        public string? ReporterEmail { get; set; }
        public string? ReporterPhone { get; set; }
        public string? BookingStatus { get; set; }
        public string? FacilityAddress { get; set; }

        // CourtOwner response (Part 2)
        public string? OwnerResponse { get; set; }
        public List<string> OwnerEvidenceUrls { get; set; } = new();
        public DateTimeOffset? OwnerRespondedAt { get; set; }

        // Admin resolution (Part 3)
        public string? AdminNote { get; set; }
        public Guid? ResolvedByAdminId { get; set; }
        public string? ResolvedByAdminName { get; set; }
        public DateTimeOffset? ResolvedAt { get; set; }

        // Khiếu nại trận giải đấu
        public string? RefereeNote { get; set; }
        public DateTimeOffset? RefereeSubmittedAt { get; set; }
        public Guid? RefereeUserId { get; set; }
        public string? OrganizerDecisionNote { get; set; }
        public DateTimeOffset? OrganizerDecidedAt { get; set; }
        public bool IsEscalatedToAdmin { get; set; }
        public string? EscalatedReason { get; set; }
        public DateTimeOffset? EscalatedAt { get; set; }
        public DateTimeOffset? EscalationClosedAt { get; set; }
        /// <summary>Ticket nghi dìm điểm Fair Play (hệ thống tạo): điểm đang treo chờ Admin quyết (RESOLVE_NO_REFUND = áp, REJECT = bỏ). null = không phải ticket Fair Play</summary>
        public decimal? PendingFairPlayDelta { get; set; }
    }

    public class OwnerReportListResponse
    {
        public int TotalCount { get; set; }
        public int PendingCount { get; set; }
        public int OwnerRespondedCount { get; set; }
        public int ResolvedRefundedCount { get; set; }
        public int ResolvedNoRefundCount { get; set; }
        public int RejectedOrWithdrawnCount { get; set; }
        public int PageIndex { get; set; }
        public int PageSize { get; set; }
        public List<ReportDetailResponse> Items { get; set; } = new();
    }

    public class AdminReportListResponse
    {
        public int TotalCount { get; set; }
        public int PendingCount { get; set; }
        public int OwnerRespondedCount { get; set; }
        public int ResolvedRefundedCount { get; set; }
        public int ResolvedNoRefundCount { get; set; }
        public int RejectedCount { get; set; }
        public int WithdrawnCount { get; set; }
        /// <summary>Đang chờ Admin = PENDING + OWNER_RESPONDED (cùng số với badge menu pending.openReports)</summary>
        public int OpenCount { get; set; }
        public decimal TotalRefundedAmount { get; set; }
        public int PageIndex { get; set; }
        public int PageSize { get; set; }
        public List<ReportDetailResponse> Items { get; set; } = new();
    }

    public class AdminReportStatisticsResponse
    {
        public int TotalReports { get; set; }
        public int PendingReports { get; set; }
        public int OwnerRespondedReports { get; set; }
        public int ResolvedRefundedReports { get; set; }
        public int ResolvedNoRefundReports { get; set; }
        public int RejectedReports { get; set; }
        public int WithdrawnReports { get; set; }
        /// <summary>Đang chờ Admin = PENDING + OWNER_RESPONDED (cùng số với badge menu pending.openReports)</summary>
        public int OpenReports { get; set; }
        public decimal ResolutionRatePercent { get; set; }
        public decimal TotalDisputeRefundAmount { get; set; }
        public List<ReportTargetTypeCountDto> ByTargetType { get; set; } = new();
        public List<ReportReasonCountDto> ByReason { get; set; } = new();
        public List<TopReportedFacilityDto> TopReportedFacilities { get; set; } = new();
    }

    public class ReportTargetTypeCountDto
    {
        public string TargetType { get; set; } = null!;
        public int Count { get; set; }
    }

    public class ReportReasonCountDto
    {
        public string Reason { get; set; } = null!;
        public int Count { get; set; }
    }

    public class TopReportedFacilityDto
    {
        public Guid FacilityId { get; set; }
        public string FacilityName { get; set; } = null!;
        public Guid OwnerId { get; set; }
        public int TotalReportCount { get; set; }
        public int PendingOrRespondedCount { get; set; }
        public int ResolvedRefundedCount { get; set; }
        public decimal TotalRefundedAmount { get; set; }
    }
}

