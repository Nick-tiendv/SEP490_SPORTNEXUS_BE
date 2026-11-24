using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances
{
    /// <summary>
    /// Mã giảm giá của người chơi. Hiện được cấp khi chủ sân hủy đơn (hệ thống chịu phần giảm), hiển thị trong ví.
    /// </summary>
    public class Voucher : Entity<Guid>
    {
        [Required]
        public Guid UserId { get; set; }

        [ForeignKey(nameof(UserId))]
        public Account User { get; set; } = null!;

        /// <summary>Phần trăm giảm (1 - 100)</summary>
        public int DiscountPercent { get; set; }

        /// <summary>ACTIVE | USED | EXPIRED (VoucherStatuses)</summary>
        [Required, MaxLength(20)]
        public string Status { get; set; } = VoucherStatuses.Active;

        public DateTimeOffset ExpiredDate { get; set; }

        /// <summary>Đơn đặt sân bị chủ sân hủy dẫn tới việc cấp mã (null nếu cấp vì lý do khác)</summary>
        public Guid? SourceBookingId { get; set; }

        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    }
}
