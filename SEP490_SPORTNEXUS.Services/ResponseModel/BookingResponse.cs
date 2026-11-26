using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    /// <summary>Item hiển thị trong danh sách "Lịch sử đặt sân / Vé của tôi".</summary>
    public class BookingSummaryResponse
    {
        public Guid BookingId { get; set; }
        /// <summary>Đơn thuộc gói đặt định kỳ: chỉ hủy được cả gói, trước buổi đầu tiên 48h. null = đơn lẻ</summary>
        public Guid? RecurringGroupId { get; set; }
        /// <summary>"Host" nếu mình là người đặt, "Participant" nếu được bạn bè mời.</summary>
        public string MyRole { get; set; } = null!;
        public string BookingStatus { get; set; } = null!;
        /// <summary>Hết ca mà không ai check-in</summary>
        public bool IsNoShow { get; set; }
        public string FacilityName { get; set; } = null!;
        public string? FacilityAddress { get; set; }
        public string CourtName { get; set; } = null!;
        public string? SportName { get; set; }
        public DateTimeOffset StartTime { get; set; }
        public DateTimeOffset EndTime { get; set; }
        public decimal TotalAmount { get; set; }
        /// <summary>Số tiền phần của mình trong đơn.</summary>
        public decimal MyAmount { get; set; }
        public string MyPaymentStatus { get; set; } = null!;
        public int ParticipantCount { get; set; }
        /// <summary>Đơn chủ sân tạo tại quầy (gắn vào tài khoản khách theo SĐT): khách không tự hủy trên app</summary>
        public bool IsWalkIn { get; set; }
        /// <summary>Đơn chia tiền PENDING: hạn mọi người góp đủ (giờ VN). Quá hạn đơn tự hủy (job chạy mỗi 5 phút). null = không phải đơn chờ góp</summary>
        public DateTimeOffset? PaymentDeadline { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
    }

    public class BookingParticipantResponse
    {
        public Guid UserId { get; set; }
        public string FullName { get; set; } = null!;
        public string? Phone { get; set; }
        public string? AvatarUrl { get; set; }
        public bool IsHost { get; set; }
        public decimal AmountContributed { get; set; }
        public string PaymentStatus { get; set; } = null!;
        public bool IsCheckedIn { get; set; }
    }

    public class BookingCancellationInfo
    {
        public string Reason { get; set; } = null!;
        public decimal RefundAmount { get; set; }
        public decimal PenaltyAmount { get; set; }
        public DateTimeOffset CancelledAt { get; set; }
    }

    /// <summary>Chi tiết 1 đơn đặt sân.</summary>
    public class BookingDetailResponse
    {
        public Guid BookingId { get; set; }
        /// <summary>Đơn thuộc gói đặt định kỳ: chỉ hủy được cả gói, trước buổi đầu tiên 48h. null = đơn lẻ</summary>
        public Guid? RecurringGroupId { get; set; }
        /// <summary>Giá gốc của ca trước chiết khấu (TotalAmount là số khách thực trả)</summary>
        public decimal OriginalAmount { get; set; }
        /// <summary>BULK_BOOKING = gói định kỳ được giảm 10%. null = không giảm</summary>
        public string? DiscountType { get; set; }
        /// <summary>Voucher đơn đang dùng (null = không dùng hoặc voucher đã được trả lại ví)</summary>
        public Guid? VoucherId { get; set; }
        /// <summary>Số tiền voucher đã giảm cho đơn (0 = không dùng voucher). Hệ thống bù phần này cho chủ sân</summary>
        public decimal VoucherDiscountAmount { get; set; }
        /// <summary>Đơn từng dùng voucher và voucher đã được trả lại ví khách (hủy có hoàn / hoàn hết)</summary>
        public bool VoucherReturned { get; set; }
        public string BookingStatus { get; set; } = null!;
        /// <summary>Hết ca mà không ai check-in</summary>
        public bool IsNoShow { get; set; }
        public string MyRole { get; set; } = null!;
        public bool IsWalkIn { get; set; }
        public string? CustomerNote { get; set; }

        public Guid HostId { get; set; }
        public string HostName { get; set; } = null!;
        public string? HostPhone { get; set; }

        public Guid FacilityId { get; set; }
        public string FacilityName { get; set; } = null!;
        public string? FacilityAddress { get; set; }
        public Guid CourtId { get; set; }
        public string CourtName { get; set; } = null!;
        public string? SportName { get; set; }

        public Guid CourtSlotId { get; set; }
        public DateTimeOffset StartTime { get; set; }
        public DateTimeOffset EndTime { get; set; }

        public decimal TotalAmount { get; set; }
        public decimal PaidAmount { get; set; }
        public decimal PendingAmount { get; set; }
        /// <summary>Đơn chia tiền PENDING: hạn mọi người góp đủ (giờ VN). null = không phải đơn chờ góp</summary>
        public DateTimeOffset? PaymentDeadline { get; set; }
        public DateTimeOffset CreatedAt { get; set; }

        public List<BookingParticipantResponse> Participants { get; set; } = new();
        public BookingCancellationInfo? Cancellation { get; set; }

        /// <summary>Kèo LFG gắn với đơn đặt sân này (null nếu đơn không dùng để ghép kèo)</summary>
        public BookingLfgInfo? Lfg { get; set; }
    }

    public class BookingLfgInfo
    {
        public Guid LfgCardId { get; set; }
        /// <summary>PENDING (đang mở) | FILLED | CANCELLED</summary>
        public string Status { get; set; } = null!;
        public int TotalSlots { get; set; }
        public int RemainingSlots { get; set; }
        public decimal PricePerPerson { get; set; }
        public bool RequireApproval { get; set; }
        /// <summary>Số người đã vào kèo (sẽ đến sân)</summary>
        public int AcceptedCount { get; set; }
        public int CheckedInCount { get; set; }
        public string? CancelReason { get; set; }
        /// <summary>Người đã vào kèo trước, sau đó tới người chờ duyệt / đã rời / bị hủy</summary>
        public List<BookingLfgParticipantInfo> Participants { get; set; } = new();
    }

    public class BookingLfgParticipantInfo
    {
        public Guid UserId { get; set; }
        public string FullName { get; set; } = null!;
        /// <summary>Chỉ trả về cho chủ sân và Admin</summary>
        public string? Phone { get; set; }
        public string? AvatarUrl { get; set; }
        public string Status { get; set; } = null!;
        public string PaymentStatus { get; set; } = null!;
        public decimal AmountPaid { get; set; }
        public bool IsCheckedIn { get; set; }
        public DateTimeOffset JoinedAt { get; set; }
    }

    public class OwnerBookingSummaryResponse
    {
        public Guid BookingId { get; set; }
        public string BookingStatus { get; set; } = null!;
        /// <summary>Hết ca mà không ai check-in</summary>
        public bool IsNoShow { get; set; }
        public bool IsWalkIn { get; set; }
        public Guid FacilityId { get; set; }
        public string FacilityName { get; set; } = null!;
        public Guid CourtId { get; set; }
        public string CourtName { get; set; } = null!;
        public string? SportName { get; set; }
        public Guid CourtSlotId { get; set; }
        public DateTimeOffset StartTime { get; set; }
        public DateTimeOffset EndTime { get; set; }
        public decimal TotalAmount { get; set; }
        public Guid HostId { get; set; }
        public string CustomerName { get; set; } = null!;
        public string? CustomerPhone { get; set; }
        public string? CustomerNote { get; set; }
        public int ParticipantCount { get; set; }
        public int CheckedInCount { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
    }

    public class OwnerBookingListResponse
    {
        public int TotalCount { get; set; }
        public int Page { get; set; }
        public int PageSize { get; set; }
        public int TotalPages { get; set; }
        public decimal TotalActiveRevenue { get; set; }
        public int PaidCount { get; set; }
        public int CheckedInCount { get; set; }
        public int CancelledCount { get; set; }
        public List<OwnerBookingSummaryResponse> Items { get; set; } = new();
    }

    // =========================================================================
    // PHẦN 3: ROLE ADMIN (QUẢN LÝ TOÀN SÀN, THỐNG KÊ & XỬ LÝ KHIẾU NẠI)
    // =========================================================================

    public class AdminBookingSummaryResponse
    {
        public Guid BookingId { get; set; }
        public string BookingStatus { get; set; } = null!;
        /// <summary>Hết ca mà không ai check-in</summary>
        public bool IsNoShow { get; set; }
        public bool IsWalkIn { get; set; }

        public Guid FacilityId { get; set; }
        public string FacilityName { get; set; } = null!;
        public Guid OwnerId { get; set; }
        public string OwnerName { get; set; } = null!;
        public string? OwnerPhone { get; set; }

        public Guid CourtId { get; set; }
        public string CourtName { get; set; } = null!;
        public string? SportName { get; set; }
        public Guid CourtSlotId { get; set; }
        public DateTimeOffset StartTime { get; set; }
        public DateTimeOffset EndTime { get; set; }

        public decimal TotalAmount { get; set; }
        public Guid HostId { get; set; }
        public string CustomerName { get; set; } = null!;
        public string? CustomerPhone { get; set; }
        public string? CustomerNote { get; set; }

        public int ParticipantCount { get; set; }
        public int CheckedInCount { get; set; }

        public string? CancellationReason { get; set; }
        public decimal? RefundAmount { get; set; }
        public decimal? PenaltyAmount { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
    }

    public class AdminBookingListResponse
    {
        public int TotalCount { get; set; }
        public int Page { get; set; }
        public int PageSize { get; set; }
        public int TotalPages { get; set; }
        public decimal TotalActiveRevenue { get; set; }
        public int PaidCount { get; set; }
        public int CheckedInCount { get; set; }
        public int CancelledCount { get; set; }
        public List<AdminBookingSummaryResponse> Items { get; set; } = new();
    }

    public class AdminFacilityBookingRankDto
    {
        public Guid FacilityId { get; set; }
        public string FacilityName { get; set; } = null!;
        public Guid OwnerId { get; set; }
        public string OwnerName { get; set; } = null!;
        public int TotalBookings { get; set; }
        public int ActiveBookings { get; set; }
        public int CancelledBookings { get; set; }
        public decimal ActiveRevenue { get; set; }
    }

    public class AdminCancellationReasonBreakdownDto
    {
        public string Reason { get; set; } = null!;
        public int Count { get; set; }
        public decimal TotalRefunded { get; set; }
        public decimal TotalPenalty { get; set; }
    }

    public class AdminBookingStatisticsResponse
    {
        public int TotalBookings { get; set; }
        public int OnlineBookingsCount { get; set; }
        public int WalkInBookingsCount { get; set; }
        public int PaidBookingsCount { get; set; }
        public int CheckedInBookingsCount { get; set; }
        public int CancelledBookingsCount { get; set; }

        public decimal CancellationRatePercent { get; set; }
        public decimal CheckInRatePercent { get; set; }

        public decimal GrossBookingVolume { get; set; }
        public decimal ActiveRevenue { get; set; }
        public decimal OnlineAppRevenue { get; set; }
        public decimal WalkInCounterRevenue { get; set; }
        public decimal TotalRefundedAmount { get; set; }
        public decimal TotalPenaltyRetainedAmount { get; set; }

        public List<AdminFacilityBookingRankDto> TopFacilities { get; set; } = new();
        public List<AdminCancellationReasonBreakdownDto> CancellationBreakdown { get; set; } = new();
    }
}

