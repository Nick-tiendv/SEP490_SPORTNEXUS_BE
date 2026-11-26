using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments
{
    /// <summary>
    /// Tiền thuê 1 ca sân của giải do người ngoài (không phải chủ sân) tổ chức: tạm giữ trong ví Ban tổ chức từ lúc gửi form.
    /// Đá xong ca thì chuyển cho chủ sân (trừ phí nền tảng); trả ca trước giờ đá thì hoàn theo mốc hủy đặt sân;
    /// bị từ chối / quá hạn duyệt / rút form thì hoàn 100%
    /// </summary>
    public class TournamentCourtRental : Entity<Guid>
    {
        public Guid TournamentId { get; set; }
        [ForeignKey(nameof(TournamentId))]
        public Tournament Tournament { get; set; } = null!;

        public Guid CourtSlotId { get; set; }
        [ForeignKey(nameof(CourtSlotId))]
        public CourtSlot CourtSlot { get; set; } = null!;

        /// <summary>Ban tổ chức trả tiền thuê</summary>
        public Guid PayerId { get; set; }
        /// <summary>Chủ sân nhận tiền thuê</summary>
        public Guid OwnerId { get; set; }

        /// <summary>Giá ca chốt lúc gửi form</summary>
        [Column(TypeName = "decimal(18,2)")]
        public decimal Amount { get; set; }
        [Column(TypeName = "decimal(18,2)")]
        public decimal RefundedAmount { get; set; }
        /// <summary>Chủ sân thực nhận (sau phí nền tảng)</summary>
        [Column(TypeName = "decimal(18,2)")]
        public decimal OwnerEarning { get; set; }
        [Column(TypeName = "decimal(18,2)")]
        public decimal PlatformFee { get; set; }

        /// <summary>HELD (đang giữ) | SETTLED (đã chốt: chuyển chủ sân và / hoặc hoàn Ban tổ chức)</summary>
        [Required, MaxLength(20)]
        public string Status { get; set; } = TournamentRentalStatuses.Held;
        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
        public DateTimeOffset? SettledAt { get; set; }
    }

    public static class TournamentRentalStatuses
    {
        public const string Held = "HELD";
        public const string Settled = "SETTLED";
    }
}
