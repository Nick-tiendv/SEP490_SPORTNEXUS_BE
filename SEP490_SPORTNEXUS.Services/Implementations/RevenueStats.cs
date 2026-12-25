using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Định nghĩa doanh thu dùng chung cho Dashboard chủ sân, Dashboard Admin và thống kê dòng tiền (AdminWalletService).
    /// Ghi nhận theo lúc tiền được chốt (không tính đơn vãng lai trả tiền mặt tại quầy vì không đi qua ví):
    /// - Đơn chơi xong (không bị hủy): tại SettledAt. GMV = giá gốc trước giảm giá; phí nền tảng = Booking.PlatformFee.
    /// - Đơn bị hủy: tại lúc hủy. GMV = phần tiền giữ lại (chủ sân + nền tảng); phí nền tảng = Booking.PlatformFee.
    /// - Phí giải đấu: tại lúc quyết toán lệ phí (giao dịch DEPOSIT TOURNAMENT_FEE của Ban tổ chức); phí nền tảng = Tournament.PlatformFee.
    /// - Chủ sân thực nhận = đúng các giao dịch trong ví chủ sân (BOOKING_EARNING / BOOKING_CLAWBACK / VOUCHER_SUBSIDY / VOUCHER_SUBSIDY_CLAWBACK,
    ///   TOURNAMENT_FEE) theo ngày giao dịch, nên khớp với sổ giao dịch mà WalletReconciliationService đối soát.
    /// - Nền tảng = hoa hồng đặt sân + hoa hồng giải + gói đẩy tin (PAYOUT PROMOTION) + phạt chủ sân hủy đơn (PAYOUT OWNER_CANCEL_PENALTY)
    ///   + phí rút tiền người chơi (RELEASE WITHDRAW_FEE);
    ///   thực thu = trừ tiền trợ giá voucher Ví Nền Tảng đã chi (SYSTEM_SUBSIDY).
    /// </summary>
    public static class RevenueStats
    {
        public const string SourceSingle = "SINGLE_BOOKING";
        public const string SourceRecurring = "RECURRING_PACKAGE";
        public const string SourceLfg = "LFG";
        public const string SourceTournament = "TOURNAMENT_FEE";
        public const string SourceTournamentRent = "TOURNAMENT_RENT";
        public const string SourcePromotion = "PROMOTION";
        public const string SourceOwnerCancelPenalty = "OWNER_CANCEL_PENALTY";
        public const string SourceWithdrawalFee = "WITHDRAWAL_FEE";
        public const string TournamentFeeStatus = "TOURNAMENT_FEE";

        public static readonly IReadOnlyList<(string Code, string Label)> OwnerSources = new[]
        {
            (SourceSingle, "Đặt lẻ"), (SourceRecurring, "Gói định kỳ"), (SourceLfg, "LFG"), (SourceTournament, "Phí giải đấu"), (SourceTournamentRent, "Thuê sân giải")
        };
        public static readonly IReadOnlyList<(string Code, string Label)> AdminSources = OwnerSources
            .Concat(new[] { (SourcePromotion, "Gói đẩy tin"), (SourceOwnerCancelPenalty, "Phạt chủ sân hủy đơn"), (SourceWithdrawalFee, "Phí rút tiền") }).ToList();

        public const string GroupDay = "day", GroupMonth = "month", GroupQuarter = "quarter", GroupYear = "year";
        public const string ComparePrevious = "previous_period", CompareLastYear = "same_period_last_year";
        public const int MaxDayRange = 366;
        public const int MaxRange = 5 * 366;

        /// <summary>Một khoản ghi nhận doanh thu. Revenue = phần tính vào TotalRevenue của phạm vi đang xem</summary>
        /// <summary>FacilityId / OwnerEarning chỉ có ở khoản đơn đặt sân (OwnerEarning = chủ sân thực nhận của đơn, Booking.OwnerEarning)</summary>
        public sealed record Event(DateTimeOffset At, string Source, decimal Revenue, decimal Gross, decimal Net, decimal PlatformFee, int Bookings,
            Guid? FacilityId = null, decimal OwnerEarning = 0);

        /// <summary>
        /// Tải các khoản doanh thu trong [fromUtc, toUtc). ownerId != null: phạm vi chủ sân (chỉ các cơ sở facilityIds của chủ sân đó);
        /// null: phạm vi nền tảng (toàn hệ thống)
        /// </summary>
        public static async Task<List<Event>> LoadAsync(ApplicationDbContext ctx, DateTimeOffset fromUtc, DateTimeOffset toUtc,
            Guid? ownerId = null, IReadOnlyCollection<Guid>? facilityIds = null)
        {
            bool owner = ownerId.HasValue;
            var ids = facilityIds?.ToList();
            var events = new List<Event>();

            // 1. Đơn đặt sân được ghi nhận trong kỳ
            var online = ctx.Bookings.AsNoTracking()
                .Where(b => !b.IsDeleted && (b.DynamicQRCode == null || !b.DynamicQRCode.StartsWith("WALKIN|")));
            if (ids != null) online = online.Where(b => ids.Contains(b.CourtSlot.Court.FacilityId));
            var bookings = await online
                .Select(b => new
                {
                    b.Id, b.Status, b.SettledAt, b.RecurringGroupId, b.OriginalAmount, b.TotalAmount, b.OwnerEarning, b.PlatformFee, b.CourtSlot.Court.FacilityId,
                    IsLfg = ctx.LfgCards.Any(c => c.BookingId == b.Id),
                    CancelledAt = ctx.BookingCancellations.Where(c => c.BookingId == b.Id).Min(c => (DateTimeOffset?)c.CreatedAt)
                })
                .Where(b => (b.Status != BookingStatus.CANCELLED && b.SettledAt >= fromUtc && b.SettledAt < toUtc)
                    || (b.Status == BookingStatus.CANCELLED && b.CancelledAt >= fromUtc && b.CancelledAt < toUtc))
                .ToListAsync();
            foreach (var b in bookings)
            {
                bool cancelled = b.Status == BookingStatus.CANCELLED;
                decimal gross = cancelled ? b.OwnerEarning + b.PlatformFee : (b.OriginalAmount > 0 ? b.OriginalAmount : b.TotalAmount);
                decimal platform = owner ? 0 : b.PlatformFee;
                events.Add(new Event(cancelled ? b.CancelledAt!.Value : b.SettledAt!.Value, SourceOf(b.IsLfg, b.RecurringGroupId), platform, gross, platform,
                    b.PlatformFee, cancelled ? 0 : 1, b.FacilityId, b.OwnerEarning));
            }

            // Nguồn của các đơn được tham chiếu bởi giao dịch (đơn có thể được ghi nhận ở kỳ khác)
            async Task<Dictionary<Guid, string>> SourcesAsync(IEnumerable<Guid> bookingIds)
            {
                var list = bookingIds.Distinct().ToList();
                if (list.Count == 0) return new();
                return await ctx.Bookings.AsNoTracking().Where(b => list.Contains(b.Id))
                    .Select(b => new { b.Id, b.RecurringGroupId, IsLfg = ctx.LfgCards.Any(c => c.BookingId == b.Id) })
                    .ToDictionaryAsync(b => b.Id, b => SourceOf(b.IsLfg, b.RecurringGroupId));
            }

            // Tiền thuê ca sân của giải người ngoài tổ chức: ghi nhận lúc chốt (chủ sân nhận OwnerEarning, nền tảng nhận PlatformFee)
            var rentQuery = ctx.TournamentCourtRentals.AsNoTracking()
                .Where(r => !r.IsDeleted && r.Status == TournamentRentalStatuses.Settled && r.SettledAt >= fromUtc && r.SettledAt < toUtc
                    && (r.OwnerEarning > 0 || r.PlatformFee > 0));
            if (owner) rentQuery = rentQuery.Where(r => r.OwnerId == ownerId);
            if (ids != null) rentQuery = rentQuery.Where(r => ids.Contains(r.CourtSlot.Court.FacilityId));
            foreach (var r in await rentQuery.Select(r => new { r.SettledAt, r.OwnerEarning, r.PlatformFee }).ToListAsync())
            {
                decimal revenue = owner ? r.OwnerEarning : r.PlatformFee;
                events.Add(new Event(r.SettledAt!.Value, SourceTournamentRent, revenue, r.OwnerEarning + r.PlatformFee, revenue, r.PlatformFee, 0));
            }

            var tournamentTx = ctx.Transactions.AsNoTracking()
                .Where(t => t.Type == TransactionType.DEPOSIT && t.Status == TournamentFeeStatus && t.ReferenceId != null && t.CreatedAt >= fromUtc && t.CreatedAt < toUtc);

            if (owner)
            {
                var walletId = await ctx.Wallets.AsNoTracking().Where(w => w.UserId == ownerId).Select(w => (Guid?)w.Id).FirstOrDefaultAsync();
                if (walletId == null) return events;

                // 2a. Chủ sân thực nhận từ đơn đặt sân = giao dịch trong ví chủ sân
                var statuses = new[] { BookingPayoutHelper.EarningStatus, BookingPayoutHelper.ClawbackStatus, BookingPayoutHelper.SubsidyInStatus, BookingPayoutHelper.SubsidyClawbackStatus };
                var ledger = await ctx.Transactions.AsNoTracking()
                    .Where(t => t.WalletId == walletId && t.ReferenceId != null && statuses.Contains(t.Status) && t.CreatedAt >= fromUtc && t.CreatedAt < toUtc
                        && ctx.Bookings.Any(b => b.Id == t.ReferenceId && (ids == null || ids.Contains(b.CourtSlot.Court.FacilityId))))
                    .Select(t => new { BookingId = t.ReferenceId!.Value, t.Status, t.Amount, t.CreatedAt })
                    .ToListAsync();
                var sources = await SourcesAsync(ledger.Select(l => l.BookingId));
                foreach (var l in ledger)
                {
                    decimal signed = l.Status is BookingPayoutHelper.ClawbackStatus or BookingPayoutHelper.SubsidyClawbackStatus ? -l.Amount : l.Amount;
                    events.Add(new Event(l.CreatedAt, sources.GetValueOrDefault(l.BookingId, SourceSingle), signed, 0, signed, 0, 0));
                }

                // 2b. Lệ phí giải đấu (đã trừ phí nền tảng) về ví chủ sân với vai trò Ban tổ chức
                var fees = await tournamentTx.Where(t => t.WalletId == walletId)
                    .Select(t => new { t.Amount, t.CreatedAt, Tour = ctx.Tournaments.Where(x => x.Id == t.ReferenceId).Select(x => new { x.PlatformFee, x.FacilityId }).FirstOrDefault() })
                    .ToListAsync();
                foreach (var f in fees.Where(f => f.Tour != null && (ids == null || ids.Contains(f.Tour.FacilityId))))
                    events.Add(new Event(f.CreatedAt, SourceTournament, f.Amount, f.Amount + f.Tour!.PlatformFee, f.Amount, f.Tour.PlatformFee, 0));
                return events;
            }

            // 3. Phạm vi nền tảng: hoa hồng giải đấu
            var tours = await tournamentTx
                .Select(t => new { t.Amount, t.CreatedAt, Fee = ctx.Tournaments.Where(x => x.Id == t.ReferenceId).Select(x => (decimal?)x.PlatformFee).FirstOrDefault() ?? 0 })
                .ToListAsync();
            foreach (var t in tours)
                events.Add(new Event(t.CreatedAt, SourceTournament, t.Fee, t.Amount + t.Fee, t.Fee, t.Fee, 0));

            // Gói đẩy tin, phạt chủ sân hủy đơn: tiền chủ sân trả cho nền tảng
            var payouts = await ctx.Transactions.AsNoTracking()
                .Where(t => t.Type == TransactionType.PAYOUT && (t.Status == PromotionService.PaymentStatus || t.Status == WalletTransactionDisplay.OwnerCancelPenaltyStatus)
                    && t.CreatedAt >= fromUtc && t.CreatedAt < toUtc)
                .Select(t => new { t.Status, t.Amount, t.CreatedAt }).ToListAsync();
            foreach (var p in payouts)
                events.Add(new Event(p.CreatedAt, p.Status == PromotionService.PaymentStatus ? SourcePromotion : SourceOwnerCancelPenalty, p.Amount, p.Amount, p.Amount, 0, 0));
            // Hoàn tiền gói đẩy tin kết thúc sớm: trừ vào doanh thu gói đẩy tin
            var promotionRefunds = await ctx.Transactions.AsNoTracking()
                .Where(t => t.Type == TransactionType.REFUND && t.Status == PromotionService.RefundStatus && t.CreatedAt >= fromUtc && t.CreatedAt < toUtc)
                .Select(t => new { t.Amount, t.CreatedAt }).ToListAsync();
            foreach (var r in promotionRefunds)
                events.Add(new Event(r.CreatedAt, SourcePromotion, -r.Amount, -r.Amount, -r.Amount, 0, 0));

            // Phí rút tiền của người chơi: ghi nhận lúc Admin xác nhận đã chuyển khoản
            var withdrawalFees = await ctx.Transactions.AsNoTracking()
                .Where(t => t.Type == TransactionType.RELEASE && t.Status == WithdrawalService.FeeStatus && t.CreatedAt >= fromUtc && t.CreatedAt < toUtc)
                .Select(t => new { t.Amount, t.CreatedAt }).ToListAsync();
            foreach (var f in withdrawalFees)
                events.Add(new Event(f.CreatedAt, SourceWithdrawalFee, f.Amount, f.Amount, f.Amount, 0, 0));

            // Trợ giá voucher Ví Nền Tảng chi ra / thu về: chỉ ảnh hưởng doanh thu thực thu
            var subsidies = await ctx.Transactions.AsNoTracking()
                .Where(t => t.Type == TransactionType.SYSTEM_SUBSIDY && t.Wallet.UserId == SystemAccount.Id && t.ReferenceId != null && t.CreatedAt >= fromUtc && t.CreatedAt < toUtc)
                .Select(t => new { BookingId = t.ReferenceId!.Value, t.Status, t.Amount, t.CreatedAt }).ToListAsync();
            var subsidySources = await SourcesAsync(subsidies.Select(s => s.BookingId));
            foreach (var s in subsidies)
            {
                decimal signed = s.Status == BookingPayoutHelper.SubsidyReturnStatus ? s.Amount : -s.Amount;
                events.Add(new Event(s.CreatedAt, subsidySources.GetValueOrDefault(s.BookingId, SourceSingle), 0, 0, signed, 0, 0));
            }
            return events;
        }

        private static string SourceOf(bool isLfg, Guid? recurringGroupId) => isLfg ? SourceLfg : recurringGroupId.HasValue ? SourceRecurring : SourceSingle;

        /// <summary>Kiểm tra tham số và dựng thống kê theo kỳ (kỳ hiện tại + kỳ so sánh). Trả về lỗi (mã, thông báo) nếu tham số sai</summary>
        public static async Task<(RevenueStatsResponse? Data, int Code, string Message)> BuildAsync(ApplicationDbContext ctx, RevenueStatsRequest request,
            Guid? ownerId, IReadOnlyCollection<Guid>? facilityIds)
        {
            request ??= new RevenueStatsRequest();
            var groupBy = (request.GroupBy ?? GroupDay).Trim().ToLowerInvariant();
            if (groupBy is not (GroupDay or GroupMonth or GroupQuarter or GroupYear))
                return (null, 400, "groupBy chỉ nhận: day, month, quarter, year");
            var compareMode = (request.CompareMode ?? ComparePrevious).Trim().ToLowerInvariant();
            if (compareMode is not (ComparePrevious or CompareLastYear))
                return (null, 400, "compareMode chỉ nhận: previous_period, same_period_last_year");

            var to = (request.ToDate ?? VietnamTime.Today).Date;
            var from = (request.FromDate ?? to.AddDays(-29)).Date;
            if (from > to) return (null, 400, "Ngày bắt đầu không được sau ngày kết thúc");
            int maxDays = groupBy == GroupDay ? MaxDayRange : MaxRange;
            if ((to - from).TotalDays + 1 > maxDays)
                return (null, 400, groupBy == GroupDay
                    ? $"Gom theo ngày chỉ xem được tối đa {MaxDayRange} ngày mỗi lần, hãy chọn groupBy = month / quarter / year"
                    : $"Chỉ xem được tối đa {MaxRange} ngày (5 năm) mỗi lần");

            var current = Buckets(from, to, groupBy);
            var comparison = current.Select(b => Shift(b, groupBy, compareMode, current.Count)).ToList();
            var compFrom = comparison.Min(b => b.Start);
            var compTo = comparison.Max(b => b.End);

            var loadFrom = VietnamTime.StartOfDayUtc(compFrom < from ? compFrom : from);
            var loadTo = VietnamTime.StartOfDayUtc((compTo > to ? compTo : to).AddDays(1));
            var events = await LoadAsync(ctx, loadFrom, loadTo, ownerId, facilityIds);
            // Mỗi khoản ghi nhận theo ngày (giờ Việt Nam)
            var byDay = events.Select(e => (Day: VietnamTime.ToVietnam(e.At).Date, e)).ToList();
            List<Event> In(DateTime s, DateTime e) => byDay.Where(x => x.Day >= s && x.Day <= e).Select(x => x.e).ToList();

            var cur = In(from, to);
            var cmp = In(compFrom, compTo);
            var sources = ownerId.HasValue ? OwnerSources : AdminSources;

            var data = new RevenueStatsResponse
            {
                Scope = ownerId.HasValue ? "OWNER" : "ADMIN",
                FacilityId = request.FacilityId,
                GroupBy = groupBy,
                CompareMode = compareMode,
                From = from, To = to, ComparisonFrom = compFrom, ComparisonTo = compTo,
                TotalRevenue = cur.Sum(e => e.Revenue),
                ComparisonRevenue = cmp.Sum(e => e.Revenue),
                GrossRevenue = cur.Sum(e => e.Gross),
                ComparisonGrossRevenue = cmp.Sum(e => e.Gross),
                NetRevenue = cur.Sum(e => e.Net),
                ComparisonNetRevenue = cmp.Sum(e => e.Net),
                PlatformFee = cur.Sum(e => e.PlatformFee),
                Bookings = cur.Sum(e => e.Bookings),
                ComparisonBookings = cmp.Sum(e => e.Bookings),
                RevenueBySource = sources.Select(s =>
                {
                    decimal now = cur.Where(e => e.Source == s.Code).Sum(e => e.Revenue);
                    decimal before = cmp.Where(e => e.Source == s.Code).Sum(e => e.Revenue);
                    return new RevenueSourceItem
                    {
                        Source = s.Code, Label = s.Label, Revenue = now, ComparisonRevenue = before, GrowthPercent = Growth(now, before),
                        GrossRevenue = cur.Where(e => e.Source == s.Code).Sum(e => e.Gross)
                    };
                }).ToList(),
                CurrentSeries = current.Select(b => Series(b, groupBy, In(b.Start, b.End))).ToList(),
                ComparisonSeries = comparison.Select(b => Series(b, groupBy, In(b.Start, b.End))).ToList()
            };
            data.GrowthPercent = Growth(data.TotalRevenue, data.ComparisonRevenue);
            if (ownerId.HasValue)
            {
                data.Expenses = await OwnerExpensesAsync(ctx, ownerId.Value, facilityIds, VietnamTime.StartOfDayUtc(from), VietnamTime.StartOfDayUtc(to.AddDays(1)));
                data.NetProfit = data.TotalRevenue - data.Expenses.Total;
            }
            return (data, 200, "Success");
        }

        /// <summary>Chi phí chủ sân trả cho nền tảng trong kỳ: mua gói đẩy tin (trừ phần được hoàn) và phạt chủ sân hủy đơn</summary>
        private static async Task<OwnerExpensesItem> OwnerExpensesAsync(ApplicationDbContext ctx, Guid ownerId, IReadOnlyCollection<Guid>? facilityIds,
            DateTimeOffset fromUtc, DateTimeOffset toUtc)
        {
            var ids = facilityIds?.ToList();
            var walletId = await ctx.Wallets.AsNoTracking().Where(w => w.UserId == ownerId).Select(w => (Guid?)w.Id).FirstOrDefaultAsync();
            if (walletId == null) return new OwnerExpensesItem();
            var tx = ctx.Transactions.AsNoTracking().Where(t => t.WalletId == walletId && t.CreatedAt >= fromUtc && t.CreatedAt < toUtc);
            // Gói đẩy tin gắn cơ sở / giải của cơ sở đang lọc
            var promotionIds = ctx.Promotions.Where(p => p.OwnerId == ownerId && (ids == null
                || (p.TargetType == PromotionService.Facility && ids.Contains(p.TargetId))
                || (p.TargetType == PromotionService.Tournament && ctx.Tournaments.Any(t => t.Id == p.TargetId && ids.Contains(t.FacilityId)))))
                .Select(p => p.Id);
            decimal bought = await tx.Where(t => t.Type == TransactionType.PAYOUT && t.Status == PromotionService.PaymentStatus && promotionIds.Contains(t.ReferenceId!.Value))
                .SumAsync(t => (decimal?)t.Amount) ?? 0;
            decimal refunded = await tx.Where(t => t.Type == TransactionType.REFUND && t.Status == PromotionService.RefundStatus && promotionIds.Contains(t.ReferenceId!.Value))
                .SumAsync(t => (decimal?)t.Amount) ?? 0;
            decimal penalty = await tx.Where(t => t.Type == TransactionType.PAYOUT && t.Status == WalletTransactionDisplay.OwnerCancelPenaltyStatus
                    && (ids == null || ctx.Bookings.Any(b => b.Id == t.ReferenceId && ids.Contains(b.CourtSlot.Court.FacilityId))))
                .SumAsync(t => (decimal?)t.Amount) ?? 0;
            return new OwnerExpensesItem { Promotion = bought - refunded, OwnerCancelPenalty = penalty, Total = bought - refunded + penalty };
        }

        public static double? Growth(decimal current, decimal previous)
        {
            if (previous == 0) return current == 0 ? 0 : null;
            return Math.Round((double)((current - previous) / Math.Abs(previous) * 100m), 1);
        }

        private readonly record struct Bucket(DateTime Start, DateTime End, DateTime UnitStart);

        private static DateTime UnitStart(DateTime d, string g) => g switch
        {
            GroupMonth => new DateTime(d.Year, d.Month, 1),
            GroupQuarter => new DateTime(d.Year, (d.Month - 1) / 3 * 3 + 1, 1),
            GroupYear => new DateTime(d.Year, 1, 1),
            _ => d.Date
        };

        private static DateTime NextUnit(DateTime unitStart, string g) => g switch
        {
            GroupMonth => unitStart.AddMonths(1),
            GroupQuarter => unitStart.AddMonths(3),
            GroupYear => unitStart.AddYears(1),
            _ => unitStart.AddDays(1)
        };

        /// <summary>Các mốc trong [from, to]: mốc đầu / cuối bị cắt theo khoảng ngày được chọn</summary>
        private static List<Bucket> Buckets(DateTime from, DateTime to, string g)
        {
            var list = new List<Bucket>();
            for (var u = UnitStart(from, g); u <= to; u = NextUnit(u, g))
            {
                var end = NextUnit(u, g).AddDays(-1);
                list.Add(new Bucket(u < from ? from : u, end > to ? to : end, u));
            }
            return list;
        }

        /// <summary>
        /// Mốc so sánh của 1 mốc: cùng kỳ năm trước (lùi 1 năm) hoặc kỳ liền trước (lùi đúng số mốc của kỳ đang xem).
        /// Mốc trọn đơn vị (cả tháng / quý / năm) thì so với trọn đơn vị tương ứng (vd tháng 3 so với trọn tháng 2)
        /// </summary>
        private static Bucket Shift(Bucket b, string g, string mode, int count)
        {
            DateTime Move(DateTime d) => mode == CompareLastYear ? d.AddYears(-1) : g switch
            {
                GroupMonth => d.AddMonths(-count),
                GroupQuarter => d.AddMonths(-3 * count),
                GroupYear => d.AddYears(-count),
                _ => d.AddDays(-count)
            };
            var unit = Move(b.UnitStart);
            var unitEnd = NextUnit(unit, g).AddDays(-1);
            bool fullStart = b.Start == b.UnitStart;
            bool fullEnd = b.End == NextUnit(b.UnitStart, g).AddDays(-1);
            var start = fullStart ? unit : Move(b.Start);
            var end = fullEnd ? unitEnd : Move(b.End);
            if (end > unitEnd) end = unitEnd;
            return new Bucket(start, end < start ? start : end, unit);
        }

        private static RevenueSeriesItem Series(Bucket b, string g, List<Event> events) => new()
        {
            Label = g switch
            {
                GroupMonth => b.UnitStart.ToString("yyyy-MM"),
                GroupQuarter => $"{b.UnitStart.Year}-Q{(b.UnitStart.Month - 1) / 3 + 1}",
                GroupYear => b.UnitStart.ToString("yyyy"),
                _ => b.Start.ToString("yyyy-MM-dd")
            },
            PeriodStart = b.Start,
            PeriodEnd = b.End,
            Revenue = events.Sum(e => e.Revenue),
            GrossRevenue = events.Sum(e => e.Gross),
            NetRevenue = events.Sum(e => e.Net),
            PlatformFee = events.Sum(e => e.PlatformFee),
            Bookings = events.Sum(e => e.Bookings)
        };
    }
}
