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
    }
}
