using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities
{
    public class RefreshToken : Entity<Guid>
    {
        public Guid AccountId { get; set; }

        [ForeignKey("AccountId")]
        public Account Account { get; set; } = null!;

        [Required]
        [MaxLength(255)]
        public string Token { get; set; } = null!;

        public DateTimeOffset ExpiresAt { get; set; }

        public bool IsRevoked { get; set; } = false;

        /// <summary>Phiên đăng nhập (1 máy): giữ nguyên qua các lần làm mới token, ghi vào claim "sid" của access token</summary>
        public Guid SessionId { get; set; }

        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    }
}

