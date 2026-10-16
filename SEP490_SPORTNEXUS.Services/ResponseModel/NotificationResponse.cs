using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    public class NotificationResponse
    {
        public Guid Id { get; set; }
        public string Title { get; set; } = null!;
        public string Body { get; set; } = null!;
        /// <summary>BOOKING | LFG | TEAM | TOURNAMENT | REVIEW | COMMUNITY | WALLET | REPORT | SYSTEM</summary>
        public string Type { get; set; } = null!;
        /// <summary>BOOKING | LFG_CARD | TEAM | TEAM_INVITATION | TOURNAMENT | FACILITY_REVIEW | FACILITY | COMMUNITY_POST | REPORT | WALLET</summary>
        public string? ReferenceType { get; set; }
        public Guid? ReferenceId { get; set; }
        public bool IsRead { get; set; }
        public DateTimeOffset? ReadAt { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
    }

    public class UnreadCountResponse
    {
        public int Total { get; set; }
        /// <summary>Số chưa đọc theo từng nhóm (chỉ nhóm có thông báo chưa đọc)</summary>
        public Dictionary<string, int> ByType { get; set; } = new();
    }

    public class NotificationTypeSetting
    {
        public string Type { get; set; } = null!;
        public bool Enabled { get; set; }
        /// <summary>Nhóm bắt buộc, không tắt được</summary>
        public bool Mandatory { get; set; }
    }

    public class NotificationSettingsResponse
    {
        public List<NotificationTypeSetting> Types { get; set; } = new();
    }
}
