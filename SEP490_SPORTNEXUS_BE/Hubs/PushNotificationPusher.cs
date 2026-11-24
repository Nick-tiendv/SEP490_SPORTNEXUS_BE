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
            QueuePush(new[] { userId }, notification);
        }

        public async Task NotificationsBroadcastAsync(IReadOnlyCollection<Guid> userIds, NotificationResponse notification)
        {
            await _signalR.NotificationsBroadcastAsync(userIds, notification);
            QueuePush(userIds, notification);
        }

        public Task UnreadCountChangedAsync(Guid userId, int unreadCount) => _signalR.UnreadCountChangedAsync(userId, unreadCount);

        private void QueuePush(IReadOnlyCollection<Guid> userIds, NotificationResponse notification)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var fcm = scope.ServiceProvider.GetRequiredService<IFcmClient>();
                    if (!fcm.IsConfigured) return;
                    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

                    var data = new Dictionary<string, string>
                    {
                        ["notificationId"] = notification.Id.ToString(),
                        ["type"] = notification.Type,
                        ["referenceType"] = notification.ReferenceType ?? "",
                        ["referenceId"] = notification.ReferenceId?.ToString() ?? ""
                    };
                    foreach (var chunk in userIds.Chunk(500))
                    {
                        var tokens = await db.DeviceTokens.Where(t => chunk.Contains(t.AccountId) && !t.IsDeleted).Select(t => new { t.Id, t.Token }).ToListAsync();
                        var invalid = new List<Guid>();
                        foreach (var t in tokens)
                        {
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
