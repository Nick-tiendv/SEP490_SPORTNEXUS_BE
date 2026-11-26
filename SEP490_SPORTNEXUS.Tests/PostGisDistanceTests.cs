using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>
/// Khoảng cách tính trong PostGIS trên cột geography Facilities.Location (GIST index). Người chơi ở (21.03, 105.85);
/// cơ sở A cách ~5,2 km (105.90), cơ sở B cách ~57 km (106.40), cơ sở C chưa có tọa độ
/// </summary>
public class PostGisDistanceTests(DbFixture fx) : LfgBase(fx)
{
    const double UserLat = 21.03, UserLng = 105.85;

    async Task<(Facility a, Facility b, Facility c, Court ca, Court cb, Court cc, Guid sport)> Venues()
    {
        var o = await Owner(); var s = await Sport();
        var a = await Facility(o, lng: 105.90, lat: UserLat); var b = await Facility(o, lng: 106.40, lat: UserLat); var c = await Facility(o);
        await using (var db = Db()) { (await db.Facilities.FindAsync(c.Id))!.Location = null; await db.SaveChangesAsync(); }
        return (a, b, c, await Court(a, s), await Court(b, s), await Court(c, s), s.Id);
    }

    /// <summary>Người chơi môn sport, rảnh cả tuần, vị trí khảo sát (21.03, 105.85), bán kính 10 km</summary>
    async Task<Account> Player(Guid sport)
    {
        var u = await User(balance: 500_000);
        await using var db = Db();
        db.Add(new UserSportProfile { Id = Guid.NewGuid(), UserId = u.Id, SportCategoryId = sport, SkillLevel = "BEGINNER" });
        for (int d = 0; d < 7; d++) db.Add(new UserAvailability { Id = Guid.NewGuid(), UserId = u.Id, DayOfWeek = d, StartTime = new TimeOnly(0, 0), EndTime = TimeOnly.MaxValue });
        db.Add(new UserPreference { Id = Guid.NewGuid(), UserId = u.Id, Latitude = UserLat, Longitude = UserLng, RadiusKm = 10 });
        await db.SaveChangesAsync();
        return u;
    }

    [Fact, UT("FacilityLocationGeographyGist", 'N', "Migration đã chạy", "", "Facilities.Location kiểu geography(Point,4326), có GIST index IX_Facilities_Location")]
    public async Task Schema_geographyWithGist()
    {
        await using var db = Db();
        var type = await db.Database.SqlQuery<string>($"""SELECT format_type(atttypid, atttypmod) AS "Value" FROM pg_attribute WHERE attrelid = '"Facilities"'::regclass AND attname = 'Location'""").SingleAsync();
        Assert.Equal("geography(Point,4326)", type);
        var index = await db.Database.SqlQuery<string>($"""SELECT indexdef AS "Value" FROM pg_indexes WHERE indexname = 'IX_Facilities_Location'""").SingleAsync();
        Assert.Contains("USING gist", index);
    }

    [Fact, UT("GetCourtSuggestionsAsync", 'N', "Cơ sở A cách ~5,2 km, B cách ~57 km, C chưa có tọa độ; người chơi bán kính 10 km", "userId", "200; có A (DistanceKm ~5,2) và C (không có khoảng cách), không có B (ngoài bán kính)")]
    public async Task CourtSuggestions_radiusAndDistanceFromPostGis()
    {
        var (a, b, c, ca, cb, cc, sport) = await Venues();
        await Slot(ca, Hour(30)); await Slot(cb, Hour(30)); await Slot(cc, Hour(30));
        var u = await Player(sport);
        var r = await Svc<IRecommendationService>().GetCourtSuggestionsAsync(u.Id, 30); Is(r, 200);
        var hitA = Assert.Single(r.Data!, x => x.FacilityId == a.Id); Assert.InRange(hitA.DistanceKm!.Value, 5.0, 5.4);
        Assert.DoesNotContain(r.Data!, x => x.FacilityId == b.Id);
        Assert.Null(Assert.Single(r.Data!, x => x.FacilityId == c.Id).DistanceKm);
        Assert.True(r.Data!.FindIndex(x => x.FacilityId == a.Id) < r.Data!.FindIndex(x => x.FacilityId == c.Id));
    }

    [Fact, UT("GetRecommendedAsync", 'N', "Kèo ở cơ sở A (~5,2 km) và kèo ở cơ sở B (~57 km), người chơi bán kính 10 km", "userId", "200; kèo A có lý do \"Cách bạn ... km\", kèo B không")]
    public async Task LfgRecommend_distanceFromPostGis()
    {
        var (_, _, _, ca, cb, _, sport) = await Venues();
        var h = await User(balance: 1_000_000);
        // Cùng chủ kèo nên 2 ca phải khác giờ (BE chặn tạo kèo trùng khung giờ với lịch chơi của chủ kèo)
        var sa = await Slot(ca, Hour(72), price: 150_000); var sb = await Slot(cb, Hour(75), price: 150_000);
        var cardA = (await Lfg.CreateAsync(h.Id, new() { CourtSlotId = sa.Id, SlotsNeeded = 2 })).Data!.Id;
        var cardB = (await Lfg.CreateAsync(h.Id, new() { CourtSlotId = sb.Id, SlotsNeeded = 2 })).Data!.Id;
        var u = await Player(sport);
        var r = await Lfg.GetRecommendedAsync(u.Id, 50); Is(r, 200);
        Assert.Contains(Assert.Single(r.Data!, x => x.Card.Id == cardA).Reasons, x => x.StartsWith("Cách bạn"));
        var far = r.Data!.SingleOrDefault(x => x.Card.Id == cardB);
        if (far != null) Assert.DoesNotContain(far.Reasons, x => x.StartsWith("Cách bạn"));
    }

    [Fact, UT("SearchFacilitiesAdvancedAsync", 'N', "Cơ sở A cách ~5,2 km", "Lat / Lng người dùng, keyword = tên A", "200; DistanceKm của A ~5,2 (ST_Distance trên DB)")]
    public async Task FacilitySearch_distanceFromPostGis()
    {
        var (a, _, _, _, _, _, _) = await Venues();
        var r = await Svc<IFacilityService>().SearchFacilitiesAdvancedAsync(new() { Lat = UserLat, Lng = UserLng, RadiusKm = 10, Keyword = a.Name }); Is(r, 200);
        Assert.InRange(Assert.Single(r.Data!.Items, x => x.Id == a.Id).DistanceKm!.Value, 5.0, 5.4);
    }

    [Fact, UT("SearchAsync", 'N', "Kèo ở cơ sở A (~5,2 km)", "Lat / Lng người dùng, sortBy = nearest", "200; DistanceKm của kèo ~5,2 (ST_Distance trên DB)")]
    public async Task LfgSearch_distanceFromPostGis()
    {
        var (_, _, _, ca, _, _, _) = await Venues();
        var h = await User(balance: 1_000_000); var sa = await Slot(ca, Hour(72), price: 150_000);
        var card = (await Lfg.CreateAsync(h.Id, new() { CourtSlotId = sa.Id, SlotsNeeded = 2, Description = $"Gần {sa.Id:N}" })).Data!.Id;
        var r = await Lfg.SearchAsync(new() { Lat = UserLat, Lng = UserLng, RadiusKm = 10, SortBy = "nearest", Keyword = sa.Id.ToString("N") }); Is(r, 200);
        Assert.InRange(Assert.Single(r.Data!.Items, x => x.Id == card).DistanceKm!.Value, 5.0, 5.4);
    }

    [Fact, UT("CreateAsync", 'N', "Người chơi cùng môn, rảnh cả tuần, vị trí cách cơ sở A ~5,2 km (bán kính 10 km)", "Tạo kèo ở A", "201; người chơi nhận \"Có kèo phù hợp với bạn\" kèm lý do \"Cách bạn ... km\" (khoảng cách tính trên DB)")]
    public async Task NotifyMatching_distanceFromPostGis()
    {
        var (_, _, _, ca, _, _, sport) = await Venues();
        var u = await Player(sport);
        var h = await User(balance: 1_000_000); var sa = await Slot(ca, Hour(72), price: 150_000);
        Is(await Lfg.CreateAsync(h.Id, new() { CourtSlotId = sa.Id, SlotsNeeded = 2 }), 201);
        await using var db = Db();
        var n = await db.NotificationLogs.SingleAsync(x => x.UserId == u.Id && x.Title == "Có kèo phù hợp với bạn");
        Assert.Contains("Cách bạn", n.Body);
    }

    [Fact, UT("GetDetailAsync", 'N', "Kèo ở cơ sở A (21.03, 105.90) trên cột geography", "cardId", "200; Latitude / Longitude đọc đúng qua ST_Y / ST_X(geometry(...))")]
    public async Task LfgDetail_readsCoordinates()
    {
        var (_, _, _, ca, _, _, _) = await Venues();
        var h = await User(balance: 1_000_000); var sa = await Slot(ca, Hour(72), price: 150_000);
        var card = (await Lfg.CreateAsync(h.Id, new() { CourtSlotId = sa.Id, SlotsNeeded = 2 })).Data!.Id;
        var r = await Lfg.GetDetailAsync(card, null); Is(r, 200);
        Assert.Equal(21.03, r.Data!.Latitude!.Value, 6); Assert.Equal(105.90, r.Data.Longitude!.Value, 6);
    }
}
