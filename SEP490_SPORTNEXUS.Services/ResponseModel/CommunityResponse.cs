using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    public class PostResponse
    {
        /// <summary>ACTIVE | DELETED (tác giả đã xóa) | HIDDEN (Admin ẩn); bài khác ACTIVE chỉ tác giả thấy ("bài viết của tôi", chi tiết bài)</summary>
        public string Status { get; set; } = "ACTIVE";
        /// <summary>Lý do Admin ẩn (chỉ tác giả thấy)</summary>
        public string? HiddenReason { get; set; }
        /// <summary>Đã từng sửa (xem lịch sử: GET /api/v1/community/posts/{id}/edits)</summary>
        public bool IsEdited { get; set; }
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
        public DateTimeOffset? StartDate { get; set; }
        public DateTimeOffset? RegistrationDeadline { get; set; }
        /// <summary>Còn nhận đăng ký: đang mở, đã duyệt, không bị khóa, chưa quá hạn đăng ký (chưa xét đủ suất)</summary>
        public bool IsJoinable { get; set; }
    }

    public class ContentEditResponse
    {
        /// <summary>Nội dung trước lần sửa này</summary>
        public string OldContent { get; set; } = null!;
        public List<string>? OldMediaUrls { get; set; }
        public DateTimeOffset EditedAt { get; set; }
    }

    public class CommentResponse
    {
        /// <summary>ACTIVE | HIDDEN (Admin ẩn; chỉ người viết thấy bình luận ở trạng thái này)</summary>
        public string Status { get; set; } = "ACTIVE";
        /// <summary>Lý do Admin ẩn (chỉ người viết thấy)</summary>
        public string? HiddenReason { get; set; }
        /// <summary>Đã từng sửa (xem lịch sử: GET /api/v1/community/comments/{id}/edits)</summary>
        public bool IsEdited { get; set; }
        /// <summary>Còn sửa được (của tôi, không bị ẩn và trong 15 phút sau khi đăng)</summary>
        public bool CanEdit { get; set; }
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
        /// <summary>Link file đầu tiên (giữ cho FE upload 1 file)</summary>
        public string Url { get; set; } = null!;
        /// <summary>Link tất cả file theo đúng thứ tự gửi lên (chỉ có ở API nhận nhiều file)</summary>
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public List<string>? Urls { get; set; }
        /// <summary>Tài liệu: từng file kèm tên file gốc người dùng chọn (gửi lại vào documents[].fileName khi tạo / sửa giải)</summary>
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public List<UploadedFileResponse>? Files { get; set; }
    }

    public class UploadedFileResponse
    {
        public string Url { get; set; } = null!;
        /// <summary>Tên file gốc (vd "Dieu_le_giai.pdf")</summary>
        public string FileName { get; set; } = null!;
        public long Size { get; set; }
        public string ContentType { get; set; } = null!;
    }
}
