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
        /// <summary>Cơ sở đăng bài (null = bài cá nhân). FE hiện nhãn "Bài viết của sân {Name}"</summary>
        public PostFacilityResponse? Facility { get; set; }
    }

    public class PostFacilityResponse
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = null!;
        public string? Address { get; set; }
        public string? ThumbnailUrl { get; set; }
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

    public class AdminPostListItemResponse
    {
        public Guid Id { get; set; }
        public Guid AuthorId { get; set; }
        public string AuthorName { get; set; } = null!;
        public string? AuthorPhone { get; set; }
        public string Content { get; set; } = null!;
        public int MediaCount { get; set; }
        public Guid? FacilityId { get; set; }
        public string? FacilityName { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset? UpdatedAt { get; set; }
        /// <summary>VISIBLE | HIDDEN | DELETED</summary>
        public string Status { get; set; } = null!;
        public string? HiddenReason { get; set; }
        public DateTimeOffset? HiddenAt { get; set; }
        public int LikeCount { get; set; }
        public int CommentCount { get; set; }
        public int ReportCount { get; set; }
        /// <summary>Báo cáo chưa xử lý (PENDING / OWNER_RESPONDED)</summary>
        public int PendingReportCount { get; set; }
        /// <summary>Tác giả đang bị cấm đăng bài</summary>
        public bool AuthorBanned { get; set; }
    }

    public class AdminCommentResponse
    {
        public Guid Id { get; set; }
        public Guid? ParentCommentId { get; set; }
        public Guid UserId { get; set; }
        public string UserName { get; set; } = null!;
        public string Content { get; set; } = null!;
        public DateTimeOffset CreatedAt { get; set; }
        /// <summary>VISIBLE | HIDDEN | DELETED</summary>
        public string Status { get; set; } = null!;
        public string? HiddenReason { get; set; }
    }

    public class AdminPostReportResponse
    {
        public Guid Id { get; set; }
        public Guid ReporterId { get; set; }
        public string ReporterName { get; set; } = null!;
        public string Reason { get; set; } = null!;
        public string Description { get; set; } = null!;
        public string Status { get; set; } = null!;
        public DateTimeOffset CreatedAt { get; set; }
    }

    public class AdminPostDetailResponse : AdminPostListItemResponse
    {
        public List<string> MediaUrls { get; set; } = new();
        public string? AuthorEmail { get; set; }
        public DateTimeOffset? AuthorBannedUntil { get; set; }
        public Guid? HiddenById { get; set; }
        public string? HiddenByName { get; set; }
        public Guid? LfgCardId { get; set; }
        public Guid? TournamentId { get; set; }
        /// <summary>Toàn bộ bình luận (kể cả đã ẩn / xóa), theo thời gian</summary>
        public List<AdminCommentResponse> Comments { get; set; } = new();
        public List<AdminPostReportResponse> Reports { get; set; } = new();
    }

    public class CommunityDailyStatItem
    {
        /// <summary>Ngày theo giờ Việt Nam (yyyy-MM-dd)</summary>
        public string Date { get; set; } = null!;
        public int Posts { get; set; }
        public int Comments { get; set; }
    }

    public class CommunityTopPostItem
    {
        public Guid PostId { get; set; }
        public string AuthorName { get; set; } = null!;
        public string ContentPreview { get; set; } = null!;
        public int ReportCount { get; set; }
        public string Status { get; set; } = null!;
    }

    public class CommunityTopAuthorItem
    {
        public Guid UserId { get; set; }
        public string FullName { get; set; } = null!;
        public int PostCount { get; set; }
        public int CommentCount { get; set; }
    }

    public class AdminCommunityStatisticsResponse
    {
        public int Days { get; set; }
        public int TotalPosts { get; set; }
        public int VisiblePosts { get; set; }
        public int HiddenPosts { get; set; }
        public int DeletedPosts { get; set; }
        public int TotalComments { get; set; }
        public int HiddenComments { get; set; }
        public int TotalLikes { get; set; }
        public int PendingPostReports { get; set; }
        public int BannedUsers { get; set; }
        public List<CommunityDailyStatItem> Daily { get; set; } = new();
        public List<CommunityTopPostItem> MostReportedPosts { get; set; } = new();
        public List<CommunityTopAuthorItem> MostActiveAuthors { get; set; } = new();
    }

    public class CommunityBannedUserResponse
    {
        public Guid UserId { get; set; }
        public string FullName { get; set; } = null!;
        public string? Phone { get; set; }
        public DateTimeOffset BannedUntil { get; set; }
        public string? Reason { get; set; }
    }
}
