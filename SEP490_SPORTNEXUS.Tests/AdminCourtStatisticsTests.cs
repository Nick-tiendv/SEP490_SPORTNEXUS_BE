using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>GET /api/v1/admin/facilities/{id}/courts/statistics: thống kê từng sân con cho Admin (cùng cách tính dashboard chủ sân)</summary>
public class AdminCourtStatisticsTests(DbFixture fx) : TestBase(fx)
{
    IAdminFacilityService S => Svc<IAdminFacilityService>();
    static DateTime From => DateTime.Today.AddDays(-1);
    static DateTime To => DateTime.Today.AddDays(2);

    /// <summary>Cơ sở 2 sân con: sân 1 có 1 đơn đã thanh toán sắp chơi (100.000đ), sân 2 có 1 đơn bị chủ sân hủy</summary>
    async Task<(Guid owner, Guid facility, Guid court1, Guid court2, string sport)> Setup()
    {
        var (o, f, c1, s) = await Venue(); var c2 = await Court(f, s);
        var p = await User(balance: 500_000); var bs = Svc<IBookingService>();
        var sl1 = await Slot(c1, Hour(5)); var sl2 = await Slot(c2, Hour(6));
        Is(await bs.CreateBookingAsync(p.Id, new() { CourtSlotId = sl1.Id }), 201);
        Is(await bs.CreateBookingAsync(p.Id, new() { CourtSlotId = sl2.Id }), 201);
        Guid b2; await using (var db = Db()) b2 = await db.Bookings.Where(x => x.CourtSlotId == sl2.Id).Select(x => x.Id).FirstAsync();
        Is(await bs.OwnerCancelBookingAsync(o.Id, b2, new() { CancelReasonId = 1, Reason = "Sân hỏng" }), 200);
        return (o.Id, f.Id, c1.Id, c2.Id, s.Name);
    }

    [Fact, UT("GetCourtStatisticsAsync", 'N', "Cơ sở 2 sân con: sân 1 có 1 đơn đã thanh toán sắp chơi (100.000đ), sân 2 có 1 đơn bị hủy", "facilityId, from hôm qua, to 2 ngày tới", "200; sân 1: 1 đơn, 1 sắp tới, 100.000đ, có tên môn; sân 2: 0 đơn, 1 hủy; tổng 2 đơn", "Success")]
    public async Task GetCourtStatisticsAsync_01()
    {
        var (_, f, c1, c2, sport) = await Setup();
        var r = await S.GetCourtStatisticsAsync(f, From, To); Is(r, 200);
        Assert.Equal(2, r.Data!.Courts.Count); Assert.Equal(2, r.Data.TotalBookings); Assert.Equal(1, r.Data.CancelledBookings);
        var a = r.Data.Courts.Single(x => x.CourtId == c1);
        Assert.Equal(1, a.Bookings); Assert.Equal(1, a.UpcomingBookings); Assert.Equal(0, a.CancelledBookings); Assert.Equal(100_000m, a.Revenue); Assert.Equal(sport, a.SportName);
        var b = r.Data.Courts.Single(x => x.CourtId == c2);
        Assert.Equal(0, b.Bookings); Assert.Equal(1, b.CancelledBookings); Assert.Equal(0m, b.Revenue);
    }

    [Fact, UT("GetCourtStatisticsAsync", 'N', "Như trên", "Cùng cơ sở và khoảng ngày", "Số liệu từng sân con khớp dashboard của chủ sân")]
    public async Task GetCourtStatisticsAsync_matchesOwner()
    {
        var (o, f, _, _, _) = await Setup();
        var admin = (await S.GetCourtStatisticsAsync(f, From, To)).Data!.Courts;
        var owner = (await Svc<IOwnerDashboardService>().GetDashboardAsync(o, new() { FacilityId = f, From = From, To = To })).Data!.RevenueByCourt;
        Assert.Equal(owner.Select(x => (x.CourtId, x.Bookings, x.Revenue, x.BookedSlots)), admin.Select(x => (x.CourtId, x.Bookings, x.Revenue, x.BookedSlots)));
    }

    [Fact, UT("GetCourtStatisticsAsync", 'A', "", "facilityId không tồn tại", "404", "Không tìm thấy cơ sở thể thao")]
    public async Task GetCourtStatisticsAsync_notFound() => Is(await S.GetCourtStatisticsAsync(Guid.NewGuid(), null, null), 404);

    [Fact, UT("GetCourtStatisticsAsync", 'B', "Cơ sở tồn tại", "from sau to", "400", "Ngày bắt đầu không được sau ngày kết thúc")]
    public async Task GetCourtStatisticsAsync_badRange()
    {
        var (_, f, _, _) = await Venue();
        Is(await S.GetCourtStatisticsAsync(f.Id, DateTime.Today, DateTime.Today.AddDays(-1)), 400, "Ngày bắt đầu");
    }
}
