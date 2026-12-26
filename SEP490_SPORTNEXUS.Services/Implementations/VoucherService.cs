using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Bookings;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    public class VoucherService : IVoucherService
    {
        private readonly ApplicationDbContext _context;
        private readonly INotificationService _notificationService;
        private readonly ILogger<VoucherService> _logger;

        public VoucherService(ApplicationDbContext context, INotificationService notificationService, ILogger<VoucherService> logger)
        {
            _context = context;
            _notificationService = notificationService;
            _logger = logger;
        }

        // Quy tắc voucher đền bù khi chủ sân hủy booking (% mặc định, Admin đổi được qua api/v1/admin/vouchers/settings)
        public const int DefaultOwnerCancelVoucherPercent = 10;
        /// <summary>Hạn dùng của mọi mã hệ thống tặng (Admin cấu hình, mặc định 30 ngày)</summary>
        public static TimeSpan OwnerCancelVoucherValidity => RuntimeSettings.Days(SettingKeys.CompensationVoucherValidityDays);

        public static string OwnerCancelVoucherMessage(int percent) =>
            $"Chủ sân đã hủy ca. Hệ thống đền bù cho bạn mã giảm {percent}% trong ví";

        /// <summary>Mã xoa dịu hệ thống tặng khách khi Admin phân xử khiếu nại là bất khả kháng do thời tiết (FORCE_MAJEURE), cùng hạn dùng với mã trên</summary>
        public const int DefaultForceMajeureVoucherPercent = 5;

        /// <summary>Mã bù đắp hệ thống tặng người tham gia khi chủ kèo LFG hủy kèo (đặt ca lẻ ở mọi cơ sở), cùng hạn dùng với mã trên</summary>
        public const int DefaultLfgHostCancelVoucherPercent = 5;

        public static Task<int> GetOwnerCancelVoucherPercentAsync(ApplicationDbContext context) =>
            PlatformSettings.GetVoucherPercentAsync(context, PlatformSettings.OwnerCancelVoucherPercentKey, DefaultOwnerCancelVoucherPercent);

        public static Task<int> GetForceMajeureVoucherPercentAsync(ApplicationDbContext context) =>
            PlatformSettings.GetVoucherPercentAsync(context, PlatformSettings.ForceMajeureVoucherPercentKey, DefaultForceMajeureVoucherPercent);

        public static Task<int> GetLfgHostCancelVoucherPercentAsync(ApplicationDbContext context) =>
            PlatformSettings.GetVoucherPercentAsync(context, PlatformSettings.LfgHostCancelVoucherPercentKey, DefaultLfgHostCancelVoucherPercent);

        /// <summary>Voucher chỉ áp dụng cho đơn 1 ca lẻ (không áp cho gói định kỳ, đặt nhiều ca, chia tiền)</summary>
        public const string SingleSlotOnlyMessage = "Voucher chỉ áp dụng khi đặt 1 ca lẻ (không áp dụng đặt định kỳ hoặc nhiều ca).";

        // =========================================================
        // USER: LẤY DANH SÁCH VOUCHER CỦA USER
        // =========================================================

        public async Task<ApiResponse<List<VoucherResponse>?>> GetMyVouchersAsync(
            Guid userId, string? status)
        {
            var (filter, error) = ParseStatusFilter(status);
            if (error != null)
                return new ApiResponse<List<VoucherResponse>?> { StatusCode = 400, Message = error, Data = null };

            var now = DateTimeOffset.UtcNow;

            var query = FilterByStatus(_context.Vouchers
                .AsNoTracking()
                .Where(v => v.UserId == userId && !v.IsDeleted), filter, now);

            var data = await query
                .OrderByDescending(v => v.CreatedAt)
                .Select(v => new VoucherResponse
                {
                    Id = v.Id,
                    DiscountPercent = v.DiscountPercent,
                    Status = v.Status == VoucherStatuses.Active &&
                             v.ExpiredDate <= now
                        ? VoucherStatuses.Expired
                        : v.Status,
                    Source = v.Source,
                    ExpiredDate = v.ExpiredDate,
                    SourceBookingId = v.SourceBookingId,
                    FacilityId = v.FacilityId,
                    CreatedAt = v.CreatedAt
                })
                .ToListAsync();

            return new ApiResponse<List<VoucherResponse>?>
            {
                StatusCode = 200,
                Message = data.Count == 0
                    ? "Bạn chưa có mã giảm giá nào"
                    : "Success",
                Data = data
            };
        }

        /// <summary>Chuẩn hóa tham số lọc status (bỏ trống = tất cả)</summary>
        private static (string? Filter, string? Error) ParseStatusFilter(string? status)
        {
            if (string.IsNullOrWhiteSpace(status)) return (null, null);
            var filter = VoucherStatuses.Normalize(status);
            return filter == null
                ? (null, $"status chỉ nhận: {string.Join(", ", VoucherStatuses.All)}")
                : (filter, null);
        }

        /// <summary>Lọc theo trạng thái hiển thị: ACTIVE nhưng đã hết hạn được tính là EXPIRED</summary>
        private static IQueryable<Voucher> FilterByStatus(IQueryable<Voucher> query, string? filter, DateTimeOffset now)
        {
            if (filter == VoucherStatuses.Active)
                return query.Where(v => v.Status == VoucherStatuses.Active && v.ExpiredDate > now);
            if (filter == VoucherStatuses.Expired)
                return query.Where(v => v.Status == VoucherStatuses.Expired ||
                                        (v.Status == VoucherStatuses.Active && v.ExpiredDate <= now));
            if (filter != null)
                return query.Where(v => v.Status == filter);
            return query;
        }

        // =========================================================
        // BOOKING: CẤP VOUCHER KHI CHỦ SÂN HỦY BOOKING
        // =========================================================

        public async Task<List<Guid>> IssueOwnerCancellationVouchersAsync(
            Guid bookingId, IEnumerable<Guid> payerIds)
        {
            // Mã đền bù chủ sân hủy chỉ dùng lại ở chính cơ sở đó
            var facilityId = await _context.Bookings.AsNoTracking().Where(b => b.Id == bookingId)
                .Select(b => (Guid?)b.CourtSlot.Court.FacilityId).FirstOrDefaultAsync();
            var userIds = payerIds
                .Where(id => id != Guid.Empty)
                .Distinct()
                .ToList();

            var expiredDate = DateTimeOffset.UtcNow +
                              OwnerCancelVoucherValidity;
            var percent = await GetOwnerCancelVoucherPercentAsync(_context);

            foreach (var userId in userIds)
            {
                _context.Vouchers.Add(new Voucher
                {
                    Id = Guid.NewGuid(),
                    UserId = userId,
                    DiscountPercent = percent,
                    Status = VoucherStatuses.Active,
                    ExpiredDate = expiredDate,
                    Source = VoucherSources.OwnerCancel,
                    SourceBookingId = bookingId,
                    FacilityId = facilityId
                });
            }

            // Không SaveChanges ở đây.
            // BookingService sẽ SaveChanges và Commit transaction.
            return userIds;
        }

        /// <summary>Cấp mã (mặc định 5%) cho người tham gia khi chủ kèo hủy kèo LFG, trả về % đã cấp (không SaveChanges: gọi trong transaction hủy kèo)</summary>
        public static async Task<int> IssueLfgHostCancelVouchersAsync(ApplicationDbContext context, Guid bookingId, IEnumerable<Guid> userIds)
        {
            var expiredDate = DateTimeOffset.UtcNow + OwnerCancelVoucherValidity;
            var percent = await GetLfgHostCancelVoucherPercentAsync(context);
            foreach (var userId in userIds.Where(id => id != Guid.Empty).Distinct())
            {
                context.Vouchers.Add(new Voucher
                {
                    Id = Guid.NewGuid(),
                    UserId = userId,
                    DiscountPercent = percent,
                    Status = VoucherStatuses.Active,
                    ExpiredDate = expiredDate,
                    Source = VoucherSources.LfgHostCancel,
                    SourceBookingId = bookingId
                });
            }
            return percent;
        }

        // =========================================================
        // BOOKING: VALIDATE AND USE VOUCHER
        // =========================================================

        public async Task<(Voucher? Voucher, string? Error)> ValidateAndUseVoucherAsync(
            Guid voucherId,
            Guid userId,
            Guid facilityId)
        {
            // Ensure this method is called inside BookingService's transaction.
            if (_context.Database.CurrentTransaction == null)
            {
                return (null, "Voucher phải được xử lý trong transaction của Booking");
            }

            if (voucherId == Guid.Empty || userId == Guid.Empty)
            {
                return (null, "VoucherId hoặc UserId không hợp lệ");
            }

            // Lock voucher row to prevent simultaneous redemption.
            var voucher = await _context.Vouchers
                .FromSqlInterpolated($@"
            SELECT *
            FROM ""Vouchers""
            WHERE ""Id"" = {voucherId}
            FOR UPDATE")
                .FirstOrDefaultAsync();

            if (voucher == null || voucher.IsDeleted)
            {
                return (null, "Không tìm thấy voucher");
            }

            if (voucher.UserId != userId)
            {
                return (null, "Voucher không thuộc quyền sở hữu của bạn");
            }

            if (voucher.Status != VoucherStatuses.Active)
            {
                return (null, "Voucher không còn khả dụng");
            }

            if (voucher.ExpiredDate <= DateTimeOffset.UtcNow)
            {
                return (null, "Voucher đã hết hạn");
            }

            if (voucher.FacilityId.HasValue && voucher.FacilityId != facilityId)
            {
                return (null, "Voucher chỉ áp dụng khi đặt sân tại cơ sở đã hủy đơn của bạn");
            }

            // Mark as USED, but do not save here.
            // BookingService will SaveChanges and Commit the transaction.
            voucher.Status = VoucherStatuses.Used;

            return (voucher, null);
        }

        // =========================================================
        // BOOKING: TRẢ LẠI VOUCHER KHI ĐƠN BỊ HỦY / HOÀN TIỀN
        // =========================================================

        /// <summary>
        /// Trả voucher đang gắn với đơn cho khách: còn hạn -> ACTIVE, quá hạn -> EXPIRED.
        /// Bỏ liên kết Booking.VoucherId (đơn không còn được trợ giá; DiscountAmount giữ lại để biết khách đã trả ít hơn bao nhiêu).
        /// Không SaveChanges: gọi trong transaction của luồng hủy đơn (BookingPayoutHelper)
        /// </summary>
        public static async Task ReleaseBookingVoucherAsync(ApplicationDbContext context, Booking booking)
        {
            if (booking.VoucherId == null) return;
            var voucher = await context.Vouchers.FirstOrDefaultAsync(v => v.Id == booking.VoucherId.Value);
            if (voucher != null && voucher.Status == VoucherStatuses.Used)
                voucher.Status = voucher.ExpiredDate > DateTimeOffset.UtcNow ? VoucherStatuses.Active : VoucherStatuses.Expired;
            booking.VoucherId = null;
        }

        // =========================================================
        // ADMIN: LẤY TẤT CẢ VOUCHER (PHÂN TRANG)
        // =========================================================

        public async Task<ApiResponse<AdminVoucherPageResponse?>> GetAllAsync(
            string? status, int page, int pageSize, string? keyword = null, Guid? userId = null, string? source = null)
        {
            var (filter, error) = ParseStatusFilter(status);
            if (error != null)
                return new ApiResponse<AdminVoucherPageResponse?> { StatusCode = 400, Message = error, Data = null };

            page = page < 1 ? 1 : page;
            pageSize = pageSize < 1 ? 20 : Math.Min(pageSize, 100);
            var now = DateTimeOffset.UtcNow;

            var baseQuery = _context.Vouchers.AsNoTracking().Where(v => !v.IsDeleted);
            if (userId.HasValue) baseQuery = baseQuery.Where(v => v.UserId == userId.Value);
            if (!string.IsNullOrWhiteSpace(source))
            {
                var src = source.Trim().ToUpperInvariant();
                if (src is not (VoucherSources.OwnerCancel or VoucherSources.ForceMajeure or VoucherSources.LfgHostCancel or VoucherSources.Admin))
                    return new ApiResponse<AdminVoucherPageResponse?> { StatusCode = 400, Message = $"source chỉ nhận: {VoucherSources.OwnerCancel}, {VoucherSources.ForceMajeure}, {VoucherSources.LfgHostCancel}, {VoucherSources.Admin}", Data = null };
                baseQuery = baseQuery.Where(v => v.Source == src);
            }
            if (!string.IsNullOrWhiteSpace(keyword))
            {
                var kw = keyword.Trim();
                var pattern = $"%{kw}%";
                baseQuery = baseQuery.Where(v => EF.Functions.ILike(v.User.FullName, pattern)
                    || (v.User.Email != null && EF.Functions.ILike(v.User.Email, pattern))
                    || (v.User.Phone != null && v.User.Phone.Contains(kw)));
            }

            var counts = await baseQuery
                .GroupBy(v => v.Status == VoucherStatuses.Active && v.ExpiredDate <= now ? VoucherStatuses.Expired : v.Status)
                .Select(g => new { Status = g.Key, Count = g.Count() })
                .ToListAsync();
            var summary = new AdminVoucherSummary
            {
                Active = counts.Where(c => c.Status == VoucherStatuses.Active).Sum(c => c.Count),
                Used = counts.Where(c => c.Status == VoucherStatuses.Used).Sum(c => c.Count),
                Expired = counts.Where(c => c.Status == VoucherStatuses.Expired).Sum(c => c.Count)
            };

            var query = FilterByStatus(baseQuery, filter, now);

            int total = await query.CountAsync();
            var items = await ProjectAdmin(query
                    .OrderByDescending(v => v.CreatedAt)
                    .Skip((page - 1) * pageSize)
                    .Take(pageSize), now)
                .ToListAsync();

            return new ApiResponse<AdminVoucherPageResponse?>
            {
                StatusCode = 200,
                Message = "Success",
                Data = new AdminVoucherPageResponse { Page = page, PageSize = pageSize, TotalItems = total, Items = items, Summary = summary }
            };
        }

        // =========================================================
        // ADMIN: LẤY CHI TIẾT VOUCHER
        // =========================================================

        public async Task<ApiResponse<AdminVoucherResponse?>> GetByIdAsync(
            Guid id)
        {
            var voucher = await FindAdminAsync(id);

            if (voucher == null)
                return Fail(404, "Không tìm thấy voucher");

            return new ApiResponse<AdminVoucherResponse?>
            {
                StatusCode = 200,
                Message = "Success",
                Data = voucher
            };
        }

        // =========================================================
        // ADMIN: TẠO VOUCHER
        // =========================================================

        public async Task<ApiResponse<AdminVoucherResponse?>> CreateAsync(
            AdminCreateVoucherRequest request, Guid? adminId = null)
        {
            if (request == null)
                return Fail(400, "Dữ liệu voucher không hợp lệ");

            if (request.UserId == Guid.Empty)
                return Fail(400, "UserId không hợp lệ");

            var (status, error) = ValidateAdminInput(request.DiscountPercent, request.Status, request.ExpiredDate);
            if (error != null)
                return Fail(400, error);

            var user = await _context.Accounts.AsNoTracking()
                .Where(a => a.Id == request.UserId && !a.IsDeleted)
                .Select(a => new { a.RoleId, a.IsActive })
                .FirstOrDefaultAsync();

            if (user == null)
                return Fail(404, "Không tìm thấy User");
            // Chỉ người chơi đặt sân được nên chỉ tặng mã cho tài khoản người chơi đang hoạt động
            if (user.RoleId != RoleIds.Player)
                return Fail(400, "Chỉ tặng voucher cho tài khoản người chơi");
            if (!user.IsActive)
                return Fail(400, "Tài khoản người nhận đang bị khóa, không thể tặng voucher");

            var voucher = new Voucher
            {
                Id = Guid.NewGuid(),
                UserId = request.UserId,
                DiscountPercent = request.DiscountPercent,
                Status = status!,
                Source = VoucherSources.Admin,
                ExpiredDate = request.ExpiredDate,
                SourceBookingId = null,
                CreatedById = adminId,
                CreatedAt = DateTimeOffset.UtcNow
            };

            _context.Vouchers.Add(voucher);
            await _context.SaveChangesAsync();

            // Báo người nhận (chỉ mã còn dùng được); lỗi gửi thông báo không làm hỏng thao tác
            if (voucher.Status == VoucherStatuses.Active)
            {
                try
                {
                    await _notificationService.SendAndLogNotificationAsync(voucher.UserId, "Bạn được tặng mã giảm giá",
                        $"Quản trị viên tặng bạn mã giảm {voucher.DiscountPercent}% khi đặt sân, hạn dùng tới {Helpers.VietnamTime.Format(voucher.ExpiredDate)}. Mã đã có trong ví voucher của bạn.",
                        NotificationTypes.Wallet, NotificationReferenceTypes.Voucher, voucher.Id);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Notify voucher {Id} failed", voucher.Id);
                }
            }

            return new ApiResponse<AdminVoucherResponse?>
            {
                StatusCode = 201,
                Message = "Tạo voucher thành công",
                Data = await FindAdminAsync(voucher.Id)
            };
        }

        // =========================================================
        // ADMIN: CẬP NHẬT VOUCHER
        // =========================================================

        public async Task<ApiResponse<AdminVoucherResponse?>> UpdateAsync(
            Guid id, AdminUpdateVoucherRequest request)
        {
            if (request == null)
                return Fail(400, "Dữ liệu voucher không hợp lệ");

            var voucher = await _context.Vouchers
                .FirstOrDefaultAsync(v => v.Id == id && !v.IsDeleted);

            if (voucher == null)
                return Fail(404, "Không tìm thấy voucher");

            if (await IsAttachedToBookingAsync(id))
                return Fail(400, VoucherInUseMessage);

            var (status, error) = ValidateAdminInput(request.DiscountPercent, request.Status, request.ExpiredDate);
            if (error != null)
                return Fail(400, error);

            voucher.DiscountPercent = request.DiscountPercent;
            voucher.Status = status!;
            voucher.ExpiredDate = request.ExpiredDate;

            await _context.SaveChangesAsync();

            return new ApiResponse<AdminVoucherResponse?>
            {
                StatusCode = 200,
                Message = "Cập nhật voucher thành công",
                Data = await FindAdminAsync(voucher.Id)
            };
        }

        // =========================================================
        // ADMIN: XÓA VOUCHER (SOFT DELETE)
        // =========================================================

        public async Task<ApiResponse<object?>> DeleteAsync(Guid id)
        {
            var voucher = await _context.Vouchers
                .FirstOrDefaultAsync(v => v.Id == id && !v.IsDeleted);

            if (voucher == null)
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 404,
                    Message = "Không tìm thấy voucher",
                    Data = null
                };
            }

            if (await IsAttachedToBookingAsync(id))
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 400,
                    Message = VoucherInUseMessage,
                    Data = null
                };
            }

            voucher.IsDeleted = true;
            await _context.SaveChangesAsync();

            return new ApiResponse<object?>
            {
                StatusCode = 200,
                Message = "Xóa voucher thành công",
                Data = null
            };
        }

        public const string VoucherInUseMessage =
            "Voucher đang gắn với đơn đặt sân, không thể sửa hoặc xóa";

        /// <summary>Mã đang được một đơn đặt sân giữ (Booking.VoucherId): sửa / xóa sẽ cho khách dùng lại mã hoặc lệch tiền bù</summary>
        private Task<bool> IsAttachedToBookingAsync(Guid voucherId) =>
            _context.Bookings.AnyAsync(b => b.VoucherId == voucherId);

        /// <summary>Admin chỉ đặt ACTIVE hoặc EXPIRED (USED do hệ thống đặt khi đặt sân); ACTIVE phải có hạn ở tương lai</summary>
        private static (string? Status, string? Error) ValidateAdminInput(int discountPercent, string? rawStatus, DateTimeOffset expiredDate)
        {
            if (discountPercent < 1 || discountPercent > 100)
                return (null, "DiscountPercent phải nằm trong khoảng 1 đến 100");

            var status = VoucherStatuses.Normalize(rawStatus);
            if (status != VoucherStatuses.Active && status != VoucherStatuses.Expired)
                return (null, $"status chỉ nhận: {VoucherStatuses.Active}, {VoucherStatuses.Expired}");

            if (status == VoucherStatuses.Active && expiredDate <= DateTimeOffset.UtcNow)
                return (null, "ExpiredDate phải nằm trong tương lai");

            return (status, null);
        }

        // =========================================================
        // ADMIN: CẤU HÌNH % VOUCHER HỆ THỐNG TỰ TẶNG
        // =========================================================

        private static readonly string[] VoucherSettingKeys =
        {
            PlatformSettings.OwnerCancelVoucherPercentKey,
            PlatformSettings.ForceMajeureVoucherPercentKey,
            PlatformSettings.LfgHostCancelVoucherPercentKey
        };

        public async Task<ApiResponse<VoucherSettingsResponse?>> GetSettingsAsync()
        {
            var updatedAt = await _context.SystemSettings.AsNoTracking().Where(s => VoucherSettingKeys.Contains(s.Key))
                .MaxAsync(s => (DateTimeOffset?)s.UpdatedAt);
            return new ApiResponse<VoucherSettingsResponse?>
            {
                StatusCode = 200, Message = "Success",
                Data = new VoucherSettingsResponse
                {
                    OwnerCancelPercent = await GetOwnerCancelVoucherPercentAsync(_context),
                    ForceMajeurePercent = await GetForceMajeureVoucherPercentAsync(_context),
                    LfgHostCancelPercent = await GetLfgHostCancelVoucherPercentAsync(_context),
                    ValidityDays = (int)OwnerCancelVoucherValidity.TotalDays,
                    UpdatedAt = updatedAt
                }
            };
        }

        /// <summary>Đổi % voucher tự động; chỉ áp cho mã cấp từ thời điểm này, mã đã cấp giữ nguyên %</summary>
        public async Task<ApiResponse<VoucherSettingsResponse?>> UpdateSettingsAsync(Guid adminId, VoucherSettingsRequest request)
        {
            var changes = new (string Key, int? Value)[]
            {
                (PlatformSettings.OwnerCancelVoucherPercentKey, request?.OwnerCancelPercent),
                (PlatformSettings.ForceMajeureVoucherPercentKey, request?.ForceMajeurePercent),
                (PlatformSettings.LfgHostCancelVoucherPercentKey, request?.LfgHostCancelPercent)
            }.Where(c => c.Value.HasValue).ToList();

            if (changes.Count == 0)
                return new ApiResponse<VoucherSettingsResponse?> { StatusCode = 400, Message = "Cần truyền ít nhất một mức % để cập nhật", Data = null };
            if (changes.Any(c => c.Value < 1 || c.Value > 100))
                return new ApiResponse<VoucherSettingsResponse?> { StatusCode = 400, Message = "% voucher phải từ 1 đến 100", Data = null };

            var old = (await GetSettingsAsync()).Data!;
            _context.AuditLogs.Add(new Repositories.Entities.System.AuditLog
            {
                Id = Guid.NewGuid(), UserId = adminId, Action = "UPDATE_VOUCHER_SETTINGS", TableName = "SystemSettings",
                OldValues = System.Text.Json.JsonSerializer.Serialize(new { old.OwnerCancelPercent, old.ForceMajeurePercent, old.LfgHostCancelPercent }),
                NewValues = System.Text.Json.JsonSerializer.Serialize(changes.ToDictionary(c => c.Key, c => c.Value))
            });
            PolicyNotice.AddSettings(_context, adminId,
                (PlatformSettings.OwnerCancelVoucherPercentKey, old.OwnerCancelPercent, request!.OwnerCancelPercent ?? old.OwnerCancelPercent),
                (PlatformSettings.ForceMajeureVoucherPercentKey, old.ForceMajeurePercent, request.ForceMajeurePercent ?? old.ForceMajeurePercent),
                (PlatformSettings.LfgHostCancelVoucherPercentKey, old.LfgHostCancelPercent, request.LfgHostCancelPercent ?? old.LfgHostCancelPercent));
            // SetAsync lưu luôn AuditLog và thông báo vừa thêm
            foreach (var (key, value) in changes)
                await PlatformSettings.SetAsync(_context, key, value!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture), adminId);

            var res = await GetSettingsAsync();
            res.Message = "Đã cập nhật % voucher hệ thống (áp dụng cho mã cấp từ bây giờ; mã đã cấp giữ % cũ)";
            return res;
        }

        private static ApiResponse<AdminVoucherResponse?> Fail(int statusCode, string message) =>
            new() { StatusCode = statusCode, Message = message, Data = null };

        private Task<AdminVoucherResponse?> FindAdminAsync(Guid id) =>
            ProjectAdmin(_context.Vouchers.AsNoTracking().Where(v => v.Id == id && !v.IsDeleted), DateTimeOffset.UtcNow)
                .FirstOrDefaultAsync();

        private IQueryable<AdminVoucherResponse> ProjectAdmin(IQueryable<Voucher> query, DateTimeOffset now) =>
            query.Select(v => new AdminVoucherResponse
            {
                Id = v.Id,
                UserId = v.UserId,
                UserName = v.User.FullName,
                UserEmail = v.User.Email,
                DiscountPercent = v.DiscountPercent,
                Status = v.Status == VoucherStatuses.Active && v.ExpiredDate <= now
                    ? VoucherStatuses.Expired
                    : v.Status,
                Source = v.Source,
                ExpiredDate = v.ExpiredDate,
                SourceBookingId = v.SourceBookingId,
                UsedBookingId = _context.Bookings
                    .Where(b => b.VoucherId == v.Id)
                    .Select(b => (Guid?)b.Id)
                    .FirstOrDefault(),
                CreatedAt = v.CreatedAt,
                CreatedById = v.CreatedById,
                CreatedByName = _context.Accounts.Where(a => a.Id == v.CreatedById).Select(a => a.FullName).FirstOrDefault()
            });
    }
}
