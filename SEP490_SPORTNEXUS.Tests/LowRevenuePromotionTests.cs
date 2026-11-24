using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Implementations;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Admin: danh sách cơ sở doanh thu thấp và gợi ý chủ sân mua gói đẩy tin</summary>
public class LowRevenuePromotionTests(DbFixture fx) : TestBase(fx)
{
    IAdminDashboardService Admin => Svc<IAdminDashboardService>();
    IPromotionService Promo => Svc<IPromotionService>();

    async Task<Guid> Package(string type = PromotionService.Facility, bool active = true)
    {
        var r = await Promo.CreatePackageAsync(new() { Name = Uniq("Gói "), TargetType = type, DurationDays = 7, Price = 99_000, IsActive = active });
        Is(r, 201);
        return r.Data!.Id;
    }

    [Fact, UT("GetLowRevenueFacilitiesAsync", 'N', "Cơ sở A có 1 đơn 100.000đ đã chơi xong (chủ sân nhận 95.000đ), cơ sở B chưa có đơn và đang chạy gói đẩy tin",
        "days = 30, limit = 50", "200; B xếp trước A; A: doanh thu 95.000đ, 1 đơn, lấp đầy 100%; B: IsPromoted = true", "Success")]
    public async Task LowRevenue_orderAndFlags()
    {
        var (_, fa, ca, _) = await Venue(); var p = await User(balance: 500_000); var sl = await Slot(ca, Hour(48));
        Is(await Svc<IBookingService>().CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id }), 201);
        await using (var db = Db()) { var s = await db.CourtSlots.FindAsync(sl.Id); s!.StartTime = Now.AddHours(-30); s.EndTime = Now.AddHours(-29); await db.SaveChangesAsync(); }
        Assert.True(await Svc<IBookingSettlementService>().SettleDueAsync(Now) >= 1);

        var (ob, fb, _, _) = await Venue(); var pkg = await Package();
        await using (var db = Db())
        {
            db.Promotions.Add(new Promotion { Id = Guid.NewGuid(), PackageId = pkg, OwnerId = ob.Id, TargetType = PromotionService.Facility, TargetId = fb.Id, Price = 99_000, StartAt = Now.AddDays(-1), EndAt = Now.AddDays(6) });
            await db.SaveChangesAsync();
        }

        var r = await Admin.GetLowRevenueFacilitiesAsync(30, 50); Is(r, 200);
        var items = r.Data!.Items;
        int ia = items.FindIndex(i => i.FacilityId == fa.Id), ib = items.FindIndex(i => i.FacilityId == fb.Id);
        Assert.True(ia >= 0 && ib >= 0 && ib < ia, $"A ở vị trí {ia}, B ở vị trí {ib}");
        var a = items[ia];
        Assert.Equal(95_000m, a.Revenue); Assert.Equal(100_000m, a.GrossRevenue); Assert.Equal(1, a.Bookings);
        Assert.Equal(1, a.SellableSlots); Assert.Equal(100, a.OccupancyRate); Assert.False(a.IsPromoted);
        Assert.True(items[ib].IsPromoted); Assert.NotNull(items[ib].PromotionEndsAt); Assert.Equal(0m, items[ib].Revenue);
    }

    [Fact, UT("GetLowRevenueFacilitiesAsync", 'B', "Cơ sở đang bị khóa", "days = 30, limit = 50", "Không có trong danh sách (chỉ cơ sở đang hoạt động)")]
    public async Task LowRevenue_excludesLocked()
    {
        var o = await Owner(); var f = await Facility(o, locked: true);
        var r = await Admin.GetLowRevenueFacilitiesAsync(30, 50);
        Assert.DoesNotContain(r.Data!.Items, i => i.FacilityId == f.Id);
    }

    [Fact, UT("GetLowRevenueFacilitiesAsync", 'A', "", "days = 0", "400", "days phải từ 1 đến 90")]
    public async Task LowRevenue_invalidDays() => Is(await Admin.GetLowRevenueFacilitiesAsync(0, 10), 400, "days");

    [Fact, UT("GetLowRevenueFacilitiesAsync", 'A', "", "limit = 51", "400", "limit phải từ 1 đến 50")]
    public async Task LowRevenue_invalidLimit() => Is(await Admin.GetLowRevenueFacilitiesAsync(30, 51), 400, "limit");

    [Fact, UT("RecommendAsync", 'N', "Cơ sở đang hoạt động, gói đẩy tin FACILITY đang bán", "promotionPackageId, message",
        "201; chủ sân nhận thông báo trỏ tới gợi ý (PROMOTION_RECOMMENDATION); chủ sân mở được gợi ý; danh sách doanh thu thấp có LastRecommendedAt", "Đã gửi gợi ý gói đẩy tin tới chủ sân")]
    public async Task Recommend_notifiesOwner()
    {
        var (o, f, _, _) = await Venue(); var pkg = await Package(); var admin = await User("Admin");
        var r = await Promo.RecommendAsync(admin.Id, f.Id, new() { PromotionPackageId = pkg, Message = "Thử gói tuần này nhé" });
        Is(r, 201, "Đã gửi gợi ý");
        await using (var db = Db())
        {
            var n = await db.NotificationLogs.SingleAsync(x => x.UserId == o.Id && x.ReferenceId == r.Data!.Id);
            Assert.Equal(NotificationReferenceTypes.PromotionRecommendation, n.ReferenceType);
            Assert.Contains("Thử gói tuần này nhé", n.Body);
        }
        var g = await Promo.GetRecommendationAsync(o.Id, r.Data!.Id); Is(g, 200);
        Assert.Equal(pkg, g.Data!.Package.Id); Assert.Equal(f.Id, g.Data.FacilityId);
        Is(await Promo.GetRecommendationAsync((await Owner()).Id, r.Data.Id), 404);
        var list = await Admin.GetLowRevenueFacilitiesAsync(30, 50);
        Assert.NotNull(list.Data!.Items.Single(i => i.FacilityId == f.Id).LastRecommendedAt);
    }

    [Fact, UT("RecommendAsync", 'A', "Gói đẩy tin dành cho giải đấu", "promotionPackageId = gói TOURNAMENT", "400", "Chỉ gợi ý được gói đẩy tin dành cho cơ sở (FACILITY)")]
    public async Task Recommend_tournamentPackage() { var (_, f, _, _) = await Venue(); Is(await Promo.RecommendAsync(Guid.NewGuid(), f.Id, new() { PromotionPackageId = await Package(PromotionService.Tournament) }), 400, "FACILITY"); }

    [Fact, UT("RecommendAsync", 'A', "Gói đã ngừng bán", "promotionPackageId", "400", "Gói đẩy tin đã ngừng bán")]
    public async Task Recommend_inactivePackage() { var (_, f, _, _) = await Venue(); Is(await Promo.RecommendAsync(Guid.NewGuid(), f.Id, new() { PromotionPackageId = await Package(active: false) }), 400, "ngừng bán"); }

    [Fact, UT("RecommendAsync", 'A', "Cơ sở đang bị khóa", "promotionPackageId", "400", "Cơ sở chưa được duyệt hoặc đang bị khóa")]
    public async Task Recommend_lockedFacility() { var o = await Owner(); var f = await Facility(o, locked: true); Is(await Promo.RecommendAsync(Guid.NewGuid(), f.Id, new() { PromotionPackageId = await Package() }), 400, "bị khóa"); }

    [Fact, UT("RecommendAsync", 'A', "", "facilityId không tồn tại", "404", "Không tìm thấy cơ sở thể thao")]
    public async Task Recommend_facilityNotFound() => Is(await Promo.RecommendAsync(Guid.NewGuid(), Guid.NewGuid(), new() { PromotionPackageId = await Package() }), 404);
}
