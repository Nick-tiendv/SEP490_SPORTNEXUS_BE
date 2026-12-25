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

        public async Task NotificationsBroadcastAsync(IReadOnlyDictionary<Guid, Guid> notificationIds, NotificationResponse notification)
        {
            try
            {
                // Mỗi người có id thông báo riêng (để đánh dấu đã đọc), nên gửi theo từng người
                foreach (var (userId, notificationId) in notificationIds)
                    await _hub.Clients.User(userId.ToString()).SendAsync(NotificationHub.NotificationReceived, WithId(notification, notificationId));
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Push broadcast notification to {Count} users failed", notificationIds.Count);
            }
        }

        public async Task NotificationRemovedAsync(Guid userId, NotificationRemovedResponse removed)
        {
            try
            {
                var client = _hub.Clients.User(userId.ToString());
                await client.SendAsync(NotificationHub.NotificationRemoved, removed);
                await client.SendAsync(NotificationHub.UnreadCountChanged, removed.UnreadCount);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Push notification removed to user {UserId} failed", userId);
            }
        }

        private static NotificationResponse WithId(NotificationResponse n, Guid id) => new()
        {
            Id = id, Title = n.Title, Body = n.Body, Type = n.Type, ReferenceType = n.ReferenceType, ReferenceId = n.ReferenceId, MatchId = n.MatchId,
            IsRead = n.IsRead, ReadAt = n.ReadAt, CreatedAt = n.CreatedAt, BroadcastId = n.BroadcastId
        };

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
