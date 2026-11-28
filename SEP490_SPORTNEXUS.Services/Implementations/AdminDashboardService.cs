using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Dashboard tổng của Admin: người dùng, cơ sở, đặt sân, doanh thu nền tảng, giải đấu, ghép kèo, việc đang chờ xử lý.
    /// Số liệu tiền lấy chung công thức với thống kê dòng tiền (AdminWalletService)
    /// </summary>
    public class AdminDashboardService : IAdminDashboardService
    {
        private const int MaxRangeDays = 366;
        private readonly ApplicationDbContext _context;
        private readonly IAdminWalletService _walletService;

        public AdminDashboardService(ApplicationDbContext context, IAdminWalletService walletService)
        {
            _context = context;
            _walletService = walletService;
        }

        public async Task<ApiResponse<AdminDashboardResponse?>> GetOverviewAsync(DateTime? fromDate, DateTime? toDate)
        {
            var to = (toDate ?? VietnamTime.Today).Date;
            var from = (fromDate ?? to.AddDays(-29)).Date;
            if (from > to) return Fail(400, "Ngày bắt đầu không được sau ngày kết thúc");
            if ((to - from).TotalDays + 1 > MaxRangeDays) return Fail(400, $"Chỉ xem được tối đa {MaxRangeDays} ngày mỗi lần");
            var fromUtc = VietnamTime.StartOfDayUtc(from);
            var toUtc = VietnamTime.StartOfDayUtc(to.AddDays(1));
            var now = DateTimeOffset.UtcNow;

            var money = await _walletService.GetStatisticsAsync(from, to);
            if (money.StatusCode != 200 || money.Data == null) return Fail(money.StatusCode, money.Message);
            var m = money.Data;

            var accounts = _context.Accounts.AsNoTracking().Where(a => !a.IsDeleted);
            var minClaim = await FairPlayRules.GetMinClaimScoreAsync(_context);
            var facilities = _context.Facilities.AsNoTracking().Where(f => !f.IsDeleted);
            var bookings = _context.Bookings.AsNoTracking().Where(b => !b.IsDeleted && b.CreatedAt >= fromUtc && b.CreatedAt < toUtc);
            var bookingByStatus = await bookings.GroupBy(b => b.Status).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count);
            int bookingTotal = bookingByStatus.Values.Sum();
            var tournaments = _context.Tournaments.AsNoTracking().Where(t => !t.IsDeleted);
            var tournamentByStatus = await tournaments.GroupBy(t => t.Status).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count);
            var lfg = _context.LfgCards.AsNoTracking().Where(c => !c.IsDeleted);

            var newUsers = await accounts.Where(a => a.CreateAt >= fromUtc && a.CreateAt < toUtc).Select(a => a.CreateAt).ToListAsync();
            var dayBookings = await bookings.Select(b => new { b.CreatedAt, b.TotalAmount }).ToListAsync();

            var data = new AdminDashboardResponse
            {
                From = from,
                To = to,
                Users = new DashboardUsers
                {
                    Total = await accounts.CountAsync(),
                    Players = await accounts.CountAsync(a => a.RoleId == RoleIds.Player),
                    Owners = await accounts.CountAsync(a => a.RoleId == RoleIds.Owner),
                    Admins = await accounts.CountAsync(a => a.RoleId == RoleIds.Admin),
                    Locked = await accounts.CountAsync(a => !a.IsActive),
                    NewInRange = newUsers.Count,
                    ClaimBanned = await accounts.CountAsync(a => a.IsClaimBanned && (a.ClaimBannedUntil == null || a.ClaimBannedUntil > now)),
                    BelowFairPlayThreshold = await accounts.CountAsync(a => a.RoleId != RoleIds.Admin && a.FairPlayScore < minClaim)
                },
                Facilities = new DashboardFacilities
                {
                    Total = await facilities.CountAsync(),
                    Approved = await facilities.CountAsync(f => f.ApprovalStatus == FacilityApprovalStatuses.Approved),
                    Pending = await facilities.CountAsync(f => f.ApprovalStatus == FacilityApprovalStatuses.Pending),
                    Rejected = await facilities.CountAsync(f => f.ApprovalStatus == FacilityApprovalStatuses.Rejected),
                    Courts = await _context.Courts.AsNoTracking().CountAsync(c => !c.IsDeleted && !c.Facility.IsDeleted)
                },
                Bookings = new DashboardBookings
                {
                    InRange = bookingTotal,
                    Pending = bookingByStatus.GetValueOrDefault(BookingStatus.PENDING),
                    Paid = bookingByStatus.GetValueOrDefault(BookingStatus.PAID),
                    CheckedIn = bookingByStatus.GetValueOrDefault(BookingStatus.CHECKED_IN),
                    Cancelled = bookingByStatus.GetValueOrDefault(BookingStatus.CANCELLED),
                    CancelRate = bookingTotal == 0 ? 0 : Math.Round(bookingByStatus.GetValueOrDefault(BookingStatus.CANCELLED) * 100m / bookingTotal, 2)
                },
                Revenue = new DashboardRevenue
                {
                    BookingGrossValue = m.BookingGrossValue,
                    PlatformRevenue = m.PlatformRevenue,
                    BookingCommissionRevenue = m.BookingCommissionRevenue,
                    TournamentCommissionRevenue = m.TournamentCommissionRevenue,
                    PromotionRevenue = m.PromotionRevenue,
                    OwnerBookingEarnings = m.OwnerBookingEarnings,
                    TotalDeposits = m.TotalDeposits,
                    WithdrawalsCompleted = m.WithdrawalsCompleted,
                    TotalWalletBalance = m.TotalBalance,
                    TotalFrozenBalance = m.TotalFrozenBalance,
                    CurrentBookingFeePercent = m.CurrentBookingFeePercent
                },
                Tournaments = new DashboardTournaments
                {
                    Total = await tournaments.CountAsync(),
                    Locked = await tournaments.CountAsync(t => t.IsLocked),
                    Open = tournamentByStatus.GetValueOrDefault(TournamentStatus.OPEN),
                    InProgress = tournamentByStatus.GetValueOrDefault(TournamentStatus.IN_PROGRESS),
                    Finished = tournamentByStatus.GetValueOrDefault(TournamentStatus.FINISHED),
                    Cancelled = tournamentByStatus.GetValueOrDefault(TournamentStatus.CANCELLED)
                },
                Lfg = new DashboardLfg
                {
                    CreatedInRange = await lfg.CountAsync(c => c.CreatedAt >= fromUtc && c.CreatedAt < toUtc),
                    Open = await lfg.CountAsync(c => c.Status == LfgCardStatus.PENDING),
                    Filled = await lfg.CountAsync(c => c.Status == LfgCardStatus.FILLED),
                    Cancelled = await lfg.CountAsync(c => c.Status == LfgCardStatus.CANCELLED)
                },
                Pending = new DashboardPending
                {
                    FacilityApprovals = await facilities.CountAsync(f => f.ApprovalStatus == FacilityApprovalStatuses.Pending),
                    TournamentApprovals = await _context.Tournaments.AsNoTracking().CountAsync(t => !t.IsDeleted && t.ApprovalStatus == SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments.TournamentApprovalStatuses.PendingAdmin),
                    TournamentSettlements = await _context.Tournaments.AsNoTracking().CountAsync(t => !t.IsDeleted && t.AwaitingAdminSettlementAt != null && t.SettledAt == null),
                    SkillEvidence = await _context.SkillAssessments.AsNoTracking().CountAsync(a => !a.IsDeleted && a.EvidenceStatus == SkillRatingService.EvidencePending),
                    FlaggedRatings = await _context.SportRatings.AsNoTracking().CountAsync(r => r.IsFlagged),
                    OwnerVerifications = await _context.OwnerVerifications.AsNoTracking().CountAsync(v => !v.IsDeleted && v.Status == UserProfileService.Pending),
                    Withdrawals = await _context.WithdrawalRequests.AsNoTracking().CountAsync(w => !w.IsDeleted && w.Status == WithdrawalService.Pending),
                    WithdrawalAmount = m.WithdrawalsPending,
                    OpenReports = await _context.SystemReports.AsNoTracking().CountAsync(r => !r.IsDeleted
                        && (r.Status == ReportStatus.PENDING || r.Status == ReportStatus.OWNER_RESPONDED))
                },
                ByDay = Enumerable.Range(0, (int)(to - from).TotalDays + 1).Select(i => from.AddDays(i)).Select(day => new AdminDashboardDayItem
                {
                    Date = day,
                    NewUsers = newUsers.Count(c => VietnamTime.ToVietnam(c).Date == day),
                    Bookings = dayBookings.Count(b => VietnamTime.ToVietnam(b.CreatedAt).Date == day),
                    BookingGrossValue = dayBookings.Where(b => VietnamTime.ToVietnam(b.CreatedAt).Date == day).Sum(b => b.TotalAmount)
                }).ToList()
            };
            return new ApiResponse<AdminDashboardResponse?> { StatusCode = 200, Message = "Success", Data = data };
        }

        /// <summary>Doanh thu nền tảng theo ngày / tháng / quý / năm, so với kỳ liền trước hoặc cùng kỳ năm trước (định nghĩa chung RevenueStats)</summary>
        public async Task<ApiResponse<RevenueStatsResponse?>> GetRevenueStatsAsync(RevenueStatsRequest request)
        {
            var (data, code, message) = await RevenueStats.BuildAsync(_context, request, null, null);
            return new ApiResponse<RevenueStatsResponse?> { StatusCode = code, Message = message, Data = data };
        }

        public async Task<ApiResponse<QuarterComparisonResponse?>> GetQuarterComparisonAsync()
        {
            var today = VietnamTime.Today;
            var quarterStart = new DateTime(today.Year, (today.Month - 1) / 3 * 3 + 1, 1);
            // 1 mốc quý, kỳ liền trước: RevenueStats tự lấy cùng số ngày của Quý trước khi Quý này chưa trọn
            var (stats, code, message) = await RevenueStats.BuildAsync(_context, new RevenueStatsRequest
            {
                GroupBy = RevenueStats.GroupQuarter, CompareMode = RevenueStats.ComparePrevious, FromDate = quarterStart, ToDate = today
            }, null, null);
            if (stats == null) return new ApiResponse<QuarterComparisonResponse?> { StatusCode = code, Message = message };

            static QuarterRevenueItem Item(RevenueSeriesItem s) => new()
            {
                Label = s.Label, From = s.PeriodStart, To = s.PeriodEnd, Revenue = s.Revenue, Bookings = s.Bookings
            };
            return new ApiResponse<QuarterComparisonResponse?>
            {
                StatusCode = 200,
                Message = "Success",
                Data = new QuarterComparisonResponse
                {
                    CurrentQuarter = Item(stats.CurrentSeries.Single()),
                    PreviousQuarter = Item(stats.ComparisonSeries.Single()),
                    GrowthPercent = stats.GrowthPercent
                }
            };
        }

        /// <summary>
        /// Các cơ sở đang hoạt động (đã duyệt, không khóa, đang mở cửa) có doanh thu thấp nhất trong 'days' ngày gần nhất (tính cả hôm nay),
        /// cùng doanh thu thì xếp theo tỷ lệ lấp đầy thấp hơn. Doanh thu theo định nghĩa chung RevenueStats (chủ sân thực nhận, ghi nhận lúc tiền chốt);
        /// tỷ lệ lấp đầy = ca đã đặt / ca mở bán đã qua giờ bắt đầu trong kỳ. Kèm cờ đang chạy gói đẩy tin và lần gợi ý gần nhất
        /// </summary>
        public async Task<ApiResponse<LowRevenueFacilitiesResponse?>> GetLowRevenueFacilitiesAsync(int days, int limit)
        {
            if (days < 1 || days > 90) return new() { StatusCode = 400, Message = "days phải từ 1 đến 90" };
            if (limit < 1 || limit > 50) return new() { StatusCode = 400, Message = "limit phải từ 1 đến 50" };
            var to = VietnamTime.Today;
            var from = to.AddDays(-(days - 1));
            var fromUtc = VietnamTime.StartOfDayUtc(from);
            var toUtc = VietnamTime.StartOfDayUtc(to.AddDays(1));
            var now = DateTimeOffset.UtcNow;

            var facilities = await _context.Facilities.AsNoTracking()
                .Where(f => !f.IsDeleted && !f.IsLocked && f.ApprovalStatus == FacilityApprovalStatuses.Approved && f.Status == FacilityStatuses.Active)
                .Select(f => new { f.Id, f.Name, f.StreetAddress, f.OwnerId, OwnerName = f.Owner.FullName, f.Owner.Email, f.Owner.Phone })
                .ToListAsync();

            var revenue = (await RevenueStats.LoadAsync(_context, fromUtc, toUtc))
                .Where(e => e.FacilityId.HasValue).GroupBy(e => e.FacilityId!.Value)
                .ToDictionary(g => g.Key, g => (Owner: g.Sum(e => e.OwnerEarning), Gross: g.Sum(e => e.Gross), Bookings: g.Sum(e => e.Bookings)));
            var slots = await _context.CourtSlots.AsNoTracking()
                .Where(s => !s.IsDeleted && !s.Court.IsDeleted && s.StartTime >= fromUtc && s.StartTime < now
                    && s.Status != CourtSlotStatus.Maintenance && s.Status != CourtSlotStatus.Reserved)
                .GroupBy(s => s.Court.FacilityId)
                .Select(g => new { g.Key, Sellable = g.Count(), Booked = g.Count(x => x.Status == CourtSlotStatus.Booked) })
                .ToDictionaryAsync(x => x.Key, x => (x.Sellable, x.Booked));
            var promoted = await _context.Promotions.AsNoTracking()
                .Where(p => !p.IsDeleted && p.TargetType == PromotionService.Facility && p.StartAt <= now && p.EndAt > now)
                .GroupBy(p => p.TargetId).Select(g => new { g.Key, End = g.Max(p => p.EndAt) })
                .ToDictionaryAsync(x => x.Key, x => x.End);
            var recommended = await _context.PromotionRecommendations.AsNoTracking().Where(r => !r.IsDeleted)
                .GroupBy(r => r.FacilityId).Select(g => new { g.Key, Last = g.Max(r => r.CreatedAt) })
                .ToDictionaryAsync(x => x.Key, x => x.Last);

            var items = facilities.Select(f =>
            {
                var (owner, gross, bookings) = revenue.TryGetValue(f.Id, out var r) ? r : (0m, 0m, 0);
                var (sellable, booked) = slots.TryGetValue(f.Id, out var s) ? s : (0, 0);
                return new LowRevenueFacilityItem
                {
                    FacilityId = f.Id, FacilityName = f.Name, Address = f.StreetAddress,
                    OwnerId = f.OwnerId, OwnerName = f.OwnerName, OwnerEmail = f.Email, OwnerPhone = f.Phone,
                    Revenue = owner, GrossRevenue = gross, Bookings = bookings,
                    SellableSlots = sellable, BookedSlots = booked, OccupancyRate = sellable == 0 ? 0 : Math.Round(booked * 100.0 / sellable, 1),
                    IsPromoted = promoted.ContainsKey(f.Id), PromotionEndsAt = promoted.TryGetValue(f.Id, out var end) ? end : null,
                    LastRecommendedAt = recommended.TryGetValue(f.Id, out var last) ? last : null
                };
            })
            .OrderBy(i => i.Revenue).ThenBy(i => i.OccupancyRate).ThenBy(i => i.Bookings).ThenBy(i => i.FacilityName)
            .Take(limit).ToList();

            return new()
            {
                StatusCode = 200,
                Message = items.Count == 0 ? "Chưa có cơ sở nào đang hoạt động" : "Success",
                Data = new LowRevenueFacilitiesResponse { Days = days, From = from, To = to, Items = items }
            };
        }

        private static ApiResponse<AdminDashboardResponse?> Fail(int statusCode, string message) => new() { StatusCode = statusCode, Message = message };
    }
}
