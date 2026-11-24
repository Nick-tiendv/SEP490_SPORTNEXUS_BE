using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Socials
{
    public class LfgParticipant : Entity<Guid>
    {
        [Required]
        public Guid LfgCardId { get; set; }
        [ForeignKey(nameof(LfgCardId))]
        public LfgCard LfgCard { get; set; } = null!;

        public Guid? UserId { get; set; }
        [ForeignKey(nameof(UserId))]
        public Account? User { get; set; }

        public Guid? TeamId { get; set; }
        [ForeignKey(nameof(TeamId))]
        public Team? Team { get; set; }

        [Required]
        [MaxLength(20)]
        public LfgParticipantStatus Status { get; set; } = LfgParticipantStatus.PENDING;
        public string? QrCode { get; set; }
        public bool IsCheckedIn { get; set; } = false;

        /// <summary>Số tiền người chơi đã trả (đang tạm giữ hoặc đã chuyển cho chủ kèo)</summary>
        [Column(TypeName = "decimal(18,2)")]
        public decimal AmountPaid { get; set; }

        /// <summary>PENDING | HELD (đang tạm giữ) | RELEASED (đã chuyển chủ kèo) | REFUNDED</summary>
        [MaxLength(20)]
        public PaymentStatus PaymentStatus { get; set; } = PaymentStatus.PENDING;

        /// <summary>Thời điểm tiền tạm giữ được chốt: chuyển cho chủ kèo hoặc hoàn lại người chơi</summary>
        public DateTimeOffset? SettledAt { get; set; }

        /// <summary>Kèo đối kháng: phe A (phe chủ kèo) hoặc B (đối thủ)</summary>
        [MaxLength(1)]
        public string? Side { get; set; }

        /// <summary>Người đã mời người này đi cùng (chủ kèo hoặc người nhận nhiều suất); null = tự nhận suất</summary>
        public Guid? InvitedById { get; set; }

        /// <summary>Người trả hộ suất này (tiền nằm trong phần AmountPaid của người trả hộ); null = tự trả</summary>
        public Guid? PaidById { get; set; }

        /// <summary>Hạn tự xác nhận và trả tiền khi đang INVITED</summary>
        public DateTimeOffset? InviteExpiresAt { get; set; }

        /// <summary>Lý do người chơi tự hủy suất</summary>
        [MaxLength(500)]
        public string? CancelReason { get; set; }

        public DateTimeOffset JoinedAt { get; set; } = DateTimeOffset.UtcNow;
        public DateTimeOffset? RespondedAt { get; set; }
    }
}