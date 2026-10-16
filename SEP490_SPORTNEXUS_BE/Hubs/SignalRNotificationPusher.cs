using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Hubs
{
    public class SignalRNotificationPusher : INotificationPusher
    {
        private readonly IHubContext<NotificationHub> _hub;
        private readonly ILogger<SignalRNotificationPusher> _logger;

        public SignalRNotificationPusher(IHubContext<NotificationHub> hub, ILogger<SignalRNotificationPusher> logger)
        {
            _hub = hub;
            _logger = logger;
        }

        public async Task NotificationCreatedAsync(Guid userId, NotificationResponse notification, int unreadCount)
        {
            try
            {
                var client = _hub.Clients.User(userId.ToString());
                await client.SendAsync(NotificationHub.NotificationReceived, notification);
                await client.SendAsync(NotificationHub.UnreadCountChanged, unreadCount);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Push notification to user {UserId} failed", userId);
            }
        }

        public async Task NotificationsBroadcastAsync(IReadOnlyCollection<Guid> userIds, NotificationResponse notification)
        {
            try
            {
                // Gửi theo lô để không tạo 1 message quá lớn khi số người nhận nhiều
                foreach (var chunk in userIds.Select(id => id.ToString()).Chunk(500))
                    await _hub.Clients.Users(chunk).SendAsync(NotificationHub.NotificationReceived, notification);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Push broadcast notification to {Count} users failed", userIds.Count);
            }
        }

        public async Task UnreadCountChangedAsync(Guid userId, int unreadCount)
        {
            try
            {
                await _hub.Clients.User(userId.ToString()).SendAsync(NotificationHub.UnreadCountChanged, unreadCount);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Push unread count to user {UserId} failed", userId);
            }
        }
    }
}
