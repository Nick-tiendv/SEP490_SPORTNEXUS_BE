using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities
{
    public class FacilityReview : Entity<Guid>
    {
        [Required]
        public Guid FacilityId { get; set; }

        [ForeignKey(nameof(FacilityId))]
        public Facility Facility { get; set; } = null!;

        [Required]
        public Guid UserId { get; set; }

        [ForeignKey(nameof(UserId))]
        public Account User { get; set; } = null!;

        [Range(1, 5)]
        public int Rating { get; set; }

        public string? Comment { get; set; }

        /// <summary>Phản hồi của chủ sân cho đánh giá này</summary>
        [MaxLength(1000)]
        public string? OwnerReply { get; set; }
        public DateTimeOffset? RepliedAt { get; set; }

        /// <summary>Admin ẩn đánh giá vi phạm: không hiển thị công khai và không tính vào điểm trung bình</summary>
        public bool IsHidden { get; set; } = false;
        [MaxLength(500)]
        public string? HiddenReason { get; set; }
        public DateTimeOffset? HiddenAt { get; set; }
        public Guid? HiddenById { get; set; }

        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    }
}
