using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.System
{
    public class NotificationLog : Entity<Guid>
    {
        public Guid UserId { get; set; }
        [ForeignKey(nameof(UserId))]
        public Account User { get; set; } = null!;

        [MaxLength(255)]
        public string Title { get; set; } = null!;

        public string Body { get; set; } = null!;

        /// <summary>Nhóm thông báo, xem NotificationTypes (BOOKING, LFG, TEAM, ... , SYSTEM)</summary>
        [MaxLength(50)]
        public string Type { get; set; } = "SYSTEM";

        /// <summary>Loại đối tượng được nhắc tới (xem NotificationReferenceTypes) để FE mở đúng màn hình</summary>
        [MaxLength(50)]
        public string? ReferenceType { get; set; }
        public Guid? ReferenceId { get; set; }

        /// <summary>Trận đấu được nhắc tới, khi thông báo giải đấu (ReferenceType = TOURNAMENT) nói về đúng 1 trận</summary>
        public Guid? MatchId { get; set; }

        /// <summary>Đợt thông báo hệ thống của Admin sinh ra thông báo này (null = thông báo nghiệp vụ)</summary>
        public Guid? BroadcastId { get; set; }

        public bool IsRead { get; set; } = false;
        public DateTimeOffset? ReadAt { get; set; }

        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    }
}