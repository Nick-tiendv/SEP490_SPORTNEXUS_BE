using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Repositories.Interceptors;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Hubs
{
    /// <summary>
    /// Báo "statusChanged" { type, id, status } tới nhóm người đang xem bản ghi (NotificationHub.WatchEntity).
    /// Chạy nền sau khi lưu, lỗi gửi không ảnh hưởng luồng chính
    /// </summary>
    public class SignalREntityStatusNotifier : IEntityStatusChangeSink
    {
        private readonly IHubContext<NotificationHub> _hub;
        private readonly ILogger<SignalREntityStatusNotifier> _logger;

        public SignalREntityStatusNotifier(IHubContext<NotificationHub> hub, ILogger<SignalREntityStatusNotifier> logger)
        {
            _hub = hub;
            _logger = logger;
        }

        public void Publish(IReadOnlyCollection<EntityStatusChange> changes)
        {
            if (changes.Count == 0) return;
            _ = Task.Run(async () =>
            {
                try
                {
                    foreach (var c in changes)
                        await _hub.Clients.Group(NotificationHub.EntityGroup(c.Type, c.Id))
                            .SendAsync(NotificationHub.StatusChanged, new { type = c.Type, id = c.Id, status = c.Status });
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Push statusChanged failed");
                }
            });
        }
    }
}
