using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>
/// Đợt giá đặc biệt (Lễ / Tết / Sale) của cơ sở: validate, chống chồng lấn, đổi giá ca trống khi tạo / sửa / xóa (giữ giá ca đã có khách),
/// đợt đang diễn ra / đã kết thúc, job tự sinh ca / áp dụng lại từ ngày / sinh tay dùng giá đợt, quyền chủ sân
/// </summary>
public class PricePeriodTests(DbFixture fx) : TestBase(fx)
{
    IPricePeriodService P => Svc<IPricePeriodService>();
    ICourtSlotService S => Svc<ICourtSlotService>();
    static DateTime VnDay(int addDays) => DateTime.SpecifyKind(DateTime.UtcNow.AddHours(7).Date.AddDays(addDays), DateTimeKind.Unspecified);
    static DateTimeOffset VnAt(int addDays, int hour) => new(VnDay(addDays).AddHours(hour), TimeSpan.FromHours(7));
    static TimeSpan H(int h) => TimeSpan.FromHours(h);

    static PricePeriodRequest Req(int from = 1, int to = 3, decimal price = 300_000, int? start = null, int? end = null, List<Guid>? courts = null, string name = "Phụ thu Tết") => new()
    {
        Name = name, FromDate = VnDay(from), ToDate = VnDay(to), Price = price, CourtIds = courts,
        StartTime = start.HasValue ? H(start.Value) : null, EndTime = end.HasValue ? H(end.Value) : null,
    };

    async Task<decimal> PriceOf(Guid slotId)
    {
        await using var db = Db();
        return (await db.CourtSlots.AsNoTracking().FirstAsync(s => s.Id == slotId)).Price;
    }

    async Task<List<CourtSlot>> SlotsOn(Guid courtId, int addDays)
    {
        var from = VnAt(addDays, 0).ToUniversalTime(); var to = from.AddDays(1);
        await using var db = Db();
        return await db.CourtSlots.AsNoTracking().Where(s => s.CourtId == courtId && !s.IsDeleted && s.StartTime >= from && s.StartTime < to).OrderBy(s => s.StartTime).ToListAsync();
    }

    async Task SetGoldenHour(Guid courtId)
    {
        await using var db = Db();
        var c = (await db.Courts.FindAsync(courtId))!;
        c.PriceRulesJson = SlotPriceRules.Serialize(new() { new() { StartTime = H(17), EndTime = H(21), Price = 150_000 } });
        await db.SaveChangesAsync();
    }

    Task<FacilityPricePeriod> Period(Facility f, int from, int to, decimal price, int? start = null, int? end = null, List<Guid>? courts = null) => Add(new FacilityPricePeriod
    {
        Id = Guid.NewGuid(), FacilityId = f.Id, Name = "Đợt cũ", FromDate = VnDay(from), ToDate = VnDay(to), Price = price, CourtIds = courts,
        StartTime = start.HasValue ? H(start.Value) : null, EndTime = end.HasValue ? H(end.Value) : null,
    });

    // ---------------- Validate
    public static TheoryData<string, PricePeriodRequest, string> InvalidRequests => new()
    {
        { "tên rỗng", Req(name: "  "), "tên đợt giá" },
        { "tên quá 100 ký tự", Req(name: new string('a', 101)), "tối đa 100 ký tự" },
        { "bắt đầu hôm qua", Req(from: -1), "không được trước hôm nay" },
        { "kết thúc trước bắt đầu", Req(from: 3, to: 2), "Ngày kết thúc không được trước ngày bắt đầu" },
        { "giờ kết thúc = giờ bắt đầu", Req(start: 18, end: 18), "Khung giờ không hợp lệ" },
        { "giờ kết thúc trước giờ bắt đầu", Req(start: 20, end: 17), "Khung giờ không hợp lệ" },
        { "chỉ nhập giờ bắt đầu", new PricePeriodRequest { Name = "X", FromDate = VnDay(1), ToDate = VnDay(1), Price = 1, StartTime = H(17) }, "nhập đủ giờ bắt đầu và giờ kết thúc" },
        { "giá 0", Req(price: 0), "lớn hơn 0" },
        { "giá âm", Req(price: -5), "lớn hơn 0" },
    };

    [Theory, MemberData(nameof(InvalidRequests)), UT("CreateAsync", 'A', "Chủ sân có cơ sở", "Dữ liệu sai (tên / ngày / giờ / giá)", "400")]
    public async Task Create_invalid_400(string _, PricePeriodRequest req, string msg)
    {
        var (o, f, _, _) = await Venue();
        Is(await P.CreateAsync(f.Id, o.Id, req), 400, msg);
    }

    [Fact, UT("CreateAsync", 'A', "Sân con thuộc cơ sở khác", "courtIds = [sân của cơ sở khác]", "400", "Có sân con không thuộc cơ sở này")]
    public async Task Create_foreignCourt_400()
    {
        var (o, f, _, _) = await Venue();
        var (_, _, other, _) = await Venue();
        Is(await P.CreateAsync(f.Id, o.Id, Req(courts: new() { other.Id })), 400, "không thuộc cơ sở này");
    }

    [Fact, UT("CreateAsync", 'B', "", "Bắt đầu hôm nay, khung 21:00 - 24:00, tên 100 ký tự", "201")]
    public async Task Create_boundaries_201()
    {
        var (o, f, _, _) = await Venue();
        var r = await P.CreateAsync(f.Id, o.Id, Req(from: 0, to: 0, start: 21, end: 24, name: new string('a', 100)));
        Is(r, 201);
        Assert.Equal(H(24), r.Data!.EndTime);
        var list = await P.GetAsync(f.Id, o.Id, null, null, null);
        Assert.Equal(H(24), Assert.Single(list.Data!).EndTime);
    }

    // ---------------- Chồng lấn
    [Fact, UT("CreateAsync", 'A', "Đã có đợt toàn cơ sở 'Phụ thu Tết' ngày +1 → +3", "Đợt mới cho Sân 1 ngày +3 → +5", "409", "Toàn cơ sở đã có đợt 'Phụ thu Tết'")]
    public async Task Overlap_courtVsWholeFacility_409()
    {
        var (o, f, c, _) = await Venue();
        Is(await P.CreateAsync(f.Id, o.Id, Req(1, 3)), 201);
        var r = await P.CreateAsync(f.Id, o.Id, Req(3, 5, courts: new() { c.Id }, name: "Sale"));
        Is(r, 409, $"Toàn cơ sở đã có đợt 'Phụ thu Tết' từ {VnDay(1):dd/MM/yyyy} đến {VnDay(3):dd/MM/yyyy}");
    }

    [Fact, UT("CreateAsync", 'A', "Sân 1 đã có đợt 'Phụ thu Tết' 17:00 - 21:00", "Đợt mới toàn cơ sở, cả ngày", "409", "<Sân 1> đã có đợt 'Phụ thu Tết' ... khung giờ 17:00 - 21:00")]
    public async Task Overlap_wholeFacilityVsCourt_allDayVsTimeRange_409()
    {
        var (o, f, c, _) = await Venue();
        Is(await P.CreateAsync(f.Id, o.Id, Req(1, 2, start: 17, end: 21, courts: new() { c.Id })), 201);
        var r = await P.CreateAsync(f.Id, o.Id, Req(2, 2, name: "Sale"));
        Is(r, 409, $"{c.Name} đã có đợt 'Phụ thu Tết'");
        Assert.Contains("khung giờ 17:00 - 21:00", r.Message);
    }

    [Fact, UT("CreateAsync", 'A', "Sân 1 đã có đợt cả ngày", "Đợt mới Sân 1 khung 18:00 - 19:00 cùng ngày", "409")]
    public async Task Overlap_timeRangeVsAllDay_409()
    {
        var (o, f, c, _) = await Venue();
        Is(await P.CreateAsync(f.Id, o.Id, Req(1, 1, courts: new() { c.Id })), 201);
        Is(await P.CreateAsync(f.Id, o.Id, Req(1, 1, start: 18, end: 19, courts: new() { c.Id })), 409, "đã có đợt");
    }

    [Fact, UT("CreateAsync", 'N', "Sân 1 có đợt 17:00 - 21:00 ngày +1", "Khung 21:00 - 23:00 cùng sân / sân 2 cùng giờ / ngày +2", "201 cả 3 (không chồng)")]
    public async Task NoOverlap_allowed()
    {
        var (o, f, c, s) = await Venue();
        var c2 = await Court(f, s);
        Is(await P.CreateAsync(f.Id, o.Id, Req(1, 1, start: 17, end: 21, courts: new() { c.Id })), 201);
        Is(await P.CreateAsync(f.Id, o.Id, Req(1, 1, start: 21, end: 23, courts: new() { c.Id }, name: "Đêm")), 201);
        Is(await P.CreateAsync(f.Id, o.Id, Req(1, 1, start: 17, end: 21, courts: new() { c2.Id }, name: "Sân 2")), 201);
        Is(await P.CreateAsync(f.Id, o.Id, Req(2, 2, name: "Hôm sau")), 201);
    }

    [Fact, UT("UpdateAsync", 'N', "2 đợt không chồng nhau", "Sửa đợt 1 giữ nguyên / sửa đợt 1 lấn sang đợt 2", "200 (không trùng với chính nó); 409")]
    public async Task Update_overlapExcludesSelf()
    {
        var (o, f, _, _) = await Venue();
        var a = (await P.CreateAsync(f.Id, o.Id, Req(1, 2))).Data!;
        Is(await P.CreateAsync(f.Id, o.Id, Req(4, 5, name: "Sale")), 201);
        Is(await P.UpdateAsync(f.Id, a.Id, o.Id, Req(1, 2, price: 250_000)), 200);
        Is(await P.UpdateAsync(f.Id, a.Id, o.Id, Req(1, 4)), 409, "đã có đợt 'Sale'");
    }

    // ---------------- Tạo / sửa / xóa đổi giá ca
    [Fact, UT("CreateAsync", 'N', "Ngày +2 Sân 1: ca trống 10:00, 17:00; ca đã đặt 18:00; ca khóa 19:00; ca trống 17:00 của Sân 2", "Đợt Sân 1 17:00 - 21:00 giá 300.000", "201; updatedSlots = 1 (17:00), skippedBookedSlots = 2; ca 10:00, Sân 2, ca đã đặt giữ giá")]
    public async Task Create_updatesAvailableOnly()
    {
        var (o, f, c, s) = await Venue();
        var c2 = await Court(f, s);
        var s10 = await Slot(c, VnAt(2, 10)); var s17 = await Slot(c, VnAt(2, 17));
        var booked = await Slot(c, VnAt(2, 18), status: CourtSlotStatus.Booked);
        var locked = await Slot(c, VnAt(2, 19), status: CourtSlotStatus.Maintenance);
        var other = await Slot(c2, VnAt(2, 17));

        var r = await P.CreateAsync(f.Id, o.Id, Req(2, 2, start: 17, end: 21, courts: new() { c.Id }));
        Is(r, 201);
        Assert.Equal(1, r.Data!.UpdatedSlots);
        Assert.Equal(2, r.Data.SkippedBookedSlots);
        Assert.Equal(300_000m, await PriceOf(s17.Id));
        Assert.Equal(100_000m, await PriceOf(s10.Id));
        Assert.Equal(100_000m, await PriceOf(booked.Id));
        Assert.Equal(100_000m, await PriceOf(locked.Id));
        Assert.Equal(100_000m, await PriceOf(other.Id));
    }

    [Fact, UT("UpdateAsync", 'N', "Sân có giờ vàng 17:00 - 21:00 giá 150.000; đợt 17:00 - 21:00 giá 300.000 đang áp cho ca 17:00, 20:00", "Thu hẹp đợt còn 17:00 - 18:00, giá 280.000", "200; ca 17:00 = 280.000, ca 20:00 về giá giờ vàng 150.000, ca đã đặt giữ giá")]
    public async Task Update_narrowing_revertsToRegularPrice()
    {
        var (o, f, c, _) = await Venue(); await SetGoldenHour(c.Id);
        var s17 = await Slot(c, VnAt(2, 17), price: 150_000); var s20 = await Slot(c, VnAt(2, 20), price: 150_000);
        var booked = await Slot(c, VnAt(2, 19), price: 150_000, status: CourtSlotStatus.Booked);
        var p = (await P.CreateAsync(f.Id, o.Id, Req(2, 2, start: 17, end: 21))).Data!;
        Assert.Equal(300_000m, await PriceOf(s20.Id));

        var r = await P.UpdateAsync(f.Id, p.Id, o.Id, Req(2, 2, price: 280_000, start: 17, end: 18));
        Is(r, 200);
        Assert.Equal(2, r.Data!.UpdatedSlots);
        Assert.Equal(1, r.Data.SkippedBookedSlots);
        Assert.Equal(280_000m, await PriceOf(s17.Id));
        Assert.Equal(150_000m, await PriceOf(s20.Id));
        Assert.Equal(150_000m, await PriceOf(booked.Id));
    }

    [Fact, UT("UpdateAsync", 'N', "Đợt ngày +2 đang áp cho ca ngày +2", "Dời đợt sang ngày +3", "200; ca ngày +2 về giá mặc định, ca ngày +3 giá đợt")]
    public async Task Update_moveDates()
    {
        var (o, f, c, _) = await Venue();
        var d2 = await Slot(c, VnAt(2, 8)); var d3 = await Slot(c, VnAt(3, 8));
        var p = (await P.CreateAsync(f.Id, o.Id, Req(2, 2))).Data!;
        Is(await P.UpdateAsync(f.Id, p.Id, o.Id, Req(3, 3)), 200);
        Assert.Equal(100_000m, await PriceOf(d2.Id));
        Assert.Equal(300_000m, await PriceOf(d3.Id));
    }

    [Fact, UT("DeleteAsync", 'N', "Sân giờ vàng 150.000; đợt cả ngày giá 300.000 áp cho ca 08:00, 18:00; ca 09:00 đã đặt", "Xóa đợt", "200; ca 08:00 về 100.000, ca 18:00 về 150.000, skippedBookedSlots = 1; đợt không còn")]
    public async Task Delete_revertsToRegularPrice()
    {
        var (o, f, c, _) = await Venue(); await SetGoldenHour(c.Id);
        var s8 = await Slot(c, VnAt(2, 8)); var s18 = await Slot(c, VnAt(2, 18), price: 150_000);
        var booked = await Slot(c, VnAt(2, 9), status: CourtSlotStatus.Booked);
        var p = (await P.CreateAsync(f.Id, o.Id, Req(2, 2))).Data!;
        Assert.Equal(300_000m, await PriceOf(s8.Id));

        var r = await P.DeleteAsync(f.Id, p.Id, o.Id);
        Is(r, 200, "Đã xóa đợt giá");
        Assert.Equal(2, r.Data!.UpdatedSlots);
        Assert.Equal(1, r.Data.SkippedBookedSlots);
        Assert.Equal(100_000m, await PriceOf(s8.Id));
        Assert.Equal(150_000m, await PriceOf(s18.Id));
        Assert.Equal(100_000m, await PriceOf(booked.Id));
        Assert.Empty((await P.GetAsync(f.Id, o.Id, null, null, null)).Data!);
    }

    // ---------------- Đợt đang diễn ra / đã kết thúc
    [Fact, UT("UpdateAsync", 'N', "Đợt ngày -1 → +2 giá 300.000 đang diễn ra; ca hôm qua (trống) và ca ngày +1", "Giữ ngày bắt đầu, giá 250.000", "200; ca ngày +1 = 250.000, ca đã qua giữ 300.000")]
    public async Task Update_ongoing_onlyFutureSlots()
    {
        var (o, f, c, _) = await Venue();
        var p = await Period(f, -1, 2, 300_000);
        var past = await Slot(c, VnAt(-1, 10), price: 300_000); var future = await Slot(c, VnAt(1, 10), price: 300_000);
        var r = await P.UpdateAsync(f.Id, p.Id, o.Id, Req(-1, 2, price: 250_000));
        Is(r, 200);
        Assert.Equal(1, r.Data!.UpdatedSlots);
        Assert.Equal(250_000m, await PriceOf(future.Id));
        Assert.Equal(300_000m, await PriceOf(past.Id));
    }

    [Fact, UT("UpdateAsync", 'A', "Đợt ngày -1 → +2 đang diễn ra", "Đổi ngày bắt đầu sang hôm nay / ngày kết thúc hôm qua", "400", "không thể đổi ngày bắt đầu; Ngày kết thúc không được trước hôm nay")]
    public async Task Update_ongoing_cannotChangePastStart()
    {
        var (o, f, _, _) = await Venue();
        var p = await Period(f, -1, 2, 300_000);
        Is(await P.UpdateAsync(f.Id, p.Id, o.Id, Req(0, 2)), 400, "không thể đổi ngày bắt đầu");
        Is(await P.UpdateAsync(f.Id, p.Id, o.Id, Req(-1, -1)), 400, "Ngày kết thúc không được trước hôm nay");
    }

    [Fact, UT("UpdateAsync", 'A', "Đợt chưa bắt đầu (ngày +1 → +2)", "Đổi ngày bắt đầu sang hôm qua", "400", "Ngày bắt đầu không được trước hôm nay")]
    public async Task Update_upcoming_cannotMoveToPast()
    {
        var (o, f, _, _) = await Venue();
        var p = (await P.CreateAsync(f.Id, o.Id, Req(1, 2))).Data!;
        Is(await P.UpdateAsync(f.Id, p.Id, o.Id, Req(-1, 2)), 400, "Ngày bắt đầu không được trước hôm nay");
    }

    [Fact, UT("DeleteAsync", 'N', "Đợt ngày -2 → +1 đang diễn ra; ca hôm qua và ngày +1 giá đợt", "Xóa đợt", "200; ca ngày +1 về giá mặc định, ca đã qua giữ giá")]
    public async Task Delete_ongoing_onlyFutureSlots()
    {
        var (o, f, c, _) = await Venue();
        var p = await Period(f, -2, 1, 300_000);
        var past = await Slot(c, VnAt(-1, 10), price: 300_000); var future = await Slot(c, VnAt(1, 10), price: 300_000);
        Is(await P.DeleteAsync(f.Id, p.Id, o.Id), 200);
        Assert.Equal(100_000m, await PriceOf(future.Id));
        Assert.Equal(300_000m, await PriceOf(past.Id));
    }

    [Fact, UT("UpdateAsync", 'A', "Đợt ngày -3 → -1 đã kết thúc", "Sửa / xóa", "400", "Đợt giá đã kết thúc")]
    public async Task Ended_cannotUpdateOrDelete()
    {
        var (o, f, _, _) = await Venue();
        var p = await Period(f, -3, -1, 300_000);
        Is(await P.UpdateAsync(f.Id, p.Id, o.Id, Req(-3, -1)), 400, "Đợt giá đã kết thúc");
        Is(await P.DeleteAsync(f.Id, p.Id, o.Id), 400, "Đợt giá đã kết thúc");
    }

    // ---------------- Sinh ca dùng giá đợt
    [Fact, UT("AutoGenerateUpcomingSlotsAsync", 'N', "Sân giờ vàng 17:00 - 21:00 giá 150.000; đợt ngày +1 khung 18:00 - 20:00 giá 300.000", "days = 2", "Ca 18:00, 19:00 = 300.000; 17:00, 20:00 = 150.000; còn lại 100.000")]
    public async Task AutoGenerate_usesPeriodPrice()
    {
        var (_, f, c, _) = await Venue(); await SetGoldenHour(c.Id);
        await Period(f, 1, 1, 300_000, 18, 20);
        await S.AutoGenerateUpcomingSlotsAsync(Now, 2, default, c.Id);
        var day1 = await SlotsOn(c.Id, 1);
        decimal At(int h) => day1.Single(s => VietnamTime.ToVietnam(s.StartTime).Hour == h).Price;
        Assert.Equal(300_000m, At(18)); Assert.Equal(300_000m, At(19));
        Assert.Equal(150_000m, At(17)); Assert.Equal(150_000m, At(20));
        Assert.Equal(100_000m, At(10));
    }

    [Fact, UT("AutoGenerateUpcomingSlotsAsync", 'N', "Đợt cả ngày +1 của cơ sở khác", "days = 2", "Ca của sân này giữ giá mặc định")]
    public async Task AutoGenerate_ignoresOtherFacilityPeriod()
    {
        var (_, _, c, _) = await Venue();
        var (_, f2, _, _) = await Venue();
        await Period(f2, 1, 1, 300_000);
        await S.AutoGenerateUpcomingSlotsAsync(Now, 2, default, c.Id);
        Assert.All(await SlotsOn(c.Id, 1), s => Assert.Equal(100_000m, s.Price));
    }

    [Fact, UT("RegenerateFromAsync", 'N', "Ngày +1 đã sinh ca, ca 05:00 đã đặt; sau đó thêm đợt cả ngày +1 giá 300.000 (ghi thẳng DB)", "fromDate = ngày +1, days = 3", "200; ca mới ngày +1 = 300.000, ca đã đặt giữ 100.000, ngày +2 giá mặc định")]
    public async Task Regenerate_usesPeriodPrice_keepsBooked()
    {
        var (o, f, c, _) = await Venue();
        await S.AutoGenerateUpcomingSlotsAsync(Now, 3, default, c.Id);
        Guid bookedId;
        await using (var db = Db())
        {
            var first = VnAt(1, 5).ToUniversalTime();
            var booked = await db.CourtSlots.FirstAsync(s => s.CourtId == c.Id && !s.IsDeleted && s.StartTime == first);
            booked.Status = CourtSlotStatus.Booked; bookedId = booked.Id;
            await db.SaveChangesAsync();
        }
        await Period(f, 1, 1, 300_000);

        Is(await S.RegenerateFromAsync(c.Id, o.Id, VnDay(1), 3), 200);
        var day1 = await SlotsOn(c.Id, 1);
        Assert.Equal(100_000m, day1.Single(s => s.Id == bookedId).Price);
        Assert.All(day1.Where(s => s.Id != bookedId), s => Assert.Equal(300_000m, s.Price));
        Assert.All(await SlotsOn(c.Id, 2), s => Assert.Equal(100_000m, s.Price));
    }

    [Fact, UT("GenerateCourtSlotsAsync", 'N', "Ca trống ngày +1 08:00 giá 100.000; đợt cả ngày +1 giá 300.000 (ghi thẳng DB)", "Sinh tay ngày +1 kèm price = 120.000, giờ 08:00 - 10:00", "Ca 08:00 cập nhật 300.000, ca 09:00 mới giá 300.000")]
    public async Task ManualGenerate_periodWinsOverRequestPrice()
    {
        var (o, f, c, _) = await Venue();
        var s8 = await Slot(c, VnAt(1, 8));
        await Period(f, 1, 1, 300_000);
        Is(await S.GenerateCourtSlotsAsync(c.Id, o.Id, new() { DateFrom = VnDay(1), DateTo = VnDay(1), OpenTime = H(8), CloseTime = H(10), Price = 120_000 }), 201);
        Assert.Equal(300_000m, await PriceOf(s8.Id));
        Assert.All(await SlotsOn(c.Id, 1), s => Assert.Equal(300_000m, s.Price));
    }

    // ---------------- Xem danh sách
    [Fact, UT("GetAsync", 'N', "Đợt A toàn cơ sở ngày +1, đợt B Sân 2 ngày +5", "from = +4; courtId = Sân 1", "from = +4 → [B]; courtId = Sân 1 → [A]")]
    public async Task Get_filters()
    {
        var (o, f, c, s) = await Venue();
        var c2 = await Court(f, s);
        Is(await P.CreateAsync(f.Id, o.Id, Req(1, 1, name: "A")), 201);
        Is(await P.CreateAsync(f.Id, o.Id, Req(5, 5, courts: new() { c2.Id }, name: "B")), 201);
        Assert.Equal(new[] { "B" }, (await P.GetAsync(f.Id, o.Id, VnDay(4), null, null)).Data!.Select(p => p.Name));
        Assert.Equal(new[] { "A" }, (await P.GetAsync(f.Id, o.Id, null, VnDay(2), null)).Data!.Select(p => p.Name));
        Assert.Equal(new[] { "A" }, (await P.GetAsync(f.Id, o.Id, null, null, c.Id)).Data!.Select(p => p.Name));
        Assert.Equal(new[] { "A", "B" }, (await P.GetAsync(f.Id, o.Id, null, null, c2.Id)).Data!.Select(p => p.Name));
        Is(await P.GetAsync(f.Id, o.Id, VnDay(3), VnDay(1), null), 400);
    }

    // ---------------- Quyền
    [Fact, UT("CreateAsync", 'A', "Chủ sân khác (không sở hữu cơ sở)", "GET / POST / PUT / DELETE", "403; đợt và giá ca không đổi")]
    public async Task OtherOwner_403()
    {
        var (o, f, c, _) = await Venue();
        var stranger = await Owner();
        var s8 = await Slot(c, VnAt(2, 8));
        var p = (await P.CreateAsync(f.Id, o.Id, Req(2, 2))).Data!;
        Is(await P.GetAsync(f.Id, stranger.Id, null, null, null), 403);
        Is(await P.CreateAsync(f.Id, stranger.Id, Req(4, 4)), 403);
        Is(await P.UpdateAsync(f.Id, p.Id, stranger.Id, Req(2, 2, price: 1)), 403);
        Is(await P.DeleteAsync(f.Id, p.Id, stranger.Id), 403);
        Assert.Equal(300_000m, await PriceOf(s8.Id));
        Assert.Single((await P.GetAsync(f.Id, o.Id, null, null, null)).Data!);
    }

    [Fact, UT("UpdateAsync", 'A', "", "Cơ sở không tồn tại / đợt không tồn tại / đợt của cơ sở khác", "404")]
    public async Task NotFound_404()
    {
        var (o, f, _, _) = await Venue();
        var (o2, f2, _, _) = await Venue();
        var foreign = (await P.CreateAsync(f2.Id, o2.Id, Req(1, 1))).Data!;
        Is(await P.CreateAsync(Guid.NewGuid(), o.Id, Req()), 404);
        Is(await P.UpdateAsync(f.Id, Guid.NewGuid(), o.Id, Req()), 404);
        Is(await P.DeleteAsync(f.Id, foreign.Id, o.Id), 404);
    }
}
