using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.System;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>
    /// Đẩy realtime (SignalR / FCM) các thông báo đã ghi thẳng vào NotificationLogs, gọi sau khi đã lưu.
    /// Lỗi đẩy không làm hỏng thao tác chính (thông báo vẫn có trong danh sách)
    /// </summary>
    public static class NotificationPush
    {
        public static async Task PushAsync(ApplicationDbContext context, INotificationPusher pusher, IEnumerable<NotificationLog> logs, ILogger? logger = null)
        {
            foreach (var log in logs)
            {
                try
                {
                    int unread = await context.NotificationLogs.CountAsync(n => n.UserId == log.UserId && !n.IsDeleted && !n.IsRead);
                    await pusher.NotificationCreatedAsync(log.UserId, new NotificationResponse
                    {
                        Id = log.Id, Title = log.Title, Body = log.Body, Type = log.Type,
                        ReferenceType = log.ReferenceType, ReferenceId = log.ReferenceId, MatchId = log.MatchId, IsRead = false, CreatedAt = log.CreatedAt
                    }, unread);
                }
                catch (Exception ex)
                {
                    logger?.LogWarning(ex, "Push notification {NotificationId} failed", log.Id);
                }
            }
        }
    }
}
