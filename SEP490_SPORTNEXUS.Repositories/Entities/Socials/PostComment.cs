using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Socials
{
    public class PostComment : Entity<Guid>
    {
        [Required]
        public Guid PostId { get; set; }
        [ForeignKey(nameof(PostId))]
        public CommunityPost Post { get; set; } = null!;

        [Required]
        public Guid UserId { get; set; }
        [ForeignKey(nameof(UserId))]
        public Account User { get; set; } = null!;

        [Required]
        public string Content { get; set; } = null!;

        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
        public DateTimeOffset? UpdatedAt { get; set; }

        /// <summary>Bình luận cha (trả lời bình luận, lồng 1 cấp)</summary>
        public Guid? ParentCommentId { get; set; }
        [ForeignKey(nameof(ParentCommentId))]
        public PostComment? ParentComment { get; set; }

        /// <summary>Admin ẩn bình luận vi phạm</summary>
        public bool IsHidden { get; set; } = false;
        [MaxLength(500)]
        public string? HiddenReason { get; set; }
        public DateTimeOffset? HiddenAt { get; set; }
        public Guid? HiddenById { get; set; }
    }
}