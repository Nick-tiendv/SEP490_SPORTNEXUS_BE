using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>Admin quản lý giải toàn hệ thống: danh sách, thống kê, khóa / mở khóa giải vi phạm (hủy giải dùng chung TournamentService)</summary>
    public class AdminTournamentService : IAdminTournamentService
    {
        private readonly ApplicationDbContext _context;
        private readonly INotificationService _notificationService;

        public AdminTournamentService(ApplicationDbContext context, INotificationService notificationService)
        {
            _context = context;
            _notificationService = notificationService;
        }

        public async Task<ApiResponse<PagedResponse<AdminTournamentItemResponse>?>> GetTournamentsAsync(string? keyword, string? status, Guid? facilityId, Guid? ownerId, bool? isLocked, int page, int pageSize)
        {
            page = Math.Max(1, page);
            pageSize = pageSize < 1 ? 20 : Math.Min(pageSize, 100);
            var query = _context.Tournaments.AsNoTracking().Where(t => !t.IsDeleted && t.ParentTournamentId == null);

            if (!string.IsNullOrWhiteSpace(keyword))
            {
                var k = keyword.Trim().ToLower();
                query = query.Where(t => t.Name.ToLower().Contains(k) || t.Facility.Name.ToLower().Contains(k));
            }
            if (!string.IsNullOrWhiteSpace(status))
            {
                if (!Enum.TryParse<TournamentStatus>(status, true, out var st))
                    return Fail<PagedResponse<AdminTournamentItemResponse>?>(400, "status chỉ nhận: OPEN, IN_PROGRESS, FINISHED, CANCELLED");
                // Giải mẹ có bảng con thì xét theo trạng thái các bảng con
                query = query.Where(t => t.Status == st || _context.Tournaments.Any(c => c.ParentTournamentId == t.Id && !c.IsDeleted && c.Status == st));
            }
            if (facilityId.HasValue) query = query.Where(t => t.FacilityId == facilityId.Value);
            if (ownerId.HasValue) query = query.Where(t => t.Facility.OwnerId == ownerId.Value);
            if (isLocked.HasValue) query = query.Where(t => t.IsLocked == isLocked.Value);

            var total = await query.CountAsync();
            var items = await query
                .OrderByDescending(t => t.IsLocked).ThenByDescending(t => t.Id)
                .Skip((page - 1) * pageSize).Take(pageSize)
                .Select(t => new AdminTournamentItemResponse
                {
                    Id = t.Id,
                    Name = t.Name,
                    Status = t.Status.ToString(),
                    Format = t.Format,
                    CategoryType = t.CategoryType.ToString(),
                    FacilityId = t.FacilityId,
                    FacilityName = t.Facility.Name,
                    OwnerId = t.Facility.OwnerId,
                    OwnerName = _context.Accounts.Where(a => a.Id == t.Facility.OwnerId).Select(a => a.FullName).FirstOrDefault(),
                    CategoryId = t.CategoryId,
                    CategoryName = _context.SportCategories.Where(c => c.Id == t.CategoryId).Select(c => c.Name).FirstOrDefault(),
                    SubTournamentCount = _context.Tournaments.Count(c => c.ParentTournamentId == t.Id && !c.IsDeleted),
                    ParticipantCount = _context.TournamentParticipants.Count(p => !p.IsDeleted
                        && (p.TournamentId == t.Id || p.Tournament.ParentTournamentId == t.Id)),
                    PrizeFundAmount = t.PrizeFundAmount + _context.Tournaments.Where(c => c.ParentTournamentId == t.Id && !c.IsDeleted).Sum(c => c.PrizeFundAmount),
                    PrizePaidAmount = t.PrizePaidAmount + _context.Tournaments.Where(c => c.ParentTournamentId == t.Id && !c.IsDeleted).Sum(c => c.PrizePaidAmount),
                    IsLocked = t.IsLocked,
                    LockReason = t.LockReason,
                    CancelledAt = t.CancelledAt,
                    CancelReason = t.CancelReason,
                    SettledAt = t.SettledAt
                })
                .ToListAsync();

            return Ok(new PagedResponse<AdminTournamentItemResponse> { Page = page, PageSize = pageSize, TotalItems = total, Items = items });
        }

        public async Task<ApiResponse<AdminTournamentStatisticsResponse?>> GetStatisticsAsync()
        {
            var all = _context.Tournaments.AsNoTracking().Where(t => !t.IsDeleted);
            var parents = all.Where(t => t.ParentTournamentId == null);
            // Bảng đấu thực sự diễn ra: bảng con, hoặc giải mẹ không có bảng con
            var boards = all.Where(t => t.ParentTournamentId != null || !_context.Tournaments.Any(c => c.ParentTournamentId == t.Id && !c.IsDeleted));
            var boardIds = boards.Select(t => t.Id);
            var tx = _context.Transactions.AsNoTracking().Where(t => t.ReferenceId != null && boardIds.Contains(t.ReferenceId.Value));

            var byStatus = await boards.GroupBy(t => t.Status).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count);
            var top = await parents.GroupBy(t => new { t.FacilityId, t.Facility.Name })
                .Select(g => new AdminTournamentTopFacility { FacilityId = g.Key.FacilityId, FacilityName = g.Key.Name, TournamentCount = g.Count() })
                .OrderByDescending(x => x.TournamentCount).Take(5).ToListAsync();

            return Ok(new AdminTournamentStatisticsResponse
            {
                TotalTournaments = await parents.CountAsync(),
                SubTournaments = await all.CountAsync(t => t.ParentTournamentId != null),
                Open = byStatus.GetValueOrDefault(TournamentStatus.OPEN),
                InProgress = byStatus.GetValueOrDefault(TournamentStatus.IN_PROGRESS),
                Finished = byStatus.GetValueOrDefault(TournamentStatus.FINISHED),
                Cancelled = byStatus.GetValueOrDefault(TournamentStatus.CANCELLED),
                Locked = await parents.CountAsync(t => t.IsLocked),
                TotalParticipants = await _context.TournamentParticipants.CountAsync(p => !p.IsDeleted && !p.Tournament.IsDeleted),
                EntryFeesToOwners = await tx.Where(t => t.Type == TransactionType.DEPOSIT && t.Status == "TOURNAMENT_FEE").SumAsync(t => (decimal?)t.Amount) ?? 0,
                EntryFeesRefunded = await tx.Where(t => t.Type == TransactionType.REFUND && t.Status == "SUCCESS").SumAsync(t => (decimal?)t.Amount) ?? 0,
                PrizeFundsHeld = await all.Where(t => t.SettledAt == null).SumAsync(t => (decimal?)(t.PrizeFundAmount - t.PrizePaidAmount)) ?? 0,
                PrizesPaid = await tx.Where(t => t.Type == TransactionType.RELEASE && t.Status == "PRIZE_PAYOUT").SumAsync(t => (decimal?)t.Amount) ?? 0,
                TopFacilities = top
            });
        }

        public async Task<ApiResponse<AdminTournamentItemResponse?>> SetLockAsync(Guid adminId, Guid tournamentId, bool locked, string? reason)
        {
            var tour = await _context.Tournaments.Include(t => t.Facility).FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);
            if (tour == null) return Fail<AdminTournamentItemResponse?>(404, "Giải đấu không tồn tại");
            if (tour.ParentTournamentId != null) return Fail<AdminTournamentItemResponse?>(400, "Chỉ khóa được giải tổng (giải mẹ); các bảng con bị khóa theo");
            reason = reason?.Trim();
            if (locked)
            {
                if (tour.IsLocked) return Fail<AdminTournamentItemResponse?>(400, "Giải đã bị khóa");
                if (string.IsNullOrEmpty(reason)) return Fail<AdminTournamentItemResponse?>(400, "Vui lòng nhập lý do khóa giải");
                if (reason.Length > 500) return Fail<AdminTournamentItemResponse?>(400, "Lý do tối đa 500 ký tự");
            }
            else if (!tour.IsLocked) return Fail<AdminTournamentItemResponse?>(400, "Giải không bị khóa");

            tour.IsLocked = locked;
            tour.LockReason = locked ? reason : null;
            await _context.SaveChangesAsync();

            try
            {
                await _notificationService.SendAndLogNotificationAsync(tour.Facility.OwnerId,
                    locked ? "Giải đấu bị tạm khóa" : "Giải đấu đã được mở khóa",
                    locked ? $"Quản trị viên đã tạm khóa giải \"{tour.Name}\": giải bị ẩn khỏi danh sách và ngừng nhận đăng ký. Lý do: {reason}"
                           : $"Giải \"{tour.Name}\" đã được mở khóa và hiển thị trở lại.",
                    NotificationTypes.Tournament, NotificationReferenceTypes.Tournament, tour.Id);
            }
            catch { /* Thông báo là phụ */ }

            var item = await _context.Tournaments.AsNoTracking().Where(t => t.Id == tournamentId)
                .Select(t => new AdminTournamentItemResponse
                {
                    Id = t.Id, Name = t.Name, Status = t.Status.ToString(), Format = t.Format, CategoryType = t.CategoryType.ToString(),
                    FacilityId = t.FacilityId, FacilityName = t.Facility.Name, OwnerId = t.Facility.OwnerId, CategoryId = t.CategoryId,
                    IsLocked = t.IsLocked, LockReason = t.LockReason, CancelledAt = t.CancelledAt, CancelReason = t.CancelReason, SettledAt = t.SettledAt,
                    PrizeFundAmount = t.PrizeFundAmount, PrizePaidAmount = t.PrizePaidAmount
                }).FirstAsync();
            return Ok<AdminTournamentItemResponse?>(item, locked ? "Đã khóa giải đấu" : "Đã mở khóa giải đấu");
        }

        private static ApiResponse<T> Ok<T>(T data, string message = "Success") => new() { StatusCode = 200, Message = message, Data = data };
        private static ApiResponse<T> Fail<T>(int statusCode, string message) => new() { StatusCode = statusCode, Message = message, Data = default };
    }
}
