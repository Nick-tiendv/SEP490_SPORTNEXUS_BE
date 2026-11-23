using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.RequestModel
{
    /// <summary>Thống kê doanh thu theo kỳ, có so sánh với kỳ liền trước / cùng kỳ năm trước</summary>
    public class RevenueStatsRequest
    {
        /// <summary>day | month | quarter | year (mặc định day)</summary>
        public string? GroupBy { get; set; }
        /// <summary>Ngày bắt đầu (giờ Việt Nam), mặc định 29 ngày trước ngày kết thúc</summary>
        public DateTime? FromDate { get; set; }
        /// <summary>Ngày kết thúc (giờ Việt Nam), mặc định hôm nay</summary>
        public DateTime? ToDate { get; set; }
        /// <summary>previous_period (kỳ liền trước, mặc định) | same_period_last_year (cùng kỳ năm trước)</summary>
        public string? CompareMode { get; set; }
        /// <summary>Chỉ dùng cho chủ sân: bỏ trống = gộp mọi cơ sở</summary>
        public Guid? FacilityId { get; set; }
    }

    /// <summary>Seed dữ liệu doanh thu lịch sử (2025 và các quý đã qua của 2026) cho các cơ sở demo</summary>
    public class SeedRevenueHistoryRequest
    {
        /// <summary>Các cơ sở demo cần seed (đã duyệt, có sân con)</summary>
        public List<Guid> FacilityIds { get; set; } = new();
    }
}
