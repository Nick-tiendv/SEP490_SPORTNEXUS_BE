using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    public class AiSessionResponse
    {
        public Guid Id { get; set; }
        public string Title { get; set; } = null!;
        public DateTimeOffset CreatedAt { get; set; }
        public int MessageCount { get; set; }
        /// <summary>Tin nhắn cuối cùng (cắt ngắn) để hiện trong danh sách phiên</summary>
        public string? LastMessage { get; set; }
        public DateTimeOffset? LastMessageAt { get; set; }
    }

    /// <summary>Ý định AI hiểu được từ câu hỏi</summary>
    public class AiIntent
    {
        /// <summary>SEARCH_COURT (tìm sân trống) | SEARCH_LFG (tìm kèo ghép) | SEARCH_TOURNAMENT | CREATE_LFG (mở kèo mới) | APP_HELP (hỏi cách dùng ứng dụng) | OTHER</summary>
        public string Intent { get; set; } = "OTHER";
        public Guid? SportCategoryId { get; set; }
        public string? Sport { get; set; }
        /// <summary>Khu vực / tên sân người dùng nhắc tới (vd "Quận 1", "Thủ Đức")</summary>
        public string? Location { get; set; }
        /// <summary>Ngày chơi yyyy-MM-dd (giờ Việt Nam)</summary>
        public string? Date { get; set; }
        /// <summary>Giờ bắt đầu sớm nhất HH:mm</summary>
        public string? TimeFrom { get; set; }
        /// <summary>Giờ bắt đầu muộn nhất HH:mm</summary>
        public string? TimeTo { get; set; }
        public decimal? MaxPrice { get; set; }
        /// <summary>CREATE_LFG: số người cần tìm thêm</summary>
        public int? SlotsNeeded { get; set; }
    }

    public class AiSlotSuggestion
    {
        public Guid CourtSlotId { get; set; }
        public Guid CourtId { get; set; }
        public string CourtName { get; set; } = null!;
        public DateTimeOffset StartTime { get; set; }
        public DateTimeOffset EndTime { get; set; }
        public decimal Price { get; set; }
        /// <summary>Còn đặt được ngay lúc này. Câu trả lời mới luôn true; khi tải lại lịch sử (GET messages) được tính lại theo trạng thái ca hiện tại</summary>
        public bool IsAvailable { get; set; } = true;
    }

    public class AiFacilitySuggestion
    {
        public Guid FacilityId { get; set; }
        public string FacilityName { get; set; } = null!;
        public string? Address { get; set; }
        public string SportName { get; set; } = null!;
        /// <summary>Giá ca rẻ nhất (giá của cả ca)</summary>
        public decimal MinPrice { get; set; }
        /// <summary>Giá mỗi giờ thấp nhất (giá ca quy đổi theo thời lượng ca)</summary>
        public decimal MinPricePerHour { get; set; }
        /// <summary>Các ca trống phù hợp (tối đa 6), dùng courtSlotId để gọi POST /api/v1/bookings</summary>
        public List<AiSlotSuggestion> Slots { get; set; } = new();
    }

    public class AiLfgSuggestion
    {
        public Guid LfgCardId { get; set; }
        public string FacilityName { get; set; } = null!;
        public string? FacilityAddress { get; set; }
        public string SportName { get; set; } = null!;
        public string HostName { get; set; } = null!;
        public DateTimeOffset StartTime { get; set; }
        public DateTimeOffset EndTime { get; set; }
        public int RemainingSlots { get; set; }
        public decimal PricePerPerson { get; set; }
        public string? SkillLevelTag { get; set; }
        /// <summary>Kèo còn nhận suất ngay lúc này. Câu trả lời mới luôn true; khi tải lại lịch sử được tính lại</summary>
        public bool IsAvailable { get; set; } = true;
    }

    /// <summary>Một tin nhắn trong phiên. Tin của BOT có thể kèm intent và gợi ý sân / kèo thật từ hệ thống</summary>
    public class AiTournamentSuggestion
    {
        public Guid TournamentId { get; set; }
        public string Name { get; set; } = null!;
        public string? SportName { get; set; }
        public string? FacilityName { get; set; }
        public DateTimeOffset? StartDate { get; set; }
        public DateTimeOffset? RegistrationDeadline { get; set; }
        /// <summary>AMATEUR | SEMI_PRO | PRO</summary>
        public string Tier { get; set; } = null!;
        /// <summary>Lệ phí của giải (giữ tên cũ để FE không phải đổi)</summary>
        public decimal MinEntryFee { get; set; }
        /// <summary>Giải còn mở đăng ký ngay lúc này. Câu trả lời mới luôn true; khi tải lại lịch sử được tính lại</summary>
        public bool IsAvailable { get; set; } = true;
    }

    public class AiMessageResponse
    {
        public Guid Id { get; set; }
        public Guid SessionId { get; set; }
        /// <summary>USER | BOT</summary>
        public string Sender { get; set; } = null!;
        public string Message { get; set; } = null!;
        public AiIntent? Intent { get; set; }
        public List<AiFacilitySuggestion> Facilities { get; set; } = new();
        public List<AiLfgSuggestion> LfgCards { get; set; } = new();
        public List<AiTournamentSuggestion> Tournaments { get; set; } = new();
        /// <summary>Tin BOT: người dùng đã chấm LIKE | DISLIKE, null = chưa chấm</summary>
        public string? Feedback { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
    }

    public class AiChatResponse
    {
        public Guid SessionId { get; set; }
        public string SessionTitle { get; set; } = null!;
        public AiMessageResponse UserMessage { get; set; } = null!;
        public AiMessageResponse Reply { get; set; } = null!;
    }
}
