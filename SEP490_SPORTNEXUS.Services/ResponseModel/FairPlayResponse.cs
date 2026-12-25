using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    /// <summary>Điểm Fair Play của tôi và lịch sử cộng / trừ</summary>
    public class FairPlayHistoryResponse
    {
        public decimal FairPlayScore { get; set; }
        /// <summary>Dưới mức này không được tạo / nhận suất LFG</summary>
        public decimal MinClaimScore { get; set; }
        /// <summary>Điểm tự hồi mỗi ngày tới mức này</summary>
        public decimal RecoveryCap { get; set; }
        public bool IsLfgBlocked { get; set; }
        public string? ClaimBanReason { get; set; }
        public DateTimeOffset? ClaimBannedUntil { get; set; }
        public int RatingCount { get; set; }
        public double? AverageRating { get; set; }
        public PagedResponse<FairPlayHistoryItemResponse> History { get; set; } = new();
    }

    public class FairPlayHistoryItemResponse
    {
        public Guid Id { get; set; }
        /// <summary>Số điểm cộng (+) / trừ (-)</summary>
        public decimal Delta { get; set; }
        /// <summary>Điểm sau lần này (null với dữ liệu cũ)</summary>
        public decimal? ScoreAfter { get; set; }
        /// <summary>ADMIN | REPORT | RATING | NO_SHOW | LATE | CANCEL | RECOVERY | RED_CARD</summary>
        public string Source { get; set; } = null!;
        public string Reason { get; set; } = null!;
        /// <summary>Kèo / đơn đặt sân / khiếu nại liên quan</summary>
        public Guid? ReferenceId { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
    }

    /// <summary>Một đánh giá Fair Play tôi đã chấm cho người chơi cùng</summary>
    public class MyGivenRatingResponse
    {
        public Guid Id { get; set; }
        public Guid RevieweeId { get; set; }
        public string? RevieweeName { get; set; }
        public string? RevieweeAvatarUrl { get; set; }
        /// <summary>Đơn đặt sân / kèo LFG của trận</summary>
        public Guid ContextId { get; set; }
        /// <summary>LFG | BOOKING</summary>
        public string? ContextType { get; set; }
        public string? FacilityName { get; set; }
        public string? CourtName { get; set; }
        public string? SportName { get; set; }
        public DateTimeOffset? StartTime { get; set; }
        public DateTimeOffset? EndTime { get; set; }
        /// <summary>1 - 5 sao</summary>
        public int Score { get; set; }
        public string? Comment { get; set; }
        /// <summary>Admin đã ẩn đánh giá này (không còn tính điểm)</summary>
        public bool IsHidden { get; set; }
        public string? HiddenReason { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
    }

    /// <summary>Một trận đang chờ tôi đánh giá người chơi cùng</summary>
    public class PendingRatingResponse
    {
        /// <summary>Id kèo LFG hoặc đơn đặt sân, dùng làm contextId khi gửi đánh giá</summary>
        public Guid ContextId { get; set; }
        /// <summary>LFG | BOOKING</summary>
        public string ContextType { get; set; } = null!;
        /// <summary>Cơ sở diễn ra trận, dùng để đánh giá cơ sở sau trận</summary>
        public Guid FacilityId { get; set; }
        public string? FacilityName { get; set; }
        public string? CourtName { get; set; }
        public string? SportName { get; set; }
        public DateTimeOffset StartTime { get; set; }
        public DateTimeOffset EndTime { get; set; }
        public DateTimeOffset RatingDeadline { get; set; }
        /// <summary>Những người cùng check-in mà tôi chưa đánh giá</summary>
        public List<PendingRatingUserResponse> Players { get; set; } = new();
    }

    public class PendingRatingUserResponse
    {
        public Guid UserId { get; set; }
        public string FullName { get; set; } = null!;
        public string? AvatarUrl { get; set; }
    }
}
