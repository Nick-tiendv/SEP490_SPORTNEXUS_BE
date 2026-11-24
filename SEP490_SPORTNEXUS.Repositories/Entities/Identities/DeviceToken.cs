using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities
{
    /// <summary>Token Firebase Cloud Messaging của 1 thiết bị đã đăng nhập (gửi push khi app chạy nền / đã tắt)</summary>
    public class DeviceToken : Entity<Guid>
    {
        public Guid AccountId { get; set; }
        [ForeignKey(nameof(AccountId))]
        public Account Account { get; set; } = null!;

        [Required]
        [MaxLength(512)]
        public string Token { get; set; } = null!;

        /// <summary>ANDROID | IOS | WEB</summary>
        [MaxLength(10)]
        public string Platform { get; set; } = "ANDROID";

        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
        public DateTimeOffset LastSeenAt { get; set; } = DateTimeOffset.UtcNow;
    }
}
