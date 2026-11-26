using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>
/// Sửa luồng Cơ sở / Sân & Giá / Ca sân của chủ sân (docs/LUONG_CO_SO_SAN_CA_CHU_SAN.md mục 6):
/// khóa dòng khi khóa / xóa ca, status tùy chọn khi đổi giá ca, cảnh báo ca bị tự sinh lại, sinh ca theo cơ sở,
/// cờ SlotConfigChanged, ẩn sân con / lưới ca của cơ sở chưa duyệt với người ngoài, xóa mềm ảnh khi thay danh sách ảnh
/// </summary>
public class FacilityCourtSlotFixTests(DbFixture fx) : TestBase(fx)
{
    ICourtSlotService S => Svc<ICourtSlotService>();
    static DateTime VnDay(int addDays) => DateTime.SpecifyKind(DateTime.UtcNow.AddHours(7).Date.AddDays(addDays), DateTimeKind.Unspecified);
    static DateTimeOffset VnAt(int addDays, int hour) => new(VnDay(addDays).AddHours(hour), TimeSpan.FromHours(7));
    static GenerateCourtSlotsRequest Gen() => new() { DateFrom = VnDay(1), DateTo = VnDay(1), OpenTime = TimeSpan.FromHours(6), CloseTime = TimeSpan.FromHours(10), Price = 100_000 };

    async Task<CourtSlot> Reload(Guid slotId)
    {
        await using var db = Db();
        return await db.CourtSlots.AsNoTracking().FirstAsync(s => s.Id == slotId);
    }

    /// <summary>
    /// Giả lập khách đang đặt ca: 1 kết nối khác khóa dòng ca, chạy <paramref name="ownerAction"/> của chủ sân,
    /// rồi chuyển ca sang Booked và commit. Trả kết quả của thao tác chủ sân
    /// </summary>
    async Task<T> WhileBooking<T>(Guid slotId, Func<Task<T>> ownerAction)
    {
        await using var db = Db();
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"CourtSlots\" WHERE \"Id\" = {slotId} FOR UPDATE");
        var owner = Task.Run(ownerAction);
        await Task.Delay(700); // thao tác của chủ sân phải chờ khóa của khách
        await db.CourtSlots.Where(s => s.Id == slotId).ExecuteUpdateAsync(u => u.SetProperty(s => s.Status, CourtSlotStatus.Booked));
        await tx.CommitAsync();
        return await owner;
    }

    // ---------------- 6.1 Khóa dòng ca
    [Fact, UT("UpdateSlotStatusAsync", 'A', "Ca trống, khách đang đặt (giữ khóa ca) rồi đặt xong", "Status = Maintenance", "400; ca giữ Booked", "Ca sân này đang có khách đặt.")]
    public async Task UpdateSlotStatus_waitsForBooking_doesNotOverwriteBooked()
    {
        var (o, _, c, _) = await Venue(); var sl = await Slot(c, VnAt(1, 18));
        var r = await WhileBooking(sl.Id, () => S.UpdateSlotStatusAsync(sl.Id, o.Id, new() { Status = CourtSlotStatus.Maintenance }));
        Is(r, 400, "có khách đặt");
        Assert.Equal(CourtSlotStatus.Booked, (await Reload(sl.Id)).Status);
    }

    [Fact, UT("DeleteSlotAsync", 'A', "Ca trống, khách đang đặt rồi đặt xong", "slotId", "400; ca không bị xóa", "Ca sân đang có khách đặt, không thể xóa")]
    public async Task DeleteSlot_waitsForBooking_doesNotDeleteBooked()
    {
        var (o, _, c, _) = await Venue(); var sl = await Slot(c, VnAt(1, 18));
        var r = await WhileBooking(sl.Id, () => S.DeleteSlotAsync(sl.Id, o.Id));
        Is(r, 400, "có khách đặt");
        Assert.False((await Reload(sl.Id)).IsDeleted);
    }

    [Fact, UT("BulkUpdateSlotsAsync", 'A', "1 ca trống, khách đang đặt rồi đặt xong", "Action = LOCK", "200; khóa 0/1 ca, ca giữ Booked", "Đã khóa 0/1 ca")]
    public async Task BulkLock_waitsForBooking_skipsBookedSlot()
    {
        var (o, f, c, _) = await Venue(); var sl = await Slot(c, VnAt(1, 18));
        var r = await WhileBooking(sl.Id, () => S.BulkUpdateSlotsAsync(f.Id, o.Id, new() { Action = "LOCK", DateFrom = VnDay(1), DateTo = VnDay(1) }));
        Is(r, 200, "0/1");
        Assert.Equal(CourtSlotStatus.Booked, (await Reload(sl.Id)).Status);
    }

    [Fact, UT("BulkUpdateSlotsAsync", 'A', "1 ca trống, khách đang đặt rồi đặt xong", "Action = SET_PRICE, Price = 200.000", "200; giá ca đã đặt giữ nguyên", "Đã đổi giá 0/1 ca")]
    public async Task BulkSetPrice_waitsForBooking_keepsBookedPrice()
    {
        var (o, f, c, _) = await Venue(); var sl = await Slot(c, VnAt(1, 18));
        var r = await WhileBooking(sl.Id, () => S.BulkUpdateSlotsAsync(f.Id, o.Id, new() { Action = "SET_PRICE", Price = 200_000, DateFrom = VnDay(1), DateTo = VnDay(1) }));
        Is(r, 200, "0/1");
        Assert.Equal(100_000, (await Reload(sl.Id)).Price);
    }

    [Fact, UT("BulkDeleteSlotsAsync", 'A', "1 ca trống, khách đang đặt rồi đặt xong", "Khoảng ngày = ngày mai", "200; xóa 0/1 ca, ca đã đặt còn nguyên", "Đã xóa 0/1 ca")]
    public async Task BulkDelete_waitsForBooking_keepsBookedSlot()
    {
        var (o, f, c, _) = await Venue(); var sl = await Slot(c, VnAt(1, 18));
        var r = await WhileBooking(sl.Id, () => S.BulkDeleteSlotsAsync(f.Id, o.Id, new() { DateFrom = VnDay(1), DateTo = VnDay(1) }));
        Is(r, 200, "0/1");
        Assert.False((await Reload(sl.Id)).IsDeleted);
    }

    // ---------------- 6.4 Status tùy chọn
    [Fact, UT("UpdateSlotStatusAsync", 'N', "Ca đang khóa (Maintenance)", "Chỉ Price = 150.000, không gửi Status", "200; ca vẫn khóa, giá mới", "Cập nhật ca sân thành công")]
    public async Task UpdateSlotStatus_priceOnly_keepsMaintenance()
    {
        var (o, _, c, _) = await Venue(); var sl = await Slot(c, VnAt(1, 18), status: CourtSlotStatus.Maintenance);
        var r = await S.UpdateSlotStatusAsync(sl.Id, o.Id, new() { Price = 150_000 });
        Is(r, 200);
        var after = await Reload(sl.Id);
        Assert.Equal(CourtSlotStatus.Maintenance, after.Status);
        Assert.Equal(150_000, after.Price);
    }

    [Fact, UT("UpdateSlotStatusAsync", 'A', "Ca trống", "Không gửi Status và Price", "400", "Vui lòng chọn trạng thái hoặc giá mới cho ca sân")]
    public async Task UpdateSlotStatus_empty_returns400()
    {
        var (o, _, c, _) = await Venue(); var sl = await Slot(c, VnAt(1, 18));
        Is(await S.UpdateSlotStatusAsync(sl.Id, o.Id, new()), 400, "trạng thái hoặc giá");
    }

    [Fact, UT("UpdateSlotStatusAsync", 'A', "Ca đã có khách đặt", "Chỉ Price = 150.000", "400", "Ca sân này đang có khách đặt.")]
    public async Task UpdateSlotStatus_priceOnlyOnBooked_returns400()
    {
        var (o, _, c, _) = await Venue(); var sl = await Slot(c, VnAt(1, 18), status: CourtSlotStatus.Booked);
        Is(await S.UpdateSlotStatusAsync(sl.Id, o.Id, new() { Price = 150_000 }), 400, "có khách đặt");
    }

    // ---------------- 6.2 Cảnh báo ca bị tự sinh lại
    [Fact, UT("BulkDeleteSlotsAsync", 'N', "Cơ sở bật tự sinh ca, ngày mai có 4 ca trống", "Xóa cả ngày mai", "200; WillRegenerate = true, RegenerateDates = [ngày mai]", "hệ thống sẽ tự sinh lại ca")]
    public async Task BulkDelete_wholeDay_warnsRegenerate()
    {
        var (o, f, c, _) = await Venue(); await S.GenerateCourtSlotsAsync(c.Id, o.Id, Gen());
        var r = await S.BulkDeleteSlotsAsync(f.Id, o.Id, new() { DateFrom = VnDay(1), DateTo = VnDay(1) });
        Is(r, 200, "tự sinh lại");
        Assert.True(r.Data!.WillRegenerate);
        Assert.Equal(new[] { VnDay(1).Date }, r.Data.RegenerateDates);
    }

    [Fact, UT("BulkDeleteSlotsAsync", 'N', "Ngày mai có 4 ca trống", "Chỉ xóa ca 06:00 - 08:00", "200; WillRegenerate = false (ngày còn ca)", "Đã xóa 2/2 ca")]
    public async Task BulkDelete_partOfDay_noWarning()
    {
        var (o, f, c, _) = await Venue(); await S.GenerateCourtSlotsAsync(c.Id, o.Id, Gen());
        var r = await S.BulkDeleteSlotsAsync(f.Id, o.Id, new() { DateFrom = VnDay(1), DateTo = VnDay(1), StartTime = TimeSpan.FromHours(6), EndTime = TimeSpan.FromHours(8) });
        Is(r, 200, "2/2");
        Assert.False(r.Data!.WillRegenerate);
    }

    [Fact, UT("BulkDeleteSlotsAsync", 'N', "Cơ sở tắt tự sinh ca, ngày mai có 4 ca trống", "Xóa cả ngày mai", "200; WillRegenerate = false")]
    public async Task BulkDelete_autoGenerateOff_noWarning()
    {
        var (o, f, c, _) = await Venue(); await S.GenerateCourtSlotsAsync(c.Id, o.Id, Gen());
        await using (var db = Db()) await db.Facilities.Where(x => x.Id == f.Id).ExecuteUpdateAsync(u => u.SetProperty(x => x.AutoGenerateSlots, false));
        var r = await S.BulkDeleteSlotsAsync(f.Id, o.Id, new() { DateFrom = VnDay(1), DateTo = VnDay(1) });
        Is(r, 200);
        Assert.False(r.Data!.WillRegenerate);
    }

    [Fact, UT("DeleteSlotAsync", 'N', "Ngày mai sân chỉ có 1 ca", "slotId", "200; WillRegenerate = true", "hệ thống sẽ tự sinh lại ca")]
    public async Task DeleteLastSlotOfDay_warnsRegenerate()
    {
        var (o, _, c, _) = await Venue(); var sl = await Slot(c, VnAt(1, 18));
        var r = await S.DeleteSlotAsync(sl.Id, o.Id);
        Is(r, 200, "tự sinh lại");
        Assert.Contains("\"WillRegenerate\":true", System.Text.Json.JsonSerializer.Serialize(r.Data));
    }

    // ---------------- 6.3 Sinh ca theo cơ sở
    [Fact, UT("AutoGenerateUpcomingSlotsAsync", 'N', "2 cơ sở đã duyệt, chưa có ca", "days = 2, facilityId = cơ sở 1", "Chỉ cơ sở 1 có ca")]
    public async Task AutoGenerate_byFacility_onlyThatFacility()
    {
        var (_, f1, c1, _) = await Venue();
        var (_, _, c2, _) = await Venue();
        Assert.True(await S.AutoGenerateUpcomingSlotsAsync(DateTimeOffset.UtcNow, 2, default, facilityId: f1.Id) > 0);
        await using var db = Db();
        Assert.True(await db.CourtSlots.AnyAsync(s => s.CourtId == c1.Id));
        Assert.False(await db.CourtSlots.AnyAsync(s => s.CourtId == c2.Id));
    }

    [Fact, UT("AutoGenerateUpcomingSlotsAsync", 'N', "Cơ sở chờ duyệt có sân con, chưa có ca; Admin duyệt", "days = 2, facilityId", "Trước duyệt: 0 ca; sau duyệt: có ca")]
    public async Task AutoGenerate_afterApprove_generates()
    {
        var o = await Owner(); var s = await Sport(); var f = await Facility(o, approved: false); await Court(f, s);
        Assert.Equal(0, await S.AutoGenerateUpcomingSlotsAsync(DateTimeOffset.UtcNow, 2, default, facilityId: f.Id));
        Is(await Svc<IAdminFacilityService>().ApproveAsync((await User("Admin")).Id, f.Id), 200);
        Assert.True(await S.AutoGenerateUpcomingSlotsAsync(DateTimeOffset.UtcNow, 2, default, facilityId: f.Id) > 0);
    }

    // ---------------- 6.5 SlotConfigChanged
    [Fact, UT("UpdateCourtAsync", 'N', "Sân con giá mặc định 100.000", "DefaultPrice = 120.000", "200; SlotConfigChanged = true", "Áp dụng lại từ ngày")]
    public async Task UpdateCourt_defaultPrice_flagsSlotConfig()
    {
        var (o, f, c, _) = await Venue();
        var r = await Svc<ICourtService>().UpdateCourtAsync(f.Id, c.Id, o.Id, new() { DefaultPrice = 120_000 });
        Is(r, 200, "Áp dụng lại từ ngày");
        Assert.True(r.Data!.SlotConfigChanged);
    }

    [Fact, UT("UpdateCourtAsync", 'N', "Sân con", "Chỉ đổi tên", "200; SlotConfigChanged = false", "Cập nhật sân con thành công")]
    public async Task UpdateCourt_nameOnly_noFlag()
    {
        var (o, f, c, _) = await Venue();
        var r = await Svc<ICourtService>().UpdateCourtAsync(f.Id, c.Id, o.Id, new() { Name = "Sân đổi tên " + Guid.NewGuid().ToString("N")[..6] });
        Is(r, 200);
        Assert.False(r.Data!.SlotConfigChanged);
    }

    [Fact, UT("UpdateFacilityAsync", 'N', "Cơ sở mở 05:00 - 23:00", "OpenTime = 06:00, CloseTime = 22:00", "200; SlotConfigChanged = true", "Giờ mở cửa mới áp dụng cho các ca sinh từ bây giờ")]
    public async Task UpdateFacility_hours_flagsSlotConfig()
    {
        var (o, f, _, _) = await Venue();
        var r = await Svc<IFacilityService>().UpdateFacilityAsync(f.Id, o.Id, new() { OpenTime = TimeSpan.FromHours(6), CloseTime = TimeSpan.FromHours(22) });
        Is(r, 200, "Giờ mở cửa mới");
        Assert.True(r.Data!.SlotConfigChanged);
    }

    [Fact, UT("UpdateFacilityAsync", 'N', "Cơ sở mở 05:00 - 23:00", "Gửi lại đúng giờ cũ", "200; SlotConfigChanged = false")]
    public async Task UpdateFacility_sameHours_noFlag()
    {
        var (o, f, _, _) = await Venue();
        var r = await Svc<IFacilityService>().UpdateFacilityAsync(f.Id, o.Id, new() { OpenTime = TimeSpan.FromHours(5), CloseTime = TimeSpan.FromHours(23) });
        Is(r, 200);
        Assert.False(r.Data!.SlotConfigChanged);
    }

    // ---------------- 6.7 Ẩn với người ngoài
    [Fact, UT("GetCourtsByFacilityAsync", 'A', "Cơ sở chờ duyệt có 1 sân con", "Không đăng nhập", "404", "Không tìm thấy cơ sở thể thao")]
    public async Task GetCourts_pendingFacility_anonymous404_owner200()
    {
        var o = await Owner(); var s = await Sport(); var f = await Facility(o, approved: false); await Court(f, s);
        var svc = Svc<ICourtService>();
        Is(await svc.GetCourtsByFacilityAsync(f.Id), 404);
        Is(await svc.GetCourtsByFacilityAsync(f.Id, o.Id), 200);
        Is(await svc.GetCourtsByFacilityAsync(f.Id, Guid.NewGuid(), isAdmin: true), 200);
    }

    [Fact, UT("GetCourtDetailAsync", 'A', "Cơ sở bị khóa", "Không đăng nhập", "404", "Không tìm thấy sân con trong cơ sở này")]
    public async Task GetCourtDetail_lockedFacility_anonymous404_owner200()
    {
        var o = await Owner(); var s = await Sport(); var f = await Facility(o, locked: true); var c = await Court(f, s);
        var svc = Svc<ICourtService>();
        Is(await svc.GetCourtDetailAsync(f.Id, c.Id), 404);
        Is(await svc.GetCourtDetailAsync(f.Id, c.Id, o.Id), 200);
    }

    [Fact, UT("GetTimeGridAsync", 'A', "Cơ sở chờ duyệt", "Người khác xem lưới ca", "404; chủ sân xem được", "Không tìm thấy sân con")]
    public async Task GetTimeGrid_pendingFacility_otherUser404_owner200()
    {
        var o = await Owner(); var s = await Sport(); var f = await Facility(o, approved: false); var c = await Court(f, s);
        Is(await S.GetTimeGridAsync(c.Id, VnDay(1), Guid.NewGuid()), 404);
        Is(await S.GetTimeGridAsync(c.Id, VnDay(1), o.Id), 200);
    }

    // ---------------- 6.8 Ảnh, tiện ích
    [Fact, UT("UpdateFacilityAsync", 'N', "Cơ sở có 1 ảnh", "ImageUrls = [ảnh mới]", "200; ảnh cũ xóa mềm (còn trong DB), ảnh mới là ảnh đại diện")]
    public async Task UpdateFacility_replaceImages_softDeletesOld()
    {
        var (o, f, _, _) = await Venue();
        var old = await Add(new FacilityImage { Id = Guid.NewGuid(), FacilityId = f.Id, ImageUrl = "https://img/old.jpg", IsThumbnail = true });
        var r = await Svc<IFacilityService>().UpdateFacilityAsync(f.Id, o.Id, new() { ImageUrls = new() { "https://img/new.jpg" } });
        Is(r, 200);
        Assert.Equal(new[] { "https://img/new.jpg" }, r.Data!.Images);
        await using var db = Db();
        var kept = await db.FacilityImages.AsNoTracking().FirstAsync(i => i.Id == old.Id);
        Assert.True(kept.IsDeleted);
        Assert.False(kept.IsThumbnail);
    }
}
