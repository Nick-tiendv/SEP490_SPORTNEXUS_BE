using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.RequestModel
{
    public class CreateCourtRequest
    {
        public Guid CategoryId { get; set; }
        public string Name { get; set; } = null!;
        public decimal DefaultPrice { get; set; }
        /// <summary>Loại sân, vd "Sân 5 người" (tối đa 50 ký tự)</summary>
        public string? CourtType { get; set; }
        /// <summary>true = trong nhà, false = ngoài trời</summary>
        public bool? IsIndoor { get; set; }
        /// <summary>Mặt sân, vd "Cỏ nhân tạo", "Thảm PU" (tối đa 50 ký tự)</summary>
        public string? SurfaceType { get; set; }
        /// <summary>Số người chơi tối đa cùng lúc (1-100)</summary>
        public int? MaxPlayers { get; set; }
        /// <summary>Thể thức sân: số người mỗi đội (bóng đá 5 / 7 / 11, bóng rổ 3 / 5 / 7; môn khác 1-15)</summary>
        public int? TeamSize { get; set; }
        /// <summary>Thời lượng 1 ca (phút): bội số 15, từ 15 đến 480. Bỏ trống = theo môn (thường 120)</summary>
        public int? SlotMinutes { get; set; }
        /// <summary>Bảng giá theo khung giờ / thứ (giờ vàng, cuối tuần), tối đa 20 khung. Bỏ trống = mọi ca theo DefaultPrice</summary>
        public List<SlotPriceRule>? PriceRules { get; set; }
    }
    
    public class UpdateCourtRequest
    {
        public Guid? CategoryId { get; set; }
        public string? Name { get; set; }
        public string? Status { get; set; }
        public decimal? DefaultPrice { get; set; }
        /// <summary>Gửi chuỗi rỗng "" để xóa loại sân</summary>
        public string? CourtType { get; set; }
        public bool? IsIndoor { get; set; }
        /// <summary>true = đưa trong nhà / ngoài trời về "chưa khai báo" (bỏ qua IsIndoor)</summary>
        public bool? ClearIsIndoor { get; set; }
        /// <summary>Gửi chuỗi rỗng "" để xóa mặt sân</summary>
        public string? SurfaceType { get; set; }
        /// <summary>Gửi 0 để xóa giới hạn số người</summary>
        public int? MaxPlayers { get; set; }
        /// <summary>Thể thức sân (số người mỗi đội). Gửi 0 để xóa</summary>
        public int? TeamSize { get; set; }
        /// <summary>Thời lượng 1 ca (phút, bội số 15, 15 - 480). Gửi 0 để về thời lượng mặc định của môn. Chỉ áp dụng cho ca sinh sau đó</summary>
        public int? SlotMinutes { get; set; }
        /// <summary>Bảng giá theo khung giờ / thứ. null = giữ nguyên, [] = xóa bảng giá. Chỉ áp dụng cho ca sinh sau đó (dùng "Áp dụng lại từ ngày" để cập nhật ca còn trống)</summary>
        public List<SlotPriceRule>? PriceRules { get; set; }
    }
}
