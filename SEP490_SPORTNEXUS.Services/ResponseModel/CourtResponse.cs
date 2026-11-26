using System;
using System.Collections.Generic;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    public class CourtResponse
    {
        public Guid Id { get; set; }
        public Guid FacilityId { get; set; }
        public Guid CategoryId { get; set; }
        public string CategoryName { get; set; } = null!;
        public string Name { get; set; } = null!;
        public string Status { get; set; } = null!;
        public decimal DefaultPrice { get; set; }
        public string? CourtType { get; set; }
        public bool? IsIndoor { get; set; }
        public string? SurfaceType { get; set; }
        public int? MaxPlayers { get; set; }
        /// <summary>Thể thức sân: số người mỗi đội</summary>
        public int? TeamSize { get; set; }
        /// <summary>Thời lượng ca chủ sân chọn (null = theo môn)</summary>
        public int? SlotMinutes { get; set; }
        /// <summary>Thời lượng ca đang áp dụng khi sinh ca (phút)</summary>
        public int EffectiveSlotMinutes { get; set; }
        /// <summary>Bảng giá theo khung giờ / thứ đã lưu (rỗng = mọi ca theo DefaultPrice)</summary>
        public List<SlotPriceRule> PriceRules { get; set; } = new();
        /// <summary>Chỉ có khi sửa sân con: true = đã đổi giá mặc định / thời lượng ca / bảng giá, ca đã sinh giữ nguyên (gợi ý "Áp dụng lại từ ngày")</summary>
        public bool? SlotConfigChanged { get; set; }
    }
}
