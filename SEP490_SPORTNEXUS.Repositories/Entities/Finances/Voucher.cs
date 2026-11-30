using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances
{
    /// <summary>
    /// Mã giảm giá của người chơi (hệ thống chịu phần giảm), hiển thị trong ví. Nguồn cấp: xem Source.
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

        /// <summary>OWNER_CANCEL | FORCE_MAJEURE | LFG_HOST_CANCEL | ADMIN (VoucherSources)</summary>
        [Required, MaxLength(20)]
        public string Source { get; set; } = VoucherSources.Admin;

        /// <summary>Đơn dẫn tới việc cấp mã: đơn bị chủ sân hủy / đơn bị khiếu nại (null nếu Admin tạo tay)</summary>
        public Guid? SourceBookingId { get; set; }

        /// <summary>Admin tạo mã (chỉ có với Source = ADMIN)</summary>
        public Guid? CreatedById { get; set; }

        /// <summary>Chỉ dùng được khi đặt sân ở cơ sở này (mã đền bù chủ sân hủy); null = dùng ở mọi cơ sở</summary>
        public Guid? FacilityId { get; set; }

        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    }
}
