using System;
using System.Collections.Generic;
using System.Text;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    public class ApiResponse<T>
    {
        public int StatusCode { get; set; }
        public string Message { get; set; } = null!;
        public T? Data { get; set; }
        /// <summary>Mã lỗi để FE xử lý theo mã thay vì đọc message (xem ErrorCodes), null khi không có</summary>
        public string? ErrorCode { get; set; }
        /// <summary>Thông tin kèm mã lỗi (vd sportCategoryId cần làm khảo sát)</summary>
        public object? ErrorDetail { get; set; }

        public ApiResponse<T> WithError(string code, object? detail = null)
        {
            ErrorCode = code;
            ErrorDetail = detail;
            return this;
        }
    }

    /// <summary>Mã lỗi trả về trong ApiResponse.ErrorCode</summary>
    public static class ErrorCodes
    {
        /// <summary>Chưa làm khảo sát người chơi → mở màn khảo sát người chơi</summary>
        public const string OnboardingRequired = "ONBOARDING_REQUIRED";
        /// <summary>Chưa có Elo môn (chưa làm khảo sát toàn diện) → ErrorDetail { sportCategoryId, missingUserIds }</summary>
        public const string RatingRequired = "RATING_REQUIRED";
        /// <summary>Đội chưa khai môn → ErrorDetail { teamId }, đội trưởng cập nhật môn của đội</summary>
        public const string TeamSportRequired = "TEAM_SPORT_REQUIRED";

        // ----- Ví / thanh toán -----
        /// <summary>Ví không đủ Điểm → ErrorDetail { required, balance, shortfall, minDeposit, topUpShortfall, topUpFull }: FE mở popup nạp tiền PayOS</summary>
        public const string InsufficientBalance = "INSUFFICIENT_BALANCE";

        // ----- Trợ lý AI -----
        /// <summary>Câu hỏi rỗng hoặc quá 1000 ký tự</summary>
        public const string AiMessageInvalid = "AI_MESSAGE_INVALID";
        /// <summary>Server chưa cấu hình Gemini</summary>
        public const string AiNotConfigured = "AI_NOT_CONFIGURED";
        /// <summary>Admin đang tắt trợ lý AI</summary>
        public const string AiDisabled = "AI_DISABLED";
        /// <summary>Câu trước của người dùng chưa trả lời xong → chờ rồi gửi lại</summary>
        public const string AiBusy = "AI_BUSY";
        /// <summary>Gửi quá số câu mỗi phút (mặc định 5, Admin chỉnh) → ErrorDetail { retryAfterSeconds }</summary>
        public const string AiRateLimited = "AI_RATE_LIMITED";
        /// <summary>Gemini hết lượt gọi → ErrorDetail { retryAfterSeconds }</summary>
        public const string AiOverloaded = "AI_OVERLOADED";
        /// <summary>Gemini lỗi / quá thời gian chờ → cho người dùng thử lại</summary>
        public const string AiUnavailable = "AI_UNAVAILABLE";
        /// <summary>Không tìm thấy cuộc trò chuyện (không tồn tại, của người khác hoặc đã xóa)</summary>
        public const string AiSessionNotFound = "AI_SESSION_NOT_FOUND";
        /// <summary>Không tìm thấy tin trả lời của trợ lý (messageId sai)</summary>
        public const string AiSuggestionNotFound = "AI_SUGGESTION_NOT_FOUND";
        /// <summary>Ca sân không nằm trong danh sách trợ lý đã gợi ý ở tin nhắn đó</summary>
        public const string AiSlotNotSuggested = "AI_SLOT_NOT_SUGGESTED";
        /// <summary>Mở kèo nhưng chưa chọn số người cần tìm thêm</summary>
        public const string AiSlotsNeededRequired = "AI_SLOTS_NEEDED_REQUIRED";

        // ----- Thông báo hệ thống (Admin) -----
        /// <summary>Có người nhận không tồn tại / đã bị khóa → ErrorDetail { invalidUserIds }</summary>
        public const string BroadcastInvalidUsers = "BROADCAST_INVALID_USERS";
    }
}
