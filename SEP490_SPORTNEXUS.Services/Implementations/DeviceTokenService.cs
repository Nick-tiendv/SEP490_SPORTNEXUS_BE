using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>Thiết bị nhận push: app gọi đăng ký sau khi đăng nhập / khi FCM đổi token, gọi hủy khi đăng xuất</summary>
    public class DeviceTokenService : IDeviceTokenService
    {
        private static readonly string[] Platforms = { "ANDROID", "IOS", "WEB" };
        private const int MaxDevicesPerUser = 10;
        private readonly ApplicationDbContext _context;

        public DeviceTokenService(ApplicationDbContext context) { _context = context; }

        public async Task<ApiResponse<object?>> RegisterAsync(Guid userId, RegisterDeviceTokenRequest request)
        {
            var token = request?.Token?.Trim();
            if (string.IsNullOrEmpty(token) || token.Length > 512) return Fail(400, "Token thiết bị không hợp lệ.");
            var platform = (request!.Platform ?? "ANDROID").Trim().ToUpperInvariant();
            if (!Platforms.Contains(platform)) return Fail(400, "platform chỉ nhận: ANDROID, IOS, WEB.");

            var now = DateTimeOffset.UtcNow;
            // Một token chỉ thuộc 1 tài khoản: máy đổi người đăng nhập thì chuyển token sang tài khoản mới
            var existing = await _context.DeviceTokens.FirstOrDefaultAsync(t => t.Token == token);
            if (existing != null)
            {
                existing.AccountId = userId;
                existing.Platform = platform;
                existing.LastSeenAt = now;
                existing.IsDeleted = false;
            }
            else
            {
                _context.DeviceTokens.Add(new DeviceToken { Id = Guid.NewGuid(), AccountId = userId, Token = token, Platform = platform, CreatedAt = now, LastSeenAt = now });
            }
            await _context.SaveChangesAsync();

            // Giữ tối đa 10 thiết bị gần nhất
            var stale = await _context.DeviceTokens.Where(t => t.AccountId == userId).OrderByDescending(t => t.LastSeenAt).Skip(MaxDevicesPerUser).ToListAsync();
            if (stale.Count > 0)
            {
                _context.DeviceTokens.RemoveRange(stale);
                await _context.SaveChangesAsync();
            }
            return new ApiResponse<object?> { StatusCode = 200, Message = "Đã đăng ký nhận thông báo đẩy cho thiết bị.", Data = null };
        }

        public async Task<ApiResponse<object?>> UnregisterAsync(Guid userId, string? token)
        {
            token = token?.Trim();
            if (string.IsNullOrEmpty(token)) return Fail(400, "Vui lòng truyền token thiết bị.");
            await _context.DeviceTokens.Where(t => t.AccountId == userId && t.Token == token).ExecuteDeleteAsync();
            return new ApiResponse<object?> { StatusCode = 200, Message = "Đã hủy nhận thông báo đẩy trên thiết bị.", Data = null };
        }

        public Task RemoveAllAsync(Guid userId) => _context.DeviceTokens.Where(t => t.AccountId == userId).ExecuteDeleteAsync();

        private static ApiResponse<object?> Fail(int status, string message) => new() { StatusCode = status, Message = message, Data = null };
    }
}
