using System;
using System.Collections.Generic;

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
        /// <summary>Số ca liên tiếp tính từ courtSlotId (mặc định 1), giống POST /api/v1/bookings</summary>
        public int NumberOfSlots { get; set; } = 1;
        /// <summary>Mã giảm giá của người dùng (không bắt buộc)</summary>
        public Guid? VoucherId { get; set; }
        /// <summary>Chia tiền với bạn bè (không bắt buộc)</summary>
        public bool IsSplitPayment { get; set; }
        /// <summary>Id bạn bè góp tiền khi chia tiền (không gồm người đặt)</summary>
        public List<Guid>? ParticipantIds { get; set; }
    }

    /// <summary>Mở kèo LFG ở 1 ca trợ lý AI gợi ý</summary>
    public class AiConfirmLfgRequest
    {
        public Guid CourtSlotId { get; set; }
        /// <summary>Số người cần tìm thêm (1 - 30); để trống = lấy theo câu hỏi người dùng</summary>
        public int? SlotsNeeded { get; set; }
        /// <summary>BEGINNER | INTERMEDIATE | ADVANCED | PROFESSIONAL (không bắt buộc)</summary>
        public string? SkillLevelTag { get; set; }
        public string? Description { get; set; }
    }
}
