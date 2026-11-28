using System;
using System.ComponentModel.DataAnnotations;
using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities
{
    public class OtpVerification : Entity<Guid>
    {
        [Required]
        [MaxLength(20)]
        public string PhoneNumber { get; set; } = null!;

        [MaxLength(100)]
        public string? Email { get; set; }

        [Required]
        [MaxLength(10)]
        public string OtpCode { get; set; } = null!;

        [Required]
        [MaxLength(50)]
        public string Type { get; set; } = null!; // "REGISTER", "FORGOT_PASSWORD", "CHANGE_PHONE"

        public DateTimeOffset ExpiredAt { get; set; }

        public bool IsUsed { get; set; } = false;

        /// <summary>Số lần nhập sai; đủ ngưỡng thì mã bị hủy (chống đoán mã)</summary>
        public int FailedAttempts { get; set; } = 0;

        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    }
}

