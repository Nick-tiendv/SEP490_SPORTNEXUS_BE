using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    public class PostResponse
    {
        public Guid Id { get; set; }
        public Guid AuthorId { get; set; }
        public string AuthorName { get; set; } = null!;
        public string? AuthorAvatarUrl { get; set; }
        public string Content { get; set; } = null!;
        public List<string> MediaUrls { get; set; } = new();
        public Guid? SportCategoryId { get; set; }
        public string? SportName { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset? UpdatedAt { get; set; }
        public int LikeCount { get; set; }
        public int CommentCount { get; set; }
        /// <summary>Người xem đã thích bài chưa (false nếu chưa đăng nhập)</summary>
        public bool IsLikedByMe { get; set; }
        public bool IsMine { get; set; }
        /// <summary>Kèo LFG được chia sẻ (null nếu không có hoặc kèo đã bị xóa)</summary>
        public SharedLfgCardResponse? SharedLfg { get; set; }
        /// <summary>Giải đấu được chia sẻ</summary>
        public SharedTournamentResponse? SharedTournament { get; set; }
    }

    public class SharedLfgCardResponse
    {
        public Guid Id { get; set; }
        public string FacilityName { get; set; } = null!;
        public string CourtName { get; set; } = null!;
        public string SportName { get; set; } = null!;
        public DateTimeOffset StartTime { get; set; }
        public DateTimeOffset EndTime { get; set; }
        public int TotalSlots { get; set; }
        public int RemainingSlots { get; set; }
        public decimal PricePerPerson { get; set; }
        public string? SkillLevelTag { get; set; }
        /// <summary>PENDING (đang mở) | FILLED | CANCELLED</summary>
        public string Status { get; set; } = null!;
        /// <summary>Còn nhận người: đang mở, còn suất và chưa tới giờ chơi</summary>
        public bool IsJoinable { get; set; }
    }

    public class SharedTournamentResponse
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = null!;
        public string FacilityName { get; set; } = null!;
        public string Status { get; set; } = null!;
        public decimal EntryFee { get; set; }
        public int MaxParticipants { get; set; }
    }

    public class CommentResponse
    {
        public Guid Id { get; set; }
        public Guid PostId { get; set; }
        public Guid? ParentCommentId { get; set; }
        public Guid UserId { get; set; }
        public string UserName { get; set; } = null!;
        public string? UserAvatarUrl { get; set; }
        public string Content { get; set; } = null!;
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset? UpdatedAt { get; set; }
        public bool IsMine { get; set; }
        /// <summary>Các câu trả lời (chỉ có ở bình luận gốc)</summary>
        public List<CommentResponse> Replies { get; set; } = new();
    }

    public class UploadImageResponse
    {
        public string Url { get; set; } = null!;
    }
}
