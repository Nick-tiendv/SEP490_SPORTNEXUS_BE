using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using Xunit;

namespace SportNexus.ServiceTests;

public class SlotHoldTests(DbFixture fx) : TestBase(fx)
{
    IBookingService S => Svc<IBookingService>();

    async Task<(CourtSlotStatus status, Guid? by, DateTimeOffset? until)> Hold(Guid id)
    {
        await using var db = Db();
        var s = await db.CourtSlots.AsNoTracking().FirstAsync(x => x.Id == id);
        return (s.Status, s.HeldByUserId, s.HeldUntil);
    }

    async Task Expire(Guid id)
    {
        await using var db = Db();
        var s = await db.CourtSlots.FirstAsync(x => x.Id == id);
        s.HeldUntil = DateTimeOffset.UtcNow.AddMinutes(-1);
        await db.SaveChangesAsync();
    }

    [Fact, UT("HoldSlotsAsync", 'N', "Ca trống tương lai", "courtSlotId", "200; ca Locking, giữ bởi người gọi, hạn ~5 phút")]
    public async Task HoldSlotsAsync_01()
    {
        var (_, _, c, _) = await Venue(); var p = await User(balance: 500_000); var sl = await Slot(c, Hour(24));
        Is(await S.HoldSlotsAsync(p.Id, new() { CourtSlotId = sl.Id }), 200);
        var (st, by, until) = await Hold(sl.Id);
        Assert.Equal(CourtSlotStatus.Locking, st);
        Assert.Equal(p.Id, by);
        Assert.InRange(until!.Value, DateTimeOffset.UtcNow.AddMinutes(4), DateTimeOffset.UtcNow.AddMinutes(6));
    }

    [Fact, UT("HoldSlotsAsync", 'A', "Ca đang được người A giữ", "Người B giữ cùng ca", "409; ca vẫn của A")]
    public async Task HoldSlotsAsync_otherUserHolding_409()
    {
        var (_, _, c, _) = await Venue(); var a = await User(balance: 500_000); var b = await User(balance: 500_000); var sl = await Slot(c, Hour(24));
        Is(await S.HoldSlotsAsync(a.Id, new() { CourtSlotId = sl.Id }), 200);
        Is(await S.HoldSlotsAsync(b.Id, new() { CourtSlotId = sl.Id }), 409, "giữ chỗ");
        Assert.Equal(a.Id, (await Hold(sl.Id)).by);
    }

    [Fact, UT("HoldSlotsAsync", 'B', "Người A giữ ca nhưng đã quá hạn", "Người B giữ cùng ca", "200; ca chuyển sang B")]
    public async Task HoldSlotsAsync_expiredHold_takenOver()
    {
        var (_, _, c, _) = await Venue(); var a = await User(balance: 500_000); var b = await User(balance: 500_000); var sl = await Slot(c, Hour(24));
        Is(await S.HoldSlotsAsync(a.Id, new() { CourtSlotId = sl.Id }), 200);
        await Expire(sl.Id);
        Is(await S.HoldSlotsAsync(b.Id, new() { CourtSlotId = sl.Id }), 200);
        Assert.Equal(b.Id, (await Hold(sl.Id)).by);
    }

    [Fact, UT("HoldSlotsAsync", 'N', "Người dùng đang giữ ca 1", "Giữ ca 2", "200; ca 1 được nhả về Available")]
    public async Task HoldSlotsAsync_newSelection_releasesPrevious()
    {
        var (_, _, c, _) = await Venue(); var p = await User(balance: 500_000); var s1 = await Slot(c, Hour(24)); var s2 = await Slot(c, Hour(30));
        Is(await S.HoldSlotsAsync(p.Id, new() { CourtSlotId = s1.Id }), 200);
        Is(await S.HoldSlotsAsync(p.Id, new() { CourtSlotId = s2.Id }), 200);
        Assert.Equal((CourtSlotStatus.Available, (Guid?)null, (DateTimeOffset?)null), await Hold(s1.Id));
        Assert.Equal(CourtSlotStatus.Locking, (await Hold(s2.Id)).status);
    }

    [Fact, UT("CreateBookingAsync", 'N', "Người dùng đang giữ ca", "Chính người đó đặt ca", "201; ca Booked, xóa thông tin giữ chỗ")]
    public async Task CreateBookingAsync_byHolder_ok()
    {
        var (_, _, c, _) = await Venue(); var p = await User(balance: 500_000); var sl = await Slot(c, Hour(24));
        Is(await S.HoldSlotsAsync(p.Id, new() { CourtSlotId = sl.Id }), 200);
        Is(await S.CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id }), 201);
        Assert.Equal((CourtSlotStatus.Booked, (Guid?)null, (DateTimeOffset?)null), await Hold(sl.Id));
    }

    [Fact, UT("CreateBookingAsync", 'A', "Người A đang giữ ca", "Người B đặt ca", "400; không trừ tiền B")]
    public async Task CreateBookingAsync_byOther_rejected()
    {
        var (_, _, c, _) = await Venue(); var a = await User(balance: 500_000); var b = await User(balance: 500_000); var sl = await Slot(c, Hour(24));
        Is(await S.HoldSlotsAsync(a.Id, new() { CourtSlotId = sl.Id }), 200);
        Is(await S.CreateBookingAsync(b.Id, new() { CourtSlotId = sl.Id }), 400, "giữ chỗ");
        Assert.Equal(500_000m, (await WalletOf(b.Id))[0]);
    }

    [Fact, UT("ReleaseHoldsAsync", 'N', "Người dùng đang giữ ca", "Nhả chỗ", "200; ca Available")]
    public async Task ReleaseHoldsAsync_01()
    {
        var (_, _, c, _) = await Venue(); var p = await User(balance: 500_000); var sl = await Slot(c, Hour(24));
        Is(await S.HoldSlotsAsync(p.Id, new() { CourtSlotId = sl.Id }), 200);
        Is(await S.ReleaseHoldsAsync(p.Id), 200);
        Assert.Equal(CourtSlotStatus.Available, (await Hold(sl.Id)).status);
    }

    [Fact, UT("ExpireSlotHoldsAsync", 'N', "1 ca giữ quá hạn, 1 ca giữ còn hạn, 1 ca Locking của đơn chia tiền", "Chạy job", "Chỉ ca quá hạn về Available")]
    public async Task ExpireSlotHoldsAsync_onlyExpiredHolds()
    {
        var (_, _, c, _) = await Venue(); var a = await User(balance: 500_000); var b = await User(balance: 500_000);
        var expired = await Slot(c, Hour(24)); var live = await Slot(c, Hour(30)); var split = await Slot(c, Hour(36), status: CourtSlotStatus.Locking);
        Is(await S.HoldSlotsAsync(a.Id, new() { CourtSlotId = expired.Id }), 200);
        Is(await S.HoldSlotsAsync(b.Id, new() { CourtSlotId = live.Id }), 200);
        await Expire(expired.Id);
        await S.ExpireSlotHoldsAsync(DateTimeOffset.UtcNow);
        Assert.Equal(CourtSlotStatus.Available, (await Hold(expired.Id)).status);
        Assert.Equal(CourtSlotStatus.Locking, (await Hold(live.Id)).status);
        Assert.Equal(CourtSlotStatus.Locking, (await Hold(split.Id)).status);
    }
}
