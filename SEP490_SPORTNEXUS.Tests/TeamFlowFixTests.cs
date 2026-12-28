using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Sửa luồng Đội (26/11): vai trò người chơi, lời mời, chấp nhận đồng thời, đội tự sinh, khóa đội, tìm đội, chuyển đội trưởng</summary>
public class TeamFlowFixTests(DbFixture fx) : TeamBase(fx)
{
    ITeamService S => Teams;

    async Task<Guid> NewTeam(Account cap, string? logo = null)
    {
        var r = await S.CreateTeamAsync(cap.Id, new() { Name = Uniq("Đội "), SportCategoryId = (await TeamSport()).Id, LogoUrl = logo });
        Is(r, 201);
        return r.Data!.Id;
    }

    // ---------------- P5: chỉ người chơi
    [Fact, UT("CreateTeamAsync", 'A', "Tài khoản chủ sân", "Tạo đội", "403", "Chỉ tài khoản người chơi mới tạo được đội.")]
    public async Task CreateTeam_ownerForbidden()
    {
        var o = await User("Owner");
        Is(await S.CreateTeamAsync(o.Id, new() { Name = Uniq("Đội "), SportCategoryId = (await TeamSport()).Id }), 403, "người chơi");
    }

    [Fact, UT("CreateTeamAsync", 'B', "Có 1 chủ sân, 1 người chơi", "MemberAccountIds = [chủ sân, người chơi]", "201; chỉ mời người chơi")]
    public async Task CreateTeam_skipsNonPlayerInvitee()
    {
        var cap = await User(); var o = await User("Owner"); var p = await User();
        var r = await S.CreateTeamAsync(cap.Id, new() { Name = Uniq("Đội "), SportCategoryId = (await TeamSport()).Id, MemberAccountIds = new() { o.Id, p.Id } });
        Is(r, 201, "1 lời mời");
        var inv = (await S.GetTeamInvitationsAsync(cap.Id, r.Data!.Id, "PENDING")).Data!.ToList();
        Assert.Single(inv); Assert.Equal(p.Id, inv[0].InviteeId);
    }

    [Fact, UT("InviteMemberAsync", 'A', "Tài khoản admin", "AccountId = admin", "400", "Chỉ mời được tài khoản người chơi vào đội.")]
    public async Task Invite_nonPlayer()
    {
        var cap = await User(); var t = await NewTeam(cap); var a = await User("Admin");
        Is(await S.InviteMemberAsync(cap.Id, t, new() { AccountId = a.Id }), 400, "người chơi");
    }

    // ---------------- P4: thông báo trỏ tới lời mời
    [Fact, UT("CreateTeamAsync", 'N', "Mời 1 người khi tạo đội", "MemberAccountIds = [A]", "Thông báo của A có ReferenceType = TEAM_INVITATION, ReferenceId = id lời mời")]
    public async Task CreateTeam_notificationReferencesInvitation()
    {
        var cap = await User(); var a = await User();
        var r = await S.CreateTeamAsync(cap.Id, new() { Name = Uniq("Đội "), SportCategoryId = (await TeamSport()).Id, MemberAccountIds = new() { a.Id } });
        Is(r, 201);
        var invId = (await S.GetTeamInvitationsAsync(cap.Id, r.Data!.Id, null)).Data!.Single().Id;
        await using var db = Db();
        var n = await db.NotificationLogs.SingleAsync(x => x.UserId == a.Id && x.Title == "Lời mời tham gia đội");
        Assert.Equal(NotificationReferenceTypes.TeamInvitation, n.ReferenceType);
        Assert.Equal(invId, n.ReferenceId);
    }

    // ---------------- P7: cảnh báo người được mời chưa có Elo
    [Fact, UT("InviteMemberAsync", 'B', "Người được mời chưa có Elo môn của đội", "AccountId", "201; inviteeMissingRating = true", "Đã gửi lời mời. Người này chưa có Elo môn của đội ...")]
    public async Task Invite_missingRatingFlag()
    {
        var cap = await User(); var t = await NewTeam(cap); var x = await User(); await Unrate(x.Id, (await TeamSport()).Id);
        var r = await S.InviteMemberAsync(cap.Id, t, new() { AccountId = x.Id });
        Is(r, 201, "chưa có Elo"); Assert.True(r.Data!.InviteeMissingRating);
        var ok = await S.InviteMemberAsync(cap.Id, t, new() { AccountId = (await User()).Id });
        Is(ok, 201); Assert.False(ok.Data!.InviteeMissingRating);
    }

    [Fact, UT("CreateTeamAsync", 'B', "1 người được mời chưa có Elo môn", "MemberAccountIds = [A]", "201; message nhắc làm khảo sát")]
    public async Task CreateTeam_missingRatingNote()
    {
        var cap = await User(); var a = await User(); await Unrate(a.Id, (await TeamSport()).Id);
        Is(await S.CreateTeamAsync(cap.Id, new() { Name = Uniq("Đội "), SportCategoryId = (await TeamSport()).Id, MemberAccountIds = new() { a.Id } }), 201, "chưa có Elo");
    }

    // ---------------- P9: logo URL
    [Theory, UT("CreateTeamAsync", 'A', "", "LogoUrl không phải http/https", "400", "Link logo không hợp lệ ...")]
    [InlineData("javascript:alert(1)")]
    [InlineData("abc")]
    [InlineData("ftp://x.vn/a.png")]
    public async Task CreateTeam_badLogoUrl(string logo)
    {
        var cap = await User();
        Is(await S.CreateTeamAsync(cap.Id, new() { Name = Uniq("Đội "), SportCategoryId = (await TeamSport()).Id, LogoUrl = logo }), 400, "Link logo");
    }

    [Fact, UT("UpdateTeamAsync", 'A', "", "LogoUrl = javascript:..., rồi https://...", "400 rồi 200")]
    public async Task Update_logoUrl()
    {
        var cap = await User(); var t = await NewTeam(cap, "https://img.vn/a.png");
        Is(await S.UpdateTeamAsync(cap.Id, t, new() { LogoUrl = "javascript:alert(1)" }), 400, "Link logo");
        Is(await S.UpdateTeamAsync(cap.Id, t, new() { LogoUrl = "https://img.vn/b.png" }), 200);
        Assert.Equal("https://img.vn/b.png", (await S.GetTeamDetailAsync(t)).Data!.LogoUrl);
    }

    // ---------------- P2: chấp nhận đồng thời
    [Fact, UT("AcceptInvitationAsync", 'B', "1 lời mời PENDING", "Bấm chấp nhận 2 lần cùng lúc", "1 lần 200, lần kia 409 / 400; đội chỉ có 1 dòng thành viên của người đó")]
    public async Task Accept_doubleClick()
    {
        var cap = await User(); var t = await NewTeam(cap); var x = await User();
        var inv = (await S.InviteMemberAsync(cap.Id, t, new() { AccountId = x.Id })).Data!.Id;
        var rs = await Task.WhenAll(S.AcceptInvitationAsync(x.Id, inv), S.AcceptInvitationAsync(x.Id, inv));
        Assert.Single(rs, r => r.StatusCode == 200);
        await using var db = Db();
        Assert.Equal(1, await db.TeamMembers.CountAsync(m => m.TeamId == t && m.AccountId == x.Id && !m.IsDeleted));
    }

    [Fact, UT("AcceptInvitationAsync", 'B', "Đội 18 người gửi 2 lời mời, sau đó thêm 1 người (19 người, 2 lời mời PENDING)", "2 người chấp nhận cùng lúc", "Chỉ 1 người vào; đội đúng 20 người", "Đội đã đủ tối đa 20 thành viên của môn.")]
    public async Task Accept_concurrentAtLimit()
    {
        await NoSportTeamLimit();
        var cap = await User(); var t = await NewTeam(cap);
        await using (var db = Db())
        {
            for (int i = 0; i < 17; i++) db.TeamMembers.Add(new TeamMember { Id = Guid.NewGuid(), TeamId = t, AccountId = (await User()).Id });
            await db.SaveChangesAsync();
        }
        var a = await User(); var b = await User();
        var ia = (await S.InviteMemberAsync(cap.Id, t, new() { AccountId = a.Id })).Data!.Id;
        var ib = (await S.InviteMemberAsync(cap.Id, t, new() { AccountId = b.Id })).Data!.Id;
        // Lời mời đã gửi khi còn suất; sau đó đội có thêm người -> còn đúng 1 suất cho 2 lời mời
        await using (var db = Db()) { db.TeamMembers.Add(new TeamMember { Id = Guid.NewGuid(), TeamId = t, AccountId = (await User()).Id }); await db.SaveChangesAsync(); }
        var rs = await Task.WhenAll(S.AcceptInvitationAsync(a.Id, ia), S.AcceptInvitationAsync(b.Id, ib));
        Assert.Single(rs, r => r.StatusCode == 200);
        Assert.Contains(rs, r => r.StatusCode == 400 && r.Message.Contains("tối đa 20"));
        await using var db2 = Db();
        Assert.Equal(20, await db2.TeamMembers.CountAsync(m => m.TeamId == t && !m.IsDeleted));
    }

    [Fact, UT("DB", 'A', "Thành viên đang hoạt động", "Thêm dòng thành viên trùng (cùng đội, cùng người)", "DbUpdateException (unique index)")]
    public async Task UniqueActiveMemberIndex()
    {
        var cap = await User(); var t = await NewTeam(cap);
        await using var db = Db();
        db.TeamMembers.Add(new TeamMember { Id = Guid.NewGuid(), TeamId = t, AccountId = cap.Id });
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact, UT("AcceptInvitationAsync", 'N', "Người đã rời đội (dòng thành viên cũ bị xóa mềm)", "Được mời lại và chấp nhận", "200 (unique index chỉ tính dòng chưa xóa)")]
    public async Task Accept_rejoinAfterLeave()
    {
        var x = await User(); var (cap, t) = await Team(x);
        Is(await S.LeaveTeamAsync(x.Id, t), 200);
        var inv = (await S.InviteMemberAsync(cap.Id, t, new() { AccountId = x.Id })).Data!.Id;
        Is(await S.AcceptInvitationAsync(x.Id, inv), 200);
    }

    // ---------------- P6: đội bị khóa không tự giải tán
    [Fact, UT("DisbandTeamAsync", 'A', "Đội bị Admin khóa", "Đội trưởng giải tán", "403", "Đội đang bị Quản trị viên khóa ... Không thể tự giải tán đội ...")]
    public async Task Disband_lockedForbidden()
    {
        var (cap, t) = await Team(); await SetTeamLocked(t);
        Is(await S.DisbandTeamAsync(cap.Id, t), 403, "tự giải tán");
        Is(await Svc<IAdminTeamService>().DisbandTeamAsync(t, new() { Reason = "Vi phạm" }), 200);
    }

    // ---------------- P11: chuyển đội trưởng
    [Fact, UT("TransferCaptainAsync", 'N', "Đội có M1, M2", "NewCaptainId = M1", "200; M2 nhận thông báo đội trưởng mới; ghi audit TRANSFER_TEAM_CAPTAIN")]
    public async Task Transfer_notifiesAndAudits()
    {
        var m1 = await User(); var m2 = await User(); var (cap, t) = await Team(m1, m2);
        var r = await S.TransferCaptainAsync(cap.Id, t, new() { NewCaptainId = m1.Id });
        Is(r, 200); Assert.Equal(m1.Id, r.Data!.CaptainId);
        await using var db = Db();
        Assert.True(await db.NotificationLogs.AnyAsync(n => n.UserId == m2.Id && n.Title == "Đội có đội trưởng mới"));
        Assert.False(await db.NotificationLogs.AnyAsync(n => n.UserId == cap.Id && n.Title == "Đội có đội trưởng mới"));
        Assert.True(await db.AuditLogs.AnyAsync(l => l.UserId == cap.Id && l.Action == "TRANSFER_TEAM_CAPTAIN"));
    }

    // ---------------- P8: tìm đội theo môn, bỏ đội khóa
    [Fact, UT("SearchTeamsAsync", 'N', "Đội môn S", "sportCategoryId, excludeLocked", "Lọc đúng môn; đội khóa bị loại khi excludeLocked = true")]
    public async Task Search_filters()
    {
        var (_, t) = await Team(); var name = (await S.GetTeamDetailAsync(t)).Data!.Name; var sport = await TeamSport();
        var hit = await S.SearchTeamsAsync(name, 1, 10, sport.Id);
        Assert.Single(hit.Data!.Items); Assert.Equal(sport.Name, hit.Data.Items.First().SportName);
        Assert.Empty((await S.SearchTeamsAsync(name, 1, 10, (await Sport()).Id)).Data!.Items);
        await SetTeamLocked(t);
        Assert.Single((await S.SearchTeamsAsync(name, 1, 10)).Data!.Items);
        Assert.Empty((await S.SearchTeamsAsync(name, 1, 10, excludeLocked: true)).Data!.Items);
    }

    // ---------------- P3: đội tự sinh khi ghép đôi ngẫu nhiên
    async Task<(Account player, Guid team)> AutoTeam()
    {
        var (o, _, _, tour) = await Tour(TournamentCategoryType.RANDOM_DOUBLES);
        var players = new List<Account>();
        for (int i = 0; i < 2; i++) { var p = await User(); players.Add(p); Is(await Tours.RegisterTournamentAsync(p.Id, tour, null), 200); }
        Is(await Tours.ExecuteRandomPairingAsync(tour, o.Id), 200);
        await using var db = Db();
        var team = await db.Teams.SingleAsync(x => x.Members.Any(m => m.AccountId == players[0].Id));
        Assert.True(team.IsAutoGenerated);
        return (players[0], team.Id);
    }

    [Fact, UT("GetMyTeamsAsync / SearchTeamsAsync", 'B', "Người chơi được ghép cặp tự động ở giải RANDOM_DOUBLES", "Xem đội của tôi, tìm theo tên cặp", "Đội tự sinh không hiện; chi tiết đội có isAutoGenerated = true")]
    public async Task AutoTeam_hidden()
    {
        var (p, t) = await AutoTeam();
        Assert.Empty((await S.GetMyTeamsAsync(p.Id)).Data!);
        var detail = (await S.GetTeamDetailAsync(t)).Data!;
        Assert.True(detail.IsAutoGenerated);
        Assert.Empty((await S.SearchTeamsAsync(detail.Name, 1, 10)).Data!.Items);
        var admin = await Svc<IAdminTeamService>().GetTeamDetailAsync(t);
        Assert.True(admin.Data!.IsAutoGenerated);
    }

    [Fact, UT("RegisterTournamentAsync / InviteMemberAsync", 'A', "Đội tự sinh của giải ghép đôi", "Đăng ký giải đội khác, mời thêm người", "400", "Đội ghép cặp tự động của giải ...")]
    public async Task AutoTeam_cannotBeReused()
    {
        var (p, t) = await AutoTeam();
        var (_, _, _, premade) = await Tour(TournamentCategoryType.PREMADE_TEAMS);
        Is(await Tours.RegisterTournamentAsync(p.Id, premade, t), 400, "ghép cặp tự động");
        await using var db = Db(); var cap = (await db.Teams.FindAsync(t))!.CreatedById;
        Is(await S.InviteMemberAsync(cap, t, new() { AccountId = (await User()).Id }), 400, "ghép cặp tự động");
    }
}

/// <summary>P1: đội đang làm chủ kèo đội (Team vs Team) chờ đội nhận thì không đổi người / giải tán được</summary>
public class TeamOpenLfgTests(DbFixture fx) : LfgBase(fx)
{
    ITeamService Teams => Svc<ITeamService>();

    async Task<Team> Team(Account captain, params Account[] members)
    {
        await using var db = Db();
        var t = new Team { Id = Guid.NewGuid(), Name = Uniq("Đội "), CreatedById = captain.Id };
        db.Teams.Add(t);
        foreach (var m in members.Prepend(captain)) db.TeamMembers.Add(new TeamMember { Id = Guid.NewGuid(), TeamId = t.Id, AccountId = m.Id });
        await db.SaveChangesAsync();
        return t;
    }

    async Task<(Account host, Account mate, Team team, Guid card)> TeamCard()
    {
        var (_, _, c, _) = await Venue(); var h = await User(balance: 1_000_000); var mate = await User(balance: 500_000);
        var team = await Team(h, mate); var sl = await Slot(c, Hour(72), price: 200_000);
        var r = await Lfg.CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SideSize = 2, HostTeamId = team.Id });
        Is(r, 201);
        return (h, mate, team, r.Data!.Id);
    }

    [Fact, UT("LeaveTeamAsync", 'A', "Đội có kèo đội 2v2 đang chờ đội nhận", "Thành viên rời đội", "400", "Đội đang có kèo đội chờ đội khác nhận, chưa thể rời đội. Hãy hủy kèo đội trước.")]
    public async Task Leave_blockedByOpenTeamCard()
    {
        var (_, mate, team, _) = await TeamCard();
        Is(await Teams.LeaveTeamAsync(mate.Id, team.Id), 400, "kèo đội");
    }

    [Fact, UT("RemoveTeamMemberAsync", 'A', "Đội có kèo đội đang chờ đội nhận", "Đội trưởng xóa thành viên", "400", "... chưa thể xóa thành viên ...")]
    public async Task Remove_blockedByOpenTeamCard()
    {
        var (h, mate, team, _) = await TeamCard();
        Is(await Teams.RemoveTeamMemberAsync(h.Id, team.Id, mate.Id), 400, "xóa thành viên");
    }

    [Fact, UT("DisbandTeamAsync (đội trưởng / Admin)", 'A', "Đội có kèo đội đang chờ đội nhận", "Giải tán", "400", "... kèo đội ...")]
    public async Task Disband_blockedByOpenTeamCard()
    {
        var (h, _, team, _) = await TeamCard();
        Is(await Teams.DisbandTeamAsync(h.Id, team.Id), 400, "kèo đội");
        Is(await Svc<IAdminTeamService>().DisbandTeamAsync(team.Id, null), 400, "kèo đội");
    }

    [Fact, UT("LeaveTeamAsync", 'N', "Kèo đội đã hủy / đã có đội nhận", "Thành viên rời đội", "200")]
    public async Task Leave_allowedAfterCardClosed()
    {
        var (h, mate, team, card) = await TeamCard();
        var cap = await User(balance: 500_000); var ch = await Team(cap, await User());
        Is(await Lfg.ClaimSlotAsync(cap.Id, card, new() { ChallengerTeamId = ch.Id }), 200);
        Is(await Teams.LeaveTeamAsync(mate.Id, team.Id), 200);
    }

    [Fact, UT("CreateAsync (kèo đội)", 'A', "Đội tự sinh của giải ghép đôi", "HostTeamId = đội tự sinh", "400", "Đội ... là cặp ghép tự động của giải ...")]
    public async Task AutoTeam_cannotHostLfg()
    {
        var (_, _, c, _) = await Venue(); var h = await User(balance: 1_000_000); var team = await Team(h, await User());
        await using (var db = Db()) { var t = (await db.Teams.FindAsync(team.Id))!; t.IsAutoGenerated = true; await db.SaveChangesAsync(); }
        var sl = await Slot(c, Hour(72), price: 200_000);
        Is(await Lfg.CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SideSize = 2, HostTeamId = team.Id }), 400, "ghép tự động");
    }
}
