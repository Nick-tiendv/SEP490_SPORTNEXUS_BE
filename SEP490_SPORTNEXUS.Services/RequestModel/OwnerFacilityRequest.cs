using System;
using System.Collections.Generic;
using System.IO;

namespace SEP490_SPORTNEXUS_BE.Services.RequestModel
{
    /// <summary>File ảnh đã đọc từ multipart (controller chuyển IFormFile sang)</summary>
    public record UploadFileRequest(Stream Stream, string FileName, string? ContentType, long Length);

    public class UpdateFacilityAmenitiesRequest
    {
        /// <summary>Danh sách tiện ích mới của cơ sở (thay thế toàn bộ); mảng rỗng = bỏ hết</summary>
        public List<Guid> AmenityIds { get; set; } = new();
    }

    /// <summary>Giá riêng cho 1 khung giờ khi sinh ca (giờ vàng, cuối tuần...)</summary>
    public class SlotPriceRule
    {
        /// <summary>Thứ áp dụng: 0 = Chủ nhật, 1 = Thứ 2 ... 6 = Thứ 7. Bỏ trống = mọi ngày</summary>
        public List<DayOfWeek>? DaysOfWeek { get; set; }
        /// <summary>Ca bắt đầu trong [StartTime, EndTime) (giờ Việt Nam) sẽ dùng giá này</summary>
        public TimeSpan StartTime { get; set; }
        public TimeSpan EndTime { get; set; }
        public decimal Price { get; set; }
    }

    /// <summary>Chọn các ca cần thao tác hàng loạt. Ngày / giờ theo giờ Việt Nam; chỉ tác động ca chưa bắt đầu</summary>
    public class BulkSlotFilterRequest
    {
        /// <summary>Các sân con cần áp dụng; bỏ trống = mọi sân con của cơ sở</summary>
        public List<Guid>? CourtIds { get; set; }
        public DateTime DateFrom { get; set; }
        public DateTime DateTo { get; set; }
        /// <summary>Chỉ lấy ca bắt đầu trong [StartTime, EndTime); bỏ trống = cả ngày</summary>
        public TimeSpan? StartTime { get; set; }
        public TimeSpan? EndTime { get; set; }
        /// <summary>0 = Chủ nhật ... 6 = Thứ 7; bỏ trống = mọi ngày</summary>
        public List<DayOfWeek>? DaysOfWeek { get; set; }
    }

    public class BulkUpdateSlotsRequest : BulkSlotFilterRequest
    {
        /// <summary>
        /// LOCK: khóa ca trống (nghỉ lễ, bảo trì). UNLOCK: mở lại ca đã khóa.
        /// SET_PRICE: đổi giá các ca chưa có người đặt
        /// </summary>
        public string Action { get; set; } = null!;
        public decimal? Price { get; set; }
    }

    public class OwnerDashboardRequest
    {
        /// <summary>Bỏ trống = gộp mọi cơ sở của chủ sân</summary>
        public Guid? FacilityId { get; set; }
        /// <summary>Ngày bắt đầu (giờ Việt Nam), mặc định 29 ngày trước</summary>
        public DateTime? From { get; set; }
        /// <summary>Ngày kết thúc (giờ Việt Nam), mặc định hôm nay</summary>
        public DateTime? To { get; set; }
    }
}
