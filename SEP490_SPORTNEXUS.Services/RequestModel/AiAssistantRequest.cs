using System;

namespace SEP490_SPORTNEXUS_BE.Services.RequestModel
{
    public class AiChatRequest
    {
        /// <summary>Bắt buộc. Câu hỏi của người dùng (1-1000 ký tự)</summary>
        public string Message { get; set; } = null!;
        /// <summary>Chỉ dùng cho POST /api/v1/ai/chat: bỏ trống = tạo phiên mới</summary>
        public Guid? SessionId { get; set; }
        /// <summary>Vị trí hiện tại của người dùng (không bắt buộc) để ưu tiên sân / kèo gần</summary>
        public double? Lat { get; set; }
        public double? Lng { get; set; }
    }
    /// <summary>Ca sân (CourtSlotId) chọn từ danh sách trợ lý AI gợi ý</summary>
    public class AiConfirmBookingRequest
    {
        public Guid CourtSlotId { get; set; }
    }
}
