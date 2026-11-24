using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.RequestModel
{
    /// <summary>Tạo / sửa đợt giá đặc biệt (Lễ / Tết / Sale). Ngày và giờ tính theo giờ Việt Nam</summary>
    public class PricePeriodRequest
    {
        /// <summary>Tên đợt, vd "Phụ thu Tết" (tối đa 100 ký tự)</summary>
        public string? Name { get; set; }
        /// <summary>Ngày bắt đầu / kết thúc (tính cả 2 ngày)</summary>
        public DateTime FromDate { get; set; }
        public DateTime ToDate { get; set; }
        /// <summary>Sân con áp dụng; bỏ trống = mọi sân của cơ sở</summary>
        public List<Guid>? CourtIds { get; set; }
        /// <summary>Khung giờ theo giờ bắt đầu ca, vd "17:00:00" - "21:00:00"; bỏ trống cả 2 = cả ngày</summary>
        public TimeSpan? StartTime { get; set; }
        public TimeSpan? EndTime { get; set; }
        /// <summary>Giá cố định mỗi ca</summary>
        public decimal Price { get; set; }
    }
}
