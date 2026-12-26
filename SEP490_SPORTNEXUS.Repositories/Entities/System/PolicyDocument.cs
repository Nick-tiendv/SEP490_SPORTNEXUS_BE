using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using System;
using System.ComponentModel.DataAnnotations;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.System
{
    /// <summary>Văn bản chính sách công khai (điều khoản dịch vụ, chính sách bảo mật...), mỗi văn bản 1 file PDF. Link bản cũ nằm trong AuditLogs</summary>
    public class PolicyDocument : Entity<Guid>
    {
        /// <summary>Điều khoản dịch vụ, hiện ở màn đăng ký (chỉ có 1)</summary>
        public const string Terms = "TERMS";
        /// <summary>Chính sách bảo mật, hiện ở màn đăng ký (chỉ có 1)</summary>
        public const string Privacy = "PRIVACY";
        /// <summary>Quy định khác, có thể có nhiều</summary>
        public const string Other = "OTHER";

        /// <summary>TERMS | PRIVACY | OTHER</summary>
        [Required]
        [MaxLength(20)]
        public string Type { get; set; } = Other;

        [Required]
        [MaxLength(255)]
        public string Title { get; set; } = null!;

        [Required]
        [MaxLength(1000)]
        public string FileUrl { get; set; } = null!;

        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
        public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    }
}
