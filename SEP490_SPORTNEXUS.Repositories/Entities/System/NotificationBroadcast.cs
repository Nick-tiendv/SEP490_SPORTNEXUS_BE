using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.System
{
    /// <summary>
    /// Một đợt thông báo hệ thống do Admin gửi (ngay hoặc hẹn giờ). Khi gửi, mỗi người nhận có 1 NotificationLog trỏ về BroadcastId.
    /// </summary>
    public class NotificationBroadcast : Entity<Guid>
    {
        [Required]
        [MaxLength(255)]
        public string Title { get; set; } = null!;

        [Required]
        public string Body { get; set; } = null!;

        /// <summary>Mọi tài khoản kể cả các Admin khác, trừ người tạo đợt</summary>
        public const string TargetEveryone = "EVERYONE";

        /// <summary>ALL (người chơi + chủ sân) | EVERYONE | PLAYER | OWNER | USERS (danh sách cụ thể trong TargetUserIds)</summary>
        [Required]
        [MaxLength(20)]
        public string Target { get; set; } = "ALL";

        [Column(TypeName = "jsonb")]
        public List<Guid> TargetUserIds { get; set; } = new List<Guid>();

        [MaxLength(50)]
        public string? ReferenceType { get; set; }
        public Guid? ReferenceId { get; set; }

        /// <summary>SCHEDULED | SENT | CANCELLED (hủy trước giờ gửi) | RECALLED (thu hồi sau khi gửi)</summary>
        [Required]
        [MaxLength(20)]
        public string Status { get; set; } = "SCHEDULED";

        public DateTimeOffset? ScheduledAt { get; set; }
        public DateTimeOffset? SentAt { get; set; }
        public int RecipientCount { get; set; }

        public Guid CreatedById { get; set; }
        [ForeignKey(nameof(CreatedById))]
        public Account CreatedBy { get; set; } = null!;

        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
        public DateTimeOffset? RecalledAt { get; set; }
    }
}
