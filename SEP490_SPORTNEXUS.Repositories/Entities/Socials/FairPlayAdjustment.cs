using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Socials
{
    /// <summary>
    /// Cộng / trừ điểm Fair Play ngoài đánh giá của người chơi: Admin chỉnh tay hoặc phạt khi xử lý khiếu nại.
    /// Điểm = trung bình đánh giá (quy về thang 100) + tổng các lần điều chỉnh
    /// </summary>
    public class FairPlayAdjustment : Entity<Guid>
    {
        public Guid UserId { get; set; }
        [ForeignKey(nameof(UserId))]
        public Account User { get; set; } = null!;

        [Column(TypeName = "decimal(6,2)")]
        public decimal Delta { get; set; }

        [MaxLength(500)]
        public string Reason { get; set; } = null!;

        /// <summary>ADMIN | REPORT</summary>
        [MaxLength(20)]
        public string Source { get; set; } = "ADMIN";

        /// <summary>Id khiếu nại khi Source = REPORT</summary>
        public Guid? ReferenceId { get; set; }

        public Guid? CreatedById { get; set; }
        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    }
}
