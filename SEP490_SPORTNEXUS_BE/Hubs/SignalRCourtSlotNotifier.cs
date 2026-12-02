using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Interceptors;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Hubs
{
    /// <summary>
    /// Báo "courtSlotsChanged" { facilityId, courtIds, dates } tới nhóm người đang xem lịch sân của cơ sở (NotificationHub.WatchFacility)
    /// mỗi khi ca được đặt / trả lại / bảo trì / thêm / xóa. Chạy nền sau khi lưu, lỗi gửi không ảnh hưởng luồng chính
    /// </summary>
    public class SignalRCourtSlotNotifier : ICourtSlotChangeSink
    {
        private readonly IHubContext<NotificationHub> _hub;
        private readonly IServiceScopeFactory _scopes;
        private readonly ILogger<SignalRCourtSlotNotifier> _logger;

        private readonly IHttpContextAccessor _http;

        public SignalRCourtSlotNotifier(IHubContext<NotificationHub> hub, IServiceScopeFactory scopes, ILogger<SignalRCourtSlotNotifier> logger, IHttpContextAccessor http)
        {
            _hub = hub;
            _scopes = scopes;
            _logger = logger;
            _http = http;
        }

        public void Publish(IReadOnlyCollection<CourtSlotChange> changes)
        {
            if (changes.Count == 0) return;
            // Người gây ra thay đổi (null khi do job nền): FE so với userId của mình để không báo "ca đã có người đặt" cho chính người vừa đặt.
            // Lấy ngay tại đây vì trong Task.Run không còn HttpContext của request
            Guid? byUserId = Guid.TryParse(_http.HttpContext?.User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var uid) ? uid : null;
            _ = Task.Run(async () =>
            {
                try
                {
                    var courtIds = changes.Select(c => c.CourtId).Distinct().ToList();
                    Dictionary<Guid, Guid> facilityOf;
                    using (var scope = _scopes.CreateScope())
                    {
                        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                        facilityOf = await db.Courts.AsNoTracking().Where(c => courtIds.Contains(c.Id))
                            .Select(c => new { c.Id, c.FacilityId }).ToDictionaryAsync(c => c.Id, c => c.FacilityId);
                    }
                    foreach (var g in changes.Where(c => facilityOf.ContainsKey(c.CourtId)).GroupBy(c => facilityOf[c.CourtId]))
                    {
                        await _hub.Clients.Group(NotificationHub.FacilityGroup(g.Key)).SendAsync(NotificationHub.CourtSlotsChanged, new
                        {
                            facilityId = g.Key,
                            courtIds = g.Select(c => c.CourtId).Distinct().ToList(),
                            // Ngày chơi (giờ VN) có ca thay đổi: FE đang xem ngày nào trong danh sách thì tải lại ca của ngày đó
                            dates = g.Select(c => VietnamTime.ToVietnam(c.StartTime).ToString("yyyy-MM-dd")).Distinct().OrderBy(d => d).ToList(),
                            byUserId
                        });
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Push courtSlotsChanged failed");
                }
            });
        }
    }
}
