using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace SEP490_SPORTNEXUS_BE.Services.RequestModel
{
    public class CreatePostRequest
    {
        [Required(ErrorMessage = "Nội dung bài viết không được để trống.")]
        [MaxLength(5000, ErrorMessage = "Nội dung bài viết tối đa 5000 ký tự.")]
        public string Content { get; set; } = null!;

        /// <summary>Link ảnh (bắt buộc upload trước qua POST /api/v1/community/posts/images, không nhận link ngoài), tối đa 10 ảnh</summary>
        public List<string>? MediaUrls { get; set; }

        /// <summary>Môn thể thao của bài (không bắt buộc)</summary>
        public Guid? SportCategoryId { get; set; }

        /// <summary>Chia sẻ một kèo LFG đang mở để rủ người vào kèo</summary>
        public Guid? LfgCardId { get; set; }

        /// <summary>Chia sẻ một giải đấu đang mở (chỉ gắn 1 trong 2: lfgCardId hoặc tournamentId)</summary>
        public Guid? TournamentId { get; set; }
    }

    public class UpdatePostRequest
    {
        [MaxLength(5000, ErrorMessage = "Nội dung bài viết tối đa 5000 ký tự.")]
        public string? Content { get; set; }

        /// <summary>Gửi danh sách mới để thay toàn bộ ảnh; gửi [] để xóa hết ảnh; bỏ trống = giữ nguyên</summary>
        public List<string>? MediaUrls { get; set; }

        public Guid? SportCategoryId { get; set; }

        /// <summary>true = bỏ môn thể thao của bài</summary>
        public bool ClearSportCategory { get; set; } = false;
    }

    public class CommunityFeedRequest
    {
        public Guid? SportCategoryId { get; set; }
        public Guid? AuthorId { get; set; }
        /// <summary>Tìm trong nội dung bài viết hoặc tên tác giả</summary>
        public string? Keyword { get; set; }
        /// <summary>newest (mặc định) | hot (bài đăng trong 7 ngày gần nhất, xếp theo lượt thích + 2 × bình luận)</summary>
        public string? SortBy { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 10;
        /// <summary>Chỉ áp dụng cho bài viết của chính mình: gồm cả bài đã xóa / bị Admin ẩn (xem Status)</summary>
        public bool IncludeRemoved { get; set; }
    }

    public class CreateCommentRequest
    {
        [Required(ErrorMessage = "Nội dung bình luận không được để trống.")]
        [MaxLength(1000, ErrorMessage = "Bình luận tối đa 1000 ký tự.")]
        public string Content { get; set; } = null!;

        /// <summary>Trả lời một bình luận (chỉ lồng 1 cấp)</summary>
        public Guid? ParentCommentId { get; set; }
    }

    public class UpdateCommentRequest
    {
        [Required(ErrorMessage = "Nội dung bình luận không được để trống.")]
        [MaxLength(1000, ErrorMessage = "Bình luận tối đa 1000 ký tự.")]
        public string Content { get; set; } = null!;
    }
}
