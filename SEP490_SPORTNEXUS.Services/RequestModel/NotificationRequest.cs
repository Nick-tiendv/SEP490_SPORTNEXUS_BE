using System.Collections.Generic;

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
}
