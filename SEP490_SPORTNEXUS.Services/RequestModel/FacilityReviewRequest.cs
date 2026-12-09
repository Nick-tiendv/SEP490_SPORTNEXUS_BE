using System;
using System.ComponentModel.DataAnnotations;

namespace SEP490_SPORTNEXUS_BE.Services.RequestModel
{
    /// <summary>Lượt chơi cần đánh giá: truyền đúng 1 trong 3 (đơn đặt sân / kèo LFG đã nhận suất / giải đấu đã thi đấu)</summary>
    public class FacilityReviewTargetRequest
    {
        public Guid? BookingId { get; set; }
        public Guid? LfgCardId { get; set; }
        public Guid? TournamentId { get; set; }
    }

    public class CreateFacilityReviewRequest : FacilityReviewTargetRequest
    {
        [Range(1, 5, ErrorMessage = "Số sao phải từ 1 đến 5.")]
        public int Rating { get; set; }

        [MaxLength(1000, ErrorMessage = "Nội dung đánh giá tối đa 1000 ký tự.")]
        public string? Comment { get; set; }
    }

    public class UpdateFacilityReviewRequest
    {
        [Range(1, 5, ErrorMessage = "Số sao phải từ 1 đến 5.")]
        public int? Rating { get; set; }

        [MaxLength(1000, ErrorMessage = "Nội dung đánh giá tối đa 1000 ký tự.")]
        public string? Comment { get; set; }
    }

    public class OwnerReviewFilterRequest
    {
        /// <summary>Lọc theo 1 cơ sở của tôi (bỏ trống = tất cả cơ sở)</summary>
        public Guid? FacilityId { get; set; }
        /// <summary>Lọc theo số sao 1-5</summary>
        public int? Rating { get; set; }
        /// <summary>true = đã phản hồi, false = chưa phản hồi</summary>
        public bool? Replied { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 10;
    }

    public class AdminReviewFilterRequest
    {
        public Guid? FacilityId { get; set; }
        public Guid? UserId { get; set; }
        /// <summary>Lọc theo số sao 1-5</summary>
        public int? Rating { get; set; }
        /// <summary>Tìm trong nội dung đánh giá, tên người viết hoặc tên cơ sở</summary>
        public string? Keyword { get; set; }
        public DateTimeOffset? FromDate { get; set; }
        public DateTimeOffset? ToDate { get; set; }
        /// <summary>visible | hidden | all (mặc định: all)</summary>
        public string? Status { get; set; }
        /// <summary>true = chủ sân đã phản hồi, false = chưa phản hồi</summary>
        public bool? Replied { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 20;
    }

    public class HideFacilityReviewRequest
    {
        [Required(ErrorMessage = "Vui lòng nhập lý do ẩn đánh giá.")]
        [MaxLength(500, ErrorMessage = "Lý do tối đa 500 ký tự.")]
        public string Reason { get; set; } = null!;
    }

    public class ReplyFacilityReviewRequest
    {
        [Required(ErrorMessage = "Vui lòng nhập nội dung phản hồi.")]
        [MaxLength(1000, ErrorMessage = "Nội dung phản hồi tối đa 1000 ký tự.")]
        public string Reply { get; set; } = null!;
    }
}
