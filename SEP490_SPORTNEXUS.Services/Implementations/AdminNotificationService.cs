using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.System;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Admin gửi thông báo hệ thống (ngay hoặc hẹn giờ) tới mọi người / theo role / danh sách user,
    /// xem lịch sử, thu hồi, thống kê. Mỗi người nhận có 1 NotificationLog (Type = SYSTEM, BroadcastId).
    /// </summary>
    public class AdminNotificationService : IAdminNotificationService
    {
        private const int MaxTargetUsers = 1000;
        private const int MaxScheduleDays = 30;
        private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);
        private static readonly string[] Targets = { "ALL", "PLAYER", "OWNER", "USERS" };
        private static readonly string[] ReferenceTypes =
        {
            NotificationReferenceTypes.Booking, NotificationReferenceTypes.LfgCard, NotificationReferenceTypes.Team,
            NotificationReferenceTypes.TeamInvitation, NotificationReferenceTypes.Tournament, NotificationReferenceTypes.FacilityReview,
            NotificationReferenceTypes.Facility, NotificationReferenceTypes.CommunityPost, NotificationReferenceTypes.Report,
            NotificationReferenceTypes.Wallet
        };

        private readonly ApplicationDbContext _context;
        private readonly INotificationPusher _pusher;
        private readonly ILogger<AdminNotificationService> _logger;

        public AdminNotificationService(ApplicationDbContext context, INotificationPusher pusher, ILogger<AdminNotificationService> logger)
        {
            _context = context;
            _pusher = pusher;
            _logger = logger;
        }

        private Expression<Func<NotificationBroadcast, BroadcastResponse>> ToResponse => b => new BroadcastResponse
        {
            Id = b.Id,
            Title = b.Title,
            Body = b.Body,
            Target = b.Target,
            TargetUserCount = b.TargetUserIds.Count,
            ReferenceType = b.ReferenceType,
            ReferenceId = b.ReferenceId,
            Status = b.Status,
            ScheduledAt = b.ScheduledAt,
            SentAt = b.SentAt,
            RecalledAt = b.RecalledAt,
            RecipientCount = b.RecipientCount,
            ReadCount = _context.NotificationLogs.Count(n => n.BroadcastId == b.Id && n.IsRead),
            CreatedById = b.CreatedById,
            CreatedByName = b.CreatedBy.FullName,
            CreatedAt = b.CreatedAt
        };

        public async Task<ApiResponse<BroadcastResponse?>> CreateBroadcastAsync(Guid adminId, CreateBroadcastRequest request)
        {
            if (string.IsNullOrWhiteSpace(request?.Title) || string.IsNullOrWhiteSpace(request.Body))
                return Fail<BroadcastResponse?>(400, "Vui lòng nhập tiêu đề và nội dung.");

            var target = (request.Target ?? "ALL").Trim().ToUpperInvariant();
            if (!Targets.Contains(target))
                return Fail<BroadcastResponse?>(400, "target chỉ nhận: ALL, PLAYER, OWNER, USERS.");

            var userIds = (request.UserIds ?? new List<Guid>()).Where(id => id != Guid.Empty).Distinct().ToList();
            if (target == "USERS")
            {
                if (userIds.Count == 0) return Fail<BroadcastResponse?>(400, "Vui lòng chọn ít nhất 1 người nhận (userIds).");
                if (userIds.Count > MaxTargetUsers) return Fail<BroadcastResponse?>(400, $"Tối đa {MaxTargetUsers} người nhận cho mỗi đợt.");
                int valid = await _context.Accounts.CountAsync(a => userIds.Contains(a.Id) && a.IsActive && !a.IsDeleted);
                if (valid != userIds.Count) return Fail<BroadcastResponse?>(400, "Một hoặc nhiều người nhận không tồn tại hoặc đã bị khóa.");
            }
            else
            {
                userIds = new List<Guid>();
            }

            string? referenceType = string.IsNullOrWhiteSpace(request.ReferenceType) ? null : request.ReferenceType.Trim().ToUpperInvariant();
            if (referenceType != null && !ReferenceTypes.Contains(referenceType))
                return Fail<BroadcastResponse?>(400, $"referenceType chỉ nhận: {string.Join(", ", ReferenceTypes)}.");
            if ((referenceType == null) != (request.ReferenceId == null))
                return Fail<BroadcastResponse?>(400, "referenceType và referenceId phải đi cùng nhau.");

            var now = DateTimeOffset.UtcNow;
            DateTimeOffset? scheduledAt = request.ScheduledAt?.ToUniversalTime();
            if (scheduledAt.HasValue)
            {
                if (scheduledAt < now.AddMinutes(1)) return Fail<BroadcastResponse?>(400, "Thời gian hẹn gửi phải sau thời điểm hiện tại ít nhất 1 phút.");
                if (scheduledAt > now.AddDays(MaxScheduleDays)) return Fail<BroadcastResponse?>(400, $"Chỉ hẹn gửi trong vòng {MaxScheduleDays} ngày.");
            }

            var broadcast = new NotificationBroadcast
            {
                Id = Guid.NewGuid(),
                Title = request.Title.Trim(),
                Body = request.Body.Trim(),
                Target = target,
                TargetUserIds = userIds,
                ReferenceType = referenceType,
                ReferenceId = request.ReferenceId,
                Status = "SCHEDULED",
                ScheduledAt = scheduledAt,
                CreatedById = adminId,
                CreatedAt = now
            };
            _context.NotificationBroadcasts.Add(broadcast);
            await _context.SaveChangesAsync();

            string message;
            if (scheduledAt.HasValue)
            {
                message = $"Đã hẹn gửi thông báo lúc {scheduledAt.Value.ToOffset(VietnamOffset):HH:mm dd/MM/yyyy}.";
            }
            else
            {
                int sent = await DispatchAsync(broadcast.Id);
                message = sent > 0 ? $"Đã gửi thông báo tới {sent} người." : "Không có người nhận phù hợp, đợt thông báo được ghi nhận với 0 người nhận.";
            }

            var data = await _context.NotificationBroadcasts.AsNoTracking().Where(b => b.Id == broadcast.Id).Select(ToResponse).FirstAsync();
            data.ReadRate = 0;
            return new ApiResponse<BroadcastResponse?> { StatusCode = 201, Message = message, Data = data };
        }

        public async Task<ApiResponse<PagedResponse<BroadcastResponse>?>> GetBroadcastsAsync(BroadcastFilterRequest filter)
        {
            string? status = string.IsNullOrWhiteSpace(filter.Status) ? null : filter.Status.Trim().ToUpperInvariant();
            if (status != null && status is not ("SCHEDULED" or "SENT" or "CANCELLED" or "RECALLED"))
                return Fail<PagedResponse<BroadcastResponse>?>(400, "status chỉ nhận: SCHEDULED, SENT, CANCELLED, RECALLED.");

            int page = filter.Page < 1 ? 1 : filter.Page;
            int pageSize = filter.PageSize < 1 ? 20 : Math.Min(filter.PageSize, 100);

            var query = _context.NotificationBroadcasts.AsNoTracking().Where(b => !b.IsDeleted);
            if (status != null) query = query.Where(b => b.Status == status);

            int total = await query.CountAsync();
            var items = await query.OrderByDescending(b => b.CreatedAt).Skip((page - 1) * pageSize).Take(pageSize).Select(ToResponse).ToListAsync();
            foreach (var i in items) i.ReadRate = Rate(i.ReadCount, i.RecipientCount);

            return new ApiResponse<PagedResponse<BroadcastResponse>?>
            {
                StatusCode = 200,
                Message = total == 0 ? "Chưa có đợt thông báo nào" : "Success",
                Data = new PagedResponse<BroadcastResponse> { Page = page, PageSize = pageSize, TotalItems = total, Items = items }
            };
        }

        public async Task<ApiResponse<BroadcastResponse?>> GetBroadcastAsync(Guid broadcastId)
        {
            var data = await _context.NotificationBroadcasts.AsNoTracking().Where(b => b.Id == broadcastId && !b.IsDeleted).Select(ToResponse).FirstOrDefaultAsync();
            if (data == null) return Fail<BroadcastResponse?>(404, "Không tìm thấy đợt thông báo.");
            data.ReadRate = Rate(data.ReadCount, data.RecipientCount);
            return new ApiResponse<BroadcastResponse?> { StatusCode = 200, Message = "Success", Data = data };
        }

        public async Task<ApiResponse<object?>> CancelOrRecallAsync(Guid broadcastId)
        {
            var broadcast = await _context.NotificationBroadcasts.FirstOrDefaultAsync(b => b.Id == broadcastId && !b.IsDeleted);
            if (broadcast == null) return Fail<object?>(404, "Không tìm thấy đợt thông báo.");

            var now = DateTimeOffset.UtcNow;
            if (broadcast.Status == "SCHEDULED")
            {
                // Chỉ hủy nếu job nền chưa kịp gửi (điều kiện Status trong câu UPDATE)
                int changed = await _context.NotificationBroadcasts
                    .Where(b => b.Id == broadcastId && b.Status == "SCHEDULED")
                    .ExecuteUpdateAsync(s => s.SetProperty(b => b.Status, "CANCELLED").SetProperty(b => b.RecalledAt, now));
                if (changed == 1) return new ApiResponse<object?> { StatusCode = 200, Message = "Đã hủy đợt thông báo hẹn giờ." };
                await _context.Entry(broadcast).ReloadAsync();
            }

            if (broadcast.Status != "SENT")
                return Fail<object?>(400, "Đợt thông báo này đã bị hủy hoặc thu hồi trước đó.");

            int recalled = await _context.NotificationLogs
                .Where(n => n.BroadcastId == broadcastId && !n.IsDeleted)
                .ExecuteUpdateAsync(s => s.SetProperty(n => n.IsDeleted, true));
            broadcast.Status = "RECALLED";
            broadcast.RecalledAt = now;
            await _context.SaveChangesAsync();

            return new ApiResponse<object?> { StatusCode = 200, Message = $"Đã thu hồi thông báo khỏi hộp thư của {recalled} người.", Data = new { recalled } };
        }

        public async Task<ApiResponse<AdminNotificationStatisticsResponse?>> GetStatisticsAsync(int days)
        {
            if (days < 1 || days > 90) return Fail<AdminNotificationStatisticsResponse?>(400, "days phải từ 1 đến 90.");

            var todayVn = DateTimeOffset.UtcNow.ToOffset(VietnamOffset).Date;
            var sinceUtc = new DateTimeOffset(todayVn.AddDays(-(days - 1)), VietnamOffset).ToUniversalTime();

            var logs = _context.NotificationLogs.AsNoTracking().Where(n => !n.IsDeleted && n.CreatedAt >= sinceUtc);
            var byType = await logs.GroupBy(n => n.Type)
                .Select(g => new { Type = g.Key, Total = g.Count(), Read = g.Count(n => n.IsRead) })
                .ToListAsync();
            var points = await logs.Select(n => new { n.CreatedAt, n.IsRead }).ToListAsync();

            int total = byType.Sum(t => t.Total);
            int read = byType.Sum(t => t.Read);
            var data = new AdminNotificationStatisticsResponse
            {
                Days = days,
                TotalSent = total,
                TotalRead = read,
                ReadRate = Rate(read, total),
                BroadcastsSent = await _context.NotificationBroadcasts.CountAsync(b => !b.IsDeleted && b.Status == "SENT" && b.SentAt >= sinceUtc),
                BroadcastsScheduled = await _context.NotificationBroadcasts.CountAsync(b => !b.IsDeleted && b.Status == "SCHEDULED"),
                ByType = byType.OrderByDescending(t => t.Total)
                    .Select(t => new NotificationTypeStatItem { Type = t.Type, Total = t.Total, Read = t.Read, ReadRate = Rate(t.Read, t.Total) })
                    .ToList(),
                Daily = Enumerable.Range(0, days).Select(i =>
                {
                    var day = todayVn.AddDays(-(days - 1) + i);
                    var ofDay = points.Where(p => p.CreatedAt.ToOffset(VietnamOffset).Date == day).ToList();
                    return new NotificationDailyStatItem { Date = day.ToString("yyyy-MM-dd"), Sent = ofDay.Count, Read = ofDay.Count(p => p.IsRead) };
                }).ToList()
            };
            return new ApiResponse<AdminNotificationStatisticsResponse?> { StatusCode = 200, Message = "Success", Data = data };
        }

        public async Task<int> DispatchDueBroadcastsAsync(DateTimeOffset now, CancellationToken cancellationToken = default)
        {
            var dueIds = await _context.NotificationBroadcasts.AsNoTracking()
                .Where(b => !b.IsDeleted && b.Status == "SCHEDULED" && b.ScheduledAt != null && b.ScheduledAt <= now)
                .OrderBy(b => b.ScheduledAt)
                .Select(b => b.Id)
                .ToListAsync(cancellationToken);

            int dispatched = 0;
            foreach (var id in dueIds)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    if (await DispatchAsync(id) >= 0) dispatched++;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Dispatch notification broadcast {BroadcastId} failed", id);
                }
            }
            return dispatched;
        }

        /// <summary>
        /// Gửi 1 đợt: chuyển SCHEDULED -> SENT có điều kiện (tránh gửi trùng nếu nhiều tiến trình cùng chạy)
        /// rồi tạo NotificationLog cho từng người nhận, tất cả trong 1 transaction. Trả về -1 nếu đợt đã được xử lý.
        /// </summary>
        private async Task<int> DispatchAsync(Guid broadcastId)
        {
            using var tx = await _context.Database.BeginTransactionAsync();
            var now = DateTimeOffset.UtcNow;
            int claimed = await _context.NotificationBroadcasts
                .Where(b => b.Id == broadcastId && b.Status == "SCHEDULED")
                .ExecuteUpdateAsync(s => s.SetProperty(b => b.Status, "SENT").SetProperty(b => b.SentAt, now));
            if (claimed == 0)
            {
                await tx.RollbackAsync();
                return -1;
            }

            var broadcast = await _context.NotificationBroadcasts.AsNoTracking().FirstAsync(b => b.Id == broadcastId);
            var recipients = _context.Accounts.Where(a => a.IsActive && !a.IsDeleted);
            recipients = broadcast.Target switch
            {
                "PLAYER" => recipients.Where(a => a.RoleId == RoleIds.Player),
                "OWNER" => recipients.Where(a => a.RoleId == RoleIds.Owner),
                "USERS" => recipients.Where(a => broadcast.TargetUserIds.Contains(a.Id)),
                _ => recipients.Where(a => a.RoleId == RoleIds.Player || a.RoleId == RoleIds.Owner)
            };
            var recipientIds = await recipients.Select(a => a.Id).ToListAsync();

            _context.NotificationLogs.AddRange(recipientIds.Select(userId => new NotificationLog
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                Title = broadcast.Title,
                Body = broadcast.Body,
                Type = NotificationTypes.System,
                ReferenceType = broadcast.ReferenceType,
                ReferenceId = broadcast.ReferenceId,
                BroadcastId = broadcast.Id,
                CreatedAt = now
            }));
            await _context.NotificationBroadcasts.Where(b => b.Id == broadcastId)
                .ExecuteUpdateAsync(s => s.SetProperty(b => b.RecipientCount, recipientIds.Count));
            await _context.SaveChangesAsync();
            await tx.CommitAsync();

            _logger.LogInformation("Notification broadcast {BroadcastId} sent to {Count} users", broadcastId, recipientIds.Count);

            // Đẩy realtime; mỗi người có Id thông báo riêng nên client nhận nội dung rồi tự gọi lại danh sách / unread-count
            await _pusher.NotificationsBroadcastAsync(recipientIds, new NotificationResponse
            {
                Id = broadcast.Id,
                Title = broadcast.Title,
                Body = broadcast.Body,
                Type = NotificationTypes.System,
                ReferenceType = broadcast.ReferenceType,
                ReferenceId = broadcast.ReferenceId,
                IsRead = false,
                CreatedAt = now
            });
            return recipientIds.Count;
        }

        private static double Rate(int part, int total) => total == 0 ? 0 : Math.Round(part * 100.0 / total, 1);

        private static ApiResponse<T> Fail<T>(int statusCode, string message) => new() { StatusCode = statusCode, Message = message, Data = default };
    }
}
