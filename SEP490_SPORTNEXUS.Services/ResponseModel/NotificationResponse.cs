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
        /// <summary>Thông báo giải đấu nói về đúng 1 trận thì có id trận, để mở thẳng GET /api/v1/matches/{matchId}; còn lại null</summary>
        public Guid? MatchId { get; set; }
        public bool IsRead { get; set; }
        public DateTimeOffset? ReadAt { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        /// <summary>Thông báo thuộc đợt Admin gửi (Type = SYSTEM) thì có id đợt; Admin thu hồi đợt → sự kiện notificationRemoved</summary>
        public Guid? BroadcastId { get; set; }
    }

    /// <summary>Sự kiện SignalR notificationRemoved: thông báo bị Admin thu hồi, client xóa khỏi danh sách đang hiện</summary>
    public class NotificationRemovedResponse
    {
        public Guid Id { get; set; }
        public Guid? BroadcastId { get; set; }
        public int UnreadCount { get; set; }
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

    public class BroadcastResponse
    {
        public Guid Id { get; set; }
        public string Title { get; set; } = null!;
        public string Body { get; set; } = null!;
        public string Target { get; set; } = null!;
        public int TargetUserCount { get; set; }
        public string? ReferenceType { get; set; }
        public Guid? ReferenceId { get; set; }
        /// <summary>SCHEDULED | SENT | CANCELLED | RECALLED</summary>
        public string Status { get; set; } = null!;
        public DateTimeOffset? ScheduledAt { get; set; }
        public DateTimeOffset? SentAt { get; set; }
        public DateTimeOffset? RecalledAt { get; set; }
        public int RecipientCount { get; set; }
        public int ReadCount { get; set; }
        /// <summary>Tỷ lệ đã đọc (%)</summary>
        public double ReadRate { get; set; }
        public Guid CreatedById { get; set; }
        public string CreatedByName { get; set; } = null!;
        public DateTimeOffset CreatedAt { get; set; }
    }

    public class NotificationTypeStatItem
    {
        public string Type { get; set; } = null!;
        public int Total { get; set; }
        public int Read { get; set; }
        public double ReadRate { get; set; }
    }

    public class NotificationDailyStatItem
    {
        /// <summary>Ngày theo giờ Việt Nam (yyyy-MM-dd)</summary>
        public string Date { get; set; } = null!;
        public int Sent { get; set; }
        public int Read { get; set; }
    }

    public class AdminNotificationStatisticsResponse
    {
        public int Days { get; set; }
        public int TotalSent { get; set; }
        public int TotalRead { get; set; }
        public double ReadRate { get; set; }
        public int BroadcastsSent { get; set; }
        public int BroadcastsScheduled { get; set; }
        public List<NotificationTypeStatItem> ByType { get; set; } = new();
        public List<NotificationDailyStatItem> Daily { get; set; } = new();
    }
}
