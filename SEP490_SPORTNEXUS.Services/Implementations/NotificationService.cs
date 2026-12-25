using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.System;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    public class NotificationService : INotificationService
    {
        private readonly ApplicationDbContext _context;
        private readonly INotificationPusher _pusher;

        public NotificationService(ApplicationDbContext context, INotificationPusher pusher)
        {
            _context = context;
            _pusher = pusher;
        }

        private Task<int> CountUnreadAsync(Guid userId) => Mine(userId).CountAsync(n => !n.IsRead);

        private async Task PushUnreadCountAsync(Guid userId) => await _pusher.UnreadCountChangedAsync(userId, await CountUnreadAsync(userId));

        /// <summary>Thông báo còn hiệu lực của người dùng (chưa bị xóa)</summary>
        private IQueryable<NotificationLog> Mine(Guid userId) => _context.NotificationLogs.Where(n => n.UserId == userId && !n.IsDeleted);

        public async Task SendAndLogNotificationAsync(Guid userId, string title, string body, string type, string? referenceType = null, Guid? referenceId = null, Guid? matchId = null)
        {
            var normalized = NotificationTypes.Normalize(type);

            // Người dùng đã tắt nhóm này thì bỏ qua (nhóm bắt buộc luôn gửi)
            if (!NotificationTypes.Mandatory.Contains(normalized))
            {
                var disabled = await _context.Accounts.AsNoTracking()
                    .Where(a => a.Id == userId)
                    .Select(a => a.DisabledNotificationTypes)
                    .FirstOrDefaultAsync();
                if (disabled != null && disabled.Contains(normalized)) return;
            }

            var log = new NotificationLog
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                Title = title.Length > 255 ? title[..255] : title,
                Body = body,
                Type = normalized,
                ReferenceType = referenceType,
                ReferenceId = referenceId,
                MatchId = matchId,
                CreatedAt = DateTimeOffset.UtcNow
            };
            _context.NotificationLogs.Add(log);
            await _context.SaveChangesAsync();

            // Đẩy realtime tới các thiết bị đang mở của người nhận
            await _pusher.NotificationCreatedAsync(userId, new NotificationResponse
            {
                Id = log.Id,
                Title = log.Title,
                Body = log.Body,
                Type = log.Type,
                ReferenceType = log.ReferenceType,
                ReferenceId = log.ReferenceId,
                MatchId = log.MatchId,
                IsRead = false,
                CreatedAt = log.CreatedAt
            }, await CountUnreadAsync(userId));
        }

        public async Task<ApiResponse<PagedResponse<NotificationResponse>?>> GetMyNotificationsAsync(Guid userId, NotificationFilterRequest filter)
        {
            var (type, error) = ParseType(filter.Type);
            if (error != null) return Fail<PagedResponse<NotificationResponse>?>(400, error);

            int page = filter.Page < 1 ? 1 : filter.Page;
            int pageSize = filter.PageSize < 1 ? 20 : Math.Min(filter.PageSize, 100);

            var query = Mine(userId).AsNoTracking();
            if (type != null) query = query.Where(n => n.Type == type);
            if (filter.UnreadOnly) query = query.Where(n => !n.IsRead);

            int total = await query.CountAsync();
            var items = await query
                .OrderByDescending(n => n.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(n => new NotificationResponse
                {
                    Id = n.Id,
                    Title = n.Title,
                    Body = n.Body,
                    Type = n.Type,
                    ReferenceType = n.ReferenceType,
                    ReferenceId = n.ReferenceId,
                    MatchId = n.MatchId,
                    IsRead = n.IsRead,
                    ReadAt = n.ReadAt,
                    CreatedAt = n.CreatedAt,
                    BroadcastId = n.BroadcastId
                })
                .ToListAsync();

            return new ApiResponse<PagedResponse<NotificationResponse>?>
            {
                StatusCode = 200,
                Message = total == 0 ? "Bạn chưa có thông báo nào" : "Success",
                Data = new PagedResponse<NotificationResponse> { Page = page, PageSize = pageSize, TotalItems = total, Items = items }
            };
        }

        public async Task<ApiResponse<UnreadCountResponse?>> GetUnreadCountAsync(Guid userId)
        {
            var byType = await Mine(userId).AsNoTracking()
                .Where(n => !n.IsRead)
                .GroupBy(n => n.Type)
                .Select(g => new { Type = g.Key, Count = g.Count() })
                .ToListAsync();

            return new ApiResponse<UnreadCountResponse?>
            {
                StatusCode = 200,
                Message = "Success",
                Data = new UnreadCountResponse { Total = byType.Sum(x => x.Count), ByType = byType.ToDictionary(x => x.Type, x => x.Count) }
            };
        }

        public async Task<ApiResponse<object?>> MarkAsReadAsync(Guid userId, Guid notificationId)
        {
            // Chỉ thao tác trên thông báo của chính mình (thông báo của người khác trả 404 như không tồn tại)
            var n = await Mine(userId).FirstOrDefaultAsync(x => x.Id == notificationId);
            if (n == null) return Fail<object?>(404, "Không tìm thấy thông báo.");

            if (!n.IsRead)
            {
                n.IsRead = true;
                n.ReadAt = DateTimeOffset.UtcNow;
                await _context.SaveChangesAsync();
                await PushUnreadCountAsync(userId);
            }
            return new ApiResponse<object?> { StatusCode = 200, Message = "Đã đánh dấu đã đọc." };
        }

        public async Task<ApiResponse<object?>> MarkAllAsReadAsync(Guid userId, string? type)
        {
            var (parsed, error) = ParseType(type);
            if (error != null) return Fail<object?>(400, error);

            var query = Mine(userId).Where(n => !n.IsRead);
            if (parsed != null) query = query.Where(n => n.Type == parsed);

            var now = DateTimeOffset.UtcNow;
            int updated = await query.ExecuteUpdateAsync(s => s
                .SetProperty(n => n.IsRead, true)
                .SetProperty(n => n.ReadAt, now));
            if (updated > 0) await PushUnreadCountAsync(userId);

            return new ApiResponse<object?>
            {
                StatusCode = 200,
                Message = updated == 0 ? "Không có thông báo chưa đọc." : $"Đã đánh dấu {updated} thông báo là đã đọc.",
                Data = new { updated }
            };
        }

        public async Task<ApiResponse<object?>> DeleteAsync(Guid userId, Guid notificationId)
        {
            var n = await Mine(userId).FirstOrDefaultAsync(x => x.Id == notificationId);
            if (n == null) return Fail<object?>(404, "Không tìm thấy thông báo.");

            n.IsDeleted = true;
            await _context.SaveChangesAsync();
            if (!n.IsRead) await PushUnreadCountAsync(userId);
            return new ApiResponse<object?> { StatusCode = 200, Message = "Đã xóa thông báo." };
        }

        public async Task<ApiResponse<object?>> DeleteAllReadAsync(Guid userId)
        {
            int deleted = await Mine(userId).Where(n => n.IsRead).ExecuteUpdateAsync(s => s.SetProperty(n => n.IsDeleted, true));
            return new ApiResponse<object?>
            {
                StatusCode = 200,
                Message = deleted == 0 ? "Không có thông báo đã đọc để xóa." : $"Đã xóa {deleted} thông báo đã đọc.",
                Data = new { deleted }
            };
        }

        public async Task<ApiResponse<NotificationSettingsResponse?>> GetSettingsAsync(Guid userId)
        {
            var disabled = await _context.Accounts.AsNoTracking().Where(a => a.Id == userId).Select(a => a.DisabledNotificationTypes).FirstOrDefaultAsync();
            if (disabled == null) return Fail<NotificationSettingsResponse?>(404, "Không tìm thấy tài khoản.");
            return new ApiResponse<NotificationSettingsResponse?> { StatusCode = 200, Message = "Success", Data = BuildSettings(disabled) };
        }

        public async Task<ApiResponse<NotificationSettingsResponse?>> UpdateSettingsAsync(Guid userId, UpdateNotificationSettingsRequest request)
        {
            var requested = (request?.DisabledTypes ?? new List<string>())
                .Where(t => !string.IsNullOrWhiteSpace(t))
                .Select(t => t.Trim().ToUpperInvariant())
                .Distinct()
                .ToList();

            var invalid = requested.Where(t => !NotificationTypes.All.Contains(t)).ToList();
            if (invalid.Count > 0)
                return Fail<NotificationSettingsResponse?>(400, $"Nhóm thông báo không hợp lệ: {string.Join(", ", invalid)}. Hợp lệ: {string.Join(", ", NotificationTypes.All)}.");
            var mandatory = requested.Where(t => NotificationTypes.Mandatory.Contains(t)).ToList();
            if (mandatory.Count > 0)
                return Fail<NotificationSettingsResponse?>(400, $"Không thể tắt nhóm thông báo bắt buộc: {string.Join(", ", mandatory)}.");

            var account = await _context.Accounts.FirstOrDefaultAsync(a => a.Id == userId && !a.IsDeleted);
            if (account == null) return Fail<NotificationSettingsResponse?>(404, "Không tìm thấy tài khoản.");

            account.DisabledNotificationTypes = requested;
            await _context.SaveChangesAsync();
            return new ApiResponse<NotificationSettingsResponse?> { StatusCode = 200, Message = "Đã cập nhật cài đặt thông báo.", Data = BuildSettings(requested) };
        }

        private static NotificationSettingsResponse BuildSettings(List<string> disabled) => new()
        {
            Types = NotificationTypes.All.Select(t => new NotificationTypeSetting
            {
                Type = t,
                Mandatory = NotificationTypes.Mandatory.Contains(t),
                Enabled = NotificationTypes.Mandatory.Contains(t) || !disabled.Contains(t)
            }).ToList()
        };

        private static (string? Type, string? Error) ParseType(string? type)
        {
            if (string.IsNullOrWhiteSpace(type)) return (null, null);
            var value = type.Trim().ToUpperInvariant();
            return NotificationTypes.All.Contains(value)
                ? (value, null)
                : (null, $"type chỉ nhận: {string.Join(", ", NotificationTypes.All)}.");
        }

        private static ApiResponse<T> Fail<T>(int statusCode, string message) => new() { StatusCode = statusCode, Message = message, Data = default };
    }
}
