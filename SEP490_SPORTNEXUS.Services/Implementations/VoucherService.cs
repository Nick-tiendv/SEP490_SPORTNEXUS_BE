using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Bookings;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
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
    public class VoucherService : IVoucherService
    {
        private readonly ApplicationDbContext _context;

        public VoucherService(ApplicationDbContext context)
        {
            _context = context;
        }

        // Quy tắc voucher đền bù khi chủ sân hủy booking
        public const int OwnerCancelVoucherPercent = 10;
        public static readonly TimeSpan OwnerCancelVoucherValidity =
            TimeSpan.FromDays(30);

        public const string OwnerCancelVoucherMessage =
            "Chủ sân đã hủy ca. Hệ thống đền bù cho bạn mã giảm 10% trong ví";

        /// <summary>Mã xoa dịu hệ thống tặng khách khi Admin phân xử khiếu nại là bất khả kháng do thời tiết (FORCE_MAJEURE), cùng hạn 30 ngày</summary>
        public const int ForceMajeureVoucherPercent = 5;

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

        public Task<List<Guid>> IssueOwnerCancellationVouchersAsync(
            Guid bookingId, IEnumerable<Guid> payerIds)
        {
            var userIds = payerIds
                .Where(id => id != Guid.Empty)
                .Distinct()
                .ToList();

            var expiredDate = DateTimeOffset.UtcNow +
                              OwnerCancelVoucherValidity;

            foreach (var userId in userIds)
            {
                _context.Vouchers.Add(new Voucher
                {
                    Id = Guid.NewGuid(),
                    UserId = userId,
                    DiscountPercent = OwnerCancelVoucherPercent,
                    Status = VoucherStatuses.Active,
                    ExpiredDate = expiredDate,
                    Source = VoucherSources.OwnerCancel,
                    SourceBookingId = bookingId
                });
            }

            // Không SaveChanges ở đây.
            // BookingService sẽ SaveChanges và Commit transaction.
            return Task.FromResult(userIds);
        }

        // =========================================================
        // BOOKING: VALIDATE AND USE VOUCHER
        // =========================================================

        public async Task<(Voucher? Voucher, string? Error)> ValidateAndUseVoucherAsync(
            Guid voucherId,
            Guid userId)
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
            string? status, int page, int pageSize)
        {
            var (filter, error) = ParseStatusFilter(status);
            if (error != null)
                return new ApiResponse<AdminVoucherPageResponse?> { StatusCode = 400, Message = error, Data = null };

            page = page < 1 ? 1 : page;
            pageSize = pageSize < 1 ? 20 : Math.Min(pageSize, 100);
            var now = DateTimeOffset.UtcNow;

            var query = FilterByStatus(_context.Vouchers
                .AsNoTracking()
                .Where(v => !v.IsDeleted), filter, now);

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
                Data = new AdminVoucherPageResponse { Page = page, PageSize = pageSize, TotalItems = total, Items = items }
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
            AdminCreateVoucherRequest request)
        {
            if (request == null)
                return Fail(400, "Dữ liệu voucher không hợp lệ");

            if (request.UserId == Guid.Empty)
                return Fail(400, "UserId không hợp lệ");

            var (status, error) = ValidateAdminInput(request.DiscountPercent, request.Status, request.ExpiredDate);
            if (error != null)
                return Fail(400, error);

            var userExists = await _context.Accounts
                .AnyAsync(a => a.Id == request.UserId && !a.IsDeleted);

            if (!userExists)
                return Fail(404, "Không tìm thấy User");

            var voucher = new Voucher
            {
                Id = Guid.NewGuid(),
                UserId = request.UserId,
                DiscountPercent = request.DiscountPercent,
                Status = status!,
                Source = VoucherSources.Admin,
                ExpiredDate = request.ExpiredDate,
                SourceBookingId = null,
                CreatedAt = DateTimeOffset.UtcNow
            };

            _context.Vouchers.Add(voucher);
            await _context.SaveChangesAsync();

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
                CreatedAt = v.CreatedAt
            });
    }
}
