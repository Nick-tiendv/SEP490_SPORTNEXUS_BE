using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Services.Implementations;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using Xunit;

namespace SportNexus.ServiceTests;

public class RevenueStatsTests(DbFixture fx) : TestBase(fx)
{
    IOwnerDashboardService Owner_ => Svc<IOwnerDashboardService>();
    IAdminDashboardService Admin => Svc<IAdminDashboardService>();
    static DateTime Today => SEP490_SPORTNEXUS_BE.Services.Helpers.VietnamTime.Today;

    /// <summary>Đơn 100.000đ đã chơi xong và được chuyển tiền cho chủ sân hôm nay</summary>
    async Task<(Account owner, Guid facility)> SettledBooking()
    {
        var (o, f, c, _) = await Venue(); var p = await User(balance: 500_000); var sl = await Slot(c, Hour(48));
        Is(await Svc<IBookingService>().CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id }), 201);
        await using (var db = Db()) { var s = await db.CourtSlots.FindAsync(sl.Id); s!.StartTime = Now.AddHours(-30); s.EndTime = Now.AddHours(-29); await db.SaveChangesAsync(); }
        Assert.True(await Svc<IBookingSettlementService>().SettleDueAsync(Now) >= 1);
        return (o, f.Id);
    }

    [Fact, UT("GetRevenueStatsAsync", 'N', "Chủ sân có 1 đơn 100.000đ vừa chuyển tiền (hoa hồng 5%)", "groupBy = day, hôm nay", "200; thực nhận 95.000đ, GMV 100.000đ, phí nền tảng 5.000đ, nguồn Đặt lẻ", "Success")]
    public async Task Owner_settledBooking()
    {
        var (o, f) = await SettledBooking();
        var r = await Owner_.GetRevenueStatsAsync(o.Id, new() { FromDate = Today, ToDate = Today }); Is(r, 200);
        var d = r.Data!;
        Assert.Equal(95_000m, d.TotalRevenue); Assert.Equal(95_000m, d.NetRevenue); Assert.Equal(100_000m, d.GrossRevenue); Assert.Equal(5_000m, d.PlatformFee);
        Assert.Equal(1, d.Bookings);
        Assert.Equal(95_000m, d.RevenueBySource.Single(s => s.Source == RevenueStats.SourceSingle).Revenue);
        Assert.Single(d.CurrentSeries); Assert.Single(d.ComparisonSeries);
        Assert.Equal(Today.AddDays(-1), d.ComparisonFrom);
        Assert.Null(d.GrowthPercent);
        var ownerWallet = await WalletOf(o.Id);
        Assert.Equal(ownerWallet[0], d.NetRevenue);
    }

    [Fact, UT("GetRevenueStatsAsync", 'N', "Có đơn đã chuyển tiền trong kỳ", "Admin, cùng khoảng ngày với thống kê dòng tiền", "TotalRevenue = PlatformRevenue của thống kê dòng tiền", "Success")]
    public async Task Admin_matchesCashFlowStatistics()
    {
        await SettledBooking();
        var from = Today.AddDays(-6);
        var r = await Admin.GetRevenueStatsAsync(new() { FromDate = from, ToDate = Today }); Is(r, 200);
        var cash = await Svc<IAdminWalletService>().GetStatisticsAsync(from, Today);
        Assert.True(r.Data!.TotalRevenue >= 5_000m);
        Assert.Equal(cash.Data!.PlatformRevenue, r.Data.TotalRevenue);
        Assert.Equal(cash.Data.BookingCommissionRevenue + cash.Data.TournamentCommissionRevenue + cash.Data.PromotionRevenue + cash.Data.OwnerCancelPenaltyRevenue + cash.Data.WithdrawalFeeRevenue, r.Data.TotalRevenue);
    }

    [Fact, UT("GetRevenueStatsAsync", 'N', "", "groupBy = quarter, 01/01/2026 - 31/12/2026, compareMode = same_period_last_year", "4 mốc 2026-Q1..Q4, so sánh 2025-Q1..Q4")]
    public async Task Admin_quarterBuckets_lastYear()
    {
        var r = await Admin.GetRevenueStatsAsync(new() { GroupBy = "quarter", FromDate = new DateTime(2026, 1, 1), ToDate = new DateTime(2026, 12, 31), CompareMode = "same_period_last_year" });
        Is(r, 200);
        Assert.Equal(new[] { "2026-Q1", "2026-Q2", "2026-Q3", "2026-Q4" }, r.Data!.CurrentSeries.Select(s => s.Label));
        Assert.Equal(new[] { "2025-Q1", "2025-Q2", "2025-Q3", "2025-Q4" }, r.Data.ComparisonSeries.Select(s => s.Label));
        Assert.Equal(new DateTime(2025, 1, 1), r.Data.ComparisonFrom); Assert.Equal(new DateTime(2025, 12, 31), r.Data.ComparisonTo);
    }

    [Fact, UT("GetRevenueStatsAsync", 'B', "", "groupBy = month, 01/03/2026 - 31/03/2026, compareMode = previous_period", "So với trọn tháng 2/2026 (01/02 - 28/02)")]
    public async Task Admin_monthPreviousPeriod_fullMonth()
    {
        var r = await Admin.GetRevenueStatsAsync(new() { GroupBy = "month", FromDate = new DateTime(2026, 3, 1), ToDate = new DateTime(2026, 3, 31) });
        Is(r, 200);
        Assert.Equal("2026-02", r.Data!.ComparisonSeries.Single().Label);
        Assert.Equal(new DateTime(2026, 2, 1), r.Data.ComparisonFrom); Assert.Equal(new DateTime(2026, 2, 28), r.Data.ComparisonTo);
    }

    [Fact, UT("GetRevenueStatsAsync", 'A', "", "groupBy = week", "400", "groupBy chỉ nhận: day, month, quarter, year")]
    public async Task InvalidGroupBy() => Is(await Admin.GetRevenueStatsAsync(new() { GroupBy = "week" }), 400, "groupBy");

    [Fact, UT("GetRevenueStatsAsync", 'A', "", "compareMode = yoy", "400", "compareMode chỉ nhận: previous_period, same_period_last_year")]
    public async Task InvalidCompareMode() => Is(await Admin.GetRevenueStatsAsync(new() { CompareMode = "yoy" }), 400, "compareMode");

    [Fact, UT("GetRevenueStatsAsync", 'A', "", "groupBy = day, 400 ngày", "400", "Gom theo ngày chỉ xem được tối đa 366 ngày")]
    public async Task DayRangeTooLong() => Is(await Admin.GetRevenueStatsAsync(new() { FromDate = Today.AddDays(-400), ToDate = Today }), 400, "366");

    [Fact, UT("GetRevenueStatsAsync", 'A', "Cơ sở của chủ sân khác", "facilityId", "403", "Bạn không có quyền xem thống kê của cơ sở này")]
    public async Task Owner_otherFacility() { var (_, f, _, _) = await Venue(); var o2 = await Owner(); Is(await Owner_.GetRevenueStatsAsync(o2.Id, new() { FacilityId = f.Id }), 403); }

    // ---------------- Seed dữ liệu lịch sử
    [Fact, UT("SeedAsync", 'N', "Cơ sở demo đã duyệt, 1 sân con; hôm nay 23/11/2026", "facilityIds = [cơ sở], chạy 2 lần",
        "Lần 1 seed 21 tháng (1/2025 - 9/2026); lần 2 bỏ qua cả 21 tháng; 2026 tăng trưởng so với 2025; ví chủ sân / khách demo không lệch sổ")]
    public async Task Seed_idempotent_growth_reconciled()
    {
        var (o, f, _, _) = await Venue();
        var seeder = Svc<IDemoRevenueSeedService>();
        var now = new DateTimeOffset(2026, 11, 23, 3, 0, 0, TimeSpan.Zero);
        var r1 = await seeder.SeedAsync(new() { FacilityIds = new() { f.Id } }, now); Is(r1, 200);
        Assert.Equal(21, r1.Data!.MonthsSeeded); Assert.True(r1.Data.BookingsCreated > 300);
        Assert.True(r1.Data.RecurringPackagesCreated > 0 && r1.Data.LfgCardsCreated > 0 && r1.Data.CancelledBookingsCreated > 0);

        var r2 = await seeder.SeedAsync(new() { FacilityIds = new() { f.Id } }, now); Is(r2, 200);
        Assert.Equal(0, r2.Data!.MonthsSeeded); Assert.Equal(21, r2.Data.MonthsSkipped);
        await using (var db = Db())
            Assert.Equal(r1.Data.BookingsCreated, await db.Bookings.CountAsync(b => b.DynamicQRCode != null && b.DynamicQRCode.StartsWith(DemoRevenueSeedService.Marker + f.Id.ToString("N"))));

        var yoy = await Owner_.GetRevenueStatsAsync(o.Id, new() { GroupBy = "quarter", FromDate = new DateTime(2026, 1, 1), ToDate = new DateTime(2026, 6, 30), CompareMode = "same_period_last_year" });
        Is(yoy, 200);
        Assert.True(yoy.Data!.TotalRevenue > 0 && yoy.Data.ComparisonRevenue > 0);
        Assert.True(yoy.Data.GrowthPercent > 0, $"Tăng trưởng {yoy.Data.GrowthPercent}");
        Assert.All(new[] { RevenueStats.SourceSingle, RevenueStats.SourceRecurring, RevenueStats.SourceLfg },
            s => Assert.True(yoy.Data.RevenueBySource.Single(x => x.Source == s).Revenue > 0, s));

        // Thực nhận của chủ sân qua mọi kỳ = số dư ví (chủ sân mới, chỉ có tiền từ dữ liệu seed)
        // Từ 12/2024: đơn đầu tháng 1/2025 có thể bị hủy ngay từ cuối tháng 12/2024
        var all = await Owner_.GetRevenueStatsAsync(o.Id, new() { GroupBy = "year", FromDate = new DateTime(2024, 12, 1), ToDate = Today });
        Assert.Equal((await WalletOf(o.Id))[0], all.Data!.NetRevenue);

        // Admin: doanh thu nền tảng 2025 khớp thống kê dòng tiền
        var adminYear = await Admin.GetRevenueStatsAsync(new() { GroupBy = "month", FromDate = new DateTime(2025, 1, 1), ToDate = new DateTime(2025, 12, 31) });
        var cash = await Svc<IAdminWalletService>().GetStatisticsAsync(new DateTime(2025, 1, 1), new DateTime(2025, 12, 31));
        Assert.Equal(cash.Data!.PlatformRevenue, adminYear.Data!.TotalRevenue);
        Assert.Equal(12, adminYear.Data.CurrentSeries.Count);

        var rec = Svc<IWalletReconciliationService>();
        List<Guid> ids;
        await using (var db = Db()) ids = await db.Accounts.Where(a => a.Email.EndsWith("@seed.sportnexus.local")).Select(a => a.Id).ToListAsync();
        foreach (var id in ids.Append(o.Id))
        {
            var res = await rec.ReconcileAsync(id, true);
            Assert.Equal(0, res.Data!.MismatchedWallets);
        }
    }

    [Fact, UT("SeedAsync", 'A', "Cơ sở chưa được duyệt", "facilityIds = [cơ sở]", "400", "Cơ sở chưa được duyệt hoặc chưa có sân con đang hoạt động")]
    public async Task Seed_unapprovedFacility()
    {
        var o = await Owner(); var f = await Facility(o, approved: false);
        Is(await Svc<IDemoRevenueSeedService>().SeedAsync(new() { FacilityIds = new() { f.Id } }, Now), 400, "chưa được duyệt");
    }

    [Fact, UT("SeedAsync", 'A', "", "facilityIds rỗng", "400", "Vui lòng chọn ít nhất 1 cơ sở demo")]
    public async Task Seed_empty() => Is(await Svc<IDemoRevenueSeedService>().SeedAsync(new(), Now), 400, "ít nhất 1 cơ sở");
}
