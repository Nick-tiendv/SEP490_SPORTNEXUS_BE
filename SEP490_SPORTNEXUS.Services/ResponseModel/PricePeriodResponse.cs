using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    public class PricePeriodResponse
    {
        public Guid Id { get; set; }
        public Guid FacilityId { get; set; }
        public string Name { get; set; } = null!;
        public DateTime FromDate { get; set; }
        public DateTime ToDate { get; set; }
        /// <summary>Rỗng = mọi sân của cơ sở</summary>
        public List<Guid> CourtIds { get; set; } = new();
        public TimeSpan? StartTime { get; set; }
        public TimeSpan? EndTime { get; set; }
        public decimal Price { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
    }

    /// <summary>Kết quả tạo / sửa / xóa đợt giá: số ca trống đã đổi giá và số ca đã có khách / đang khóa được giữ giá cũ</summary>
    public class PricePeriodChangeResponse : PricePeriodResponse
    {
        public int UpdatedSlots { get; set; }
        public int SkippedBookedSlots { get; set; }
    }
}
