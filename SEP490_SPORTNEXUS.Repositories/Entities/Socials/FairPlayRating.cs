using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Socials
{
    public class FairPlayRating : Entity<Guid>
    {
        public Guid ReviewerId { get; set; }
        [ForeignKey(nameof(ReviewerId))]
        public Account Reviewer { get; set; } = null!;

        public Guid RevieweeId { get; set; }
        [ForeignKey(nameof(RevieweeId))]
        public Account Reviewee { get; set; } = null!;

        public Guid ContextId { get; set; } // BookingId or LfgCardId

        [Range(1, 5)]
        public int Score { get; set; }

        [MaxLength(500)]
        public string? Comment { get; set; }

        /// <summary>Lý do bắt buộc khi đánh giá 1-2 sao (FairPlayRules.ReviewReasons): 1 Bỏ về giữa chừng, 2 Chửi thề, 3 Cố ý phạm lỗi, 4 Khác</summary>
        public int? ReasonId { get; set; }
        
        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

        /// <summary>Admin ẩn đánh giá ác ý: không tính vào điểm Fair Play</summary>
        public bool IsHidden { get; set; } = false;
        [MaxLength(500)]
        public string? HiddenReason { get; set; }
        public DateTimeOffset? HiddenAt { get; set; }
        /// <summary>Admin đã ẩn đánh giá</summary>
        public Guid? HiddenById { get; set; }
    }
}