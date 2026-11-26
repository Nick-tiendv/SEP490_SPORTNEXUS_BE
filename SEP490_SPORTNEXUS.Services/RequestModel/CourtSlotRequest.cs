using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.RequestModel
{
    /// <summary>Sinh ca hàng loạt. Ngày và giờ đều tính theo giờ Việt Nam</summary>
    public class GenerateCourtSlotsRequest
    {
        public DateTime DateFrom { get; set; }
        public DateTime DateTo { get; set; }
        /// <summary>Giờ mở cửa (giờ Việt Nam), vd "06:00:00". Bỏ trống = giờ mở cửa của cơ sở</summary>
        public TimeSpan? OpenTime { get; set; }
        /// <summary>Giờ đóng cửa (giờ Việt Nam), vd "22:00:00". Bỏ trống = giờ đóng cửa của cơ sở</summary>
        public TimeSpan? CloseTime { get; set; }
        /// <summary>Không cần gửi: thời lượng ca luôn theo cấu hình sân con (Court.SlotMinutes, chưa chọn thì theo môn). Gửi khác thì trả 400</summary>
        public int? DurationMinutes { get; set; }
        /// <summary>Giá mỗi ca. Bỏ trống thì lấy giá mặc định của sân con</summary>
        public decimal? Price { get; set; }
        /// <summary>Giá theo khung giờ / thứ (vd giờ vàng 17h-21h, cuối tuần). Ca khớp quy tắc đầu tiên dùng giá của quy tắc đó. Bỏ trống = bảng giá đã lưu trên sân con</summary>
        public List<SlotPriceRule>? PriceRules { get; set; }
    }

    public class RegenerateSlotsRequest
    {
        /// <summary>Áp dụng từ ngày này (giờ Việt Nam). Bỏ trống = ngày mai</summary>
        public DateTime? FromDate { get; set; }
    }

    /// <summary>Sinh ca cho nhiều sân con của cơ sở cùng lúc</summary>
    public class GenerateFacilitySlotsRequest : GenerateCourtSlotsRequest
    {
        /// <summary>Các sân con cần sinh ca; bỏ trống = mọi sân con đang dùng (không tính sân ngưng sử dụng)</summary>
        public List<Guid>? CourtIds { get; set; }
    }

    public class UpdateSlotStatusRequest
    {
        /// <summary>Available (mở) hoặc Maintenance (khóa / bảo trì). Bỏ trống = giữ trạng thái hiện tại (chỉ đổi giá)</summary>
        public CourtSlotStatus? Status { get; set; }
        public decimal? Price { get; set; }
    }
}
