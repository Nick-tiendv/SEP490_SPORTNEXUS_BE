using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>
/// Biểu đồ thống kê: GET /api/v1/owner/dashboard/revenue-by-court (Chủ sân) và GET /api/v1/admin/dashboard/quarter-comparison (Admin)
/// </summary>
public class DashboardChartTests(DbFixture fx) : TestBase(fx)
{
    IOwnerDashboardService Owner_ => Svc<IOwnerDashboardService>();
    IAdminDashboardService Admin => Svc<IAdminDashboardService>();
    static DateTime Today => SEP490_SPORTNEXUS_BE.Services.Helpers.VietnamTime.Today;
    static DateTime From => DateTime.Today.AddDays(-1);
    static DateTime To => DateTime.Today.AddDays(2);

    /// <summary>Cơ sở 2 sân con: sân 1 có 1 đơn đã thanh toán (100.000 Điểm), sân 2 có 1 đơn bị chủ sân hủy (hoàn 100%)</summary>
    async Task<(Guid owner, Guid facility)> TwoCourts()
    {
        var (o, f, c1, s) = await Venue(); var c2 = await Court(f, s);
        var p = await User(balance: 500_000); var bs = Svc<IBookingService>();
        var sl1 = await Slot(c1, Hour(5)); var sl2 = await Slot(c2, Hour(6));
        Is(await bs.CreateBookingAsync(p.Id, new() { CourtSlotId = sl1.Id }), 201);
        Is(await bs.CreateBookingAsync(p.Id, new() { CourtSlotId = sl2.Id }), 201);
        Guid b2; await using (var db = Db()) b2 = await db.Bookings.Where(x => x.CourtSlotId == sl2.Id).Select(x => x.Id).FirstAsync();
        Is(await bs.OwnerCancelBookingAsync(o.Id, b2, new() { CancelReasonId = 1, Reason = "Sân hỏng" }), 200);
        return (o.Id, f.Id);
    }

    [Fact, UT("GetRevenueByCourtAsync", 'N', "Cơ sở 2 sân con: sân 1 có đơn 100.000 Điểm, sân 2 chỉ có đơn bị chủ sân hủy", "facilityId, from hôm qua, to 2 ngày tới", "200; [{sân 1, 100.000}, {sân 2, 0}] xếp doanh thu giảm dần, khớp RevenueByCourt của dashboard", "Success")]
    public async Task GetRevenueByCourtAsync_01()
    {
        var (o, f) = await TwoCourts();
        var r = await Owner_.GetRevenueByCourtAsync(o, new() { FacilityId = f, From = From, To = To }); Is(r, 200);
        Assert.Equal(new[] { 100_000m, 0m }, r.Data!.Select(x => x.Revenue));
        var dashboard = (await Owner_.GetDashboardAsync(o, new() { FacilityId = f, From = From, To = To })).Data!.RevenueByCourt;
        Assert.Equal(dashboard.Select(x => (x.CourtName, x.Revenue)), r.Data.Select(x => (x.CourtName, x.Revenue)));
    }

    [Fact, UT("GetRevenueByCourtAsync", 'B', "Chủ sân chưa có cơ sở", "", "200 + mảng rỗng", "Bạn chưa có cơ sở nào")]
    public async Task GetRevenueByCourtAsync_02() { var o = await Owner(); var r = await Owner_.GetRevenueByCourtAsync(o.Id, new()); Is(r, 200, "chưa có cơ sở"); Assert.Empty(r.Data!); }

    [Fact, UT("GetRevenueByCourtAsync", 'A', "Cơ sở của chủ sân khác", "FacilityId khác", "403, không có dữ liệu", "Bạn không có quyền xem thống kê của cơ sở này")]
    public async Task GetRevenueByCourtAsync_03() { var (_, f, _, _) = await Venue(); var other = await Owner(); var r = await Owner_.GetRevenueByCourtAsync(other.Id, new() { FacilityId = f.Id }); Is(r, 403); Assert.Null(r.Data); }

    [Fact, UT("GetRevenueByCourtAsync", 'A', "", "From sau To", "400", "Ngày bắt đầu không được sau ngày kết thúc")]
    public async Task GetRevenueByCourtAsync_04() { var o = await Owner(); Is(await Owner_.GetRevenueByCourtAsync(o.Id, new() { From = DateTime.Today, To = DateTime.Today.AddDays(-1) }), 400); }

    [Fact, UT("GetQuarterComparisonAsync", 'N', "", "Hôm nay", "200; Quý này = đầu quý tới hôm nay, Quý trước = đầu quý trước tới cùng số ngày", "Success")]
    public async Task GetQuarterComparisonAsync_01()
    {
        var r = await Admin.GetQuarterComparisonAsync(); Is(r, 200);
        var quarterStart = new DateTime(Today.Year, (Today.Month - 1) / 3 * 3 + 1, 1);
        var prevStart = quarterStart.AddMonths(-3);
        var cur = r.Data!.CurrentQuarter; var prev = r.Data.PreviousQuarter;
        Assert.Equal($"{Today.Year}-Q{(Today.Month - 1) / 3 + 1}", cur.Label);
        Assert.Equal(quarterStart, cur.From); Assert.Equal(Today, cur.To);
        Assert.Equal($"{prevStart.Year}-Q{(prevStart.Month - 1) / 3 + 1}", prev.Label);
        Assert.Equal(prevStart, prev.From);
        Assert.True(prev.To >= Today.AddMonths(-3) && prev.To < quarterStart);
    }

    [Fact, UT("GetQuarterComparisonAsync", 'N', "Có đơn vừa chuyển tiền hôm nay (hoa hồng 5.000 Điểm)", "Hôm nay", "Doanh thu Quý này và Quý trước khớp revenue-stats cùng khoảng ngày")]
    public async Task GetQuarterComparisonAsync_02()
    {
        var (_, _, c, _) = await Venue(); var p = await User(balance: 500_000); var sl = await Slot(c, Hour(48));
        Is(await Svc<IBookingService>().CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id }), 201);
        await using (var db = Db()) { var s = await db.CourtSlots.FindAsync(sl.Id); s!.StartTime = Now.AddHours(-30); s.EndTime = Now.AddHours(-29); await db.SaveChangesAsync(); }
        Assert.True(await Svc<IBookingSettlementService>().SettleDueAsync(Now) >= 1);

        var r = (await Admin.GetQuarterComparisonAsync()).Data!;
        Assert.True(r.CurrentQuarter.Revenue >= 5_000m);
        var cur = (await Admin.GetRevenueStatsAsync(new() { FromDate = r.CurrentQuarter.From, ToDate = r.CurrentQuarter.To })).Data!;
        var prev = (await Admin.GetRevenueStatsAsync(new() { FromDate = r.PreviousQuarter.From, ToDate = r.PreviousQuarter.To })).Data!;
        Assert.Equal(cur.TotalRevenue, r.CurrentQuarter.Revenue);
        Assert.Equal(prev.TotalRevenue, r.PreviousQuarter.Revenue);
    }
}
