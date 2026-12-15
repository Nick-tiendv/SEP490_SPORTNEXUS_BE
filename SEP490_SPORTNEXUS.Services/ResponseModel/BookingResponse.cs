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
        /// <summary>Giờ check-in (giờ VN), null = chưa check-in</summary>
        public DateTimeOffset? CheckedInAt { get; set; }
        /// <summary>Check-in sau giờ bắt đầu quá 15 phút</summary>
        public bool IsLate { get; set; }
        /// <summary>Giờ check-out (giờ VN), null = chưa check-out</summary>
        public DateTimeOffset? CheckedOutAt { get; set; }
        /// <summary>AUTO (hết ca) | OWNER (chủ sân kết thúc ca sớm) | null</summary>
        public string? CheckOutType { get; set; }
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

        /// <summary>Người tham gia đơn (vé đơn). Người chơi kèo LFG không nằm ở đây mà ở Lfg.Participants</summary>
        public List<BookingParticipantResponse> Participants { get; set; } = new();
        public BookingCancellationInfo? Cancellation { get; set; }

        /// <summary>Giờ mở check-in (giờ VN) = giờ chơi - CheckInOpenBeforeMinutes</summary>
        public DateTimeOffset CheckInOpensAt { get; set; }
        /// <summary>Giờ chủ sân kết thúc ca sớm (giờ VN), null = chưa kết thúc sớm</summary>
        public DateTimeOffset? SessionEndedAt { get; set; }
        /// <summary>Chỉ có nghĩa với chủ sân: đang trong khung check-in và còn người chưa check-in</summary>
        public bool CanCheckIn { get; set; }
        /// <summary>Chỉ có nghĩa với chủ sân: đang trong giờ chơi và có người đang check-in</summary>
        public bool CanEndSession { get; set; }
        /// <summary>Chỉ có nghĩa với chủ sân: chủ sân còn hủy được đơn</summary>
        public bool CanCancel { get; set; }
        /// <summary>Giờ khách thực sự rời sân (giờ VN), null = chưa ghi nhận (khách chưa quét check-out)</summary>
        public DateTimeOffset? ActualEndAt { get; set; }
        /// <summary>Số phút chơi lố sau giờ hết ca</summary>
        public int? OvertimeMinutes { get; set; }
        /// <summary>Phụ phí chơi lố thu tại quầy (không trừ ví)</summary>
        public decimal? OvertimeFee { get; set; }
        /// <summary>QR = quét mã check-out | OWNER = chủ sân tự ghi nhận giờ ra</summary>
        public string? OvertimeSource { get; set; }
        /// <summary>Chỉ có nghĩa với chủ sân: còn ghi nhận giờ ra thủ công được (đã hết ca, trong hạn, chưa quét QR check-out, có người đã check-in)</summary>
        public bool CanRecordOvertime { get; set; }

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
        /// <summary>Giờ check-in vé kèo (giờ VN), null = chưa check-in</summary>
        public DateTimeOffset? CheckedInAt { get; set; }
        /// <summary>Check-in sau giờ bắt đầu quá 15 phút</summary>
        public bool IsLate { get; set; }
        public DateTimeOffset? CheckedOutAt { get; set; }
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
        /// <summary>Số người có vé đơn (không tính người chơi kèo LFG)</summary>
        public int ParticipantCount { get; set; }
        /// <summary>Số người có vé đơn đã check-in</summary>
        public int CheckedInCount { get; set; }
        /// <summary>Kèo LFG gắn với đơn, null = không có kèo</summary>
        public Guid? LfgCardId { get; set; }
        /// <summary>Số người chơi đã vào kèo (sẽ tới sân bằng vé kèo)</summary>
        public int LfgAcceptedCount { get; set; }
        /// <summary>Số người chơi kèo đã check-in</summary>
        public int LfgCheckedInCount { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
    }

    public class OwnerBookingListResponse
    {
        public int TotalCount { get; set; }
        public int Page { get; set; }
        public int PageSize { get; set; }
        public int TotalPages { get; set; }
        public decimal TotalActiveRevenue { get; set; }
        /// <summary>4 ô đếm theo trạng thái + doanh thu: theo mọi bộ lọc trừ status (dùng làm số trên tab)</summary>
        public int PendingCount { get; set; }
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

        /// <summary>Số người có vé đơn (không gồm người chơi kèo LFG, họ đếm ở LfgAcceptedCount)</summary>
        public int ParticipantCount { get; set; }
        public int CheckedInCount { get; set; }
        /// <summary>Kèo LFG gắn với đơn (nếu có) và số người chơi kèo đã vào / đã check-in bằng vé kèo</summary>
        public Guid? LfgCardId { get; set; }
        public int LfgAcceptedCount { get; set; }
        public int LfgCheckedInCount { get; set; }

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
        /// <summary>Ô đếm theo trạng thái + doanh thu: theo mọi bộ lọc trừ status (dùng làm số trên tab)</summary>
        public int PendingCount { get; set; }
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
        /// <summary>Khoảng ngày (giờ chơi, giờ Việt Nam) đã thống kê; không truyền thì mặc định 30 ngày gần nhất</summary>
        public DateTime DateFrom { get; set; }
        public DateTime DateTo { get; set; }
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

    /// <summary>Kết quả POST /api/v1/bookings/schedule-conflicts</summary>
    public class ScheduleConflictResponse
    {
        public bool HasConflict { get; set; }
        /// <summary>Câu cảnh báo FE hiện trong popup (null khi không trùng)</summary>
        public string? Message { get; set; }
        public List<ScheduleConflictItem> Conflicts { get; set; } = new();
    }

    public class ScheduleConflictItem
    {
        /// <summary>BOOKING (đơn đặt sân mình đặt / góp tiền) | LFG (kèo mình đang tham gia / chờ duyệt / được mời)</summary>
        public string Type { get; set; } = null!;
        public Guid? BookingId { get; set; }
        public Guid? LfgCardId { get; set; }
        public string FacilityName { get; set; } = null!;
        public string CourtName { get; set; } = null!;
        public DateTimeOffset StartTime { get; set; }
        public DateTimeOffset EndTime { get; set; }
        /// <summary>Trạng thái đơn (PENDING / PAID / CHECKED_IN) hoặc trạng thái của mình trong kèo (ACCEPTED / PENDING / INVITED)</summary>
        public string Status { get; set; } = null!;
    }
}

