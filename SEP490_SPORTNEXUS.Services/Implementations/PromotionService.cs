using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Repositories.Repository;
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
    /// <summary>
    /// Gói đẩy tin: Admin tạo gói (đẩy cơ sở hoặc giải đấu lên đầu danh sách trong N ngày, giá X), chủ sân mua bằng ví.
    /// Tiền mua gói là doanh thu của nền tảng
    /// </summary>
    public class PromotionService : IPromotionService
    {
        public const string Facility = "FACILITY";
        public const string Tournament = "TOURNAMENT";
        public const string PaymentStatus = "PROMOTION";
        /// <summary>Giao dịch REFUND hoàn phần ngày chưa dùng khi lượt đẩy tin bị kết thúc sớm</summary>
        public const string RefundStatus = "PROMOTION_REFUND";

        private readonly ApplicationDbContext _context;
        private readonly IWalletRepository _walletRepo;
        private readonly INotificationService _notificationService;

        public PromotionService(ApplicationDbContext context, IWalletRepository walletRepo, INotificationService notificationService)
        {
            _context = context;
            _walletRepo = walletRepo;
            _notificationService = notificationService;
        }

        /// <summary>
        /// Admin gợi ý chủ sân mua gói đẩy tin (loại FACILITY, đang mở bán) cho 1 cơ sở đang hoạt động: lưu gợi ý và gửi thông báo
        /// (ReferenceType = PROMOTION_RECOMMENDATION, ReferenceId = id gợi ý để FE mở màn mua gói đã chọn sẵn gói + cơ sở)
        /// </summary>
        public async Task<ApiResponse<PromotionRecommendationResponse?>> RecommendAsync(Guid adminId, Guid facilityId, RecommendPromotionRequest request)
        {
            if (request == null || request.PromotionPackageId == Guid.Empty) return Fail<PromotionRecommendationResponse?>(400, "Vui lòng chọn gói đẩy tin (promotionPackageId)");
            var message = string.IsNullOrWhiteSpace(request.Message) ? null : request.Message.Trim();
            if (message?.Length > 500) return Fail<PromotionRecommendationResponse?>(400, "Lời nhắn tối đa 500 ký tự");

            var facility = await _context.Facilities.AsNoTracking().FirstOrDefaultAsync(f => f.Id == facilityId && !f.IsDeleted);
            if (facility == null) return Fail<PromotionRecommendationResponse?>(404, "Không tìm thấy cơ sở thể thao");
            if (facility.ApprovalStatus != FacilityApprovalStatuses.Approved || facility.IsLocked)
                return Fail<PromotionRecommendationResponse?>(400, "Cơ sở chưa được duyệt hoặc đang bị khóa, không thể mua gói đẩy tin");
            var package = await _context.PromotionPackages.AsNoTracking().FirstOrDefaultAsync(p => p.Id == request.PromotionPackageId && !p.IsDeleted);
            if (package == null) return Fail<PromotionRecommendationResponse?>(404, "Không tìm thấy gói đẩy tin");
            if (!package.IsActive) return Fail<PromotionRecommendationResponse?>(400, "Gói đẩy tin đã ngừng bán");
            if (package.TargetType != Facility) return Fail<PromotionRecommendationResponse?>(400, "Chỉ gợi ý được gói đẩy tin dành cho cơ sở (FACILITY)");

            var rec = new PromotionRecommendation
            {
                Id = Guid.NewGuid(), FacilityId = facility.Id, PackageId = package.Id, OwnerId = facility.OwnerId, AdminId = adminId, Message = message
            };
            _context.PromotionRecommendations.Add(rec);
            await _context.SaveChangesAsync();

            var body = (message ?? $"Cơ sở \"{facility.Name}\" đang có ít lượt đặt sân. Thử gói đẩy tin để được hiển thị nổi bật và thu hút thêm khách.")
                + $" Gợi ý: gói \"{package.Name}\" ({package.DurationDays} ngày, {package.Price:N0} Điểm) cho cơ sở \"{facility.Name}\". Bấm để mua gói.";
            await _notificationService.SendAndLogNotificationAsync(facility.OwnerId, "Gợi ý tăng lượt đặt sân", body,
                NotificationTypes.System, NotificationReferenceTypes.PromotionRecommendation, rec.Id);

            return new()
            {
                StatusCode = 201,
                Message = "Đã gửi gợi ý gói đẩy tin tới chủ sân",
                Data = new PromotionRecommendationResponse
                {
                    Id = rec.Id, FacilityId = facility.Id, FacilityName = facility.Name, Package = Map(package), Message = message, CreatedAt = rec.CreatedAt,
                    IsPromoted = await ActiveTargetIds(_context, Facility).AnyAsync(id => id == facility.Id)
                }
            };
        }

        /// <summary>Chủ sân mở gợi ý từ thông báo: gói + cơ sở được gợi ý để vào thẳng màn mua gói</summary>
        public async Task<ApiResponse<PromotionRecommendationResponse?>> GetRecommendationAsync(Guid ownerId, Guid recommendationId)
        {
            var rec = await _context.PromotionRecommendations.AsNoTracking().Include(r => r.Package).Include(r => r.Facility)
                .FirstOrDefaultAsync(r => r.Id == recommendationId && !r.IsDeleted);
            if (rec == null || rec.OwnerId != ownerId) return Fail<PromotionRecommendationResponse?>(404, "Không tìm thấy gợi ý");
            return new()
            {
                StatusCode = 200,
                Message = rec.Package.IsActive && !rec.Package.IsDeleted ? "Success" : "Gói đẩy tin được gợi ý đã ngừng bán, vui lòng chọn gói khác",
                Data = new PromotionRecommendationResponse
                {
                    Id = rec.Id, FacilityId = rec.FacilityId, FacilityName = rec.Facility.Name, Package = Map(rec.Package), Message = rec.Message, CreatedAt = rec.CreatedAt,
                    IsPromoted = await ActiveTargetIds(_context, Facility).AnyAsync(id => id == rec.FacilityId)
                }
            };
        }

        /// <summary>Id các cơ sở / giải đang được đẩy tin tại thời điểm hiện tại</summary>
        public static IQueryable<Guid> ActiveTargetIds(ApplicationDbContext context, string targetType)
        {
            var now = DateTimeOffset.UtcNow;
            var query = context.Promotions.Where(p => !p.IsDeleted && p.TargetType == targetType && p.StartAt <= now && p.EndAt > now);
            // Cơ sở đang tạm ngưng (khiếu nại quá hạn) không đặt được sân nên không đẩy lên đầu; thời gian tạm ngưng vẫn tính vào hạn gói
            if (targetType == Facility)
                query = query.Where(p => !context.Facilities.Any(f => f.Id == p.TargetId && f.IsSuspended));
            return query.Select(p => p.TargetId);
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
            var newType = request.TargetType.Trim().ToUpperInvariant();
            if (newType != package.TargetType
                && (await _context.Promotions.AnyAsync(p => p.PackageId == id) || await _context.PromotionRecommendations.AnyAsync(r => r.PackageId == id)))
                return Fail<PromotionPackageResponse?>(400, "Gói đã có lượt bán hoặc đã được gợi ý cho chủ sân, không thể đổi loại áp dụng. Hãy tạo gói mới");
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
            DateTimeOffset? tournamentEnd = null;
            if (package.TargetType == Facility)
            {
                var f = await _context.Facilities.AsNoTracking().FirstOrDefaultAsync(x => x.Id == request.TargetId && !x.IsDeleted);
                if (f == null) return Fail<PromotionResponse?>(404, "Không tìm thấy cơ sở");
                if (f.OwnerId != ownerId) return Fail<PromotionResponse?>(403, "Bạn chỉ đẩy tin được cơ sở của mình");
                if (f.ApprovalStatus != FacilityApprovalStatuses.Approved || f.IsLocked)
                    return Fail<PromotionResponse?>(400, "Cơ sở chưa được duyệt hoặc đang bị khóa, không thể đẩy tin");
                if (f.IsSuspended)
                    return Fail<PromotionResponse?>(400, $"Cơ sở đang tạm ngưng do khiếu nại quá {FacilitySuspensionRules.OwnerResponseHours} giờ chưa phản hồi, không thể đẩy tin");
                targetName = f.Name;
            }
            else
            {
                var t = await _context.Tournaments.AsNoTracking().Include(x => x.Facility)
                    .FirstOrDefaultAsync(x => x.Id == request.TargetId && !x.IsDeleted);
                if (t == null) return Fail<PromotionResponse?>(404, "Không tìm thấy giải đấu");
                if (t.Facility.OwnerId != ownerId) return Fail<PromotionResponse?>(403, "Bạn chỉ đẩy tin được giải đấu của mình");
                if (t.Status == TournamentStatus.FINISHED || t.Status == TournamentStatus.CANCELLED) return Fail<PromotionResponse?>(400, "Giải đấu đã kết thúc hoặc bị hủy, không thể đẩy tin");
                if (t.ApprovalStatus != TournamentApprovalStatuses.Approved || t.IsLocked)
                    return Fail<PromotionResponse?>(400, "Giải đấu chưa được Quản trị viên duyệt hoặc đang bị khóa, không thể đẩy tin");
                if (t.Facility.ApprovalStatus != FacilityApprovalStatuses.Approved || t.Facility.IsLocked || t.Facility.IsSuspended)
                    return Fail<PromotionResponse?>(400, "Cơ sở của giải đang bị khóa / tạm ngưng, không thể đẩy tin");
                tournamentEnd = t.EndDate;
                targetName = t.Name;
            }

            using var tx = await _context.Database.BeginTransactionAsync();
            var wallet = await _walletRepo.GetOrCreateWalletForUpdateAsync(ownerId);
            if (wallet.Balance < package.Price)
            {
                await tx.RollbackAsync();
                return Fail<PromotionResponse?>(400, $"Số dư ví không đủ (cần {package.Price:N0} Điểm, hiện có {wallet.Balance:N0} Điểm)");
            }

            // Mua tiếp khi đang chạy: nối thời hạn sau lượt hiện tại
            var now = DateTimeOffset.UtcNow;
            var currentEnd = await _context.Promotions
                .Where(p => !p.IsDeleted && p.TargetType == package.TargetType && p.TargetId == request.TargetId && p.EndAt > now)
                .MaxAsync(p => (DateTimeOffset?)p.EndAt);
            var start = currentEnd ?? now;
            // Gói giải đấu không được chạy quá ngày kết thúc giải (cho dư 1 ngày): tránh chủ sân trả tiền cho những ngày giải đã xong
            if (tournamentEnd.HasValue && start.AddDays(package.DurationDays) > tournamentEnd.Value.AddDays(1))
            {
                await tx.RollbackAsync();
                return Fail<PromotionResponse?>(400, $"Gói {package.DurationDays} ngày kéo dài quá ngày kết thúc giải ({Helpers.VietnamTime.Format(tournamentEnd.Value)}). Vui lòng chọn gói ngắn hơn");
            }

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

        public async Task<ApiResponse<PromotionPageResponse?>> GetPromotionsAsync(Guid? ownerId, string? targetType, bool activeOnly, int page, int pageSize,
            string? status = null, string? keyword = null)
        {
            page = page < 1 ? 1 : page;
            pageSize = pageSize < 1 ? 20 : Math.Min(pageSize, 100);
            var now = DateTimeOffset.UtcNow;
            var query = _context.Promotions.AsNoTracking().Where(p => !p.IsDeleted);
            if (ownerId.HasValue) query = query.Where(p => p.OwnerId == ownerId.Value);
            if (!string.IsNullOrWhiteSpace(targetType))
            {
                var type = targetType.Trim().ToUpperInvariant();
                if (type is not (Facility or Tournament)) return Fail<PromotionPageResponse?>(400, "targetType chỉ nhận: FACILITY, TOURNAMENT");
                query = query.Where(p => p.TargetType == type);
            }
            if (!string.IsNullOrWhiteSpace(keyword))
            {
                var pattern = $"%{keyword.Trim()}%";
                query = query.Where(p => EF.Functions.ILike(p.Owner.FullName, pattern) || EF.Functions.ILike(p.Package.Name, pattern)
                    || _context.Facilities.Any(f => f.Id == p.TargetId && EF.Functions.ILike(f.Name, pattern))
                    || _context.Tournaments.Any(t => t.Id == p.TargetId && EF.Functions.ILike(t.Name, pattern)));
            }
            string? statusFilter = string.IsNullOrWhiteSpace(status) ? null : status.Trim().ToUpperInvariant();
            if (statusFilter is not (null or "ACTIVE" or "SCHEDULED" or "EXPIRED" or "CANCELLED"))
                return Fail<PromotionPageResponse?>(400, "status chỉ nhận: ACTIVE, SCHEDULED, EXPIRED, CANCELLED");

            // Lượt "CANCELLED" = đã được hoàn (kết thúc sớm); các trạng thái khác tính theo thời gian
            var refundedIds = _context.Transactions.Where(t => t.Type == TransactionType.REFUND && t.Status == RefundStatus && t.ReferenceId != null)
                .Select(t => t.ReferenceId!.Value);
            var summaryRows = await query
                .Select(p => new
                {
                    p.Price,
                    Cancelled = refundedIds.Contains(p.Id),
                    State = p.StartAt > now ? 0 : p.EndAt > now ? 1 : 2,
                    Refunded = _context.Transactions.Where(t => t.ReferenceId == p.Id && t.Type == TransactionType.REFUND && t.Status == RefundStatus)
                        .Sum(t => (decimal?)t.Amount) ?? 0
                })
                .GroupBy(x => new { x.Cancelled, x.State })
                .Select(g => new { g.Key.Cancelled, g.Key.State, Count = g.Count(), Price = g.Sum(x => x.Price), Refunded = g.Sum(x => x.Refunded) })
                .ToListAsync();
            decimal refundedTotal = summaryRows.Sum(r => r.Refunded);
            var summary = new PromotionSummary
            {
                Cancelled = summaryRows.Where(r => r.Cancelled).Sum(r => r.Count),
                Scheduled = summaryRows.Where(r => !r.Cancelled && r.State == 0).Sum(r => r.Count),
                Active = summaryRows.Where(r => !r.Cancelled && r.State == 1).Sum(r => r.Count),
                Expired = summaryRows.Where(r => !r.Cancelled && r.State == 2).Sum(r => r.Count),
                RefundedAmount = refundedTotal,
                NetRevenue = summaryRows.Sum(r => r.Price) - refundedTotal
            };

            if (activeOnly) query = query.Where(p => p.EndAt > now);
            query = statusFilter switch
            {
                "ACTIVE" => query.Where(p => p.StartAt <= now && p.EndAt > now && !refundedIds.Contains(p.Id)),
                "SCHEDULED" => query.Where(p => p.StartAt > now && !refundedIds.Contains(p.Id)),
                "EXPIRED" => query.Where(p => p.EndAt <= now && !refundedIds.Contains(p.Id)),
                "CANCELLED" => query.Where(p => refundedIds.Contains(p.Id)),
                _ => query
            };

            int total = await query.CountAsync();
            var rows = await query.OrderByDescending(p => p.CreatedAt).Skip((page - 1) * pageSize).Take(pageSize)
                .Select(p => new
                {
                    P = p,
                    PackageName = p.Package.Name,
                    OwnerName = p.Owner.FullName,
                    TargetName = p.TargetType == Facility
                        ? _context.Facilities.Where(f => f.Id == p.TargetId).Select(f => f.Name).FirstOrDefault()
                        : _context.Tournaments.Where(t => t.Id == p.TargetId).Select(t => t.Name).FirstOrDefault(),
                    Refunded = _context.Transactions.Where(t => t.ReferenceId == p.Id && t.Type == TransactionType.REFUND && t.Status == RefundStatus)
                        .Sum(t => (decimal?)t.Amount) ?? 0,
                    TargetStatus = p.TargetType == Facility
                        ? _context.Facilities.Where(f => f.Id == p.TargetId)
                            .Select(f => f.IsDeleted ? "DELETED" : f.IsLocked ? "LOCKED" : "ACTIVE").FirstOrDefault()
                        : _context.Tournaments.Where(t => t.Id == p.TargetId)
                            .Select(t => t.Status == TournamentStatus.CANCELLED || t.IsDeleted ? "CANCELLED" : t.Status == TournamentStatus.FINISHED ? "FINISHED"
                                : t.IsLocked ? "LOCKED" : "ACTIVE").FirstOrDefault()
                })
                .ToListAsync();
            return new()
            {
                StatusCode = 200,
                Message = total == 0 ? "Chưa có lượt đẩy tin nào" : "Success",
                Data = new PromotionPageResponse
                {
                    Page = page, PageSize = pageSize, TotalItems = total, Summary = summary,
                    Items = rows.Select(r =>
                    {
                        var item = ToResponse(r.P, r.PackageName, r.TargetName ?? "", r.OwnerName);
                        item.RefundedAmount = r.Refunded;
                        item.TargetStatus = r.TargetStatus ?? "DELETED";
                        if (r.Refunded > 0) item.Status = "CANCELLED";
                        return item;
                    }).ToList()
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

        public async Task<ApiResponse<PromotionResponse?>> EndPromotionAsync(Guid adminId, Guid promotionId, EndPromotionRequest request)
        {
            var reason = request?.Reason?.Trim();
            if (string.IsNullOrWhiteSpace(reason) || reason.Length > 500) return Fail<PromotionResponse?>(400, "Vui lòng nhập lý do gỡ đẩy tin (tối đa 500 ký tự)");

            using var tx = await _context.Database.BeginTransactionAsync();
            await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Promotions\" WHERE \"Id\" = {promotionId} FOR UPDATE");
            var p = await _context.Promotions.Include(x => x.Package).FirstOrDefaultAsync(x => x.Id == promotionId && !x.IsDeleted);
            if (p == null) { await tx.RollbackAsync(); return Fail<PromotionResponse?>(404, "Không tìm thấy lượt đẩy tin"); }
            await _context.Entry(p).ReloadAsync();
            if (p.EndAt <= DateTimeOffset.UtcNow) { await tx.RollbackAsync(); return Fail<PromotionResponse?>(400, "Lượt đẩy tin đã hết hạn hoặc đã bị gỡ trước đó"); }

            decimal refund = await EndAndRefundManyAsync(_context, _walletRepo, new List<Promotion> { p });
            _context.AuditLogs.Add(new Repositories.Entities.System.AuditLog
            {
                Id = Guid.NewGuid(), UserId = adminId, Action = "ADMIN_END_PROMOTION", TableName = "Promotions",
                NewValues = System.Text.Json.JsonSerializer.Serialize(new { PromotionId = p.Id, Refunded = refund, Reason = reason })
            });
            await _context.SaveChangesAsync();
            await tx.CommitAsync();

            string targetName = p.TargetType == Facility
                ? await _context.Facilities.Where(f => f.Id == p.TargetId).Select(f => f.Name).FirstOrDefaultAsync() ?? ""
                : await _context.Tournaments.Where(t => t.Id == p.TargetId).Select(t => t.Name).FirstOrDefaultAsync() ?? "";
            try
            {
                await _notificationService.SendAndLogNotificationAsync(p.OwnerId, "Lượt đẩy tin đã bị gỡ",
                    $"Quản trị viên đã gỡ gói \"{p.Package.Name}\" của \"{targetName}\". Lý do: {reason}."
                    + (refund > 0 ? $" Đã hoàn {refund:N0} Điểm (phần ngày chưa dùng) vào ví của bạn." : ""),
                    NotificationTypes.Wallet, NotificationReferenceTypes.Promotion, p.Id);
            }
            catch
            {
                // Lỗi gửi thông báo không làm hỏng thao tác
            }

            var data = ToResponse(p, p.Package.Name, targetName, null);
            data.RefundedAmount = refund;
            if (refund > 0) data.Status = "CANCELLED";
            return new() { StatusCode = 200, Message = refund > 0 ? $"Đã gỡ lượt đẩy tin, hoàn {refund:N0} Điểm cho chủ sân" : "Đã gỡ lượt đẩy tin", Data = data };
        }

        /// <summary>
        /// Kết thúc sớm các lượt đẩy tin còn hạn của 1 cơ sở / giải (giải bị hủy, cơ sở bị khóa / đóng) và hoàn phần ngày chưa dùng
        /// về ví chủ sân. Không tự mở transaction / SaveChanges: gọi trong transaction của luồng gọi. Trả về tổng tiền đã hoàn
        /// </summary>
        public static async Task<decimal> EndAndRefundAsync(ApplicationDbContext context, IWalletRepository walletRepo, string targetType, Guid targetId)
        {
            var now = DateTimeOffset.UtcNow;
            var running = await context.Promotions.Where(p => !p.IsDeleted && p.TargetType == targetType && p.TargetId == targetId && p.EndAt > now).ToListAsync();
            return await EndAndRefundManyAsync(context, walletRepo, running);
        }

        private static async Task<decimal> EndAndRefundManyAsync(ApplicationDbContext context, IWalletRepository walletRepo, List<Promotion> running)
        {
            var now = DateTimeOffset.UtcNow;
            decimal total = 0;
            foreach (var p in running)
            {
                double totalSeconds = (p.EndAt - p.StartAt).TotalSeconds;
                double left = (p.EndAt - (p.StartAt > now ? p.StartAt : now)).TotalSeconds;
                decimal refund = totalSeconds <= 0 ? 0 : Math.Min(p.Price, Math.Round(p.Price * (decimal)(left / totalSeconds), 0));
                if (p.StartAt > now) p.StartAt = now;
                p.EndAt = now;
                if (refund <= 0) continue;
                var wallet = await walletRepo.GetOrCreateWalletForUpdateAsync(p.OwnerId);
                wallet.Balance += refund;
                context.Transactions.Add(new Transaction
                {
                    Id = Guid.NewGuid(), WalletId = wallet.Id, Type = TransactionType.REFUND, Amount = refund, Status = RefundStatus, ReferenceId = p.Id,
                    Note = "Hoàn phần ngày chưa dùng của gói đẩy tin"
                });
                total += refund;
            }
            return total;
        }

        private static string? Validate(PromotionPackageRequest r)
        {
            if (r == null) return "Dữ liệu không hợp lệ";
            if (string.IsNullOrWhiteSpace(r.Name) || r.Name.Trim().Length > 100) return "Vui lòng nhập tên gói (tối đa 100 ký tự)";
            var type = r.TargetType?.Trim().ToUpperInvariant();
            if (type is not (Facility or Tournament)) return "targetType chỉ nhận: FACILITY, TOURNAMENT";
            if (r.DurationDays < 1 || r.DurationDays > 365) return "Thời hạn gói phải từ 1 đến 365 ngày";
            if (r.Price <= 0 || r.Price > 100_000_000m) return "Giá gói phải lớn hơn 0 và không vượt quá 100.000.000 Điểm";
            if (r.Description != null && r.Description.Length > 500) return "Mô tả tối đa 500 ký tự";
            return null;
        }

        private static string? Clean(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
        private static ApiResponse<T> Fail<T>(int statusCode, string message) => new() { StatusCode = statusCode, Message = message, Data = default };
    }
}
