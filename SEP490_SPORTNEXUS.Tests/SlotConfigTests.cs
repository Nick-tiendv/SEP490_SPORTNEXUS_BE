using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>
/// Cấu hình ca của sân con: thời lượng ca chỉ lấy từ sân con, job tự sinh ca theo giờ mở cửa + thời lượng + bảng giá của sân
/// (không chép tuần trước), áp dụng lại lịch từ ngày X, % giảm gói định kỳ và cờ IsRecurring khi đặt sân
/// </summary>
public class SlotConfigTests(DbFixture fx) : TestBase(fx)
{
    ICourtSlotService S => Svc<ICourtSlotService>();
    static DateTime VnDay(int addDays) => DateTime.SpecifyKind(DateTime.UtcNow.AddHours(7).Date.AddDays(addDays), DateTimeKind.Unspecified);
    static DateTimeOffset VnAt(int addDays, int hour) => new(VnDay(addDays).AddHours(hour), TimeSpan.FromHours(7));

    static readonly List<SlotPriceRule> GoldenHour = new() { new() { StartTime = TimeSpan.FromHours(17), EndTime = TimeSpan.FromHours(21), Price = 150_000 } };

    async Task SetCourt(Guid courtId, int? slotMinutes = null, List<SlotPriceRule>? rules = null)
    {
        await using var db = Db();
        var c = (await db.Courts.FindAsync(courtId))!;
        c.SlotMinutes = slotMinutes;
        if (rules != null) c.PriceRulesJson = SlotPriceRules.Serialize(rules);
        await db.SaveChangesAsync();
    }

    async Task<List<CourtSlot>> SlotsOn(Guid courtId, int addDays)
    {
        var from = VnAt(addDays, 0).ToUniversalTime(); var to = from.AddDays(1);
        await using var db = Db();
        return await db.CourtSlots.Where(s => s.CourtId == courtId && !s.IsDeleted && s.StartTime >= from && s.StartTime < to).OrderBy(s => s.StartTime).ToListAsync();
    }

    // ---------------- Sinh tay: thời lượng ca chỉ theo sân con
    [Fact, UT("GenerateCourtSlotsAsync", 'A', "Sân con dùng ca 60 phút (theo môn)", "DurationMinutes = 90", "400", "Sân con đang dùng ca 60 phút...")]
    public async Task Generate_durationDiffersFromCourt_400()
    {
        var (o, _, c, _) = await Venue();
        var r = await S.GenerateCourtSlotsAsync(c.Id, o.Id, new() { DateFrom = VnDay(1), DateTo = VnDay(1), DurationMinutes = 90 });
        Is(r, 400, "đang dùng ca 60 phút");
    }

    [Fact, UT("GenerateCourtSlotsAsync", 'N', "Sân con lưu bảng giá giờ vàng 17:00-21:00 giá 150.000đ", "Không gửi priceRules, giờ 15:00-21:00", "201; 4 ca từ 17:00 giá 150.000đ, 2 ca trước giá mặc định")]
    public async Task Generate_usesSavedPriceRules()
    {
        var (o, _, c, _) = await Venue(); await SetCourt(c.Id, rules: GoldenHour);
        Is(await S.GenerateCourtSlotsAsync(c.Id, o.Id, new() { DateFrom = VnDay(1), DateTo = VnDay(1), OpenTime = TimeSpan.FromHours(15), CloseTime = TimeSpan.FromHours(21) }), 201);
        var slots = await SlotsOn(c.Id, 1);
        Assert.Equal(new[] { 100_000m, 100_000m, 150_000m, 150_000m, 150_000m, 150_000m }, slots.Select(s => s.Price));
    }

    [Fact, UT("GenerateCourtSlotsAsync", 'B', "Sân con ca 90 phút, mở cửa tới nửa đêm (FE gửi 23:59 vì API không nhận 24:00)", "Giờ 00:00 - 23:59", "201; 16 ca, ca cuối 22:30 - 24:00")]
    public async Task Generate_closeAt2359_includesLastSlotUntilMidnight()
    {
        var (o, _, c, _) = await Venue(); await SetCourt(c.Id, 90);
        Is(await S.GenerateCourtSlotsAsync(c.Id, o.Id, new() { DateFrom = VnDay(1), DateTo = VnDay(1), OpenTime = TimeSpan.Zero, CloseTime = new TimeSpan(23, 59, 0) }), 201);
        var slots = await SlotsOn(c.Id, 1);
        Assert.Equal(16, slots.Count);
        Assert.Equal(VnAt(2, 0), slots[^1].EndTime);
    }

    // ---------------- Job tự sinh ca
    [Fact, UT("AutoGenerateUpcomingSlotsAsync", 'B', "Cơ sở mở cửa 00:00 - 23:59, sân con ca 90 phút", "days = 2", "Ngày mai 16 ca, ca cuối 22:30 - 24:00")]
    public async Task AutoGenerate_closeAt2359_includesLastSlotUntilMidnight()
    {
        var (_, f, c, _) = await Venue(); await SetCourt(c.Id, 90);
        await using (var db = Db()) { var fa = (await db.Facilities.FindAsync(f.Id))!; fa.OpenTime = TimeSpan.Zero; fa.CloseTime = new TimeSpan(23, 59, 0); await db.SaveChangesAsync(); }
        await S.AutoGenerateUpcomingSlotsAsync(Now, 2, default, c.Id);
        var day1 = await SlotsOn(c.Id, 1);
        Assert.Equal(16, day1.Count);
        Assert.Equal(VnAt(2, 0), day1[^1].EndTime);
    }

    [Fact, UT("AutoGenerateUpcomingSlotsAsync", 'N', "Ngày mai có ca 120 phút (cấu hình cũ), sân con đổi sang ca 60 phút", "days = 9", "Ngày +8 sinh ca 60 phút từ 05:00 (không chép ca 120 phút của tuần trước)")]
    public async Task AutoGenerate_doesNotCopyPreviousWeek()
    {
        var (_, _, c, _) = await Venue();
        await Slot(c, VnAt(1, 5), 120); await Slot(c, VnAt(1, 7), 240, status: CourtSlotStatus.Booked);
        await S.AutoGenerateUpcomingSlotsAsync(Now, 9, default, c.Id);
        var day8 = await SlotsOn(c.Id, 8);
        Assert.Equal(18, day8.Count); // 05:00 - 23:00, ca 60 phút
        Assert.All(day8, s => { Assert.Equal(60, (s.EndTime - s.StartTime).TotalMinutes); Assert.Equal(CourtSlotStatus.Available, s.Status); });
    }

    [Fact, UT("AutoGenerateUpcomingSlotsAsync", 'N', "Sân con ca 90 phút, bảng giá giờ vàng 17:00-21:00 giá 150.000đ", "days = 2", "Ca 90 phút; ca bắt đầu 17:00 / 18:30 / 20:00 giá 150.000đ")]
    public async Task AutoGenerate_usesCourtMinutesAndPriceRules()
    {
        var (_, _, c, _) = await Venue(); await SetCourt(c.Id, 90, GoldenHour);
        await S.AutoGenerateUpcomingSlotsAsync(Now, 2, default, c.Id);
        var day1 = await SlotsOn(c.Id, 1);
        Assert.Equal(12, day1.Count); // 05:00 - 23:00 = 18h = 12 ca 90 phút
        Assert.All(day1, s => Assert.Equal(90, (s.EndTime - s.StartTime).TotalMinutes));
        Assert.Equal(3, day1.Count(s => s.Price == 150_000m));
    }

    [Fact, UT("AutoGenerateUpcomingSlotsAsync", 'N', "Ngày mai đã sinh ca rồi bị xóa hết", "Chạy lại days = 2", "Ngày mai được sinh lại")]
    public async Task AutoGenerate_regeneratesFullyDeletedDay()
    {
        var (_, _, c, _) = await Venue();
        await S.AutoGenerateUpcomingSlotsAsync(Now, 2, default, c.Id);
        await using (var db = Db())
        {
            var from = VnAt(1, 0).ToUniversalTime();
            await db.CourtSlots.Where(s => s.CourtId == c.Id && s.StartTime >= from).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsDeleted, true));
        }
        Assert.Empty(await SlotsOn(c.Id, 1));
        Assert.True(await S.AutoGenerateUpcomingSlotsAsync(Now, 2, default, c.Id) > 0);
        Assert.Equal(18, (await SlotsOn(c.Id, 1)).Count);
    }

    // ---------------- Áp dụng lại lịch từ ngày X
    [Fact, UT("RegenerateFromAsync", 'N', "Ngày mai có ca 60 phút, ca 05:00 đã đặt; sân con đổi sang ca 120 phút", "fromDate = ngày mai, days = 3", "200; ca trống cũ bị xóa, ca mới 120 phút, ca đã đặt giữ nguyên")]
    public async Task Regenerate_keepsBookedAndUsesNewLength()
    {
        var (o, _, c, _) = await Venue();
        await S.AutoGenerateUpcomingSlotsAsync(Now, 3, default, c.Id);
        Guid bookedId;
        await using (var db = Db())
        {
            var first = VnAt(1, 5).ToUniversalTime();
            var booked = await db.CourtSlots.FirstAsync(s => s.CourtId == c.Id && !s.IsDeleted && s.StartTime == first);
            booked.Status = CourtSlotStatus.Booked; bookedId = booked.Id;
            await db.SaveChangesAsync();
        }
        await SetCourt(c.Id, 120);

        Is(await S.RegenerateFromAsync(c.Id, o.Id, VnDay(1), 3), 200, "Đã áp dụng lại lịch");
        var day1 = await SlotsOn(c.Id, 1);
        Assert.Contains(day1, s => s.Id == bookedId && s.Status == CourtSlotStatus.Booked);
        var fresh = day1.Where(s => s.Id != bookedId).ToList();
        Assert.NotEmpty(fresh);
        Assert.All(fresh, s => Assert.Equal(120, (s.EndTime - s.StartTime).TotalMinutes));
        Assert.All(fresh, s => Assert.True(s.StartTime >= day1.First(b => b.Id == bookedId).EndTime)); // không chồng lên ca đã đặt
    }

    [Fact, UT("RegenerateFromAsync", 'A', "", "fromDate = hôm qua", "400", "Không thể áp dụng lại cho ngày đã qua")]
    public async Task Regenerate_pastDate_400() { var (o, _, c, _) = await Venue(); Is(await S.RegenerateFromAsync(c.Id, o.Id, VnDay(-1), 35), 400, "ngày đã qua"); }

    [Fact, UT("RegenerateFromAsync", 'A', "Sân con của chủ sân khác", "ownerId khác", "403")]
    public async Task Regenerate_otherOwner_403() { var (_, _, c, _) = await Venue(); var other = await Owner(); Is(await S.RegenerateFromAsync(c.Id, other.Id, null, 35), 403); }

    // ---------------- % giảm gói định kỳ + IsRecurring
    async Task<List<CourtSlot>> Weekly(Court c, int n, int minutes = 60)
    {
        var t = Hour(72); var list = new List<CourtSlot>();
        for (int i = 0; i < n; i++) list.Add(await Slot(c, t.AddDays(i * 7), minutes, 100_000));
        return list;
    }

    [Fact, UT("CreateBookingAsync", 'N', "Cơ sở RecurringDiscountPercent = 15; 4 ca cùng giờ, 4 tuần liên tiếp, mỗi ca 100.000đ", "courtSlotIds = 4 ca", "201; mỗi đơn 85.000đ")]
    public async Task Package_customPercent()
    {
        var (_, f, c, _) = await Venue();
        await using (var db = Db()) { (await db.Facilities.FindAsync(f.Id))!.RecurringDiscountPercent = 15; await db.SaveChangesAsync(); }
        var slots = await Weekly(c, 4); var u = await User(balance: 500_000);
        Is(await Svc<IBookingService>().CreateBookingAsync(u.Id, new() { CourtSlotIds = slots.Select(s => s.Id).ToList(), IsRecurring = true }), 201, "Giảm 15%");
        var ids = slots.Select(s => s.Id).ToList();
        await using var db2 = Db();
        Assert.All(await db2.Bookings.Where(b => ids.Contains(b.CourtSlotId)).ToListAsync(), b => Assert.Equal(85_000m, b.TotalAmount));
    }

    [Fact, UT("CreateBookingAsync", 'A', "3 ca cùng giờ, 3 tuần liên tiếp", "IsRecurring = true", "400; không trừ tiền", "Không đặt được gói định kỳ: Gói định kỳ cần ít nhất 4 buổi...")]
    public async Task IsRecurring_brokenPackage_400()
    {
        var (_, _, c, _) = await Venue(); var slots = await Weekly(c, 3); var u = await User(balance: 500_000);
        Is(await Svc<IBookingService>().CreateBookingAsync(u.Id, new() { CourtSlotIds = slots.Select(s => s.Id).ToList(), IsRecurring = true }), 400, "ít nhất 4 buổi");
        Assert.Equal(500_000m, (await WalletOf(u.Id))[0]);
        await using var db = Db();
        Assert.All(await db.CourtSlots.Where(s => slots.Select(x => x.Id).Contains(s.Id)).ToListAsync(), s => Assert.Equal(CourtSlotStatus.Available, s.Status));
    }

    [Fact, UT("CreateBookingAsync", 'A', "4 tuần liên tiếp nhưng tuần 3 ca 120 phút", "IsRecurring = true", "400", "...khác buổi đầu (60 phút)...")]
    public async Task IsRecurring_differentLength_400()
    {
        var (_, _, c, _) = await Venue(); var t = Hour(72); var u = await User(balance: 500_000);
        var slots = new List<CourtSlot>();
        for (int i = 0; i < 4; i++) slots.Add(await Slot(c, t.AddDays(i * 7), i == 2 ? 120 : 60, 100_000));
        Is(await Svc<IBookingService>().CreateBookingAsync(u.Id, new() { CourtSlotIds = slots.Select(s => s.Id).ToList(), IsRecurring = true }), 400, "dài bằng nhau");
    }

    // ---------------- Cấu hình % giảm của cơ sở
    [Fact, UT("UpdateFacilityAsync", 'B', "Chủ sân sở hữu cơ sở", "RecurringDiscountPercent = 51", "400", "Mức giảm gói định kỳ phải từ 0 đến 50%")]
    public async Task Facility_percentOver50_400() { var (o, f, _, _) = await Venue(); Is(await Svc<IFacilityService>().UpdateFacilityAsync(f.Id, o.Id, new() { RecurringDiscountPercent = 51 }), 400, "0 đến 50%"); }

    [Fact, UT("UpdateFacilityAsync", 'N', "Cơ sở 0%", "FE cũ gửi IsBulkDiscountEnabled = true", "200; RecurringDiscountPercent = 10, IsBulkDiscountEnabled = true")]
    public async Task Facility_legacyFlag_sets10()
    {
        var (o, f, _, _) = await Venue();
        var r = await Svc<IFacilityService>().UpdateFacilityAsync(f.Id, o.Id, new() { IsBulkDiscountEnabled = true }); Is(r, 200);
        Assert.Equal(10, r.Data!.RecurringDiscountPercent); Assert.True(r.Data.IsBulkDiscountEnabled);
    }
}
