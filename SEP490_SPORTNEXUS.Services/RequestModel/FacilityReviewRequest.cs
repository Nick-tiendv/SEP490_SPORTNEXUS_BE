using System;
using System.ComponentModel.DataAnnotations;

namespace SEP490_SPORTNEXUS_BE.Services.RequestModel
{
    public class CreateFacilityReviewRequest
    {
        [Required(ErrorMessage = "Vui lòng chọn cơ sở cần đánh giá.")]
        public Guid FacilityId { get; set; }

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
}
