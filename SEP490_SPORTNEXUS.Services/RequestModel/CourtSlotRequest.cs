using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using System;

namespace SEP490_SPORTNEXUS_BE.Services.RequestModel
{
    /// <summary>Sinh ca hàng loạt. Ngày và giờ đều tính theo giờ Việt Nam</summary>
    public class GenerateCourtSlotsRequest
    {
        public DateTime DateFrom { get; set; }
        public DateTime DateTo { get; set; }
        /// <summary>Giờ mở cửa (giờ Việt Nam), vd "06:00:00"</summary>
        public TimeSpan OpenTime { get; set; }
        /// <summary>Giờ đóng cửa (giờ Việt Nam), vd "22:00:00"</summary>
        public TimeSpan CloseTime { get; set; }
        public int DurationMinutes { get; set; }
        /// <summary>Giá mỗi ca. Bỏ trống thì lấy giá mặc định của sân con</summary>
        public decimal? Price { get; set; }
    }

    public class UpdateSlotStatusRequest
    {
        /// <summary>Available (mở) hoặc Maintenance (khóa / bảo trì)</summary>
        public CourtSlotStatus Status { get; set; }
        public decimal? Price { get; set; }
    }
}
