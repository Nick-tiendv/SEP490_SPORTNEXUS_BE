using System;
using System.ComponentModel.DataAnnotations;
using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Socials
{
    /// <summary>
    /// Đánh dấu các việc Fair Play đã làm cho một trận (kèo LFG hoặc đơn đặt sân), để job định kỳ không làm lại:
    /// nhắc đánh giá, phạt người không đến, cộng / trừ điểm theo đánh giá khi hết hạn đánh giá
    /// </summary>
    public class FairPlayContextSettlement : Entity<Guid>
    {
        /// <summary>Id kèo LFG hoặc đơn đặt sân (trùng với FairPlayRating.ContextId)</summary>
        public Guid ContextId { get; set; }

        /// <summary>LFG | BOOKING</summary>
        [MaxLength(20)]
        public string ContextType { get; set; } = null!;

        public DateTimeOffset? ReminderSentAt { get; set; }
        public DateTimeOffset? NoShowProcessedAt { get; set; }
        public DateTimeOffset? RatingsSettledAt { get; set; }
    }
}
