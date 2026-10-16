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

        /// <summary>Link ảnh (upload trước qua POST /api/v1/community/posts/images), tối đa 10 ảnh</summary>
        public List<string>? MediaUrls { get; set; }

        /// <summary>Môn thể thao của bài (không bắt buộc)</summary>
        public Guid? SportCategoryId { get; set; }

        /// <summary>Chia sẻ một kèo LFG đang mở để rủ người vào kèo</summary>
        public Guid? LfgCardId { get; set; }

        /// <summary>Chia sẻ một giải đấu</summary>
        public Guid? TournamentId { get; set; }

        /// <summary>Đăng nhân danh cơ sở (chỉ chủ của cơ sở đó) - bài hiện nhãn "Bài viết của sân X"</summary>
        public Guid? FacilityId { get; set; }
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
        /// <summary>Bài viết của một cơ sở</summary>
        public Guid? FacilityId { get; set; }
        /// <summary>Tìm trong nội dung bài viết hoặc tên tác giả</summary>
        public string? Keyword { get; set; }
        /// <summary>newest (mặc định) | hot (nhiều tương tác trong 7 ngày gần nhất)</summary>
        public string? SortBy { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 10;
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

    public class AdminCommunityPostFilterRequest
    {
        public Guid? AuthorId { get; set; }
        public Guid? FacilityId { get; set; }
        /// <summary>Tìm trong nội dung bài hoặc tên tác giả</summary>
        public string? Keyword { get; set; }
        public DateTimeOffset? FromDate { get; set; }
        public DateTimeOffset? ToDate { get; set; }
        /// <summary>all (mặc định) | visible | hidden | deleted</summary>
        public string? Status { get; set; }
        /// <summary>true = chỉ bài từng bị báo cáo; false = chỉ bài chưa bị báo cáo</summary>
        public bool? Reported { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 20;
    }

    public class HideContentRequest
    {
        [Required(ErrorMessage = "Vui lòng nhập lý do.")]
        [MaxLength(500, ErrorMessage = "Lý do tối đa 500 ký tự.")]
        public string Reason { get; set; } = null!;
    }

    public class CommunityBanRequest
    {
        [Range(1, 365, ErrorMessage = "Số ngày cấm phải từ 1 đến 365.")]
        public int Days { get; set; }

        [Required(ErrorMessage = "Vui lòng nhập lý do cấm.")]
        [MaxLength(500, ErrorMessage = "Lý do tối đa 500 ký tự.")]
        public string Reason { get; set; } = null!;
    }
}
