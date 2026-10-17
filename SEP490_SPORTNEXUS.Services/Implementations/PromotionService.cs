using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Repositories.Repository;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Gói đẩy tin: Admin tạo gói (đẩy cơ sở hoặc giải đấu lên đầu danh sách trong N ngày, giá X), chủ sân mua bằng ví.
    /// Tiền mua gói là doanh thu của nền tảng
    /// </summary>
    public class PromotionService : IPromotionService
    {
        public const string Facility = "FACILITY";
        public const string Tournament = "TOURNAMENT";
        public const string PaymentStatus = "PROMOTION";

        private readonly ApplicationDbContext _context;
        private readonly IWalletRepository _walletRepo;

        public PromotionService(ApplicationDbContext context, IWalletRepository walletRepo)
        {
            _context = context;
            _walletRepo = walletRepo;
        }

        /// <summary>Id các cơ sở / giải đang được đẩy tin tại thời điểm hiện tại</summary>
        public static IQueryable<Guid> ActiveTargetIds(ApplicationDbContext context, string targetType)
        {
            var now = DateTimeOffset.UtcNow;
            return context.Promotions.Where(p => !p.IsDeleted && p.TargetType == targetType && p.StartAt <= now && p.EndAt > now).Select(p => p.TargetId);
        }

        private static PromotionPackageResponse Map(PromotionPackage p) => new()
        {
            Id = p.Id, Name = p.Name, Description = p.Description, TargetType = p.TargetType,
            DurationDays = p.DurationDays, Price = p.Price, IsActive = p.IsActive, CreatedAt = p.CreatedAt
        };

        public async Task<ApiResponse<IEnumerable<PromotionPackageResponse>>> GetPackagesAsync(string? targetType, bool includeInactive)
        {
            var query = _context.PromotionPackages.AsNoTracking().Where(p => !p.IsDeleted && (includeInactive || p.IsActive));
            if (!string.IsNullOrWhiteSpace(targetType))
            {
                var type = targetType.Trim().ToUpperInvariant();
                if (type is not (Facility or Tournament)) return new() { StatusCode = 400, Message = "targetType chỉ nhận: FACILITY, TOURNAMENT", Data = null };
                query = query.Where(p => p.TargetType == type);
            }
            var data = (await query.OrderBy(p => p.TargetType).ThenBy(p => p.Price).ToListAsync()).Select(Map).ToList();
            return new() { StatusCode = 200, Message = data.Count == 0 ? "Chưa có gói đẩy tin nào" : "Success", Data = data };
        }

        public async Task<ApiResponse<PromotionPackageResponse?>> CreatePackageAsync(PromotionPackageRequest request)
        {
            var error = Validate(request);
            if (error != null) return Fail<PromotionPackageResponse?>(400, error);
            var package = new PromotionPackage
            {
                Id = Guid.NewGuid(), Name = request.Name.Trim(), Description = Clean(request.Description),
                TargetType = request.TargetType.Trim().ToUpperInvariant(), DurationDays = request.DurationDays, Price = request.Price,
                IsActive = request.IsActive ?? true
            };
            _context.PromotionPackages.Add(package);
            await _context.SaveChangesAsync();
            return new() { StatusCode = 201, Message = "Đã tạo gói đẩy tin", Data = Map(package) };
        }

        public async Task<ApiResponse<PromotionPackageResponse?>> UpdatePackageAsync(Guid id, PromotionPackageRequest request)
        {
            var error = Validate(request);
            if (error != null) return Fail<PromotionPackageResponse?>(400, error);
            var package = await _context.PromotionPackages.FirstOrDefaultAsync(p => p.Id == id && !p.IsDeleted);
            if (package == null) return Fail<PromotionPackageResponse?>(404, "Không tìm thấy gói đẩy tin");
            package.Name = request.Name.Trim();
            package.Description = Clean(request.Description);
            package.TargetType = request.TargetType.Trim().ToUpperInvariant();
            package.DurationDays = request.DurationDays;
            package.Price = request.Price;
            if (request.IsActive.HasValue) package.IsActive = request.IsActive.Value;
            await _context.SaveChangesAsync();
            return new() { StatusCode = 200, Message = "Đã cập nhật gói (lượt đã mua giữ nguyên giá và thời hạn cũ)", Data = Map(package) };
        }

        public async Task<ApiResponse<object?>> DeletePackageAsync(Guid id)
        {
            var package = await _context.PromotionPackages.FirstOrDefaultAsync(p => p.Id == id && !p.IsDeleted);
            if (package == null) return Fail<object?>(404, "Không tìm thấy gói đẩy tin");
            package.IsDeleted = true;
            package.IsActive = false;
            await _context.SaveChangesAsync();
            return new() { StatusCode = 200, Message = "Đã xóa gói đẩy tin (lượt đang chạy vẫn hiệu lực tới khi hết hạn)", Data = null };
        }

        public async Task<ApiResponse<PromotionResponse?>> PurchaseAsync(Guid ownerId, PurchasePromotionRequest request)
        {
            if (request == null || request.PackageId == Guid.Empty || request.TargetId == Guid.Empty)
                return Fail<PromotionResponse?>(400, "Vui lòng chọn gói và cơ sở / giải đấu cần đẩy tin");

            var package = await _context.PromotionPackages.AsNoTracking().FirstOrDefaultAsync(p => p.Id == request.PackageId && !p.IsDeleted && p.IsActive);
            if (package == null) return Fail<PromotionResponse?>(404, "Gói đẩy tin không tồn tại hoặc đã ngừng bán");

            string targetName;
            if (package.TargetType == Facility)
            {
                var f = await _context.Facilities.AsNoTracking().FirstOrDefaultAsync(x => x.Id == request.TargetId && !x.IsDeleted);
                if (f == null) return Fail<PromotionResponse?>(404, "Không tìm thấy cơ sở");
                if (f.OwnerId != ownerId) return Fail<PromotionResponse?>(403, "Bạn chỉ đẩy tin được cơ sở của mình");
                if (f.ApprovalStatus != FacilityApprovalStatuses.Approved || f.IsLocked)
                    return Fail<PromotionResponse?>(400, "Cơ sở chưa được duyệt hoặc đang bị khóa, không thể đẩy tin");
                targetName = f.Name;
            }
            else
            {
                var t = await _context.Tournaments.AsNoTracking().Include(x => x.Facility)
                    .FirstOrDefaultAsync(x => x.Id == request.TargetId && !x.IsDeleted && x.ParentTournamentId == null);
                if (t == null) return Fail<PromotionResponse?>(404, "Không tìm thấy giải đấu");
                if (t.Facility.OwnerId != ownerId) return Fail<PromotionResponse?>(403, "Bạn chỉ đẩy tin được giải đấu của mình");
                if (t.Status == TournamentStatus.FINISHED || t.Status == TournamentStatus.CANCELLED) return Fail<PromotionResponse?>(400, "Giải đấu đã kết thúc hoặc bị hủy, không thể đẩy tin");
                targetName = t.Name;
            }

            using var tx = await _context.Database.BeginTransactionAsync();
            var wallet = await _walletRepo.GetOrCreateWalletForUpdateAsync(ownerId);
            if (wallet.Balance < package.Price)
            {
                await tx.RollbackAsync();
                return Fail<PromotionResponse?>(400, $"Số dư ví không đủ (cần {package.Price:N0}đ, hiện có {wallet.Balance:N0}đ)");
            }

            // Mua tiếp khi đang chạy: nối thời hạn sau lượt hiện tại
            var now = DateTimeOffset.UtcNow;
            var currentEnd = await _context.Promotions
                .Where(p => !p.IsDeleted && p.TargetType == package.TargetType && p.TargetId == request.TargetId && p.EndAt > now)
                .MaxAsync(p => (DateTimeOffset?)p.EndAt);
            var start = currentEnd ?? now;

            var promotion = new Promotion
            {
                Id = Guid.NewGuid(), PackageId = package.Id, OwnerId = ownerId, TargetType = package.TargetType, TargetId = request.TargetId,
                Price = package.Price, StartAt = start, EndAt = start.AddDays(package.DurationDays)
            };
            _context.Promotions.Add(promotion);
            wallet.Balance -= package.Price;
            _context.Transactions.Add(new Transaction
            {
                Id = Guid.NewGuid(), WalletId = wallet.Id, Type = TransactionType.PAYOUT, Amount = package.Price,
                Status = PaymentStatus, ReferenceId = promotion.Id, Note = $"{package.Name} - {targetName}"
            });
            await _context.SaveChangesAsync();
            await tx.CommitAsync();

            return new()
            {
                StatusCode = 201,
                Message = $"Đã mua gói \"{package.Name}\" cho {targetName}, hiệu lực tới {Helpers.VietnamTime.Format(promotion.EndAt)}",
                Data = ToResponse(promotion, package.Name, targetName, null)
            };
        }

        public async Task<ApiResponse<PagedResponse<PromotionResponse>?>> GetPromotionsAsync(Guid? ownerId, string? targetType, bool activeOnly, int page, int pageSize)
        {
            page = page < 1 ? 1 : page;
            pageSize = pageSize < 1 ? 20 : Math.Min(pageSize, 100);
            var now = DateTimeOffset.UtcNow;
            var query = _context.Promotions.AsNoTracking().Where(p => !p.IsDeleted);
            if (ownerId.HasValue) query = query.Where(p => p.OwnerId == ownerId.Value);
            if (!string.IsNullOrWhiteSpace(targetType)) query = query.Where(p => p.TargetType == targetType.Trim().ToUpper());
            if (activeOnly) query = query.Where(p => p.EndAt > now);

            int total = await query.CountAsync();
            var rows = await query.OrderByDescending(p => p.CreatedAt).Skip((page - 1) * pageSize).Take(pageSize)
                .Select(p => new
                {
                    P = p,
                    PackageName = p.Package.Name,
                    OwnerName = p.Owner.FullName,
                    TargetName = p.TargetType == Facility
                        ? _context.Facilities.Where(f => f.Id == p.TargetId).Select(f => f.Name).FirstOrDefault()
                        : _context.Tournaments.Where(t => t.Id == p.TargetId).Select(t => t.Name).FirstOrDefault()
                })
                .ToListAsync();
            return new()
            {
                StatusCode = 200,
                Message = total == 0 ? "Chưa có lượt đẩy tin nào" : "Success",
                Data = new PagedResponse<PromotionResponse>
                {
                    Page = page, PageSize = pageSize, TotalItems = total,
                    Items = rows.Select(r => ToResponse(r.P, r.PackageName, r.TargetName ?? "", r.OwnerName)).ToList()
                }
            };
        }

        private static PromotionResponse ToResponse(Promotion p, string packageName, string targetName, string? ownerName)
        {
            var now = DateTimeOffset.UtcNow;
            return new PromotionResponse
            {
                Id = p.Id, PackageId = p.PackageId, PackageName = packageName, OwnerId = p.OwnerId, OwnerName = ownerName,
                TargetType = p.TargetType, TargetId = p.TargetId, TargetName = targetName, Price = p.Price,
                StartAt = Helpers.VietnamTime.ToVietnam(p.StartAt), EndAt = Helpers.VietnamTime.ToVietnam(p.EndAt),
                Status = p.StartAt > now ? "SCHEDULED" : p.EndAt > now ? "ACTIVE" : "EXPIRED"
            };
        }

        private static string? Validate(PromotionPackageRequest r)
        {
            if (r == null) return "Dữ liệu không hợp lệ";
            if (string.IsNullOrWhiteSpace(r.Name) || r.Name.Trim().Length > 100) return "Vui lòng nhập tên gói (tối đa 100 ký tự)";
            var type = r.TargetType?.Trim().ToUpperInvariant();
            if (type is not (Facility or Tournament)) return "targetType chỉ nhận: FACILITY, TOURNAMENT";
            if (r.DurationDays < 1 || r.DurationDays > 365) return "Thời hạn gói phải từ 1 đến 365 ngày";
            if (r.Price <= 0 || r.Price > 100_000_000m) return "Giá gói phải lớn hơn 0 và không vượt quá 100.000.000đ";
            if (r.Description != null && r.Description.Length > 500) return "Mô tả tối đa 500 ký tự";
            return null;
        }

        private static string? Clean(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
        private static ApiResponse<T> Fail<T>(int statusCode, string message) => new() { StatusCode = statusCode, Message = message, Data = default };
    }
}
