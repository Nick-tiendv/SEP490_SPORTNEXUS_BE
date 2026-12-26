using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.System;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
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
        private static readonly string[] Targets = { "ALL", NotificationBroadcast.TargetEveryone, "PLAYER", "OWNER", "USERS" };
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

        /// <summary>Dữ liệu đợt thông báo đã kiểm tra hợp lệ</summary>
        private sealed record BroadcastInput(string Title, string Body, string Target, List<Guid> UserIds, string? ReferenceType, Guid? ReferenceId, DateTimeOffset? ScheduledAt);

        /// <summary>Kiểm tra request tạo / sửa đợt. Trả lỗi (kèm ErrorCode nếu có) hoặc dữ liệu đã chuẩn hóa</summary>
        private async Task<(ApiResponse<BroadcastResponse?>? Error, BroadcastInput? Input)> ValidateAsync(CreateBroadcastRequest? request)
        {
            if (string.IsNullOrWhiteSpace(request?.Title) || string.IsNullOrWhiteSpace(request.Body))
                return (Fail<BroadcastResponse?>(400, "Vui lòng nhập tiêu đề và nội dung."), null);

            var target = (request.Target ?? "ALL").Trim().ToUpperInvariant();
            if (!Targets.Contains(target))
                return (Fail<BroadcastResponse?>(400, "target chỉ nhận: ALL, EVERYONE, PLAYER, OWNER, USERS."), null);

            var userIds = (request.UserIds ?? new List<Guid>()).Where(id => id != Guid.Empty).Distinct().ToList();
            if (target == "USERS")
            {
                if (userIds.Count == 0) return (Fail<BroadcastResponse?>(400, "Vui lòng chọn ít nhất 1 người nhận (userIds)."), null);
                if (userIds.Count > MaxTargetUsers) return (Fail<BroadcastResponse?>(400, $"Tối đa {MaxTargetUsers} người nhận cho mỗi đợt."), null);
                var valid = await _context.Accounts.Where(a => userIds.Contains(a.Id) && a.IsActive && !a.IsDeleted).Select(a => a.Id).ToListAsync();
                var invalid = userIds.Except(valid).ToList();
                if (invalid.Count > 0)
                    return (Fail<BroadcastResponse?>(400, $"{invalid.Count} người nhận không tồn tại hoặc đã bị khóa, hãy bỏ chọn rồi gửi lại.")
                        .WithError(ErrorCodes.BroadcastInvalidUsers, new { invalidUserIds = invalid }), null);
            }
            else
            {
                userIds = new List<Guid>();
            }

            string? referenceType = string.IsNullOrWhiteSpace(request.ReferenceType) ? null : request.ReferenceType.Trim().ToUpperInvariant();
            if (referenceType != null && !ReferenceTypes.Contains(referenceType))
                return (Fail<BroadcastResponse?>(400, $"referenceType chỉ nhận: {string.Join(", ", ReferenceTypes)}."), null);
            if ((referenceType == null) != (request.ReferenceId == null))
                return (Fail<BroadcastResponse?>(400, "referenceType và referenceId phải đi cùng nhau."), null);
            if (referenceType != null && !await ReferenceExistsAsync(referenceType, request.ReferenceId!.Value))
                return (Fail<BroadcastResponse?>(400, $"Không tìm thấy {ReferenceLabel(referenceType)} có id {request.ReferenceId} để liên kết (không tồn tại hoặc đã bị xóa)."), null);

            var now = DateTimeOffset.UtcNow;
            DateTimeOffset? scheduledAt = request.ScheduledAt?.ToUniversalTime();
            if (scheduledAt.HasValue)
            {
                if (scheduledAt < now.AddMinutes(1)) return (Fail<BroadcastResponse?>(400, "Thời gian hẹn gửi phải sau thời điểm hiện tại ít nhất 1 phút."), null);
                if (scheduledAt > now.AddDays(MaxScheduleDays)) return (Fail<BroadcastResponse?>(400, $"Chỉ hẹn gửi trong vòng {MaxScheduleDays} ngày."), null);
            }

            return (null, new BroadcastInput(request.Title.Trim(), request.Body.Trim(), target, userIds, referenceType, request.ReferenceId, scheduledAt));
        }

        /// <summary>Đối tượng được liên kết phải còn tồn tại, để người dùng bấm thông báo không gặp màn 404</summary>
        private Task<bool> ReferenceExistsAsync(string referenceType, Guid id) => referenceType switch
        {
            NotificationReferenceTypes.Booking => _context.Bookings.AnyAsync(x => x.Id == id && !x.IsDeleted),
            NotificationReferenceTypes.LfgCard => _context.LfgCards.AnyAsync(x => x.Id == id && !x.IsDeleted),
            NotificationReferenceTypes.Team => _context.Teams.AnyAsync(x => x.Id == id && !x.IsDeleted),
            NotificationReferenceTypes.TeamInvitation => _context.TeamInvitations.AnyAsync(x => x.Id == id && !x.IsDeleted),
            NotificationReferenceTypes.Tournament => _context.Tournaments.AnyAsync(x => x.Id == id && !x.IsDeleted),
            NotificationReferenceTypes.FacilityReview => _context.FacilityReviews.AnyAsync(x => x.Id == id && !x.IsDeleted),
            NotificationReferenceTypes.Facility => _context.Facilities.AnyAsync(x => x.Id == id && !x.IsDeleted),
            NotificationReferenceTypes.CommunityPost => _context.CommunityPosts.AnyAsync(x => x.Id == id && !x.IsDeleted),
            NotificationReferenceTypes.Report => _context.SystemReports.AnyAsync(x => x.Id == id && !x.IsDeleted),
            NotificationReferenceTypes.Wallet => _context.Wallets.AnyAsync(x => x.Id == id && !x.IsDeleted),
            _ => Task.FromResult(false)
        };

        private static string ReferenceLabel(string referenceType) => referenceType switch
        {
            NotificationReferenceTypes.Booking => "đơn đặt sân",
            NotificationReferenceTypes.LfgCard => "kèo LFG",
            NotificationReferenceTypes.Team => "đội",
            NotificationReferenceTypes.TeamInvitation => "lời mời vào đội",
            NotificationReferenceTypes.Tournament => "giải đấu",
            NotificationReferenceTypes.FacilityReview => "đánh giá cơ sở",
            NotificationReferenceTypes.Facility => "cơ sở",
            NotificationReferenceTypes.CommunityPost => "bài viết cộng đồng",
            NotificationReferenceTypes.Report => "báo cáo / khiếu nại",
            NotificationReferenceTypes.Wallet => "ví",
            _ => "đối tượng"
        };

        public async Task<ApiResponse<BroadcastResponse?>> CreateBroadcastAsync(Guid adminId, CreateBroadcastRequest request)
        {
            var (error, input) = await ValidateAsync(request);
            if (error != null) return error;

            var now = DateTimeOffset.UtcNow;
            var broadcast = new NotificationBroadcast
            {
                Id = Guid.NewGuid(),
                Title = input!.Title,
                Body = input.Body,
                Target = input.Target,
                TargetUserIds = input.UserIds,
                ReferenceType = input.ReferenceType,
                ReferenceId = input.ReferenceId,
                Status = "SCHEDULED",
                ScheduledAt = input.ScheduledAt,
                CreatedById = adminId,
                CreatedAt = now
            };
            _context.NotificationBroadcasts.Add(broadcast);
            AuditTrail.Add(_context, adminId, AuditTrail.SendBroadcast, "NotificationBroadcasts", null, AuditValues(broadcast));
            await _context.SaveChangesAsync();

            return await AfterSaveAsync(broadcast.Id, input.ScheduledAt, 201);
        }

        /// <summary>
        /// Sửa đợt đang hẹn giờ: khóa dòng (FOR UPDATE) để job nền không gửi giữa chừng; đợt đã gửi / hủy → 400.
        /// scheduledAt bỏ trống = gửi ngay sau khi sửa
        /// </summary>
        public async Task<ApiResponse<BroadcastResponse?>> UpdateBroadcastAsync(Guid adminId, Guid broadcastId, CreateBroadcastRequest request)
        {
            var exists = await _context.NotificationBroadcasts.AsNoTracking().Where(b => b.Id == broadcastId && !b.IsDeleted).Select(b => b.Status).FirstOrDefaultAsync();
            if (exists == null) return Fail<BroadcastResponse?>(404, "Không tìm thấy đợt thông báo.");
            if (exists != "SCHEDULED") return Fail<BroadcastResponse?>(400, "Chỉ sửa được đợt đang hẹn giờ (chưa gửi).");

            var (error, input) = await ValidateAsync(request);
            if (error != null) return error;

            await using (var tx = await _context.Database.BeginTransactionAsync())
            {
                var broadcast = await _context.NotificationBroadcasts
                    .FromSqlInterpolated($"SELECT * FROM \"NotificationBroadcasts\" WHERE \"Id\" = {broadcastId} FOR UPDATE").FirstAsync();
                if (broadcast.Status != "SCHEDULED") return Fail<BroadcastResponse?>(400, "Đợt thông báo vừa được gửi hoặc hủy, không thể sửa.");

                var before = AuditValues(broadcast);
                broadcast.Title = input!.Title;
                broadcast.Body = input.Body;
                broadcast.Target = input.Target;
                broadcast.TargetUserIds = input.UserIds;
                broadcast.ReferenceType = input.ReferenceType;
                broadcast.ReferenceId = input.ReferenceId;
                broadcast.ScheduledAt = input.ScheduledAt;
                AuditTrail.Add(_context, adminId, AuditTrail.UpdateBroadcast, "NotificationBroadcasts", before, AuditValues(broadcast));
                await _context.SaveChangesAsync();
                await tx.CommitAsync();
            }

            return await AfterSaveAsync(broadcastId, input.ScheduledAt, 200, updated: true);
        }

        /// <summary>Gửi ngay nếu không hẹn giờ, rồi trả lại đợt</summary>
        private async Task<ApiResponse<BroadcastResponse?>> AfterSaveAsync(Guid broadcastId, DateTimeOffset? scheduledAt, int statusCode, bool updated = false)
        {
            string message;
            if (scheduledAt.HasValue)
            {
                message = $"{(updated ? "Đã cập nhật, " : "Đã ")}hẹn gửi thông báo lúc {scheduledAt.Value.ToOffset(VietnamOffset):HH:mm dd/MM/yyyy}.";
            }
            else
            {
                int sent = await DispatchAsync(broadcastId);
                message = sent > 0 ? $"Đã gửi thông báo tới {sent} người." : "Không có người nhận phù hợp, đợt thông báo được ghi nhận với 0 người nhận.";
            }

            var data = await _context.NotificationBroadcasts.AsNoTracking().Where(b => b.Id == broadcastId).Select(ToResponse).FirstAsync();
            data.ReadRate = Rate(data.ReadCount, data.RecipientCount);
            return new ApiResponse<BroadcastResponse?> { StatusCode = statusCode, Message = message, Data = data };
        }

        private static object AuditValues(NotificationBroadcast b) =>
            new { b.Id, b.Title, b.Body, b.Target, TargetUserCount = b.TargetUserIds.Count, b.ReferenceType, b.ReferenceId, b.ScheduledAt, b.Status };

        public async Task<ApiResponse<PagedResponse<BroadcastResponse>?>> GetBroadcastsAsync(BroadcastFilterRequest filter)
        {
            string? status = string.IsNullOrWhiteSpace(filter.Status) ? null : filter.Status.Trim().ToUpperInvariant();
            if (status != null && status is not ("SCHEDULED" or "SENT" or "CANCELLED" or "RECALLED"))
                return Fail<PagedResponse<BroadcastResponse>?>(400, "status chỉ nhận: SCHEDULED, SENT, CANCELLED, RECALLED.");
            string? target = string.IsNullOrWhiteSpace(filter.Target) ? null : filter.Target.Trim().ToUpperInvariant();
            if (target != null && !Targets.Contains(target))
                return Fail<PagedResponse<BroadcastResponse>?>(400, "target chỉ nhận: ALL, EVERYONE, PLAYER, OWNER, USERS.");
            if (filter.FromDate.HasValue && filter.ToDate.HasValue && filter.FromDate.Value.Date > filter.ToDate.Value.Date)
                return Fail<PagedResponse<BroadcastResponse>?>(400, "Ngày bắt đầu không được sau ngày kết thúc.");

            int page = filter.Page < 1 ? 1 : filter.Page;
            int pageSize = filter.PageSize < 1 ? 20 : Math.Min(filter.PageSize, 100);

            var query = _context.NotificationBroadcasts.AsNoTracking().Where(b => !b.IsDeleted);
            if (status != null) query = query.Where(b => b.Status == status);
            if (target != null) query = query.Where(b => b.Target == target);
            if (!string.IsNullOrWhiteSpace(filter.Keyword))
            {
                var pattern = "%" + filter.Keyword.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
                query = query.Where(b => EF.Functions.ILike(b.Title, pattern) || EF.Functions.ILike(b.Body, pattern));
            }
            if (filter.FromDate.HasValue)
            {
                var fromUtc = new DateTimeOffset(filter.FromDate.Value.Date, VietnamOffset).ToUniversalTime();
                query = query.Where(b => b.CreatedAt >= fromUtc);
            }
            if (filter.ToDate.HasValue)
            {
                var toUtc = new DateTimeOffset(filter.ToDate.Value.Date.AddDays(1), VietnamOffset).ToUniversalTime();
                query = query.Where(b => b.CreatedAt < toUtc);
            }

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

        public async Task<ApiResponse<object?>> CancelOrRecallAsync(Guid broadcastId, Guid? adminId = null)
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
                if (changed == 1)
                {
                    AuditTrail.Add(_context, adminId, AuditTrail.CancelBroadcast, "NotificationBroadcasts", new { broadcast.Id, broadcast.Title, Status = "SCHEDULED" }, new { Status = "CANCELLED" });
                    await _context.SaveChangesAsync();
                    return new ApiResponse<object?> { StatusCode = 200, Message = "Đã hủy đợt thông báo hẹn giờ.", Data = new { status = "CANCELLED", recalled = 0 } };
                }
                await _context.Entry(broadcast).ReloadAsync();
            }

            if (broadcast.Status != "SENT")
                return Fail<object?>(400, "Đợt thông báo này đã bị hủy hoặc thu hồi trước đó.");

            var logs = await _context.NotificationLogs.AsNoTracking()
                .Where(n => n.BroadcastId == broadcastId && !n.IsDeleted)
                .Select(n => new { n.Id, n.UserId })
                .ToListAsync();
            int recalled = await _context.NotificationLogs
                .Where(n => n.BroadcastId == broadcastId && !n.IsDeleted)
                .ExecuteUpdateAsync(s => s.SetProperty(n => n.IsDeleted, true));
            broadcast.Status = "RECALLED";
            broadcast.RecalledAt = now;
            AuditTrail.Add(_context, adminId, AuditTrail.RecallBroadcast, "NotificationBroadcasts", new { broadcast.Id, broadcast.Title, Status = "SENT" }, new { Status = "RECALLED", recalled });
            await _context.SaveChangesAsync();

            await PushRecalledAsync(broadcastId, logs.Select(l => (l.Id, l.UserId)).ToList());
            return new ApiResponse<object?> { StatusCode = 200, Message = $"Đã thu hồi thông báo khỏi hộp thư của {recalled} người.", Data = new { status = "RECALLED", recalled } };
        }

        /// <summary>Báo app đang mở của từng người nhận: xóa thông báo khỏi danh sách và cập nhật số chưa đọc. Lỗi đẩy không làm hỏng thao tác</summary>
        private async Task PushRecalledAsync(Guid broadcastId, List<(Guid Id, Guid UserId)> logs)
        {
            try
            {
                var userIds = logs.Select(l => l.UserId).Distinct().ToList();
                var unread = new Dictionary<Guid, int>();
                foreach (var chunk in userIds.Chunk(1000))
                {
                    var counts = await _context.NotificationLogs.AsNoTracking()
                        .Where(n => chunk.Contains(n.UserId) && !n.IsDeleted && !n.IsRead)
                        .GroupBy(n => n.UserId).Select(g => new { g.Key, Count = g.Count() }).ToListAsync();
                    foreach (var c in counts) unread[c.Key] = c.Count;
                }
                foreach (var (id, userId) in logs)
                    await _pusher.NotificationRemovedAsync(userId, new NotificationRemovedResponse { Id = id, BroadcastId = broadcastId, UnreadCount = unread.GetValueOrDefault(userId) });
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Push recall of broadcast {BroadcastId} failed", broadcastId);
            }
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
            // Đếm theo ngày Việt Nam ngay trên DB (sinceUtc là 0h ngày đầu kỳ giờ VN nên ngày thứ i = số giờ kể từ sinceUtc / 24).
            // Phải Floor: PostgreSQL làm tròn khi ép double sang int, thông báo gửi sau 12h trưa sẽ bị tính sang ngày hôm sau
            var daily = await logs
                .GroupBy(n => (int)Math.Floor((n.CreatedAt - sinceUtc).TotalHours / 24))
                .Select(g => new { Day = g.Key, Sent = g.Count(), Read = g.Count(n => n.IsRead) })
                .ToListAsync();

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
                    var ofDay = daily.FirstOrDefault(d => d.Day == i);
                    return new NotificationDailyStatItem { Date = todayVn.AddDays(-(days - 1) + i).ToString("yyyy-MM-dd"), Sent = ofDay?.Sent ?? 0, Read = ofDay?.Read ?? 0 };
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
                NotificationBroadcast.TargetEveryone => recipients.Where(a => a.Id != broadcast.CreatedById),
                _ => recipients.Where(a => a.RoleId == RoleIds.Player || a.RoleId == RoleIds.Owner)
            };
            var recipientIds = await recipients.Select(a => a.Id).ToListAsync();
            // Mỗi người 1 thông báo riêng; giữ id để đẩy realtime / push đúng id của từng người
            var notificationIds = recipientIds.ToDictionary(userId => userId, _ => Guid.NewGuid());

            _context.NotificationLogs.AddRange(recipientIds.Select(userId => new NotificationLog
            {
                Id = notificationIds[userId],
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

            // Đẩy realtime: mỗi người nhận bản có Id = id thông báo của chính mình (đánh dấu đã đọc được), BroadcastId = id đợt
            await _pusher.NotificationsBroadcastAsync(notificationIds, new NotificationResponse
            {
                Id = broadcast.Id,
                BroadcastId = broadcast.Id,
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
