using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Socials
{
    /// <summary>
    /// Nội dung cũ của bài viết / bình luận trước mỗi lần sửa (ai cũng xem được để biết nội dung đã bị chỉnh)
    /// </summary>
    public class ContentEditHistory : Entity<Guid>
    {
        /// <summary>POST | COMMENT</summary>
        [MaxLength(20)]
        public string TargetType { get; set; } = null!;
        public Guid TargetId { get; set; }
        public Guid EditorId { get; set; }

        /// <summary>Nội dung trước khi sửa</summary>
        public string OldContent { get; set; } = null!;
        /// <summary>Ảnh trước khi sửa (chỉ bài viết)</summary>
        public List<string>? OldMediaUrls { get; set; }

        public DateTimeOffset EditedAt { get; set; } = DateTimeOffset.UtcNow;
    }

    public static class ContentEditTargets
    {
        public const string Post = "POST";
        public const string Comment = "COMMENT";
    }
}
