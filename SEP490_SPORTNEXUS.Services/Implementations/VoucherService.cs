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
            string? filter = null;

            if (!string.IsNullOrWhiteSpace(status))
            {
                filter = VoucherStatuses.Normalize(status);

                if (filter == null)
                {
                    return new ApiResponse<List<VoucherResponse>?>
                    {
                        StatusCode = 400,
                        Message = $"status chỉ nhận: {string.Join(", ", VoucherStatuses.All)}",
                        Data = null
                    };
                }
            }

            var now = DateTimeOffset.UtcNow;

            var query = _context.Vouchers
                .AsNoTracking()
                .Where(v => v.UserId == userId && !v.IsDeleted);

            // ACTIVE nhưng đã hết hạn được hiển thị như EXPIRED.
            if (filter == VoucherStatuses.Active)
            {
                query = query.Where(v =>
                    v.Status == VoucherStatuses.Active &&
                    v.ExpiredDate > now);
            }
            else if (filter == VoucherStatuses.Expired)
            {
                query = query.Where(v =>
                    v.Status == VoucherStatuses.Expired ||
                    (v.Status == VoucherStatuses.Active &&
                     v.ExpiredDate <= now));
            }
            else if (filter != null)
            {
                query = query.Where(v => v.Status == filter);
            }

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
        // ADMIN: LẤY TẤT CẢ VOUCHER
        // =========================================================

        public async Task<ApiResponse<List<AdminVoucherResponse>?>> GetAllAsync(
            string? status)
        {
            string? filter = null;

            if (!string.IsNullOrWhiteSpace(status))
            {
                filter = VoucherStatuses.Normalize(status);

                if (filter == null)
                {
                    return new ApiResponse<List<AdminVoucherResponse>?>
                    {
                        StatusCode = 400,
                        Message = $"status chỉ nhận: {string.Join(", ", VoucherStatuses.All)}",
                        Data = null
                    };
                }
            }

            var query = _context.Vouchers
                .AsNoTracking()
                .Where(v => !v.IsDeleted);

            if (filter != null)
                query = query.Where(v => v.Status == filter);

            var data = await query
                .OrderByDescending(v => v.CreatedAt)
                .Select(v => new AdminVoucherResponse
                {
                    Id = v.Id,
                    UserId = v.UserId,
                    DiscountPercent = v.DiscountPercent,
                    Status = v.Status,
                    ExpiredDate = v.ExpiredDate,
                    SourceBookingId = v.SourceBookingId,
                    CreatedAt = v.CreatedAt
                })
                .ToListAsync();

            return new ApiResponse<List<AdminVoucherResponse>?>
            {
                StatusCode = 200,
                Message = "Success",
                Data = data
            };
        }

        // =========================================================
        // ADMIN: LẤY CHI TIẾT VOUCHER
        // =========================================================

        public async Task<ApiResponse<AdminVoucherResponse?>> GetByIdAsync(
            Guid id)
        {
            var voucher = await _context.Vouchers
                .AsNoTracking()
                .Where(v => v.Id == id && !v.IsDeleted)
                .Select(v => new AdminVoucherResponse
                {
                    Id = v.Id,
                    UserId = v.UserId,
                    DiscountPercent = v.DiscountPercent,
                    Status = v.Status,
                    ExpiredDate = v.ExpiredDate,
                    SourceBookingId = v.SourceBookingId,
                    CreatedAt = v.CreatedAt
                })
                .FirstOrDefaultAsync();

            if (voucher == null)
            {
                return new ApiResponse<AdminVoucherResponse?>
                {
                    StatusCode = 404,
                    Message = "Không tìm thấy voucher",
                    Data = null
                };
            }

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
            {
                return new ApiResponse<AdminVoucherResponse?>
                {
                    StatusCode = 400,
                    Message = "Dữ liệu voucher không hợp lệ",
                    Data = null
                };
            }

            if (request.UserId == Guid.Empty)
            {
                return new ApiResponse<AdminVoucherResponse?>
                {
                    StatusCode = 400,
                    Message = "UserId không hợp lệ",
                    Data = null
                };
            }

            if (request.DiscountPercent < 1 ||
                request.DiscountPercent > 100)
            {
                return new ApiResponse<AdminVoucherResponse?>
                {
                    StatusCode = 400,
                    Message = "DiscountPercent phải nằm trong khoảng 1 đến 100",
                    Data = null
                };
            }

            var status = VoucherStatuses.Normalize(request.Status);

            if (status == null)
            {
                return new ApiResponse<AdminVoucherResponse?>
                {
                    StatusCode = 400,
                    Message = $"status chỉ nhận: {string.Join(", ", VoucherStatuses.All)}",
                    Data = null
                };
            }

            if (request.ExpiredDate <= DateTimeOffset.UtcNow)
            {
                return new ApiResponse<AdminVoucherResponse?>
                {
                    StatusCode = 400,
                    Message = "ExpiredDate phải nằm trong tương lai",
                    Data = null
                };
            }

            var userExists = await _context.Accounts
                .AnyAsync(a => a.Id == request.UserId && !a.IsDeleted);

            if (!userExists)
            {
                return new ApiResponse<AdminVoucherResponse?>
                {
                    StatusCode = 404,
                    Message = "Không tìm thấy User",
                    Data = null
                };
            }

            var voucher = new Voucher
            {
                Id = Guid.NewGuid(),
                UserId = request.UserId,
                DiscountPercent = request.DiscountPercent,
                Status = status,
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
                Data = MapAdminVoucher(voucher)
            };
        }

        // =========================================================
        // ADMIN: CẬP NHẬT VOUCHER
        // =========================================================

        public async Task<ApiResponse<AdminVoucherResponse?>> UpdateAsync(
            Guid id, AdminUpdateVoucherRequest request)
        {
            if (request == null)
            {
                return new ApiResponse<AdminVoucherResponse?>
                {
                    StatusCode = 400,
                    Message = "Dữ liệu voucher không hợp lệ",
                    Data = null
                };
            }

            var voucher = await _context.Vouchers
                .FirstOrDefaultAsync(v => v.Id == id && !v.IsDeleted);

            if (voucher == null)
            {
                return new ApiResponse<AdminVoucherResponse?>
                {
                    StatusCode = 404,
                    Message = "Không tìm thấy voucher",
                    Data = null
                };
            }

            if (request.DiscountPercent < 1 ||
                request.DiscountPercent > 100)
            {
                return new ApiResponse<AdminVoucherResponse?>
                {
                    StatusCode = 400,
                    Message = "DiscountPercent phải nằm trong khoảng 1 đến 100",
                    Data = null
                };
            }

            var status = VoucherStatuses.Normalize(request.Status);

            if (status == null)
            {
                return new ApiResponse<AdminVoucherResponse?>
                {
                    StatusCode = 400,
                    Message = $"status chỉ nhận: {string.Join(", ", VoucherStatuses.All)}",
                    Data = null
                };
            }

            if (request.ExpiredDate <= DateTimeOffset.UtcNow)
            {
                return new ApiResponse<AdminVoucherResponse?>
                {
                    StatusCode = 400,
                    Message = "ExpiredDate phải nằm trong tương lai",
                    Data = null
                };
            }

            voucher.DiscountPercent = request.DiscountPercent;
            voucher.Status = status;
            voucher.ExpiredDate = request.ExpiredDate;

            await _context.SaveChangesAsync();

            return new ApiResponse<AdminVoucherResponse?>
            {
                StatusCode = 200,
                Message = "Cập nhật voucher thành công",
                Data = MapAdminVoucher(voucher)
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

            voucher.IsDeleted = true;
            await _context.SaveChangesAsync();

            return new ApiResponse<object?>
            {
                StatusCode = 200,
                Message = "Xóa voucher thành công",
                Data = null
            };
        }

        private static AdminVoucherResponse MapAdminVoucher(Voucher voucher)
        {
            return new AdminVoucherResponse
            {
                Id = voucher.Id,
                UserId = voucher.UserId,
                DiscountPercent = voucher.DiscountPercent,
                Status = voucher.Status,
                ExpiredDate = voucher.ExpiredDate,
                SourceBookingId = voucher.SourceBookingId,
                CreatedAt = voucher.CreatedAt
            };
        }
    }
}