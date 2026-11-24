using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Bookings;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Đặt sân định kỳ: từ 4 buổi cùng sân, cùng thứ + giờ, các tuần liên tiếp là 1 gói (giảm theo RecurringDiscountPercent của cơ sở);
/// gói chỉ hủy được toàn bộ, trước buổi đầu tiên 48h</summary>
public class RecurringBookingTests(DbFixture fx) : TestBase(fx)
{
    IBookingService S => Svc<IBookingService>();

    /// <summary>n ca 60 phút giá 100.000đ trên cùng sân, ca đầu sau firstHours giờ, các ca sau cách nhau gapDays ngày; bulk = cơ sở bật giảm giá gói</summary>
    async Task<(Court court, List<CourtSlot> slots)> Weekly(int n = 4, double firstHours = 72, int gapDays = 7, bool bulk = true)
    {
        var (_, f, c, _) = await Venue(); var t = Hour(firstHours);
        if (bulk) { await using var db = Db(); (await db.Facilities.FindAsync(f.Id))!.RecurringDiscountPercent = 10; await db.SaveChangesAsync(); }
        var slots = new List<CourtSlot>();
        for (int i = 0; i < n; i++) slots.Add(await Slot(c, t.AddDays(i * gapDays), 60, 100_000));
        return (c, slots);
    }

    async Task<List<Booking>> BookingsOf(IEnumerable<CourtSlot> slots)
    {
        var ids = slots.Select(s => s.Id).ToList();
        await using var db = Db(); return await db.Bookings.Where(b => ids.Contains(b.CourtSlotId)).OrderBy(b => b.CreatedAt).ToListAsync();
    }

    async Task<CourtSlotStatus> SlotStatus(Guid id) { await using var db = Db(); return (await db.CourtSlots.FindAsync(id))!.Status; }

    [Fact, UT("CreateBookingAsync", 'N', "Cơ sở RecurringDiscountPercent = 10; 4 ca cùng sân, cùng giờ, 4 tuần liên tiếp, mỗi ca 100.000đ; ví 500.000đ", "courtSlotIds = 4 ca", "201; mỗi đơn 90.000đ (giảm 10%, giá gốc 100.000đ, BULK_BOOKING), tổng 360.000đ, chung 1 mã gói", "Đặt thành công gói 4 buổi định kỳ hằng tuần! Giảm 10% ...")]
    public async Task Package_discount10()
    {
        var (_, slots) = await Weekly(); var u = await User(balance: 500_000);
        var r = await S.CreateBookingAsync(u.Id, new() { CourtSlotIds = slots.Select(s => s.Id).ToList() }); Is(r, 201, "gói 4 buổi");
        var bs = await BookingsOf(slots);
        Assert.Equal(4, bs.Count);
        Assert.All(bs, b => { Assert.Equal(90_000m, b.TotalAmount); Assert.Equal(100_000m, b.OriginalAmount); Assert.Equal("BULK_BOOKING", b.DiscountType); });
        Assert.NotNull(bs[0].RecurringGroupId); Assert.All(bs, b => Assert.Equal(bs[0].RecurringGroupId, b.RecurringGroupId));
        Assert.Equal(new[] { 140_000m, 360_000m }, await WalletOf(u.Id));
    }

    [Fact, UT("CreateBookingAsync", 'B', "Cơ sở RecurringDiscountPercent = 0; 4 ca cùng giờ, 4 tuần liên tiếp", "courtSlotIds = 4 ca", "201; 100% giá gốc (tổng 400.000đ), không DiscountType, vẫn chung 1 mã gói")]
    public async Task BulkDisabled_noDiscountButPackage()
    {
        var (_, slots) = await Weekly(bulk: false); var u = await User(balance: 500_000);
        Is(await S.CreateBookingAsync(u.Id, new() { CourtSlotIds = slots.Select(s => s.Id).ToList() }), 201);
        var bs = await BookingsOf(slots);
        Assert.All(bs, b => { Assert.Equal(100_000m, b.TotalAmount); Assert.Equal(100_000m, b.OriginalAmount); Assert.Null(b.DiscountType); });
        Assert.NotNull(bs[0].RecurringGroupId); Assert.All(bs, b => Assert.Equal(bs[0].RecurringGroupId, b.RecurringGroupId));
        Assert.Equal(new[] { 100_000m, 400_000m }, await WalletOf(u.Id));
    }

    [Fact, UT("CreateBookingAsync", 'B', "3 ca cùng giờ, 3 tuần liên tiếp", "courtSlotIds = 3 ca", "201; không giảm (tổng 300.000đ), không có mã gói")]
    public async Task ThreeWeeks_noDiscount()
    {
        var (_, slots) = await Weekly(3); var u = await User(balance: 500_000);
        Is(await S.CreateBookingAsync(u.Id, new() { CourtSlotIds = slots.Select(s => s.Id).ToList() }), 201);
        var bs = await BookingsOf(slots);
        Assert.All(bs, b => { Assert.Equal(100_000m, b.TotalAmount); Assert.Null(b.RecurringGroupId); });
    }

    [Fact, UT("CreateBookingAsync", 'B', "4 ca cùng giờ nhưng 4 ngày liên tiếp (không cách 7 ngày)", "courtSlotIds = 4 ca", "201; không giảm, tổng 400.000đ")]
    public async Task FourDays_noDiscount()
    {
        var (_, slots) = await Weekly(4, gapDays: 1); var u = await User(balance: 500_000);
        Is(await S.CreateBookingAsync(u.Id, new() { CourtSlotIds = slots.Select(s => s.Id).ToList() }), 201);
        Assert.Equal(new[] { 100_000m, 400_000m }, await WalletOf(u.Id));
    }

    [Fact, UT("CreateBookingAsync", 'B', "4 ca 30 phút liền nhau trong 1 buổi tối", "courtSlotIds = 4 ca", "201; gộp thành 1 đơn, không giảm")]
    public async Task FourConsecutiveSameEvening_noDiscount()
    {
        var (_, _, c, _) = await Venue(); var t = Hour(72);
        var slots = new List<CourtSlot>();
        for (int i = 0; i < 4; i++) slots.Add(await Slot(c, t.AddMinutes(30 * i), 30, 50_000));
        var u = await User(balance: 500_000);
        Is(await S.CreateBookingAsync(u.Id, new() { CourtSlotIds = slots.Select(s => s.Id).ToList() }), 201);
        var b = Assert.Single(await BookingsOf(slots));
        Assert.Equal(200_000m, b.TotalAmount); Assert.Null(b.RecurringGroupId);
    }

    [Fact, UT("CreateBookingAsync", 'B', "4 tuần liên tiếp nhưng tuần 3 ở sân con khác", "courtSlotIds = 4 ca", "201; không giảm")]
    public async Task DifferentCourt_noDiscount()
    {
        var (c, slots) = await Weekly(); var u = await User(balance: 500_000);
        await using (var db = Db())
        {
            var f = await db.Courts.Where(x => x.Id == c.Id).Select(x => new { x.FacilityId, x.CategoryId }).FirstAsync();
            var other = new Court { Id = Guid.NewGuid(), FacilityId = f.FacilityId, CategoryId = f.CategoryId, Name = Uniq("Sân con "), DefaultPrice = 100_000m, Status = CourtStatuses.Active };
            db.Courts.Add(other); await db.SaveChangesAsync();
            (await db.CourtSlots.FindAsync(slots[2].Id))!.CourtId = other.Id; await db.SaveChangesAsync();
        }
        Is(await S.CreateBookingAsync(u.Id, new() { CourtSlotIds = slots.Select(s => s.Id).ToList() }), 201);
        Assert.Equal(new[] { 100_000m, 400_000m }, await WalletOf(u.Id));
    }

    [Fact, UT("CreateBookingAsync", 'A', "Gói 4 tuần hợp lệ", "IsSplitPayment = true, ParticipantIds = 1 bạn", "400; không tạo đơn, không trừ tiền", "Gói đặt sân định kỳ không hỗ trợ chia tiền ...")]
    public async Task Package_splitRejected()
    {
        var (_, slots) = await Weekly(); var u = await User(balance: 500_000); var fr = await User();
        Is(await S.CreateBookingAsync(u.Id, new() { CourtSlotIds = slots.Select(s => s.Id).ToList(), IsSplitPayment = true, ParticipantIds = new() { fr.Id } }), 400, "không hỗ trợ chia tiền");
        Assert.Empty(await BookingsOf(slots)); Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(u.Id));
    }

    [Fact, UT("CreateBookingAsync", 'A', "Gói 4 tuần, ca tuần 4 đã có người đặt", "courtSlotIds = 4 ca", "400; rollback toàn bộ: không tạo đơn nào, không trừ tiền, 3 ca kia vẫn trống", "Ca sân (...) đã có người đặt hoặc đang bảo trì")]
    public async Task OneSlotTaken_rollbackAll()
    {
        var (_, slots) = await Weekly(); var u = await User(balance: 500_000);
        await using (var db = Db()) { (await db.CourtSlots.FindAsync(slots[3].Id))!.Status = CourtSlotStatus.Booked; await db.SaveChangesAsync(); }
        Is(await S.CreateBookingAsync(u.Id, new() { CourtSlotIds = slots.Select(s => s.Id).ToList() }), 400, "đã có người đặt");
        Assert.Empty(await BookingsOf(slots)); Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(u.Id));
        foreach (var s in slots.Take(3)) Assert.Equal(CourtSlotStatus.Available, await SlotStatus(s.Id));
    }

    [Fact, UT("CreateBookingAsync", 'A', "Gói 4 tuần (360.000đ sau giảm), ví chỉ 300.000đ", "courtSlotIds = 4 ca", "400; rollback toàn bộ, không tạo đơn, không trừ tiền", "Số dư không đủ ...")]
    public async Task NotEnoughBalance_rollbackAll()
    {
        var (_, slots) = await Weekly(); var u = await User(balance: 300_000);
        Is(await S.CreateBookingAsync(u.Id, new() { CourtSlotIds = slots.Select(s => s.Id).ToList() }), 400, "Số dư không đủ");
        Assert.Empty(await BookingsOf(slots)); Assert.Equal(new[] { 300_000m, 0m }, await WalletOf(u.Id));
        foreach (var s in slots) Assert.Equal(CourtSlotStatus.Available, await SlotStatus(s.Id));
    }

    [Fact, UT("CancelBookingAsync", 'N', "Gói 4 tuần đã thanh toán 360.000đ, buổi đầu tiên còn 8 ngày", "Hủy buổi tuần 3", "200; hủy cả 4 buổi, hoàn 100% (360.000đ), 4 ca mở lại", "Đã hủy cả gói định kỳ (4 buổi). Hoàn tiền 100%")]
    public async Task CancelOne_cancelsWholePackage_refund()
    {
        var (_, slots) = await Weekly(firstHours: 24 * 8); var u = await User(balance: 500_000);
        Is(await S.CreateBookingAsync(u.Id, new() { CourtSlotIds = slots.Select(s => s.Id).ToList() }), 201);
        var bs = await BookingsOf(slots);
        Is(await S.CancelBookingAsync(bs[2].Id, u.Id, new() { Reason = "Đổi lịch" }), 200, "cả gói");
        bs = await BookingsOf(slots);
        Assert.All(bs, b => Assert.Equal(BookingStatus.CANCELLED, b.Status));
        Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(u.Id));
        foreach (var s in slots) Assert.Equal(CourtSlotStatus.Available, await SlotStatus(s.Id));
    }

    [Fact, UT("CancelBookingAsync", 'B', "Gói 4 tuần đã thanh toán 360.000đ, buổi đầu tiên còn 30 giờ (dưới 48h)", "Hủy buổi tuần 4", "400; không hủy buổi nào, tiền vẫn giữ nguyên", "Gói đặt sân định kỳ chỉ hủy được toàn bộ và phải trước buổi đầu tiên ... 48h")]
    public async Task CancelUnder48h_rejected()
    {
        var (_, slots) = await Weekly(firstHours: 30); var u = await User(balance: 500_000);
        Is(await S.CreateBookingAsync(u.Id, new() { CourtSlotIds = slots.Select(s => s.Id).ToList() }), 201);
        var bs = await BookingsOf(slots);
        Is(await S.CancelBookingAsync(bs[3].Id, u.Id, null), 400, "48h");
        Assert.All(await BookingsOf(slots), b => Assert.Equal(BookingStatus.PAID, b.Status));
        Assert.Equal(new[] { 140_000m, 360_000m }, await WalletOf(u.Id));
        foreach (var s in slots) Assert.Equal(CourtSlotStatus.Booked, await SlotStatus(s.Id));
    }

    [Fact, UT("CancelBookingAsync", 'N', "Gói 4 tuần đã thanh toán 360.000đ, buổi đầu tiên còn 5 ngày", "Hủy gói", "200; hủy cả 4 buổi, hoàn 80% (288.000đ)", "Đã hủy cả gói định kỳ (4 buổi). Hoàn tiền 80%")]
    public async Task CancelPackage_5days_refund80()
    {
        var (_, slots) = await Weekly(firstHours: 24 * 5); var u = await User(balance: 500_000);
        Is(await S.CreateBookingAsync(u.Id, new() { CourtSlotIds = slots.Select(s => s.Id).ToList() }), 201);
        var bs = await BookingsOf(slots);
        Is(await S.CancelBookingAsync(bs[0].Id, u.Id, null), 200, "Hoàn tiền 80%");
        Assert.Equal(new[] { 140_000m + 288_000m, 0m }, await WalletOf(u.Id));
    }
}
