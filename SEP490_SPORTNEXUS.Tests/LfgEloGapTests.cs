using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Nhận kèo LFG: Elo người nhận (và bạn kéo theo) chênh tối đa ±300 so với chủ kèo; chủ kèo bật duyệt khi tạo kèo</summary>
public class LfgEloGapTests(DbFixture fx) : LfgBase(fx)
{
    async Task<Guid> SportOf(Guid card)
    {
        await using var db = Db();
        return await db.LfgCards.Where(c => c.Id == card).Select(c => c.Booking.CourtSlot.Court.CategoryId).FirstAsync();
    }

    [Fact, UT("ClaimSlotAsync", 'B', "Kèo của host Elo 1000; người nhận Elo 1300 (chênh đúng 300)", "Nhận suất", "200", "Đã tham gia kèo")]
    public async Task ClaimSlotAsync_eloGap300()
    {
        var (_, card, _) = await Card(); var p = await User(balance: 500_000);
        await SetElo(p.Id, await SportOf(card), 1300);
        Is(await Lfg.ClaimSlotAsync(p.Id, card), 200);
    }

    [Fact, UT("ClaimSlotAsync", 'B', "Kèo của host Elo 1000; người nhận Elo 1301 (chênh 301)", "Nhận suất", "400; không giữ tiền", "Elo của bạn (1301) chênh 301 so với chủ kèo (1000), vượt mức cho phép ±300.")]
    public async Task ClaimSlotAsync_eloGap301()
    {
        var (_, card, _) = await Card(); var p = await User(balance: 500_000);
        await SetElo(p.Id, await SportOf(card), 1301);
        Is(await Lfg.ClaimSlotAsync(p.Id, card), 400, "chênh 301");
        Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(p.Id));
    }

    [Fact, UT("ClaimSlotAsync", 'A', "Host Elo 1301; người nhận chưa có Elo, chưa khai trình độ môn (tính Elo khởi đầu 1000)", "Nhận suất", "400", "Elo của bạn (1000) chênh 301 so với chủ kèo (1301) ...")]
    public async Task ClaimSlotAsync_eloUnrated()
    {
        var (h, card, _) = await Card(); var p = await User(balance: 500_000); var sport = await SportOf(card);
        await SetElo(h.Id, sport, 1301); await Unrate(p.Id, sport);
        Is(await Lfg.ClaimSlotAsync(p.Id, card), 400, "(1000) chênh 301");
    }

    [Fact, UT("ClaimSlotAsync", 'A', "Kèo của host Elo 1000; người nhận Elo 1000, bạn kéo theo Elo 1400", "Nhận suất kèm FriendIds", "400; không ai vào kèo", "Elo của người đi cùng ... (1400) chênh 400 so với chủ kèo (1000) ...")]
    public async Task ClaimSlotAsync_eloFriend()
    {
        var (_, card, _) = await Card(); var p = await User(balance: 500_000); var f = await User(balance: 500_000);
        await SetElo(f.Id, await SportOf(card), 1400);
        Is(await Lfg.ClaimSlotAsync(p.Id, card, new() { FriendIds = new() { f.Id } }), 400, "người đi cùng");
        await using var db = Db(); Assert.False(await db.LfgParticipants.AnyAsync(x => x.LfgCardId == card && !x.IsDeleted));
    }

    [Fact, UT("CreateAsync", 'N', "Ca trống sau 72 giờ", "SlotsNeeded = 2, RequireApproval = true; sau đó 1 người nhận suất", "201; kèo bật duyệt; người nhận vào PENDING, chưa bị giữ tiền", "Đã gửi yêu cầu tham gia, vui lòng chờ chủ kèo duyệt.")]
    public async Task CreateAsync_requireApproval()
    {
        var (_, _, c, _) = await Venue(); var h = await User(balance: 1_000_000); var sl = await Slot(c, Hour(72), price: 150_000);
        var r = await Lfg.CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SlotsNeeded = 2, RequireApproval = true }); Is(r, 201);
        Assert.True(r.Data!.RequireApproval);
        var p = await User(balance: 500_000);
        Is(await Lfg.ClaimSlotAsync(p.Id, r.Data.Id), 200, "chờ chủ kèo duyệt");
        await using var db = Db();
        Assert.Equal(LfgParticipantStatus.PENDING, (await db.LfgParticipants.FirstAsync(x => x.LfgCardId == r.Data.Id && x.UserId == p.Id)).Status);
        Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(p.Id));
    }
}
