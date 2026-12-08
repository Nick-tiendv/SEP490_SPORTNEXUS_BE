using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Kèo đội (Team vs Team): kèo 2v2, tiền sân 200.000đ, mỗi người 50.000đ (200.000 / 4)</summary>
public class LfgTeamTests(DbFixture fx) : LfgBase(fx)
{
    /// <summary>Đội do captain làm đội trưởng (captain cũng có dòng thành viên như khi tạo đội thật)</summary>
    async Task<Team> Team(Account captain, params Account[] members)
    {
        await using var db = Db();
        var t = new Team { Id = Guid.NewGuid(), Name = Uniq("Đội "), CreatedById = captain.Id };
        db.Teams.Add(t);
        foreach (var m in members.Prepend(captain)) db.TeamMembers.Add(new TeamMember { Id = Guid.NewGuid(), TeamId = t.Id, AccountId = m.Id });
        await db.SaveChangesAsync();
        return t;
    }

    /// <summary>Kèo đội 2v2 của host + 1 đồng đội (ví 500.000đ), host ví 1.000.000đ</summary>
    async Task<(Account host, Account mate, Team team, Guid card)> TeamCard()
    {
        var (_, _, c, _) = await Venue(); var h = await User(balance: 1_000_000); var mate = await User(balance: 500_000);
        var team = await Team(h, mate); var sl = await Slot(c, Hour(72), price: 200_000);
        var r = await Lfg.CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SideSize = 2, HostTeamId = team.Id });
        Is(r, 201);
        return (h, mate, team, r.Data!.Id);
    }

    async Task<(Account captain, Account member, Team team)> Challenger(decimal memberBalance = 500_000)
    {
        var cap = await User(balance: 500_000); var m = await User(balance: memberBalance);
        return (cap, m, await Team(cap, m));
    }

    [Fact, UT("CreateAsync", 'N', "Host là đội trưởng đội 2 người, ví 1.000.000đ, ca 200.000đ", "SideSize = 2, HostTeamId", "201; kèo gắn đội, host trả 200.000đ, mỗi người 50.000đ", "Tạo kèo đội 2v2 thành công")]
    public async Task CreateTeam_01()
    {
        var (h, _, team, card) = await TeamCard();
        await using var db = Db(); var c = (await db.LfgCards.FindAsync(card))!;
        Assert.Equal(team.Id, c.HostTeamId); Assert.Null(c.ChallengerTeamId); Assert.Equal(50_000m, c.PricePerPerson);
        Assert.Equal(800_000m, (await WalletOf(h.Id))[0]);
    }

    [Fact, UT("CreateAsync", 'A', "Người tạo là thành viên, không phải đội trưởng", "HostTeamId", "403", "Chỉ đội trưởng mới tạo / nhận kèo thay đội ...")]
    public async Task CreateTeam_notCaptain()
    {
        var (_, _, c, _) = await Venue(); var cap = await User(); var m = await User(balance: 1_000_000); var team = await Team(cap, m); var sl = await Slot(c, Hour(72));
        Is(await Lfg.CreateAsync(m.Id, new() { CourtSlotId = sl.Id, SideSize = 2, HostTeamId = team.Id }), 403, "đội trưởng");
    }

    [Fact, UT("CreateAsync", 'B', "Đội có 3 thành viên đang hoạt động", "SideSize = 2, HostTeamId", "400; không trừ tiền", "Kèo 2v2 cần đội có đúng 2 thành viên đang hoạt động ...")]
    public async Task CreateTeam_wrongSize()
    {
        var (_, _, c, _) = await Venue(); var h = await User(balance: 1_000_000); var team = await Team(h, await User(), await User()); var sl = await Slot(c, Hour(72));
        Is(await Lfg.CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SideSize = 2, HostTeamId = team.Id }), 400, "đúng 2 thành viên");
        Assert.Equal(1_000_000m, (await WalletOf(h.Id))[0]);
    }

    [Fact, UT("CreateAsync", 'B', "Đội 3 người, 1 người bị khóa tài khoản", "SideSize = 2, HostTeamId", "201 (chỉ tính thành viên đang hoạt động)")]
    public async Task CreateTeam_inactiveMemberIgnored()
    {
        var (_, _, c, _) = await Venue(); var h = await User(balance: 1_000_000); var team = await Team(h, await User(), await User(active: false)); var sl = await Slot(c, Hour(72));
        Is(await Lfg.CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SideSize = 2, HostTeamId = team.Id }), 201);
    }

    [Fact, UT("CreateAsync", 'A', "", "HostTeamId, không có SideSize", "400", "Kèo đội cần sideSize ...")]
    public async Task CreateTeam_noSideSize()
    {
        var (_, _, c, _) = await Venue(); var h = await User(balance: 1_000_000); var team = await Team(h, await User()); var sl = await Slot(c, Hour(72));
        Is(await Lfg.CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SlotsNeeded = 3, HostTeamId = team.Id }), 400, "sideSize");
    }

    [Fact, UT("CreateAsync", 'A', "Sân bóng đá", "SideSize = 2, HostTeamId", "400", "... chỉ nhận số người mỗi đội: 5, 7, 11.")]
    public async Task CreateTeam_badFormat()
    {
        var o = await Owner(); var s = await Sport(scoring: "FOOTBALL"); var c = await Court(await Facility(o), s);
        var h = await User(balance: 1_000_000); var team = await Team(h, await User()); var sl = await Slot(c, Hour(72));
        Is(await Lfg.CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SideSize = 2, HostTeamId = team.Id }), 400, "5, 7, 11");
    }

    [Fact, UT("ClaimSlotAsync", 'A', "Kèo đội 2v2, đội chủ kèo Elo 1000; đội thách đấu 2 người Elo 1400 (Elo đội = 1400)", "ChallengerTeamId", "400; không giữ tiền", "Elo đội bạn (1400) chênh 400 so với đội chủ kèo (1000), vượt mức cho phép ±300.")]
    public async Task ClaimTeam_eloGap()
    {
        var (_, _, _, card) = await TeamCard(); var (cap, m, ch) = await Challenger();
        Guid sport; await using (var db = Db()) sport = await db.LfgCards.Where(c => c.Id == card).Select(c => c.Booking.CourtSlot.Court.CategoryId).FirstAsync();
        await SetElo(cap.Id, sport, 1400); await SetElo(m.Id, sport, 1400);
        Is(await Lfg.ClaimSlotAsync(cap.Id, card, new() { ChallengerTeamId = ch.Id }), 400, "±300");
        Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(cap.Id));
    }

    [Fact, UT("CreateAsync", 'A', "Host là đội trưởng đội 2 người", "SideSize = 2, HostTeamId, RequireApproval = true", "400; không trừ tiền", "Kèo đội không hỗ trợ duyệt thành viên: đội nhận kèo vào ngay.")]
    public async Task CreateTeam_requireApproval()
    {
        var (_, _, c, _) = await Venue(); var h = await User(balance: 1_000_000); var team = await Team(h, await User()); var sl = await Slot(c, Hour(72));
        Is(await Lfg.CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SideSize = 2, HostTeamId = team.Id, RequireApproval = true }), 400, "không hỗ trợ duyệt");
        Assert.Equal(1_000_000m, (await WalletOf(h.Id))[0]);
    }

    [Fact, UT("ClaimSlotAsync", 'N', "Kèo đội 2v2 đang mở; đội thách đấu 2 người, mọi người ví 500.000đ", "ChallengerTeamId (đội trưởng gọi)", "200; chỉ giữ 100.000đ (50.000đ x 2) của đội trưởng đội nhận, thành viên 2 đội không bị giữ tiền, phe A / B đúng đội, kèo FILLED", "Đội ... đã nhận kèo")]
    public async Task ClaimTeam_01()
    {
        var (h, mate, team, card) = await TeamCard(); var (cap, m, ch) = await Challenger();
        var r = await Lfg.ClaimSlotAsync(cap.Id, card, new() { ChallengerTeamId = ch.Id }); Is(r, 200, "đã nhận kèo");
        Assert.Equal(new[] { 400_000m, 100_000m }, await WalletOf(cap.Id));
        foreach (var u in new[] { mate, m }) Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(u.Id));
        Assert.Equal(800_000m, (await WalletOf(h.Id))[0]);

        await using var db = Db();
        var c = (await db.LfgCards.FindAsync(card))!;
        Assert.Equal(LfgCardStatus.FILLED, c.Status); Assert.Equal(ch.Id, c.ChallengerTeamId); Assert.Equal(0, c.SlotsNeeded);
        var ps = await db.LfgParticipants.Where(p => p.LfgCardId == card && !p.IsDeleted).ToListAsync();
        Assert.Equal(3, ps.Count); Assert.All(ps, p => Assert.Equal(LfgParticipantStatus.ACCEPTED, p.Status)); Assert.All(ps, p => Assert.NotNull(p.QrCode));
        var capRow = ps.Single(p => p.UserId == cap.Id); var mRow = ps.Single(p => p.UserId == m.Id); var mateRow = ps.Single(p => p.UserId == mate.Id);
        Assert.Equal("A", mateRow.Side);
        Assert.All(new[] { capRow, mRow }, p => Assert.Equal("B", p.Side));
        Assert.Equal(cap.Id, mRow.InvitedById);
        Assert.Equal(100_000m, capRow.AmountPaid); Assert.Null(capRow.PaidById);
        Assert.Equal(0m, mRow.AmountPaid); Assert.Equal(cap.Id, mRow.PaidById);
        Assert.Equal(0m, mateRow.AmountPaid); Assert.Equal(h.Id, mateRow.PaidById);
    }

    [Fact, UT("ClaimSlotAsync", 'N', "Kèo đội 2v2; thành viên 2 đội đều ví 0đ", "ChallengerTeamId", "200; chỉ cần đội trưởng đội nhận đủ tiền")]
    public async Task ClaimTeam_membersWithoutMoney()
    {
        var (_, _, c, _) = await Venue(); var h = await User(balance: 1_000_000); var mate = await User(balance: 0);
        var team = await Team(h, mate); var sl = await Slot(c, Hour(72), price: 200_000);
        var r = await Lfg.CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SideSize = 2, HostTeamId = team.Id }); Is(r, 201);
        var (cap, _, ch) = await Challenger(memberBalance: 0);
        Is(await Lfg.ClaimSlotAsync(cap.Id, r.Data!.Id, new() { ChallengerTeamId = ch.Id }), 200);
        Assert.Equal(new[] { 400_000m, 100_000m }, await WalletOf(cap.Id));
    }

    [Fact, UT("ReleaseDueAsync", 'N', "Kèo đội 2v2 đã có đội nhận, đã chơi xong", "now", "Chủ kèo được hoàn 100.000đ (phần đội nhận do đội trưởng trả); đội trưởng đội nhận góp 100.000đ vào đơn sân")]
    public async Task ClaimTeam_release()
    {
        var (h, _, _, card) = await TeamCard(); var (cap, _, ch) = await Challenger();
        Is(await Lfg.ClaimSlotAsync(cap.Id, card, new() { ChallengerTeamId = ch.Id }), 200);
        Guid slotId; await using (var db = Db()) slotId = await db.LfgCards.Where(x => x.Id == card).Select(x => x.Booking.CourtSlotId).FirstAsync();
        await Move(slotId, -3, -2);
        await Svc<SEP490_SPORTNEXUS_BE.Services.IServices.ILfgSettlementService>().ReleaseDueAsync(Now);
        Assert.Equal(new[] { 900_000m, 100_000m }, await WalletOf(h.Id));
        Assert.Equal(100_000m, await BookingShare(card, cap.Id));
    }

    [Fact, UT("ClaimSlotAsync", 'A', "Kèo đội", "Người chơi lẻ nhận suất (không có ChallengerTeamId)", "400", "Đây là kèo đội: đội trưởng nhận kèo thay cả đội bằng challengerTeamId.")]
    public async Task ClaimTeam_individualRejected()
    {
        var (_, _, _, card) = await TeamCard(); var u = await User(balance: 500_000);
        Is(await Lfg.ClaimSlotAsync(u.Id, card), 400, "kèo đội");
    }

    [Fact, UT("ClaimSlotAsync", 'A', "Kèo đội; người gọi là thành viên, không phải đội trưởng", "ChallengerTeamId", "403; không giữ tiền", "Chỉ đội trưởng mới tạo / nhận kèo thay đội ...")]
    public async Task ClaimTeam_notCaptain()
    {
        var (_, _, _, card) = await TeamCard(); var (_, m, ch) = await Challenger();
        Is(await Lfg.ClaimSlotAsync(m.Id, card, new() { ChallengerTeamId = ch.Id }), 403, "đội trưởng");
        Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(m.Id));
    }

    [Fact, UT("ClaimSlotAsync", 'A', "Kèo đội", "ChallengerTeamId = đội của chủ kèo", "400", "Đội thách đấu phải khác đội của chủ kèo.")]
    public async Task ClaimTeam_sameTeam()
    {
        var (h, _, team, card) = await TeamCard();
        Is(await Lfg.ClaimSlotAsync(h.Id, card, new() { ChallengerTeamId = team.Id }), 400, "phải khác đội");
    }

    [Fact, UT("ClaimSlotAsync", 'A', "Đồng đội của chủ kèo cũng ở đội thách đấu", "ChallengerTeamId", "400", "... đang ở cả 2 đội, không thể thi đấu.")]
    public async Task ClaimTeam_overlap()
    {
        var (_, mate, _, card) = await TeamCard(); var cap = await User(balance: 500_000); var ch = await Team(cap, mate);
        Is(await Lfg.ClaimSlotAsync(cap.Id, card, new() { ChallengerTeamId = ch.Id }), 400, "cả 2 đội");
    }

    [Fact, UT("ClaimSlotAsync", 'A', "Kèo đội đã có đội nhận", "Đội thứ 2 nhận kèo", "400", "Kèo đã có đội nhận.")]
    public async Task ClaimTeam_alreadyClaimed()
    {
        var (_, _, _, card) = await TeamCard(); var (cap, _, ch) = await Challenger(); var (cap2, _, ch2) = await Challenger();
        Is(await Lfg.ClaimSlotAsync(cap.Id, card, new() { ChallengerTeamId = ch.Id }), 200);
        Is(await Lfg.ClaimSlotAsync(cap2.Id, card, new() { ChallengerTeamId = ch2.Id }), 400, "đã có đội nhận");
    }

    [Fact, UT("ClaimSlotAsync", 'A', "Kèo thường (không phải kèo đội)", "ChallengerTeamId", "400", "Kèo này không phải kèo đội, hãy nhận suất bình thường.")]
    public async Task ClaimTeam_notTeamCard()
    {
        var (_, card, _) = await Card(); var (cap, _, ch) = await Challenger();
        Is(await Lfg.ClaimSlotAsync(cap.Id, card, new() { ChallengerTeamId = ch.Id }), 400, "không phải kèo đội");
    }

    [Fact, UT("ClaimSlotAsync", 'A', "Kèo đội 2v2; đội trưởng đội thách đấu chỉ có 60.000đ (cần 100.000đ)", "ChallengerTeamId", "400; không giữ tiền, kèo vẫn mở", "Chưa giữ tiền vì đội trưởng ... không đủ số dư trong ví (cần 100.000đ ...)")]
    public async Task ClaimTeam_captainLacking()
    {
        var (_, mate, _, card) = await TeamCard(); var cap = await User(balance: 60_000); var m = await User(balance: 500_000); var ch = await Team(cap, m);
        Is(await Lfg.ClaimSlotAsync(cap.Id, card, new() { ChallengerTeamId = ch.Id }), 400, "Chưa giữ tiền");
        Assert.Equal(new[] { 60_000m, 0m }, await WalletOf(cap.Id)); Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(m.Id)); Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(mate.Id));
        Assert.Equal(LfgCardStatus.PENDING, await CardStatus(card));
        await using var db = Db(); Assert.False(await db.LfgParticipants.AnyAsync(p => p.LfgCardId == card && !p.IsDeleted));
    }

    [Fact, UT("LeaveAsync", 'N', "Kèo đội đã có đội nhận; thành viên đội nhận (được đội trưởng trả hộ) rời kèo", "", "200; kèo còn dưới 3 ngày nên hoàn 50% (25.000đ) về đội trưởng, 25.000đ chuyển cho chủ kèo")]
    public async Task ClaimTeam_memberLeaves()
    {
        var (_, _, _, card) = await TeamCard(); var (cap, m, ch) = await Challenger(memberBalance: 0);
        Is(await Lfg.ClaimSlotAsync(cap.Id, card, new() { ChallengerTeamId = ch.Id }), 200);
        Is(await Lfg.LeaveAsync(m.Id, card, "Bận việc đột xuất"), 200);
        Assert.Equal(new[] { 425_000m, 50_000m }, await WalletOf(cap.Id));
        Assert.Equal(new[] { 0m, 0m }, await WalletOf(m.Id));
    }

    // ---------- Số người tối đa của kèo = Court.MaxPlayers x 1.5 (làm tròn xuống) ----------

    async Task<Court> CourtWithMax(int? maxPlayers)
    {
        var (_, _, c, _) = await Venue();
        await using var db = Db(); var row = (await db.Courts.FindAsync(c.Id))!; row.MaxPlayers = maxPlayers; await db.SaveChangesAsync();
        return row;
    }

    [Theory, UT("MaxLfgPlayers", 'N', "Sức chứa sân", "MaxPlayers", "floor(MaxPlayers x 1.5); null / 0 = không giới hạn theo sân")]
    [InlineData(4, 6)] [InlineData(10, 15)] [InlineData(5, 7)] [InlineData(1, 1)] [InlineData(null, null)] [InlineData(0, null)]
    public void MaxLfgPlayers_factor(int? maxPlayers, int? expected) => Assert.Equal(expected, SEP490_SPORTNEXUS_BE.Services.Implementations.LfgService.MaxLfgPlayers(maxPlayers));

    [Theory, UT("CreateAsync", 'B', "Sân MaxPlayers = 4 (kèo tối đa 6) / 10 (kèo tối đa 15)", "SlotsNeeded = trần - 1 (vừa đủ)", "201")]
    [InlineData(4, 5)] [InlineData(10, 14)]
    public async Task CreateCap_atLimit(int maxPlayers, int slotsNeeded)
    {
        var c = await CourtWithMax(maxPlayers); var h = await User(balance: 1_000_000); var sl = await Slot(c, Hour(72));
        Is(await Lfg.CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SlotsNeeded = slotsNeeded }), 201);
    }

    [Theory, UT("CreateAsync", 'B', "Sân MaxPlayers = 4 / 10", "SlotsNeeded = trần (vượt 1 người)", "400; không trừ tiền", "Sân này tối đa ... người nên kèo tối đa ... người")]
    [InlineData(4, 6, "tối đa 6 người")] [InlineData(10, 15, "tối đa 15 người")]
    public async Task CreateCap_overLimit(int maxPlayers, int slotsNeeded, string msg)
    {
        var c = await CourtWithMax(maxPlayers); var h = await User(balance: 1_000_000); var sl = await Slot(c, Hour(72));
        Is(await Lfg.CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SlotsNeeded = slotsNeeded }), 400, msg);
        Assert.Equal(1_000_000m, (await WalletOf(h.Id))[0]);
    }

    [Fact, UT("CreateAsync", 'B', "Sân MaxPlayers = 4 (kèo tối đa 6); host mang 2 bạn", "SlotsNeeded = 4 (tổng 7)", "400", "kèo tối đa 6 người")]
    public async Task CreateCap_friendsCounted()
    {
        var c = await CourtWithMax(4); var h = await User(balance: 1_000_000); var sl = await Slot(c, Hour(72));
        Is(await Lfg.CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SlotsNeeded = 4, FriendIds = new() { (await User()).Id, (await User()).Id } }), 400, "tối đa 6 người");
    }

    [Fact, UT("CreateAsync", 'B', "Sân MaxPlayers = 2 (kèo tối đa 3), đội 2 người", "SideSize = 2, HostTeamId (kèo 4 người)", "400", "kèo tối đa 3 người")]
    public async Task CreateCap_teamCard()
    {
        var c = await CourtWithMax(2); var h = await User(balance: 1_000_000); var team = await Team(h, await User()); var sl = await Slot(c, Hour(72));
        Is(await Lfg.CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SideSize = 2, HostTeamId = team.Id }), 400, "tối đa 3 người");
    }

    [Fact, UT("UpdateAsync", 'B', "Kèo trên sân MaxPlayers = 4 (kèo tối đa 6), chưa ai vào", "TotalSlots = 6 (tổng 7)", "400", "kèo tối đa 6 người")]
    public async Task UpdateCap_overLimit()
    {
        var c = await CourtWithMax(4); var h = await User(balance: 1_000_000); var sl = await Slot(c, Hour(72));
        var r = await Lfg.CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SlotsNeeded = 2 }); Is(r, 201);
        Is(await Lfg.UpdateAsync(h.Id, r.Data!.Id, new() { TotalSlots = 6 }), 400, "tối đa 6 người");
        Is(await Lfg.UpdateAsync(h.Id, r.Data!.Id, new() { TotalSlots = 5 }), 200);
    }
}
