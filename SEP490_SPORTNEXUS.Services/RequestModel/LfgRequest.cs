using System;
using System.ComponentModel.DataAnnotations;

namespace SEP490_SPORTNEXUS_BE.Services.RequestModel
{
    public class CreateLfgRequest
    {
        /// <summary>Ca sân muốn đặt để ghép kèo (hệ thống tự đặt sân và trừ tiền ví chủ kèo)</summary>
        [Required(ErrorMessage = "Vui lòng chọn ca sân.")]
        public Guid CourtSlotId { get; set; }

        /// <summary>Số người chơi cần tìm (không tính chủ kèo)</summary>
        [Range(1, 20, ErrorMessage = "Số người cần tìm phải từ 1 đến 20.")]
        public int SlotsNeeded { get; set; }

        /// <summary>Tiền mỗi người tham gia trả cho chủ kèo. Bỏ trống = chia đều tiền sân cho (số người cần + chủ kèo)</summary>
        [Range(0, double.MaxValue, ErrorMessage = "Giá mỗi người không được âm.")]
        public decimal? PricePerPerson { get; set; }

        [MaxLength(100, ErrorMessage = "Trình độ tối đa 100 ký tự.")]
        public string? SkillLevelTag { get; set; }

        [MaxLength(1000, ErrorMessage = "Mô tả tối đa 1000 ký tự.")]
        public string? Description { get; set; }

        /// <summary>true = người tham gia phải chờ chủ kèo duyệt</summary>
        public bool RequireApproval { get; set; } = false;
    }

    public class UpdateLfgRequest
    {
        /// <summary>Tổng số người cần tìm (không nhỏ hơn số người đã vào kèo)</summary>
        [Range(1, 20, ErrorMessage = "Số người cần tìm phải từ 1 đến 20.")]
        public int? TotalSlots { get; set; }

        [MaxLength(100, ErrorMessage = "Trình độ tối đa 100 ký tự.")]
        public string? SkillLevelTag { get; set; }

        [MaxLength(1000, ErrorMessage = "Mô tả tối đa 1000 ký tự.")]
        public string? Description { get; set; }

        public bool? RequireApproval { get; set; }
    }

    public class CancelLfgRequest
    {
        [MaxLength(500, ErrorMessage = "Lý do tối đa 500 ký tự.")]
        public string? Reason { get; set; }
    }

    public class LfgSearchRequest
    {
        /// <summary>Môn thể thao</summary>
        public Guid? CategoryId { get; set; }
        /// <summary>Tìm theo tên sân, địa chỉ (khu vực), mô tả kèo</summary>
        public string? Keyword { get; set; }
        /// <summary>Vị trí người dùng cho lọc "gần tôi" / sắp xếp theo khoảng cách</summary>
        public double? Lat { get; set; }
        public double? Lng { get; set; }
        public double? RadiusKm { get; set; }
        /// <summary>Lọc theo giờ bắt đầu chơi</summary>
        public DateTimeOffset? FromTime { get; set; }
        public DateTimeOffset? ToTime { get; set; }
        /// <summary>Trình độ (khớp một phần, không phân biệt hoa thường)</summary>
        public string? SkillLevelTag { get; set; }
        /// <summary>Giá tối đa mỗi người</summary>
        public decimal? MaxPricePerPerson { get; set; }
        /// <summary>soonest (mặc định) | nearest | price_asc | newest</summary>
        public string? SortBy { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 10;
    }
}
