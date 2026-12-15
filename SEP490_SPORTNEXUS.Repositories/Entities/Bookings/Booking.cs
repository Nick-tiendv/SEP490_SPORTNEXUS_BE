using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Bookings
{
    public class Booking : Entity<Guid>
    {
        [Required]
        public Guid HostId { get; set; }
        [ForeignKey(nameof(HostId))]
        public Account Host { get; set; } = null!;

        [Required]
        public Guid CourtSlotId { get; set; }
        [ForeignKey(nameof(CourtSlotId))]
        public CourtSlot CourtSlot { get; set; } = null!;

        [Required]
        [Column(TypeName = "decimal(18,2)")]
        public decimal TotalAmount { get; set; }

        /// <summary>Giá gốc của ca (trước chiết khấu). TotalAmount là số khách thực trả (sau chiết khấu)</summary>
        [Column(TypeName = "decimal(18,2)")]
        public decimal OriginalAmount { get; set; }

        /// <summary>Loại chiết khấu áp cho đơn: BULK_BOOKING (gói định kỳ, chủ sân chịu). null = không giảm</summary>
        [MaxLength(30)]
        public string? DiscountType { get; set; }

        public string? DynamicQRCode { get; set; }
        /// <summary>Voucher đơn đang dùng (hệ thống bù DiscountAmount cho chủ sân). Về null khi voucher được trả lại cho khách (hủy đơn / hoàn hết)</summary>
        public Guid? VoucherId { get; set; }

        [ForeignKey(nameof(VoucherId))]
        public Voucher? Voucher { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal DiscountAmount { get; set; } = 0;

        [Required]
        [MaxLength(20)]
        public BookingStatus Status { get; set; } = BookingStatus.PENDING;

        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

        /// <summary>Đã gửi thông báo nhắc sắp tới giờ chơi (tránh nhắc trùng)</summary>
        public DateTimeOffset? ReminderSentAt { get; set; }

        /// <summary>
        /// Chia tiền (split payment): hạn để mọi người trả đủ phần của mình. Quá hạn mà chưa đủ thì đơn tự hủy và hoàn tiền
        /// </summary>
        public DateTimeOffset? PaymentDeadline { get; set; }

        /// <summary>Đã nhắc người đặt trả bù phần còn thiếu trước khi đơn chia tiền tự hủy (tránh nhắc trùng)</summary>
        public DateTimeOffset? SplitReminderSentAt { get; set; }

        /// <summary>
        /// Gói đặt sân định kỳ (từ 4 buổi, cùng sân con, cùng thứ + giờ, các tuần liên tiếp; giảm theo Facility.RecurringDiscountPercent): các đơn cùng gói chung mã này.
        /// Người đặt chỉ hủy được cả gói, trước buổi đầu tiên 48h. null = đơn lẻ
        /// </summary>
        public Guid? RecurringGroupId { get; set; }

        /// <summary>
        /// Thời điểm tiền đơn rời khỏi tiền tạm giữ của người chơi (chuyển cho chủ sân khi chơi xong, hoặc hoàn / chuyển phí hủy khi hủy đơn)
        /// </summary>
        public DateTimeOffset? SettledAt { get; set; }

        /// <summary>Hết ca mà không ai check-in (đánh dấu lúc chốt tiền); không hoàn tiền, không trừ Fair Play</summary>
        public bool IsNoShow { get; set; }

        /// <summary>Tổng tiền người chơi đã trả cho đơn (chốt lúc SettledAt)</summary>
        [Column(TypeName = "decimal(18,2)")]
        public decimal PaidAmount { get; set; }

        /// <summary>Tổng tiền đã hoàn cho người chơi</summary>
        [Column(TypeName = "decimal(18,2)")]
        public decimal RefundedAmount { get; set; }

        /// <summary>Số tiền (đã trừ phí nền tảng) chủ sân đã nhận từ đơn này, gồm cả phí hủy</summary>
        [Column(TypeName = "decimal(18,2)")]
        public decimal OwnerEarning { get; set; }

        /// <summary>Phí nền tảng thu trên đơn này</summary>
        [Column(TypeName = "decimal(18,2)")]
        public decimal PlatformFee { get; set; }

        /// <summary>
        /// % hoa hồng nền tảng chốt lần đầu chuyển tiền cho chủ sân. Các lần tính lại sau đó (hoàn tiền) dùng % này,
        /// không dùng % hiện tại, để Admin đổi hoa hồng không làm thay đổi đơn đã chuyển tiền. null = chưa chuyển tiền
        /// </summary>
        [Column(TypeName = "decimal(5,2)")]
        public decimal? PlatformFeePercent { get; set; }

        // ---- Chơi lố giờ (phụ phí thu tại quầy, chỉ ghi nhận, không trừ ví)
        /// <summary>Giờ khách thực sự rời sân (quét QR check-out hoặc chủ sân ghi nhận), null = chưa ghi nhận</summary>
        public DateTimeOffset? ActualEndAt { get; set; }
        /// <summary>Số phút vượt giờ hết ca</summary>
        public int? OvertimeMinutes { get; set; }
        /// <summary>Phụ phí chơi lố (đã trừ phút miễn phí, làm tròn theo block), thu tại quầy</summary>
        [Column(TypeName = "decimal(18,2)")]
        public decimal? OvertimeFee { get; set; }
        /// <summary>QR = quét mã check-out của khách | OWNER = chủ sân tự ghi nhận giờ ra (khách không quét)</summary>
        [MaxLength(10)]
        public string? OvertimeSource { get; set; }
        public Guid? OvertimeRecordedById { get; set; }

        public ICollection<BookingParticipant> Participants { get; set; } = new List<BookingParticipant>();
    }
}