using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Hubs
{
    /// <summary>
    /// Đẩy thông báo tới app: SignalR (app đang mở) và push FCM (app chạy nền / đã tắt) cho mọi thiết bị đã đăng ký token.
    /// Push FCM chạy nền, không làm chậm thao tác chính; token hết hiệu lực được xóa
    /// </summary>
    public class PushNotificationPusher : INotificationPusher
    {
        private readonly SignalRNotificationPusher _signalR;
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<PushNotificationPusher> _logger;

        public PushNotificationPusher(SignalRNotificationPusher signalR, IServiceScopeFactory scopeFactory, ILogger<PushNotificationPusher> logger)
        {
            _signalR = signalR;
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        public async Task NotificationCreatedAsync(Guid userId, NotificationResponse notification, int unreadCount)
        {
            await _signalR.NotificationCreatedAsync(userId, notification, unreadCount);
            QueuePush(new Dictionary<Guid, Guid> { [userId] = notification.Id }, notification);
        }

        public async Task NotificationsBroadcastAsync(IReadOnlyDictionary<Guid, Guid> notificationIds, NotificationResponse notification)
        {
            await _signalR.NotificationsBroadcastAsync(notificationIds, notification);
            QueuePush(notificationIds, notification);
        }

        public Task UnreadCountChangedAsync(Guid userId, int unreadCount) => _signalR.UnreadCountChangedAsync(userId, unreadCount);

        /// <summary>Push FCM đã hiện trên máy thì không thu hồi được; chỉ báo app đang mở qua SignalR</summary>
        public Task NotificationRemovedAsync(Guid userId, NotificationRemovedResponse removed) => _signalR.NotificationRemovedAsync(userId, removed);

        /// <summary>notificationIds: userId → id thông báo của người đó (gửi trong data.notificationId để app đánh dấu đã đọc)</summary>
        private void QueuePush(IReadOnlyDictionary<Guid, Guid> notificationIds, NotificationResponse notification)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var fcm = scope.ServiceProvider.GetRequiredService<IFcmClient>();
                    if (!fcm.IsConfigured) return;
                    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

                    foreach (var chunk in notificationIds.Keys.Chunk(500))
                    {
                        var tokens = await db.DeviceTokens.Where(t => chunk.Contains(t.AccountId) && !t.IsDeleted).Select(t => new { t.Id, t.Token, t.AccountId }).ToListAsync();
                        var invalid = new List<Guid>();
                        foreach (var t in tokens)
                        {
                            var data = new Dictionary<string, string>
                            {
                                ["notificationId"] = notificationIds[t.AccountId].ToString(),
                                ["type"] = notification.Type,
                                ["referenceType"] = notification.ReferenceType ?? "",
                                ["referenceId"] = notification.ReferenceId?.ToString() ?? "",
                                ["matchId"] = notification.MatchId?.ToString() ?? "",
                                ["broadcastId"] = notification.BroadcastId?.ToString() ?? ""
                            };
                            if (await fcm.SendAsync(t.Token, notification.Title, notification.Body, data) == FcmSendResult.InvalidToken)
                                invalid.Add(t.Id);
                        }
                        if (invalid.Count > 0)
                            await db.DeviceTokens.Where(t => invalid.Contains(t.Id)).ExecuteDeleteAsync();
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "FCM push for notification {NotificationId} failed", notification.Id);
                }
            });
        }
    }
}
