using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace SEP490_SPORTNEXUS_BE.Services.RequestModel
{
    public class NotificationFilterRequest
    {
        /// <summary>BOOKING | LFG | TEAM | TOURNAMENT | REVIEW | COMMUNITY | WALLET | REPORT | SYSTEM</summary>
        public string? Type { get; set; }
        /// <summary>true = chỉ thông báo chưa đọc</summary>
        public bool UnreadOnly { get; set; } = false;
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 20;
    }

    public class UpdateNotificationSettingsRequest
    {
        /// <summary>Danh sách nhóm muốn TẮT (thay toàn bộ cài đặt cũ). Không tắt được BOOKING, WALLET, REPORT, SYSTEM</summary>
        public List<string> DisabledTypes { get; set; } = new();
    }

    public class CreateBroadcastRequest
    {
        [Required(ErrorMessage = "Vui lòng nhập tiêu đề.")]
        [MaxLength(255, ErrorMessage = "Tiêu đề tối đa 255 ký tự.")]
        public string Title { get; set; } = null!;

        [Required(ErrorMessage = "Vui lòng nhập nội dung.")]
        [MaxLength(2000, ErrorMessage = "Nội dung tối đa 2000 ký tự.")]
        public string Body { get; set; } = null!;

        /// <summary>ALL (mọi Player + Owner) | PLAYER | OWNER | USERS (gửi cho userIds)</summary>
        public string Target { get; set; } = "ALL";

        /// <summary>Bắt buộc khi Target = USERS</summary>
        public List<Guid>? UserIds { get; set; }

        /// <summary>Liên kết tùy chọn (vd TOURNAMENT + id giải) để FE mở đúng màn hình</summary>
        public string? ReferenceType { get; set; }
        public Guid? ReferenceId { get; set; }

        /// <summary>Hẹn giờ gửi (bỏ trống = gửi ngay); phải sau thời điểm hiện tại ít nhất 1 phút, tối đa 30 ngày</summary>
        public DateTimeOffset? ScheduledAt { get; set; }
    }

    public class BroadcastFilterRequest
    {
        /// <summary>SCHEDULED | SENT | CANCELLED | RECALLED</summary>
        public string? Status { get; set; }
        /// <summary>Tìm trong tiêu đề / nội dung</summary>
        public string? Keyword { get; set; }
        /// <summary>ALL | EVERYONE | PLAYER | OWNER | USERS</summary>
        public string? Target { get; set; }
        /// <summary>Lọc theo ngày tạo (ngày Việt Nam, gồm cả 2 đầu)</summary>
        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 20;
    }
}
