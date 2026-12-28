using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.MasterData;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using Xunit;

namespace SportNexus.ServiceTests;

public abstract class TeamBase(DbFixture fx) : TestBase(fx)
{
    protected ITeamService Teams => Svc<ITeamService>();
    protected ITournamentService Tours => Svc<ITournamentService>();

    SportCategory? _sport;
    /// <summary>Môn dùng chung trong 1 test cho đội và giải (đội chỉ đăng ký được giải cùng môn)</summary>
    protected async Task<SportCategory> TeamSport() => _sport ??= await Sport();
    /// <summary>Dùng môn s cho đội và giải trong test (vd môn bóng đá)</summary>
    protected void UseSport(SportCategory s) => _sport = s;
    /// <summary>Môn trong test không bị Admin giới hạn số người mỗi đội: đội theo mặc định 20 người</summary>
    protected async Task NoSportTeamLimit()
    {
        var id = (await TeamSport()).Id; await using var db = Db();
        await db.SportCategories.Where(s => s.Id == id).ExecuteUpdateAsync(x => x.SetProperty(s => s.MaxTeamSize, (int?)null));
    }

    /// <summary>Đội do cap làm đội trưởng; mỗi người trong members được mời và đã chấp nhận.</summary>
    protected async Task<(Account cap, Guid team)> Team(params Account[] members)
    {
        var cap = await User(balance: 500_000);
        var r = await Teams.CreateTeamAsync(cap.Id, new() { Name = Uniq("Đội "), SportCategoryId = (await TeamSport()).Id, SkillLevel = "INTERMEDIATE" });
        Is(r, 201);
        foreach (var m in members)
        {
            var inv = await Teams.InviteMemberAsync(cap.Id, r.Data!.Id, new() { AccountId = m.Id });
            Is(inv, 201);
            Is(await Teams.AcceptInvitationAsync(m.Id, inv.Data!.Id), 200);
        }
        return (cap, r.Data!.Id);
    }

    protected async Task SetTeamLocked(Guid team, bool locked = true)
    {
        await using var db = Db(); var t = await db.Teams.FindAsync(team); t!.IsLocked = locked; t.LockedReason = locked ? "Vi phạm" : null; await db.SaveChangesAsync();
    }

    /// <summary>Giải 1 tầng (không còn bảng con); chủ sân ví 1.000.000đ. Trả về (chủ sân, cơ sở, môn, id giải).</summary>
    protected async Task<(Account owner, Facility fac, SportCategory sport, Guid tour)> Tour(
        TournamentCategoryType type = TournamentCategoryType.SINGLES, int max = 4, decimal fee = 0, decimal prize = 0, int? minTeam = null, string? purpose = null)
    {
        var o = await Owner(balance: 1_000_000); var f = await Facility(o); var s = await TeamSport(); var name = Uniq("Giải ");
        var r = await Tours.CreateTournamentAsync(o.Id, new()
        {
            FacilityId = f.Id, CategoryId = s.Id, Name = name, StartDate = Now.AddDays(7), Purpose = purpose,
            CategoryType = type, MaxParticipants = max, EntryFee = fee, MinTeamSize = minTeam,
            Prizes = prize > 0 ? new() { new() { Position = "1", RewardAmount = prize } } : new()
        });
        Is(r, 201);
        var id = TournamentIdOf(r);
        await ApproveTournament(id);
        return (o, f, s, id);
    }

    /// <summary>Id giải trong response 201 của CreateTournamentAsync (Data = { tournamentId, approvalStatus })</summary>
    protected static Guid TournamentIdOf(ApiResponse<object?> created) =>
        (Guid)created.Data!.GetType().GetProperty("tournamentId")!.GetValue(created.Data)!;

    protected async Task<Guid> Pid(Guid tour, Guid user) { await using var db = Db(); return await db.TournamentParticipants.Where(p => p.TournamentId == tour && p.UserId == user && !p.IsDeleted).Select(p => p.Id).FirstAsync(); }

    /// <summary>Bảng đơn 2 người đã đăng ký và đã sinh nhánh (1 trận chung kết).</summary>
    protected async Task<(Account owner, Facility fac, SportCategory sport, Guid child, Guid match, Account p1, Account p2)> Bracket(decimal prize = 0)
    {
        var (o, f, s, child) = await Tour(prize: prize);
        var a = await User(); var b = await User();
        Is(await Tours.RegisterTournamentAsync(a.Id, child, null), 200);
        Is(await Tours.RegisterTournamentAsync(b.Id, child, null), 200);
        Is(await Tours.GenerateBracketAsync(child, o.Id), 200);
        await using var db = Db();
        var match = await db.BracketMatches.Include(x => x.Participant1).FirstAsync(x => x.TournamentId == child);
        // Bốc thăm ngẫu nhiên: trả về 2 người theo thứ tự trong trận (p1 = đấu thủ 1)
        return match.Participant1!.UserId == a.Id ? (o, f, s, child, match.Id, a, b) : (o, f, s, child, match.Id, b, a);
    }

    protected async Task SetStatus(Guid tour, TournamentStatus st) { await using var db = Db(); (await db.Tournaments.FindAsync(tour))!.Status = st; await db.SaveChangesAsync(); }

    /// <summary>Bracket() rồi xếp trận vào ca giữ cho giải bắt đầu sau startMinutes phút (mặc định 15: đang trong khung điểm danh 45 phút trước trận)</summary>
    protected async Task<(Account owner, Facility fac, SportCategory sport, Guid child, Guid match, Account p1, Account p2)> ScheduledBracket(double startMinutes = 15)
    {
        var r = await Bracket();
        var sl = await Slot(await Court(r.fac, r.sport), DateTimeOffset.UtcNow.AddMinutes(startMinutes), status: CourtSlotStatus.Reserved);
        await using var db = Db();
        (await db.BracketMatches.FindAsync(r.match))!.CourtSlotId = sl.Id;
        await db.SaveChangesAsync();
        return r;
    }
}

public class TeamServiceTests(DbFixture fx) : TeamBase(fx)
{
    ITeamService S => Teams;

    [Fact, UT("CreateTeamAsync", 'N', "Người chơi đăng nhập", "Name hợp lệ, không mời ai", "201; người tạo là đội trưởng, đội có 1 thành viên", "Tạo đội thành công")]
    public async Task CreateTeamAsync_01() { var u = await User(); var r = await S.CreateTeamAsync(u.Id, new() { Name = Uniq("Đội "), SportCategoryId = (await TeamSport()).Id, SkillLevel = "BEGINNER" }); Is(r, 201); Assert.Single((await S.GetTeamMembersAsync(r.Data!.Id, u.Id)).Data!); }

    [Fact, UT("CreateTeamAsync", 'N', "Có người chơi B (SĐT 0388888888)", "Name, MemberAccountIds = [A], MemberPhones = [SĐT của B]", "201; gửi 2 lời mời (chưa thêm thẳng vào đội)")]
    public async Task CreateTeamAsync_02()
    {
        var u = await User(); var a = await User(); var b = await User();
        var r = await S.CreateTeamAsync(u.Id, new() { Name = Uniq("Đội "), SportCategoryId = (await TeamSport()).Id, SkillLevel = "BEGINNER", MemberAccountIds = new() { a.Id }, MemberPhones = new() { b.Phone } });
        Is(r, 201); Is(await S.GetTeamInvitationsAsync(u.Id, r.Data!.Id, "PENDING"), 200);
        Assert.Equal(2, (await S.GetTeamInvitationsAsync(u.Id, r.Data!.Id, "PENDING")).Data!.Count());
    }

    [Fact, UT("CreateTeamAsync", 'N', "Có người chơi B (SĐT 09xxxxxxxx)", "MemberPhones = [\"+84 9xx xxx xxx\", \"0999 000 111\" (không có tài khoản)]", "201; mời được B, message nêu số không tìm thấy", "Tạo đội thành công và đã gửi 1 lời mời. ... Không tìm thấy tài khoản hợp lệ với số: 0999000111.")]
    public async Task CreateTeamAsync_phoneFormats()
    {
        var u = await User(); var b = await User();
        var intl = "+84 " + b.Phone![1..4] + " " + b.Phone[4..7] + " " + b.Phone[7..];
        var r = await S.CreateTeamAsync(u.Id, new() { Name = Uniq("Đội "), SportCategoryId = (await TeamSport()).Id, MemberPhones = new() { intl, "0999 000 111" } });
        Is(r, 201, "0999000111");
        Assert.Single((await S.GetTeamInvitationsAsync(u.Id, r.Data!.Id, "PENDING")).Data!);
    }

    [Fact, UT("CreateTeamAsync", 'A', "", "Name = \"   \"", "400", "Tên đội không được để trống.")]
    public async Task CreateTeamAsync_03() { var u = await User(); Is(await S.CreateTeamAsync(u.Id, new() { Name = "   " }), 400, "Tên đội"); }

    [Fact, UT("CreateTeamAsync", 'A', "", "creatorUserId không tồn tại", "404", "Người dùng không tồn tại.")]
    public async Task CreateTeamAsync_04() => Is(await S.CreateTeamAsync(Guid.NewGuid(), new() { Name = "Đội X", SportCategoryId = (await TeamSport()).Id, SkillLevel = "BEGINNER" }), 404);

    [Fact, UT("CreateTeamAsync", 'B', "Có 20 người chơi; Admin không giới hạn số người mỗi đội của môn", "MemberAccountIds = 20 người (+ đội trưởng = 21)", "400", "Đội chỉ được tối đa 20 thành viên (bao gồm đội trưởng).")]
    public async Task CreateTeamAsync_05()
    {
        await NoSportTeamLimit(); var u = await User(); var ids = new List<Guid>(); for (int i = 0; i < 20; i++) ids.Add((await User()).Id);
        Is(await S.CreateTeamAsync(u.Id, new() { Name = Uniq("Đội "), SportCategoryId = (await TeamSport()).Id, SkillLevel = "BEGINNER", MemberAccountIds = ids }), 400, "tối đa 20");
    }

    [Fact, UT("CreateTeamAsync", 'A', "", "Không chọn môn của đội", "400", "Vui lòng chọn môn thể thao của đội.")]
    public async Task CreateTeamAsync_06() { var u = await User(); Is(await S.CreateTeamAsync(u.Id, new() { Name = Uniq("Đội "), SkillLevel = "BEGINNER" }), 400, "môn thể thao"); }

    [Fact, UT("CreateTeamAsync", 'A', "Người tạo chưa làm khảo sát toàn diện môn của đội", "Tạo đội", "403", "Bạn chưa có Elo môn này. Vui lòng làm khảo sát toàn diện ...")]
    public async Task CreateTeamAsync_07() { var u = await User(); var s = await TeamSport(); await Unrate(u.Id, s.Id); var r = await S.CreateTeamAsync(u.Id, new() { Name = Uniq("Đội "), SportCategoryId = s.Id }); Is(r, 403, "khảo sát toàn diện"); Assert.Equal(ErrorCodes.RatingRequired, r.ErrorCode); }

    [Fact, UT("CreateTeamAsync", 'N', "Người tạo có Elo cá nhân 1300", "Tạo đội", "201; Elo đội = 1300, 0 trận, trình độ đội ADVANCED")]
    public async Task CreateTeamAsync_elo()
    {
        var u = await User(); var s = await TeamSport(); await SetElo(u.Id, s.Id, 1300);
        var r = await S.CreateTeamAsync(u.Id, new() { Name = Uniq("Đội "), SportCategoryId = s.Id }); Is(r, 201);
        await using var db = Db(); var t = await db.SportRatings.FirstAsync(x => x.OwnerId == r.Data!.Id);
        Assert.Equal(1300, t.Rating); Assert.Equal(0, t.RatedMatches); Assert.Equal("ADVANCED", (await db.Teams.FindAsync(r.Data!.Id))!.SkillLevel);
    }

    [Fact, UT("AcceptInvitationAsync", 'N', "Đội trưởng Elo 1300, Elo đội đã có 3 trận; người được mời Elo 1100", "Chấp nhận lời mời", "200; Elo đội tính lại = 1200, về 0 trận")]
    public async Task AcceptInvitationAsync_recalculates()
    {
        var m = await User(); var s = await TeamSport(); await SetElo(m.Id, s.Id, 1100);
        var cap = await User(); await SetElo(cap.Id, s.Id, 1300);
        var t = await S.CreateTeamAsync(cap.Id, new() { Name = Uniq("Đội "), SportCategoryId = s.Id }); Is(t, 201);
        await using (var db = Db()) await db.SportRatings.Where(x => x.OwnerId == t.Data!.Id).ExecuteUpdateAsync(x => x.SetProperty(r => r.RatedMatches, 3));
        var inv = await S.InviteMemberAsync(cap.Id, t.Data!.Id, new() { AccountId = m.Id }); Is(inv, 201);
        Is(await S.AcceptInvitationAsync(m.Id, inv.Data!.Id), 200);
        await using var db2 = Db(); var rt = await db2.SportRatings.FirstAsync(x => x.OwnerId == t.Data!.Id);
        Assert.Equal(1200, rt.Rating); Assert.Equal(0, rt.RatedMatches);
    }

    [Fact, UT("AcceptInvitationAsync", 'A', "Người được mời chưa làm khảo sát toàn diện môn của đội", "Chấp nhận lời mời", "403", "Bạn chưa có Elo môn của đội. ...")]
    public async Task AcceptInvitationAsync_noElo()
    {
        var m = await User(); var (cap, t) = await Team(); await Unrate(m.Id, (await TeamSport()).Id);
        var inv = await S.InviteMemberAsync(cap.Id, t, new() { AccountId = m.Id }); Is(inv, 201);
        var r = await S.AcceptInvitationAsync(m.Id, inv.Data!.Id); Is(r, 403, "khảo sát toàn diện"); Assert.Equal(ErrorCodes.RatingRequired, r.ErrorCode);
    }

    [Fact, UT("LeaveTeamAsync", 'N', "Đội 2 người Elo 1300 + 1100 (Elo đội 1200)", "Người Elo 1100 rời đội", "200; Elo đội tính lại = 1300")]
    public async Task LeaveTeamAsync_recalculates()
    {
        var m = await User(); var s = await TeamSport(); await SetElo(m.Id, s.Id, 1100);
        var cap = await User(); await SetElo(cap.Id, s.Id, 1300);
        var t = await S.CreateTeamAsync(cap.Id, new() { Name = Uniq("Đội "), SportCategoryId = s.Id });
        var inv = await S.InviteMemberAsync(cap.Id, t.Data!.Id, new() { AccountId = m.Id }); await S.AcceptInvitationAsync(m.Id, inv.Data!.Id);
        Is(await S.LeaveTeamAsync(m.Id, t.Data!.Id), 200);
        await using var db = Db(); Assert.Equal(1300, (await db.SportRatings.FirstAsync(x => x.OwnerId == t.Data!.Id)).Rating);
    }

    [Fact, UT("GetMyTeamsAsync", 'N', "Người chơi là đội trưởng 1 đội", "userId", "200 + 1 đội", "Success")]
    public async Task GetMyTeamsAsync_01() { var (cap, _) = await Team(); Assert.Single((await S.GetMyTeamsAsync(cap.Id)).Data!); }

    [Fact, UT("GetMyTeamsAsync", 'B', "Người chơi chưa có đội", "userId", "200 + rỗng", "Success")]
    public async Task GetMyTeamsAsync_02() { var u = await User(); var r = await S.GetMyTeamsAsync(u.Id); Is(r, 200); Assert.Empty(r.Data!); }

    [Fact, UT("GetTeamDetailAsync", 'N', "Đội tồn tại", "teamId, viewer là thành viên", "200 + thông tin đội", "Success")]
    public async Task GetTeamDetailAsync_01() { var (cap, t) = await Team(); Is(await S.GetTeamDetailAsync(t, cap.Id), 200); }

    [Fact, UT("GetTeamDetailAsync", 'A', "", "teamId không tồn tại", "404", "Đội không tồn tại.")]
    public async Task GetTeamDetailAsync_02() => Is(await S.GetTeamDetailAsync(Guid.NewGuid()), 404);

    [Fact, UT("GetTeamMembersAsync", 'N', "Đội có đội trưởng + 1 thành viên", "teamId", "200 + 2 thành viên", "Success")]
    public async Task GetTeamMembersAsync_01() { var m = await User(); var (cap, t) = await Team(m); Assert.Equal(2, (await S.GetTeamMembersAsync(t, cap.Id)).Data!.Count()); }

    [Fact, UT("GetTeamMembersAsync", 'A', "", "teamId không tồn tại", "404", "Đội không tồn tại.")]
    public async Task GetTeamMembersAsync_02() => Is(await S.GetTeamMembersAsync(Guid.NewGuid()), 404);

    [Fact, UT("RemoveTeamMemberAsync", 'N', "Đội có 1 thành viên, chưa tham gia giải", "Đội trưởng xóa thành viên", "200", "Xóa thành viên khỏi đội thành công.")]
    public async Task RemoveTeamMemberAsync_01() { var m = await User(); var (cap, t) = await Team(m); Is(await S.RemoveTeamMemberAsync(cap.Id, t, m.Id), 200, "thành công"); }

    [Fact, UT("RemoveTeamMemberAsync", 'A', "Đội có 1 thành viên", "Thành viên thường xóa người khác", "403", "Chỉ đội trưởng mới có quyền xóa thành viên khỏi đội.")]
    public async Task RemoveTeamMemberAsync_02() { var m = await User(); var m2 = await User(); var (_, t) = await Team(m, m2); Is(await S.RemoveTeamMemberAsync(m.Id, t, m2.Id), 403); }

    [Fact, UT("RemoveTeamMemberAsync", 'A', "Đội tồn tại", "accountId không thuộc đội", "404", "Thành viên không tồn tại trong đội này.")]
    public async Task RemoveTeamMemberAsync_03() { var (cap, t) = await Team(); var x = await User(); Is(await S.RemoveTeamMemberAsync(cap.Id, t, x.Id), 404, "Thành viên"); }

    [Fact, UT("RemoveTeamMemberAsync", 'A', "", "teamId không tồn tại", "404", "Đội không tồn tại.")]
    public async Task RemoveTeamMemberAsync_04() { var u = await User(); Is(await S.RemoveTeamMemberAsync(u.Id, Guid.NewGuid(), Guid.NewGuid()), 404); }

    [Fact, UT("RemoveTeamMemberAsync", 'A', "Đội đang tham gia giải chưa kết thúc", "Đội trưởng xóa thành viên", "400", "Đội đang tham gia giải đấu chưa kết thúc, không thể xóa thành viên lúc này.")]
    public async Task RemoveTeamMemberAsync_05()
    {
        var m = await User(); var (cap, t) = await Team(m); var (_, _, _, child) = await Tour(TournamentCategoryType.PREMADE_TEAMS);
        Is(await Tours.RegisterTournamentAsync(cap.Id, child, t), 200);
        Is(await S.RemoveTeamMemberAsync(cap.Id, t, m.Id), 400, "giải đấu");
    }

    [Fact, UT("LeaveTeamAsync", 'N', "Thành viên thường của đội", "Rời đội", "200", "Bạn đã rời khỏi đội.")]
    public async Task LeaveTeamAsync_01() { var m = await User(); var (_, t) = await Team(m); Is(await S.LeaveTeamAsync(m.Id, t), 200, "rời khỏi đội"); }

    [Fact, UT("LeaveTeamAsync", 'A', "Đội trưởng", "Rời đội", "400", "Đội trưởng không thể rời đội. Hãy chuyển quyền đội trưởng hoặc giải tán đội.")]
    public async Task LeaveTeamAsync_02() { var (cap, t) = await Team(); Is(await S.LeaveTeamAsync(cap.Id, t), 400, "Đội trưởng"); }

    [Fact, UT("LeaveTeamAsync", 'A', "Người ngoài đội", "Rời đội", "404", "Bạn không phải là thành viên của đội này.")]
    public async Task LeaveTeamAsync_03() { var (_, t) = await Team(); var x = await User(); Is(await S.LeaveTeamAsync(x.Id, t), 404); }

    [Fact, UT("LeaveTeamAsync", 'A', "", "teamId không tồn tại", "404", "Đội không tồn tại.")]
    public async Task LeaveTeamAsync_04() { var x = await User(); Is(await S.LeaveTeamAsync(x.Id, Guid.NewGuid()), 404, "Đội không tồn tại"); }

    [Fact, UT("UpdateTeamAsync", 'N', "Đội không bị khóa", "Name, Description mới", "200", "Cập nhật thông tin đội thành công.")]
    public async Task UpdateTeamAsync_01() { var (cap, t) = await Team(); Is(await S.UpdateTeamAsync(cap.Id, t, new() { Name = Uniq("Đội "), Description = "Mô tả" }), 200, "thành công"); }

    [Fact, UT("UpdateTeamAsync", 'A', "Đội tồn tại", "Không truyền trường nào", "400", "Vui lòng nhập thông tin cần sửa.")]
    public async Task UpdateTeamAsync_02() { var (cap, t) = await Team(); Is(await S.UpdateTeamAsync(cap.Id, t, new()), 400); }

    [Fact, UT("UpdateTeamAsync", 'A', "Đội tồn tại", "Name = \"\"", "400", "Tên đội không được để trống.")]
    public async Task UpdateTeamAsync_03() { var (cap, t) = await Team(); Is(await S.UpdateTeamAsync(cap.Id, t, new() { Name = "" }), 400, "Tên đội"); }

    [Fact, UT("UpdateTeamAsync", 'A', "Đội bị Admin khóa", "Name mới", "403", "Đội đang bị Quản trị viên khóa (lý do: ...). Không thể sửa thông tin đội.")]
    public async Task UpdateTeamAsync_04() { var (cap, t) = await Team(); await SetTeamLocked(t); Is(await S.UpdateTeamAsync(cap.Id, t, new() { Name = "X" }), 403, "khóa"); }

    [Fact, UT("UpdateTeamAsync", 'A', "Đội có 1 thành viên", "Thành viên thường sửa", "403", "Chỉ đội trưởng mới có quyền sửa thông tin đội.")]
    public async Task UpdateTeamAsync_05() { var m = await User(); var (_, t) = await Team(m); Is(await S.UpdateTeamAsync(m.Id, t, new() { Name = "X" }), 403, "Chỉ đội trưởng"); }

    [Fact, UT("DisbandTeamAsync", 'N', "Đội không tham gia giải nào", "Đội trưởng giải tán", "200", "Đã giải tán đội.")]
    public async Task DisbandTeamAsync_01() { var m = await User(); var (cap, t) = await Team(m); Is(await S.DisbandTeamAsync(cap.Id, t), 200); Is(await S.GetTeamDetailAsync(t), 404); }

    [Fact, UT("DisbandTeamAsync", 'A', "Đội có 1 thành viên", "Thành viên thường giải tán", "403", "Chỉ đội trưởng mới có quyền giải tán đội.")]
    public async Task DisbandTeamAsync_02() { var m = await User(); var (_, t) = await Team(m); Is(await S.DisbandTeamAsync(m.Id, t), 403); }

    [Fact, UT("DisbandTeamAsync", 'A', "Đội đang tham gia giải chưa kết thúc", "Đội trưởng giải tán", "400", "Đội đang tham gia giải đấu chưa kết thúc, không thể giải tán. Vui lòng hủy đăng ký giải trước.")]
    public async Task DisbandTeamAsync_03() { var (cap, t) = await Team(await User()); var (_, _, _, child) = await Tour(TournamentCategoryType.PREMADE_TEAMS); Is(await Tours.RegisterTournamentAsync(cap.Id, child, t), 200); Is(await S.DisbandTeamAsync(cap.Id, t), 400); }

    [Fact, UT("DisbandTeamAsync", 'A', "", "teamId không tồn tại", "404", "Đội không tồn tại.")]
    public async Task DisbandTeamAsync_04() { var u = await User(); Is(await S.DisbandTeamAsync(u.Id, Guid.NewGuid()), 404); }

    [Fact, UT("TransferCaptainAsync", 'N', "Đội có thành viên M", "NewCaptainId = M", "200; M thành đội trưởng", "Chuyển quyền đội trưởng thành công.")]
    public async Task TransferCaptainAsync_01() { var m = await User(); var (cap, t) = await Team(m); Is(await S.TransferCaptainAsync(cap.Id, t, new() { NewCaptainId = m.Id }), 200); Is(await S.LeaveTeamAsync(cap.Id, t), 200); }

    [Fact, UT("TransferCaptainAsync", 'A', "Đội tồn tại", "NewCaptainId = chính đội trưởng", "400", "Bạn đang là đội trưởng của đội này.")]
    public async Task TransferCaptainAsync_02() { var (cap, t) = await Team(); Is(await S.TransferCaptainAsync(cap.Id, t, new() { NewCaptainId = cap.Id }), 400, "đang là đội trưởng"); }

    [Fact, UT("TransferCaptainAsync", 'A', "Đội tồn tại", "NewCaptainId = người ngoài đội", "400", "Người nhận phải là thành viên hiện tại của đội.")]
    public async Task TransferCaptainAsync_03() { var (cap, t) = await Team(); var x = await User(); Is(await S.TransferCaptainAsync(cap.Id, t, new() { NewCaptainId = x.Id }), 400, "thành viên hiện tại"); }

    [Fact, UT("TransferCaptainAsync", 'A', "Thành viên M bị khóa tài khoản", "NewCaptainId = M", "400", "Tài khoản nhận quyền đội trưởng đã bị khóa hoặc không tồn tại.")]
    public async Task TransferCaptainAsync_04()
    {
        var m = await User(); var (cap, t) = await Team(m);
        await using (var db = Db()) { (await db.Accounts.FindAsync(m.Id))!.IsActive = false; await db.SaveChangesAsync(); }
        Is(await S.TransferCaptainAsync(cap.Id, t, new() { NewCaptainId = m.Id }), 400, "bị khóa");
    }

    [Fact, UT("TransferCaptainAsync", 'A', "Đội có thành viên M", "M (không phải đội trưởng) chuyển quyền", "403", "Chỉ đội trưởng mới có quyền chuyển giao quyền đội trưởng.")]
    public async Task TransferCaptainAsync_05() { var m = await User(); var (cap, t) = await Team(m); Is(await S.TransferCaptainAsync(m.Id, t, new() { NewCaptainId = cap.Id }), 403); }

    static Stream Img() => new MemoryStream(new byte[] { 1, 2, 3 });

    [Fact, UT("UploadLogoAsync", 'N', "Đội không bị khóa", "logo.png 3 byte, image/png", "200; LogoUrl mới", "Cập nhật logo đội thành công.")]
    public async Task UploadLogoAsync_01()
    {
        var (cap, t) = await Team(); Is(await S.UploadLogoAsync(cap.Id, t, Img(), "logo.png", "image/png", 3), 200, "logo");
        await using var db = Db(); var log = await db.AuditLogs.SingleAsync(l => l.UserId == cap.Id && l.Action == "UPDATE_TEAM_LOGO");
        Assert.Contains(t.ToString(), log.NewValues);
    }

    [Fact, UT("UploadLogoAsync", 'B', "", "length = 0", "400", "Vui lòng chọn ảnh để tải lên.")]
    public async Task UploadLogoAsync_02() { var (cap, t) = await Team(); Is(await S.UploadLogoAsync(cap.Id, t, Img(), "logo.png", "image/png", 0), 400, "chọn ảnh"); }

    [Fact, UT("UploadLogoAsync", 'B', "", "length = 5MB + 1 byte", "400", "Logo không được vượt quá 5MB.")]
    public async Task UploadLogoAsync_03() { var (cap, t) = await Team(); Is(await S.UploadLogoAsync(cap.Id, t, Img(), "logo.png", "image/png", 5 * 1024 * 1024 + 1), 400, "5MB"); }

    [Fact, UT("UploadLogoAsync", 'A', "", "contentType = application/pdf", "400", "Chỉ hỗ trợ ảnh định dạng JPG, PNG hoặc WEBP.")]
    public async Task UploadLogoAsync_04() { var (cap, t) = await Team(); Is(await S.UploadLogoAsync(cap.Id, t, Img(), "a.pdf", "application/pdf", 3), 400, "JPG"); }

    [Fact, UT("UploadLogoAsync", 'A', "Dịch vụ lưu ảnh lỗi", "logo.png hợp lệ", "500", "Tải logo lên thất bại, vui lòng thử lại sau.")]
    public async Task UploadLogoAsync_05() { var (cap, t) = await Team(); Fakes.Storage.Fail = true; try { Is(await S.UploadLogoAsync(cap.Id, t, Img(), "logo.png", "image/png", 3), 500); } finally { Fakes.Storage.Fail = false; } }

    [Fact, UT("UploadLogoAsync", 'A', "Đội bị Admin khóa", "logo.png hợp lệ", "403", "Đội đang bị Quản trị viên khóa. Không thể đổi logo.")]
    public async Task UploadLogoAsync_06() { var (cap, t) = await Team(); await SetTeamLocked(t); Is(await S.UploadLogoAsync(cap.Id, t, Img(), "logo.png", "image/png", 3), 403); }

    [Fact, UT("SearchTeamsAsync", 'N', "Có đội tên duy nhất", "keyword = tên đội", "200 + 1 đội", "Success")]
    public async Task SearchTeamsAsync_01() { var (_, t) = await Team(); var name = (await S.GetTeamDetailAsync(t)).Data!.Name; var r = await S.SearchTeamsAsync(name, 1, 10); Is(r, 200); Assert.Single(r.Data!.Items); }

    [Fact, UT("SearchTeamsAsync", 'B', "", "keyword không khớp đội nào", "200 + rỗng", "Không tìm thấy đội phù hợp")]
    public async Task SearchTeamsAsync_02() => Is(await S.SearchTeamsAsync(Uniq("zz"), 1, 10), 200, "Không tìm thấy");

    [Fact, UT("GetTeamTournamentsAsync", 'N', "Đội 2 người đã đăng ký 1 bảng đấu", "teamId", "200 + 1 dòng cho bảng đấu đó (không lặp theo thành viên)", "Success")]
    public async Task GetTeamTournamentsAsync_01() { var (cap, t) = await Team(await User()); var (_, _, _, child) = await Tour(TournamentCategoryType.PREMADE_TEAMS); await Tours.RegisterTournamentAsync(cap.Id, child, t); Assert.Single((await S.GetTeamTournamentsAsync(t)).Data!); }

    [Fact, UT("GetTeamTournamentsAsync", 'B', "Đội chưa tham gia giải nào", "teamId", "200 + rỗng", "Đội chưa tham gia giải đấu nào")]
    public async Task GetTeamTournamentsAsync_02() { var (_, t) = await Team(); Is(await S.GetTeamTournamentsAsync(t), 200, "chưa tham gia"); }

    [Fact, UT("GetTeamTournamentsAsync", 'A', "", "teamId không tồn tại", "404", "Đội không tồn tại.")]
    public async Task GetTeamTournamentsAsync_03() => Is(await S.GetTeamTournamentsAsync(Guid.NewGuid()), 404);

    [Fact, UT("InviteMemberAsync", 'N', "Đội chưa đủ người", "AccountId của người chơi khác", "201; lời mời PENDING hạn 7 ngày", "Đã gửi lời mời.")]
    public async Task InviteMemberAsync_01() { var (cap, t) = await Team(); var x = await User(); Is(await S.InviteMemberAsync(cap.Id, t, new() { AccountId = x.Id, Message = "Vào đội nhé" }), 201); }

    [Fact, UT("InviteMemberAsync", 'N', "Đội chưa đủ người", "Phone của người chơi khác", "201", "Đã gửi lời mời.")]
    public async Task InviteMemberAsync_02() { var (cap, t) = await Team(); var x = await User(); Is(await S.InviteMemberAsync(cap.Id, t, new() { Phone = x.Phone }), 201); }

    [Fact, UT("InviteMemberAsync", 'A', "", "Không có AccountId và Phone", "400", "Vui lòng cung cấp AccountId hoặc Phone.")]
    public async Task InviteMemberAsync_03() { var (cap, t) = await Team(); Is(await S.InviteMemberAsync(cap.Id, t, new()), 400, "AccountId hoặc Phone"); }

    [Fact, UT("InviteMemberAsync", 'A', "", "Phone không tồn tại", "404", "Không tìm thấy tài khoản với số điện thoại '...'.")]
    public async Task InviteMemberAsync_04() { var (cap, t) = await Team(); Is(await S.InviteMemberAsync(cap.Id, t, new() { Phone = "0399999990" }), 404); }

    [Fact, UT("InviteMemberAsync", 'A', "", "AccountId = chính đội trưởng", "400", "Bạn không thể tự mời chính mình.")]
    public async Task InviteMemberAsync_05() { var (cap, t) = await Team(); Is(await S.InviteMemberAsync(cap.Id, t, new() { AccountId = cap.Id }), 400, "chính mình"); }

    [Fact, UT("InviteMemberAsync", 'A', "M đã là thành viên", "AccountId = M", "400", "Người dùng này đã là thành viên của đội.")]
    public async Task InviteMemberAsync_06() { var m = await User(); var (cap, t) = await Team(m); Is(await S.InviteMemberAsync(cap.Id, t, new() { AccountId = m.Id }), 400, "đã là thành viên"); }

    [Fact, UT("InviteMemberAsync", 'A', "X đang có lời mời chờ", "Mời X lần 2", "409", "Người dùng này đang có lời mời chờ phản hồi từ đội.")]
    public async Task InviteMemberAsync_07() { var (cap, t) = await Team(); var x = await User(); await S.InviteMemberAsync(cap.Id, t, new() { AccountId = x.Id }); Is(await S.InviteMemberAsync(cap.Id, t, new() { AccountId = x.Id }), 409); }

    [Fact, UT("InviteMemberAsync", 'A', "X bị khóa tài khoản", "AccountId = X", "400", "Tài khoản này đang bị khóa, không thể thêm vào đội.")]
    public async Task InviteMemberAsync_08() { var (cap, t) = await Team(); var x = await User(active: false); Is(await S.InviteMemberAsync(cap.Id, t, new() { AccountId = x.Id }), 400, "bị khóa"); }

    [Fact, UT("InviteMemberAsync", 'A', "Đội bị Admin khóa", "AccountId hợp lệ", "403", "Đội đang bị Quản trị viên khóa. Không thể mời thành viên.")]
    public async Task InviteMemberAsync_09() { var (cap, t) = await Team(); await SetTeamLocked(t); var x = await User(); Is(await S.InviteMemberAsync(cap.Id, t, new() { AccountId = x.Id }), 403); }

    [Fact, UT("InviteMemberAsync", 'A', "Có thành viên M", "M (không phải đội trưởng) mời", "403", "Chỉ đội trưởng mới có quyền mời thành viên.")]
    public async Task InviteMemberAsync_10() { var m = await User(); var (_, t) = await Team(m); var x = await User(); Is(await S.InviteMemberAsync(m.Id, t, new() { AccountId = x.Id }), 403, "Chỉ đội trưởng"); }

    [Fact, UT("GetMyInvitationsAsync", 'N', "Người chơi có 1 lời mời", "status = null (mặc định PENDING)", "200 + 1 lời mời", "Success")]
    public async Task GetMyInvitationsAsync_01() { var (cap, t) = await Team(); var x = await User(); await S.InviteMemberAsync(cap.Id, t, new() { AccountId = x.Id }); Assert.Single((await S.GetMyInvitationsAsync(x.Id, null)).Data!); }

    [Fact, UT("GetMyInvitationsAsync", 'A', "", "status = \"OPEN\"", "400", "status chỉ nhận: ALL, PENDING, ACCEPTED, DECLINED, CANCELLED, EXPIRED.")]
    public async Task GetMyInvitationsAsync_02() { var x = await User(); Is(await S.GetMyInvitationsAsync(x.Id, "OPEN"), 400); }

    [Fact, UT("GetMyInvitationsAsync", 'B', "Người chơi không có lời mời", "status = ALL", "200 + rỗng", "Bạn không có lời mời nào")]
    public async Task GetMyInvitationsAsync_03() { var x = await User(); Is(await S.GetMyInvitationsAsync(x.Id, "ALL"), 200, "không có lời mời"); }

    [Fact, UT("GetTeamInvitationsAsync", 'N', "Đội có 1 lời mời", "status = PENDING", "200 + 1 lời mời", "Success")]
    public async Task GetTeamInvitationsAsync_01() { var (cap, t) = await Team(); await S.InviteMemberAsync(cap.Id, t, new() { AccountId = (await User()).Id }); Assert.Single((await S.GetTeamInvitationsAsync(cap.Id, t, "PENDING")).Data!); }

    [Fact, UT("GetTeamInvitationsAsync", 'A', "Có thành viên M", "M (không phải đội trưởng) xem", "403", "Chỉ đội trưởng mới xem được danh sách lời mời của đội.")]
    public async Task GetTeamInvitationsAsync_02() { var m = await User(); var (_, t) = await Team(m); Is(await S.GetTeamInvitationsAsync(m.Id, t, null), 403); }

    [Fact, UT("GetTeamInvitationsAsync", 'A', "", "status = \"X\"", "400", "status chỉ nhận: ...")]
    public async Task GetTeamInvitationsAsync_03() { var (cap, t) = await Team(); Is(await S.GetTeamInvitationsAsync(cap.Id, t, "X"), 400); }

    [Fact, UT("GetTeamInvitationsAsync", 'A', "", "teamId không tồn tại", "404", "Đội không tồn tại.")]
    public async Task GetTeamInvitationsAsync_04() { var u = await User(); Is(await S.GetTeamInvitationsAsync(u.Id, Guid.NewGuid(), null), 404); }

    async Task<(Account cap, Guid team, Account x, Guid inv)> Inv()
    {
        var (cap, t) = await Team(); var x = await User();
        var r = await S.InviteMemberAsync(cap.Id, t, new() { AccountId = x.Id });
        return (cap, t, x, r.Data!.Id);
    }

    [Fact, UT("AcceptInvitationAsync", 'N', "X có lời mời PENDING", "X chấp nhận", "200; X thành thành viên", "Bạn đã tham gia đội \"...\".")]
    public async Task AcceptInvitationAsync_01() { var (_, t, x, inv) = await Inv(); Is(await S.AcceptInvitationAsync(x.Id, inv), 200, "đã tham gia đội"); Assert.Single((await S.GetMyTeamsAsync(x.Id)).Data!); }

    [Fact, UT("AcceptInvitationAsync", 'A', "Lời mời dành cho X", "Người khác chấp nhận", "403", "Lời mời này không dành cho bạn.")]
    public async Task AcceptInvitationAsync_02() { var (_, _, _, inv) = await Inv(); var y = await User(); Is(await S.AcceptInvitationAsync(y.Id, inv), 403, "không dành cho bạn"); }

    [Fact, UT("AcceptInvitationAsync", 'A', "X đã từ chối lời mời", "X chấp nhận", "400", "Lời mời này đã được xử lý trước đó.")]
    public async Task AcceptInvitationAsync_03() { var (_, _, x, inv) = await Inv(); await S.DeclineInvitationAsync(x.Id, inv); Is(await S.AcceptInvitationAsync(x.Id, inv), 400, "xử lý trước đó"); }

    [Fact, UT("AcceptInvitationAsync", 'B', "Lời mời đã quá hạn 7 ngày", "X chấp nhận", "400", "Lời mời đã hết hạn.")]
    public async Task AcceptInvitationAsync_04()
    {
        var (_, _, x, inv) = await Inv();
        await using (var db = Db()) { (await db.TeamInvitations.FindAsync(inv))!.ExpiresAt = Now.AddMinutes(-1); await db.SaveChangesAsync(); }
        Is(await S.AcceptInvitationAsync(x.Id, inv), 400, "hết hạn");
    }

    [Fact, UT("AcceptInvitationAsync", 'A', "Đội bị khóa sau khi gửi lời mời", "X chấp nhận", "403", "Đội đang bị Quản trị viên khóa. Chưa thể tham gia đội lúc này.")]
    public async Task AcceptInvitationAsync_05() { var (_, t, x, inv) = await Inv(); await SetTeamLocked(t); Is(await S.AcceptInvitationAsync(x.Id, inv), 403); }

    [Fact, UT("AcceptInvitationAsync", 'A', "", "invitationId không tồn tại", "404", "Không tìm thấy lời mời hoặc đội đã giải tán.")]
    public async Task AcceptInvitationAsync_06() { var x = await User(); Is(await S.AcceptInvitationAsync(x.Id, Guid.NewGuid()), 404); }

    [Fact, UT("DeclineInvitationAsync", 'N', "X có lời mời PENDING", "X từ chối", "200", "Đã từ chối lời mời.")]
    public async Task DeclineInvitationAsync_01() { var (_, _, x, inv) = await Inv(); Is(await S.DeclineInvitationAsync(x.Id, inv), 200, "từ chối"); }

    [Fact, UT("DeclineInvitationAsync", 'A', "Lời mời dành cho X", "Người khác từ chối", "403", "Lời mời này không dành cho bạn.")]
    public async Task DeclineInvitationAsync_02() { var (_, _, _, inv) = await Inv(); Is(await S.DeclineInvitationAsync((await User()).Id, inv), 403); }

    [Fact, UT("DeclineInvitationAsync", 'A', "", "invitationId không tồn tại", "404", "Không tìm thấy lời mời hoặc đội đã giải tán.")]
    public async Task DeclineInvitationAsync_03() => Is(await S.DeclineInvitationAsync((await User()).Id, Guid.NewGuid()), 404);

    [Fact, UT("CancelInvitationAsync", 'N', "Lời mời PENDING", "Đội trưởng hủy", "200", "Đã hủy lời mời.")]
    public async Task CancelInvitationAsync_01() { var (cap, _, _, inv) = await Inv(); Is(await S.CancelInvitationAsync(cap.Id, inv), 200, "hủy lời mời"); }

    [Fact, UT("CancelInvitationAsync", 'A', "Lời mời đã bị hủy", "Hủy lần 2", "400", "Chỉ hủy được lời mời đang chờ phản hồi.")]
    public async Task CancelInvitationAsync_02() { var (cap, _, _, inv) = await Inv(); await S.CancelInvitationAsync(cap.Id, inv); Is(await S.CancelInvitationAsync(cap.Id, inv), 400); }

    [Fact, UT("CancelInvitationAsync", 'A', "Lời mời PENDING", "Người được mời tự hủy", "403", "Chỉ đội trưởng mới có quyền hủy lời mời.")]
    public async Task CancelInvitationAsync_03() { var (_, _, x, inv) = await Inv(); Is(await S.CancelInvitationAsync(x.Id, inv), 403); }

    [Fact, UT("CancelInvitationAsync", 'A', "", "invitationId không tồn tại", "404", "Không tìm thấy lời mời.")]
    public async Task CancelInvitationAsync_04() => Is(await S.CancelInvitationAsync((await User()).Id, Guid.NewGuid()), 404);
}

public class AdminTeamServiceTests(DbFixture fx) : TeamBase(fx)
{
    IAdminTeamService S => Svc<IAdminTeamService>();

    [Fact, UT("GetTeamsAsync", 'N', "Có đội của đội trưởng C", "CaptainId = C, Status = active", "200 + 1 đội", "Success")]
    public async Task GetTeamsAsync_01() { var (cap, _) = await Team(); var r = await S.GetTeamsAsync(new() { CaptainId = cap.Id, Status = "active" }); Is(r, 200); Assert.Single(r.Data!.Items); }

    [Fact, UT("GetTeamsAsync", 'A', "", "Status = \"deleted\"", "400", "status chỉ nhận: all, active, locked, disbanded.")]
    public async Task GetTeamsAsync_02() => Is(await S.GetTeamsAsync(new() { Status = "deleted" }), 400);

    [Fact, UT("GetTeamsAsync", 'B', "Người chơi không có đội", "CaptainId = người đó", "200 + rỗng", "Không có đội nào phù hợp")]
    public async Task GetTeamsAsync_03() { var u = await User(); Is(await S.GetTeamsAsync(new() { CaptainId = u.Id }), 200, "Không có đội"); }

    [Fact, UT("GetTeamDetailAsync", 'N', "Đội tồn tại", "teamId", "200 + thành viên, lời mời, giải đấu")]
    public async Task GetTeamDetailAsync_01() { var (_, t) = await Team(); Is(await S.GetTeamDetailAsync(t), 200); }

    [Fact, UT("GetTeamDetailAsync", 'A', "", "teamId không tồn tại", "404", "Đội không tồn tại.")]
    public async Task GetTeamDetailAsync_02() => Is(await S.GetTeamDetailAsync(Guid.NewGuid()), 404);

    [Fact, UT("GetStatisticsAsync", 'N', "Có đội trong hệ thống", "", "200 + số đội theo trạng thái")]
    public async Task GetStatisticsAsync_01() { await Team(); Is(await S.GetStatisticsAsync(), 200); }

    [Fact, UT("LockTeamAsync", 'N', "Đội có 1 lời mời đang chờ", "Reason = \"Tên phản cảm\"", "200; đội bị khóa, hủy lời mời đang chờ", "Đã khóa đội và hủy 1 lời mời đang chờ.")]
    public async Task LockTeamAsync_01() { var a = await User("Admin"); var (cap, t) = await Team(); await Teams.InviteMemberAsync(cap.Id, t, new() { AccountId = (await User()).Id }); Is(await S.LockTeamAsync(a.Id, t, new() { Reason = "Tên phản cảm" }), 200, "hủy 1 lời mời"); }

    [Fact, UT("LockTeamAsync", 'A', "", "Reason rỗng", "400", "Vui lòng nhập lý do khóa đội.")]
    public async Task LockTeamAsync_02() { var a = await User("Admin"); var (_, t) = await Team(); Is(await S.LockTeamAsync(a.Id, t, new() { Reason = "" }), 400); }

    [Fact, UT("LockTeamAsync", 'A', "Đội đã bị khóa", "Khóa lần 2", "409", "Đội này đã bị khóa trước đó.")]
    public async Task LockTeamAsync_03() { var a = await User("Admin"); var (_, t) = await Team(); await S.LockTeamAsync(a.Id, t, new() { Reason = "x" }); Is(await S.LockTeamAsync(a.Id, t, new() { Reason = "x" }), 409); }

    [Fact, UT("LockTeamAsync", 'A', "", "teamId không tồn tại", "404", "Đội không tồn tại hoặc đã giải tán.")]
    public async Task LockTeamAsync_04() { var a = await User("Admin"); Is(await S.LockTeamAsync(a.Id, Guid.NewGuid(), new() { Reason = "x" }), 404); }

    [Fact, UT("UnlockTeamAsync", 'N', "Đội đang bị khóa", "teamId", "200", "Đã mở khóa đội.")]
    public async Task UnlockTeamAsync_01() { var (_, t) = await Team(); await SetTeamLocked(t); Is(await S.UnlockTeamAsync(t), 200, "mở khóa"); }

    [Fact, UT("UnlockTeamAsync", 'A', "Đội không bị khóa", "teamId", "409", "Đội này không bị khóa.")]
    public async Task UnlockTeamAsync_02() { var (_, t) = await Team(); Is(await S.UnlockTeamAsync(t), 409); }

    [Fact, UT("UnlockTeamAsync", 'A', "", "teamId không tồn tại", "404", "Đội không tồn tại hoặc đã giải tán.")]
    public async Task UnlockTeamAsync_03() => Is(await S.UnlockTeamAsync(Guid.NewGuid()), 404);

    [Fact, UT("DisbandTeamAsync", 'N', "Đội không tham gia giải nào", "Reason = \"Vi phạm\"", "200", "Đã giải tán đội.")]
    public async Task DisbandTeamAsync_01() { var (_, t) = await Team(await User()); Is(await S.DisbandTeamAsync(t, new() { Reason = "Vi phạm" }), 200); }

    [Fact, UT("DisbandTeamAsync", 'A', "Đội đang tham gia giải chưa kết thúc", "teamId", "400", "Đội đang tham gia giải đấu chưa kết thúc, không thể giải tán. Hãy khóa đội và loại đội khỏi giải trước.")]
    public async Task DisbandTeamAsync_02() { var (cap, t) = await Team(await User()); var (_, _, _, child) = await Tour(TournamentCategoryType.PREMADE_TEAMS); Is(await Tours.RegisterTournamentAsync(cap.Id, child, t), 200); Is(await S.DisbandTeamAsync(t, null), 400); }

    [Fact, UT("DisbandTeamAsync", 'A', "", "teamId không tồn tại", "404", "Đội không tồn tại hoặc đã giải tán.")]
    public async Task DisbandTeamAsync_03() => Is(await S.DisbandTeamAsync(Guid.NewGuid(), null), 404);
}

public class TournamentServiceTests(DbFixture fx) : TeamBase(fx)
{
    ITournamentService S => Tours;

    CreateTournamentRequest Req(Guid fac, Guid cat, int max = 4, decimal fee = 0, decimal prize = 0) => new()
    {
        FacilityId = fac, CategoryId = cat, Name = Uniq("Giải "), StartDate = Now.AddDays(7),
        CategoryType = TournamentCategoryType.SINGLES, MaxParticipants = max, EntryFee = fee, Prizes = prize > 0 ? new() { new() { Position = "1", RewardAmount = prize } } : new()
    };

    // ---------------- CreateTournamentAsync
    [Fact, UT("CreateTournamentAsync", 'N', "Chủ sân có cơ sở đã duyệt, ví 1.000.000đ", "1 bảng đơn 4 người, phí 0, không giải thưởng, bắt đầu sau 7 ngày, không hợp đồng", "201; giải PENDING_ADMIN (chờ Admin duyệt), Admin nhận thông báo; chưa hiện công khai, chưa nhận đăng ký; Admin duyệt xong thì đăng ký được", "Đã tạo giải, chờ Quản trị viên duyệt trước khi công khai và nhận đăng ký.")]
    public async Task CreateTournamentAsync_01()
    {
        var o = await Owner(balance: 1_000_000); var f = await Facility(o); var s = await Sport(); var admin = await User("Admin");
        var r = await S.CreateTournamentAsync(o.Id, Req(f.Id, s.Id)); Is(r, 201, "chờ Quản trị viên duyệt");
        var id = TournamentIdOf(r);
        await using (var db = Db())
        {
            Assert.Equal(TournamentApprovalStatuses.PendingAdmin, (await db.Tournaments.FindAsync(id))!.ApprovalStatus);
            Assert.True(await db.NotificationLogs.AnyAsync(n => n.UserId == admin.Id && n.ReferenceId == id && n.Title.Contains("chờ duyệt")));
        }
        Assert.DoesNotContain((List<TournamentListResponse>)(await S.GetTournamentsAsync(f.Id, null, null)).Data!, x => x.Id == id);
        Is(await S.RegisterTournamentAsync((await User()).Id, id, null), 400, "Quản trị viên duyệt");
        Is(await Svc<IAdminTournamentService>().ReviewRequestAsync(admin.Id, id, true, null), 200, "Đã duyệt");
        Is(await S.RegisterTournamentAsync((await User()).Id, id, null), 200);
    }

    [Fact, UT("CreateTournamentAsync", 'N', "Chủ sân ví 1.000.000đ", "Giải nhất 300.000đ", "201; giải thưởng chỉ lưu để hiển thị, ví không bị giữ tiền")]
    public async Task CreateTournamentAsync_02() { var o = await Owner(balance: 1_000_000); var f = await Facility(o); var s = await Sport(); Is(await S.CreateTournamentAsync(o.Id, Req(f.Id, s.Id, prize: 300_000)), 201); Assert.Equal(new[] { 1_000_000m, 0m }, await WalletOf(o.Id)); }

    [Fact, UT("CreateTournamentAsync", 'B', "Chủ sân ví 0đ", "Giải nhất 300.000đ", "201 (không cần số dư cho giải thưởng)")]
    public async Task CreateTournamentAsync_03() { var o = await Owner(balance: 0); var f = await Facility(o); var s = await Sport(); Is(await S.CreateTournamentAsync(o.Id, Req(f.Id, s.Id, prize: 300_000)), 201); }

    [Fact, UT("CreateTournamentAsync", 'A', "", "FacilityId không tồn tại", "404", "Cơ sở thể thao không tồn tại.")]
    public async Task CreateTournamentAsync_04() { var o = await Owner(); var s = await Sport(); Is(await S.CreateTournamentAsync(o.Id, Req(Guid.NewGuid(), s.Id)), 404); }

    [Fact, UT("CreateTournamentAsync", 'N', "Người chơi đã eKYC, Fair Play 100, cơ sở của chủ sân khác đã duyệt", "FacilityId đó, contractFileUrl = hợp đồng thuê sân", "201; giải PENDING_ADMIN (không còn bước chủ sân đồng ý), lưu hợp đồng, chủ sân và Admin nhận thông báo", "Đã tạo giải, chờ Quản trị viên duyệt trước khi công khai và nhận đăng ký.")]
    public async Task CreateTournamentAsync_05()
    {
        var u = await User(); await Verify(u, "APPROVED"); var o2 = await Owner(); var f = await Facility(o2); var s = await Sport(); var admin = await User("Admin");
        var req = Req(f.Id, s.Id); req.ContractFileUrl = ContractUrl;
        Is(await S.CreateTournamentAsync(u.Id, req), 201, "chờ Quản trị viên duyệt");
        await using var db = Db(); var t = await db.Tournaments.FirstAsync(x => x.Name == req.Name);
        Assert.Equal(TournamentApprovalStatuses.PendingAdmin, t.ApprovalStatus); Assert.Equal(u.Id, t.OrganizerId); Assert.Equal(ContractUrl, t.ContractFileUrl);
        Assert.True(await db.NotificationLogs.AnyAsync(n => n.UserId == o2.Id && n.ReferenceId == t.Id && n.Title.Contains("cơ sở của bạn")));
        Assert.True(await db.NotificationLogs.AnyAsync(n => n.UserId == admin.Id && n.ReferenceId == t.Id && n.Title.Contains("chờ duyệt")));
    }

    [Fact, UT("CreateTournamentAsync", 'A', "Người chơi đã eKYC, cơ sở của chủ sân khác", "Không gửi contractFileUrl", "400", "Vui lòng tải lên hợp đồng thuê sân đã ký với chủ sân (contractFileUrl).")]
    public async Task CreateTournamentAsync_noContract()
    {
        var u = await User(); await Verify(u, "APPROVED"); var f = await Facility(await Owner()); var s = await Sport();
        Is(await S.CreateTournamentAsync(u.Id, Req(f.Id, s.Id)), 400, "hợp đồng thuê sân");
    }

    [Fact, UT("CreateTournamentAsync", 'A', "Người chơi đã eKYC, cơ sở của chủ sân khác", "contractFileUrl = \"abc\" (không phải link)", "400", "File hợp đồng thuê sân phải là link http/https (tối đa 1000 ký tự).")]
    public async Task CreateTournamentAsync_badContract()
    {
        var u = await User(); await Verify(u, "APPROVED"); var f = await Facility(await Owner()); var s = await Sport(); var req = Req(f.Id, s.Id); req.ContractFileUrl = "abc";
        Is(await S.CreateTournamentAsync(u.Id, req), 400, "http");
    }

    [Fact, UT("GetTournamentDetailAsync", 'N', "Giải người chơi tổ chức, có hợp đồng thuê sân", "Người lạ / Ban tổ chức / chủ sân / Admin xem chi tiết", "200; chỉ Ban tổ chức, chủ sân của cơ sở, Admin thấy contractFileUrl")]
    public async Task GetTournamentDetailAsync_contractVisibility()
    {
        var (u, f, tour) = await PlayerTour(fee: 0);
        async Task<string?> Seen(Guid? viewer, bool admin = false) => ((TournamentDetailResponse)(await S.GetTournamentDetailAsync(tour, viewer, admin)).Data!).ContractFileUrl;
        Assert.Null(await Seen(null)); Assert.Null(await Seen((await User()).Id));
        Assert.Equal(ContractUrl, await Seen(u.Id)); Assert.Equal(ContractUrl, await Seen(f.OwnerId)); Assert.Equal(ContractUrl, await Seen((await User("Admin")).Id, true));
    }

    [Fact, UT("UpdateTournamentInfoAsync", 'N', "Giải người chơi đang chờ Admin duyệt", "Thay contractFileUrl; xóa hợp đồng; sau khi duyệt thay tiếp", "200; 400 (bắt buộc có hợp đồng); 400 (chỉ thay khi chờ duyệt)")]
    public async Task UpdateTournamentInfoAsync_contract()
    {
        var (u, _, tour) = await PlayerTour(fee: 0);
        const string newUrl = "https://res.cloudinary.com/demo/raw/upload/sportnexus/tournament-docs/hop-dong-2.pdf";
        Is(await S.UpdateTournamentInfoAsync(u.Id, tour, new() { ContractFileUrl = newUrl }), 200);
        await using (var db = Db()) Assert.Equal(newUrl, (await db.Tournaments.FindAsync(tour))!.ContractFileUrl);
        Is(await S.UpdateTournamentInfoAsync(u.Id, tour, new() { ContractFileUrl = "" }), 400, "bắt buộc có hợp đồng");
        await ApproveTournament(tour);
        Is(await S.UpdateTournamentInfoAsync(u.Id, tour, new() { ContractFileUrl = ContractUrl }), 400, "chờ Quản trị viên duyệt");
    }

    [Fact, UT("CreateTournamentAsync", 'A', "Người chơi chưa eKYC", "Tạo giải ở cơ sở của chủ sân khác", "403", "Bạn cần xác minh danh tính (eKYC) ...")]
    public async Task CreateTournamentAsync_noKyc()
    {
        var u = await User(); var f = await Facility(await Owner()); var s = await Sport();
        Is(await S.CreateTournamentAsync(u.Id, Req(f.Id, s.Id)), 403, "eKYC");
    }

    [Fact, UT("CreateTournamentAsync", 'B', "Người chơi đã eKYC, Fair Play 79", "Tạo giải ở cơ sở của chủ sân khác", "403", "Cần điểm Fair Play từ 80 trở lên để tổ chức giải ...")]
    public async Task CreateTournamentAsync_lowFairPlay()
    {
        var u = await User(fairPlay: 79); await Verify(u, "APPROVED"); var f = await Facility(await Owner()); var s = await Sport();
        Is(await S.CreateTournamentAsync(u.Id, Req(f.Id, s.Id)), 403, "Fair Play");
    }

    /// <summary>
    /// Người chơi (đã eKYC) gửi yêu cầu tổ chức giải đơn (phí 100.000đ) ở cơ sở của chủ sân khác, kèm hợp đồng thuê sân; giải chờ Admin duyệt.
    /// Trả về (người tổ chức, cơ sở, id giải)
    /// </summary>
    async Task<(Account organizer, Facility fac, Guid tour)> PlayerTour(decimal fee = 100_000)
    {
        var u = await User(); await Verify(u, "APPROVED"); var o = await Owner(); var f = await Facility(o); var s = await Sport(); var req = Req(f.Id, s.Id, fee: fee);
        req.ContractFileUrl = ContractUrl;
        var created = await S.CreateTournamentAsync(u.Id, req);
        Is(created, 201);
        return (u, f, TournamentIdOf(created));
    }

    [Fact, UT("GetMyTournamentsAsync", 'N', "Người chơi tổ chức giải tại cơ sở của chủ sân, Admin duyệt", "Chủ sân xem scope=facility", "200; thấy giải (isOrganizer = false); chủ sân nhận thông báo; người tổ chức không thấy ở scope=facility")]
    public async Task GetMyTournamentsAsync_facilityScope()
    {
        var (u, f, tour) = await PlayerTour(fee: 0);
        Is(await Svc<IAdminTournamentService>().ReviewRequestAsync((await User("Admin")).Id, tour, true, null), 200);
        var mine = (List<SEP490_SPORTNEXUS_BE.Services.ResponseModel.MyTournamentOwnerResponse>)(await S.GetMyTournamentsAsync(f.OwnerId, true)).Data!;
        var t = Assert.Single(mine, x => x.Id == tour); Assert.False(t.IsOrganizer); Assert.Equal(u.Id, t.OrganizerId);
        Assert.DoesNotContain((List<SEP490_SPORTNEXUS_BE.Services.ResponseModel.MyTournamentOwnerResponse>)(await S.GetMyTournamentsAsync(f.OwnerId)).Data!, x => x.Id == tour);
        await using var db = Db();
        Assert.True(await db.NotificationLogs.AnyAsync(n => n.UserId == f.OwnerId && n.ReferenceId == tour && n.Title.Contains("cơ sở của bạn")));
    }

    [Fact, UT("UpdateTournamentInfoAsync", 'A', "Giải chưa có ai đăng ký, lệ phí 0đ", "id giải, EntryFee = 50.000", "400; lệ phí giữ nguyên 0đ", "Không được đổi lệ phí sau khi đã tạo giải.")]
    public async Task UpdateTournamentInfoAsync_entryFee()
    {
        var (o, _, _, c) = await Tour();
        Is(await S.UpdateTournamentInfoAsync(o.Id, c, new() { EntryFee = 50_000 }), 400, "Không được đổi lệ phí");
        await using var db = Db(); Assert.Equal(0m, (await db.Tournaments.FindAsync(c))!.EntryFee);
    }

    [Fact, UT("UpdateTournamentInfoAsync", 'A', "Giải đã có 1 người đăng ký", "id giải, EntryFee = 50.000", "400", "Không được đổi lệ phí sau khi đã tạo giải.")]
    public async Task UpdateTournamentInfoAsync_entryFeeAfterRegister()
    {
        var (o, _, _, c) = await Tour(); var p = await User(balance: 500_000);
        Is(await S.RegisterTournamentAsync(p.Id, c, null), 200);
        Is(await S.UpdateTournamentInfoAsync(o.Id, c, new() { EntryFee = 50_000 }), 400, "Không được đổi lệ phí");
    }

    [Fact, UT("UpdateTournamentInfoAsync", 'B', "Giải lệ phí 20.000đ", "EntryFee = 20.000 (đúng lệ phí hiện tại, FE gửi cả form) + Name mới", "200; tên đổi, lệ phí giữ nguyên")]
    public async Task UpdateTournamentInfoAsync_sameEntryFee()
    {
        var (o, _, _, c) = await Tour(fee: 20_000);
        Is(await S.UpdateTournamentInfoAsync(o.Id, c, new() { EntryFee = 20_000, Name = "Giải đổi tên" }), 200);
        await using var db = Db(); var t = (await db.Tournaments.FindAsync(c))!;
        Assert.Equal(20_000m, t.EntryFee); Assert.Equal("Giải đổi tên", t.Name);
    }

    [Fact, UT("UpdateTournamentInfoAsync", 'A', "Giải đang mở, hạn đăng ký = ngày bắt đầu - 48 giờ", "RegistrationDeadline muộn hơn hạn hiện tại 1 giờ", "400; hạn giữ nguyên", "Không được gia hạn hạn đăng ký (hiện tại ...), chỉ được rút ngắn.")]
    public async Task UpdateTournamentInfoAsync_extendDeadline()
    {
        var (o, _, _, c) = await Tour();
        DateTimeOffset old; await using (var db = Db()) old = (await db.Tournaments.FindAsync(c))!.RegistrationDeadline!.Value;
        Is(await S.UpdateTournamentInfoAsync(o.Id, c, new() { RegistrationDeadline = old.AddHours(1) }), 400, "Không được gia hạn");
        await using (var db = Db()) Assert.Equal(old, (await db.Tournaments.FindAsync(c))!.RegistrationDeadline);
    }

    [Fact, UT("UpdateTournamentInfoAsync", 'N', "Giải đang mở, hạn đăng ký = ngày bắt đầu - 48 giờ", "RegistrationDeadline sớm hơn hạn hiện tại 1 ngày (vẫn ở tương lai)", "200; hạn được rút ngắn")]
    public async Task UpdateTournamentInfoAsync_shortenDeadline()
    {
        var (o, _, _, c) = await Tour();
        DateTimeOffset old; await using (var db = Db()) old = (await db.Tournaments.FindAsync(c))!.RegistrationDeadline!.Value;
        Is(await S.UpdateTournamentInfoAsync(o.Id, c, new() { RegistrationDeadline = old.AddDays(-1) }), 200);
        await using (var db = Db()) Assert.Equal(old.AddDays(-1), (await db.Tournaments.FindAsync(c))!.RegistrationDeadline);
    }

    [Fact, UT("CreateTournamentAsync", 'A', "Giải người chơi tạo đang chờ duyệt", "Người khác đăng ký bảng đấu", "400; giải không hiện ở danh sách công khai", "Giải đấu đang chờ Quản trị viên duyệt, chưa nhận đăng ký.")]
    public async Task CreateTournamentAsync_05b()
    {
        var (_, f, tour) = await PlayerTour(fee: 0);
        Is(await S.RegisterTournamentAsync((await User()).Id, tour, null), 400, "Quản trị viên duyệt");
        var list = await S.GetTournamentsAsync(f.Id, null, null); Is(list, 200);
        Assert.Empty((System.Collections.IEnumerable)list.Data!);
    }

    [Fact, UT("UpdateScoreAndAdvanceAsync", 'N', "Giải do người chơi tổ chức (Admin đã duyệt), 2 người đóng phí 100.000đ, phí nền tảng 5%", "Người tổ chức nhập tỉ số chung kết", "200; người tổ chức nhận 190.000đ lệ phí, chủ sân không nhận")]
    public async Task UpdateScoreAndAdvanceAsync_organizer()
    {
        var (u, f, tour) = await PlayerTour();
        Is(await Svc<IAdminTournamentService>().ReviewRequestAsync((await User("Admin")).Id, tour, true, null), 200, "Đã duyệt");
        var a = await User(balance: 500_000); var b = await User(balance: 500_000);
        Is(await S.RegisterTournamentAsync(a.Id, tour, null), 200); Is(await S.RegisterTournamentAsync(b.Id, tour, null), 200);
        Is(await S.GenerateBracketAsync(tour, u.Id), 200);
        Guid m; await using (var db = Db()) m = await db.BracketMatches.Where(x => x.TournamentId == tour).Select(x => x.Id).FirstAsync();
        Is(await S.UpdateScoreAndAdvanceAsync(u.Id, m, new() { ScoreP1 = 3, ScoreP2 = 1 }), 200);
        Assert.Equal(190_000m, (await WalletOf(u.Id))[0]);
        Assert.Equal(0m, (await WalletOf(f.OwnerId))[0]);
    }

    [Fact, UT("AssignMatchCourtAsync", 'A', "Giải do người chơi tổ chức, ca sân trống người tổ chức chưa đặt", "Xếp trận vào ca đó", "400", "Ban tổ chức chỉ được xếp trận vào ca sân mình đã đặt tại cơ sở này. Hãy đặt sân trước rồi xếp trận.")]
    public async Task AssignMatchCourtAsync_organizer()
    {
        var (u, f, tour) = await PlayerTour(fee: 0);
        Is(await Svc<IAdminTournamentService>().ReviewRequestAsync((await User("Admin")).Id, tour, true, null), 200);
        Is(await S.RegisterTournamentAsync((await User()).Id, tour, null), 200); Is(await S.RegisterTournamentAsync((await User()).Id, tour, null), 200);
        Is(await S.GenerateBracketAsync(tour, u.Id), 200);
        Guid m; SportCategory sport;
        await using (var db = Db())
        {
            m = await db.BracketMatches.Where(x => x.TournamentId == tour).Select(x => x.Id).FirstAsync();
            var sportId = await db.Tournaments.Where(x => x.Id == tour).Select(x => x.CategoryId).FirstAsync();
            sport = await db.SportCategories.FirstAsync(x => x.Id == sportId);
        }
        var court = await Court(f, sport);
        var sl = await Slot(court, Hour(48));
        Is(await S.AssignMatchCourtAsync(u.Id, m, sl.Id), 400, "đã đặt");

        // Người tổ chức đặt ca đó (trả tiền thuê sân qua hệ thống) rồi xếp trận: được
        await using (var db = Db()) { var acc = await db.Wallets.FirstAsync(w => w.UserId == u.Id); acc.Balance = 500_000; await db.SaveChangesAsync(); }
        Is(await Svc<IBookingService>().CreateBookingAsync(u.Id, new() { CourtSlotId = sl.Id }), 201);
        Is(await S.AssignMatchCourtAsync(u.Id, m, sl.Id), 200, "thành công");
    }

    [Fact, UT("CreateTournamentAsync", 'A', "Cơ sở chưa được duyệt", "FacilityId đó", "400", "Cơ sở chưa được Quản trị viên duyệt, không thể tạo giải đấu.")]
    public async Task CreateTournamentAsync_06() { var o = await Owner(); var f = await Facility(o, approved: false); var s = await Sport(); Is(await S.CreateTournamentAsync(o.Id, Req(f.Id, s.Id)), 400, "chưa được"); }

    [Fact, UT("CreateTournamentAsync", 'A', "Cơ sở bị khóa", "FacilityId đó", "400", "Cơ sở đang bị khóa, không thể tạo giải đấu.")]
    public async Task CreateTournamentAsync_07() { var o = await Owner(); var f = await Facility(o, locked: true); var s = await Sport(); Is(await S.CreateTournamentAsync(o.Id, Req(f.Id, s.Id)), 400, "bị khóa"); }

    [Fact, UT("CreateTournamentAsync", 'B', "", "MaxParticipants = 1", "400", "Giải đấu phải có số lượng người/đội tham gia tối đa từ 2 trở lên.")]
    public async Task CreateTournamentAsync_09() { var o = await Owner(); var f = await Facility(o); var s = await Sport(); Is(await S.CreateTournamentAsync(o.Id, Req(f.Id, s.Id, max: 1)), 400, "từ 2"); }

    [Fact, UT("CreateTournamentAsync", 'B', "", "EntryFee = -1", "400", "Phí tham gia không được âm.")]
    public async Task CreateTournamentAsync_10() { var o = await Owner(); var f = await Facility(o); var s = await Sport(); Is(await S.CreateTournamentAsync(o.Id, Req(f.Id, s.Id, fee: -1)), 400, "không được âm"); }

    [Fact, UT("CreateTournamentAsync", 'B', "", "MinTeamSize = 51", "400", "Số thành viên mỗi đội phải từ 1 đến 50.")]
    public async Task CreateTournamentAsync_11() { var o = await Owner(); var f = await Facility(o); var s = await Sport(); var r = Req(f.Id, s.Id); r.MinTeamSize = 51; Is(await S.CreateTournamentAsync(o.Id, r), 400, "1 đến 50"); }

    [Fact, UT("CreateTournamentAsync", 'A', "", "MinTeamSize = 5, MaxTeamSize = 3", "400", "Số thành viên tối thiểu mỗi đội không được lớn hơn tối đa.")]
    public async Task CreateTournamentAsync_12() { var o = await Owner(); var f = await Facility(o); var s = await Sport(); var r = Req(f.Id, s.Id); r.MinTeamSize = 5; r.MaxTeamSize = 3; Is(await S.CreateTournamentAsync(o.Id, r), 400, "tối thiểu"); }

    [Fact, UT("CreateTournamentAsync", 'A', "", "StartDate = hôm qua", "400", "Ngày bắt đầu giải phải ở tương lai.")]
    public async Task CreateTournamentAsync_13() { var o = await Owner(); var f = await Facility(o); var s = await Sport(); var r = Req(f.Id, s.Id); r.StartDate = Now.AddDays(-1); Is(await S.CreateTournamentAsync(o.Id, r), 400, "tương lai"); }

    [Fact, UT("CreateTournamentAsync", 'A', "", "EndDate trước StartDate", "400", "Ngày kết thúc không được trước ngày bắt đầu.")]
    public async Task CreateTournamentAsync_14() { var o = await Owner(); var f = await Facility(o); var s = await Sport(); var r = Req(f.Id, s.Id); r.EndDate = r.StartDate!.Value.AddDays(-1); Is(await S.CreateTournamentAsync(o.Id, r), 400, "kết thúc"); }

    [Fact, UT("CreateTournamentAsync", 'A', "", "RegistrationDeadline sau StartDate", "400", "Hạn đăng ký không được sau ngày bắt đầu giải.")]
    public async Task CreateTournamentAsync_15() { var o = await Owner(); var f = await Facility(o); var s = await Sport(); var r = Req(f.Id, s.Id); r.RegistrationDeadline = r.StartDate!.Value.AddDays(1); Is(await S.CreateTournamentAsync(o.Id, r), 400, "Hạn đăng ký"); }

    [Fact, UT("CreateTournamentAsync", 'A', "", "ImageUrl = \"abc\" (không phải link)", "400", "Ảnh giải đấu phải là link http/https (tối đa 1000 ký tự).")]
    public async Task CreateTournamentAsync_16() { var o = await Owner(); var f = await Facility(o); var s = await Sport(); var r = Req(f.Id, s.Id); r.ImageUrl = "abc"; Is(await S.CreateTournamentAsync(o.Id, r), 400, "http"); }

    [Fact, UT("CreateTournamentAsync", 'B', "", "EndDate = StartDate + 31 ngày", "400", "Giải đấu kéo dài tối đa 30 ngày kể từ ngày bắt đầu.")]
    public async Task CreateTournamentAsync_17() { var o = await Owner(); var f = await Facility(o); var s = await Sport(); var r = Req(f.Id, s.Id); r.EndDate = r.StartDate!.Value.AddDays(31); Is(await S.CreateTournamentAsync(o.Id, r), 400, "tối đa 30 ngày"); }

    [Fact, UT("CreateTournamentAsync", 'B', "", "EndDate = StartDate + 30 ngày", "201", "Tạo Giải đấu thành công.")]
    public async Task CreateTournamentAsync_17b() { var o = await Owner(); var f = await Facility(o); var s = await Sport(); var r = Req(f.Id, s.Id); r.EndDate = r.StartDate!.Value.AddDays(30); Is(await S.CreateTournamentAsync(o.Id, r), 201); }

    // ---------------- UpdateTournamentInfoAsync
    [Fact, UT("UpdateTournamentInfoAsync", 'N', "Giải đang mở đăng ký", "Name mới, Rules", "200 + chi tiết giải đã sửa", "Success")]
    public async Task UpdateTournamentInfoAsync_01() { var (o, _, _, p) = await Tour(); Is(await S.UpdateTournamentInfoAsync(o.Id, p, new() { Name = "Giải mới", Rules = "Điều lệ" }), 200); }

    [Fact, UT("UpdateTournamentInfoAsync", 'N', "Giải đang mở đăng ký", "StartDate dời sau 10 ngày", "200; đổi lịch giải")]
    public async Task UpdateTournamentInfoAsync_02() { var (o, _, _, p) = await Tour(); Is(await S.UpdateTournamentInfoAsync(o.Id, p, new() { StartDate = Now.AddDays(10) }), 200); }

    [Fact, UT("UpdateTournamentInfoAsync", 'A', "Giải của chủ sân khác", "Name mới", "403", "Bạn không có quyền sửa giải đấu này.")]
    public async Task UpdateTournamentInfoAsync_03() { var (_, _, _, p) = await Tour(); var o2 = await Owner(); Is(await S.UpdateTournamentInfoAsync(o2.Id, p, new() { Name = "X giải" }), 403); }

    [Fact, UT("UpdateTournamentInfoAsync", 'B', "", "Name = \"A\" (1 ký tự)", "400", "Tên giải phải từ 2 đến 255 ký tự.")]
    public async Task UpdateTournamentInfoAsync_04() { var (o, _, _, p) = await Tour(); Is(await S.UpdateTournamentInfoAsync(o.Id, p, new() { Name = "A" }), 400, "2 đến 255"); }

    [Fact, UT("UpdateTournamentInfoAsync", 'A', "Giải đã sinh nhánh (IN_PROGRESS)", "StartDate mới", "400", "Giải đấu đã chốt danh sách / đang thi đấu, không thể đổi lịch giải.")]
    public async Task UpdateTournamentInfoAsync_05() { var (o, _, _, c) = await Tour(); await SetStatus(c, TournamentStatus.IN_PROGRESS); Is(await S.UpdateTournamentInfoAsync(o.Id, c, new() { StartDate = Now.AddDays(10) }), 400, "không thể đổi lịch"); }

    [Fact, UT("UpdateTournamentInfoAsync", 'A', "Giải đã hủy", "Name mới", "400", "Giải đấu đã bị hủy.")]
    public async Task UpdateTournamentInfoAsync_06() { var (o, _, _, p) = await Tour(); await S.CancelTournamentAsync(o.Id, p, "Mưa bão"); Is(await S.UpdateTournamentInfoAsync(o.Id, p, new() { Name = "Giải mới" }), 400, "đã bị hủy"); }

    [Fact, UT("UpdateTournamentInfoAsync", 'A', "", "tournamentId không tồn tại", "404", "Giải đấu không tồn tại.")]
    public async Task UpdateTournamentInfoAsync_07() { var o = await Owner(); Is(await S.UpdateTournamentInfoAsync(o.Id, Guid.NewGuid(), new() { Name = "Giải" }), 404); }

    [Fact, UT("UpdateTournamentInfoAsync", 'A', "", "request = null", "400", "Dữ liệu không hợp lệ.")]
    public async Task UpdateTournamentInfoAsync_08() { var o = await Owner(); Is(await S.UpdateTournamentInfoAsync(o.Id, Guid.NewGuid(), null!), 400); }

    // ---------------- GetMyTournamentsAsync / GetTournamentsAsync / GetTournamentDetailAsync / SearchTournamentsAsync
    [Fact, UT("GetMyTournamentsAsync", 'N', "Chủ sân có 1 giải", "ownerId", "200 + 1 giải", "Success")]
    public async Task GetMyTournamentsAsync_01() { var (o, _, _, _) = await Tour(); Is(await S.GetMyTournamentsAsync(o.Id), 200); }

    [Fact, UT("GetMyTournamentsAsync", 'B', "Chủ sân chưa có cơ sở", "ownerId", "200 + rỗng", "Success")]
    public async Task GetMyTournamentsAsync_02() { var o = await Owner(); Is(await S.GetMyTournamentsAsync(o.Id), 200); }

    [Fact, UT("GetTournamentsAsync", 'N', "Có giải ở cơ sở F", "facilityId = F, status = OPEN", "200 + giải của F", "Success")]
    public async Task GetTournamentsAsync_01() { var (_, f, _, _) = await Tour(); Is(await S.GetTournamentsAsync(f.Id, null, "OPEN"), 200); }

    [Fact, UT("GetTournamentsAsync", 'N', "Có giải môn S", "categoryId = S", "200", "Success")]
    public async Task GetTournamentsAsync_02() { var (_, _, s, _) = await Tour(); Is(await S.GetTournamentsAsync(null, s.Id, null), 200); }

    [Fact, UT("GetTournamentDetailAsync", 'N', "Giải đơn tối đa 8 người, phí 50.000đ, giải nhất 300.000đ, 1 người đã đăng ký", "tournamentId", "200 + thể thức, lệ phí, số người, giải thưởng ngay ở cấp giải", "Success")]
    public async Task GetTournamentDetailAsync_01()
    {
        var (_, _, _, t) = await Tour(max: 8, fee: 50_000, prize: 300_000);
        Is(await S.RegisterTournamentAsync((await User(balance: 500_000)).Id, t, null), 200);
        var r = await S.GetTournamentDetailAsync(t); Is(r, 200);
        var d = (TournamentDetailResponse)r.Data!;
        Assert.Equal(t, d.Id); Assert.Equal("SINGLES", d.CategoryType); Assert.Equal(50_000m, d.EntryFee);
        Assert.Equal(8, d.MaxParticipants); Assert.Equal(1, d.CurrentParticipants); Assert.Equal(7, d.AvailableSlots); Assert.True(d.IsRegistrationOpen);
        Assert.Equal(300_000m, Assert.Single(d.Prizes).RewardAmount);
    }

    [Theory, UT("GetTournamentDetailAsync", 'B', "Giải FINISHED / CANCELLED / IN_PROGRESS / quá hạn đăng ký / bị khóa / không có hạn đăng ký nhưng đã bắt đầu", "tournamentId", "200; IsRegistrationOpen = false", "Success")]
    [InlineData("FINISHED")]
    [InlineData("CANCELLED")]
    [InlineData("IN_PROGRESS")]
    [InlineData("DEADLINE_PASSED")]
    [InlineData("LOCKED")]
    [InlineData("NO_DEADLINE_STARTED")]
    public async Task GetTournamentDetailAsync_registrationClosed(string state)
    {
        var (_, _, _, id) = await Tour();
        await using (var db = Db())
        {
            var tour = (await db.Tournaments.FindAsync(id))!;
            switch (state)
            {
                case "FINISHED": tour.Status = TournamentStatus.FINISHED; break;
                case "CANCELLED": tour.Status = TournamentStatus.CANCELLED; break;
                case "IN_PROGRESS": tour.Status = TournamentStatus.IN_PROGRESS; break;
                case "DEADLINE_PASSED": tour.RegistrationDeadline = Now.AddMinutes(-1); break;
                case "LOCKED": tour.IsLocked = true; break;
                case "NO_DEADLINE_STARTED": tour.RegistrationDeadline = null; tour.StartDate = Now.AddHours(-1); tour.EndDate = Now.AddHours(5); break;
            }
            await db.SaveChangesAsync();
        }
        var r = await S.GetTournamentDetailAsync(id); Is(r, 200);
        Assert.False(((TournamentDetailResponse)r.Data!).IsRegistrationOpen);
    }

    [Fact, UT("GetTournamentDetailAsync", 'A', "", "tournamentId không tồn tại", "404", "Giải đấu không tồn tại.")]
    public async Task GetTournamentDetailAsync_03() => Is(await S.GetTournamentDetailAsync(Guid.NewGuid()), 404);

    [Fact, UT("SearchTournamentsAsync", 'N', "Có giải ở cơ sở F", "FacilityId = F, RegistrationOpen = true, SortBy = deadline", "200 + 1 giải", "Success")]
    public async Task SearchTournamentsAsync_01() { var (_, f, _, _) = await Tour(); Is(await S.SearchTournamentsAsync(new() { FacilityId = f.Id, RegistrationOpen = true, SortBy = "deadline" }), 200, "Success"); }

    [Fact, UT("SearchTournamentsAsync", 'A', "", "SortBy = \"cheapest\"", "400", "sortBy chỉ nhận: upcoming, deadline, newest")]
    public async Task SearchTournamentsAsync_02() => Is(await S.SearchTournamentsAsync(new() { SortBy = "cheapest" }), 400);

    [Fact, UT("SearchTournamentsAsync", 'A', "", "Status = \"DONE\"", "400", "status chỉ nhận: OPEN, IN_PROGRESS, FINISHED, CANCELLED")]
    public async Task SearchTournamentsAsync_03() => Is(await S.SearchTournamentsAsync(new() { Status = "DONE" }), 400);

    [Fact, UT("SearchTournamentsAsync", 'B', "", "Keyword không khớp", "200 + rỗng", "Không tìm thấy giải đấu phù hợp")]
    public async Task SearchTournamentsAsync_04() => Is(await S.SearchTournamentsAsync(new() { Keyword = Uniq("zz") }), 200, "Không tìm thấy");

    // ---------------- RegisterTournamentAsync
    [Fact, UT("RegisterTournamentAsync", 'N', "Bảng đơn phí 50.000đ, người chơi ví 500.000đ", "Đăng ký cá nhân", "200; trừ 50.000đ, có vé QR", "Đăng ký tham gia giải đấu thành công.")]
    public async Task RegisterTournamentAsync_01() { var (_, _, _, c) = await Tour(fee: 50_000); var u = await User(balance: 500_000); Is(await S.RegisterTournamentAsync(u.Id, c, null), 200, "thành công"); Assert.Equal(450_000, (await WalletOf(u.Id))[0]); }

    [Fact, UT("RegisterTournamentAsync", 'N', "Bảng đội cố định, đội có 2 người", "Đội trưởng đăng ký cho đội", "200", "Đăng ký tham gia giải đấu thành công.")]
    public async Task RegisterTournamentAsync_02() { var (_, _, _, c) = await Tour(TournamentCategoryType.PREMADE_TEAMS); var (cap, t) = await Team(await User()); Is(await S.RegisterTournamentAsync(cap.Id, c, t), 200); }

    [Fact, UT("RegisterTournamentAsync", 'N', "Bảng đội cố định, đội 2 người đều đã xác thực email", "Đội trưởng đăng ký cho đội", "200; mỗi thành viên nhận email vé giải kèm ảnh QR và mã vé tĩnh TN- của riêng mình")]
    public async Task RegisterTournamentAsync_teamTicketEmailsHaveQr()
    {
        var (_, _, _, c) = await Tour(TournamentCategoryType.PREMADE_TEAMS); var m = await User(); var (cap, t) = await Team(m);
        await VerifyEmail(cap, m);
        Is(await S.RegisterTournamentAsync(cap.Id, c, t), 200);
        await using var db = Db();
        foreach (var u in new[] { cap, m })
        {
            var code = await db.TournamentParticipants.Where(x => x.TournamentId == c && x.UserId == u.Id).Select(x => x.QrCode!).FirstAsync();
            Assert.StartsWith(QrTokens.TournamentPrefix + "-", code);
            AssertTicketEmail(u, "Vé giải đấu SportNexus", code);
        }
    }

    [Fact, UT("RegisterTournamentAsync", 'A', "Bảng đội cố định, đội có 2 người", "Thành viên (không phải đội trưởng) đăng ký cho đội", "403; đội chưa có trong giải", "Chỉ đội trưởng mới được đăng ký giải cho đội.")]
    public async Task RegisterTournamentAsync_memberNotCaptain()
    {
        var (_, _, _, c) = await Tour(TournamentCategoryType.PREMADE_TEAMS); var m = await User(); var (_, t) = await Team(m);
        Is(await S.RegisterTournamentAsync(m.Id, c, t), 403, "Chỉ đội trưởng");
        await using var db = Db();
        Assert.False(await db.TournamentParticipants.AnyAsync(p => p.TeamId == t && !p.IsDeleted));
    }

    [Fact, UT("RegisterTournamentAsync", 'N', "Giải 1 tầng (không có bảng con) phí 50.000đ, tạo bằng id trả về khi tạo giải", "Đăng ký thẳng vào giải bằng tournamentId",
        "200; vé gắn với chính giải, lệ phí tạm giữ 50.000đ, giải có 1 người", "Đăng ký tham gia giải đấu thành công.")]
    public async Task RegisterTournamentAsync_03()
    {
        var (_, _, _, t) = await Tour(fee: 50_000); var u = await User(balance: 500_000);
        var r = await S.RegisterTournamentAsync(u.Id, t, null); Is(r, 200, "thành công");
        Assert.Equal(t, (Guid)r.Data!.GetType().GetProperty("tournamentId")!.GetValue(r.Data)!);
        Assert.Equal(new[] { 450_000m, 50_000m }, await WalletOf(u.Id));
        await using var db = Db();
        Assert.Equal(t, (await db.TournamentParticipants.SingleAsync(p => p.UserId == u.Id && !p.IsDeleted)).TournamentId);
        Assert.Equal(1, ((TournamentDetailResponse)(await S.GetTournamentDetailAsync(t)).Data!).CurrentParticipants);
    }

    [Fact, UT("RegisterTournamentAsync", 'A', "Đã đăng ký", "Đăng ký lần 2", "400", "Bạn đã đăng ký tham gia bảng đấu này rồi!")]
    public async Task RegisterTournamentAsync_04() { var (_, _, _, c) = await Tour(); var u = await User(); await S.RegisterTournamentAsync(u.Id, c, null); Is(await S.RegisterTournamentAsync(u.Id, c, null), 400, "rồi"); }

    [Fact, UT("RegisterTournamentAsync", 'B', "Bảng tối đa 2 người, đã đủ 2", "Người thứ 3 đăng ký", "400", "Bảng đấu đã đủ số lượng người đăng ký tối đa!")]
    public async Task RegisterTournamentAsync_05() { var (_, _, _, c) = await Tour(max: 2); await S.RegisterTournamentAsync((await User()).Id, c, null); await S.RegisterTournamentAsync((await User()).Id, c, null); Is(await S.RegisterTournamentAsync((await User()).Id, c, null), 400, "đã đủ"); }

    [Fact, UT("RegisterTournamentAsync", 'B', "Phí 50.000đ, ví 49.999đ", "Đăng ký", "400", "Số dư ví không đủ. Cần 50,000 Điểm nhưng số dư hiện tại là 49,999 Điểm.")]
    public async Task RegisterTournamentAsync_06() { var (_, _, _, c) = await Tour(fee: 50_000); var u = await User(balance: 49_999); Is(await S.RegisterTournamentAsync(u.Id, c, null), 400, "Số dư"); }

    [Fact, UT("RegisterTournamentAsync", 'A', "Bảng đơn", "Truyền teamId", "400", "Bảng đấu đơn (SINGLES) chỉ dành cho cá nhân đăng ký tham gia. Vui lòng không chọn Đội!")]
    public async Task RegisterTournamentAsync_07() { var (_, _, _, c) = await Tour(); var (cap, t) = await Team(); Is(await S.RegisterTournamentAsync(cap.Id, c, t), 400, "SINGLES"); }

    [Fact, UT("RegisterTournamentAsync", 'A', "Bảng đội cố định", "Không truyền teamId", "400", "Bảng đấu này là thể thức đấu đội / đôi cố định (PREMADE_TEAMS). Vui lòng chọn hoặc tạo Đội ...")]
    public async Task RegisterTournamentAsync_08() { var (_, _, _, c) = await Tour(TournamentCategoryType.PREMADE_TEAMS); Is(await S.RegisterTournamentAsync((await User()).Id, c, null), 400, "PREMADE_TEAMS"); }

    [Fact, UT("RegisterTournamentAsync", 'A', "Bảng đội cố định, đội của người khác", "Người ngoài đội đăng ký với teamId đó", "403", "Bạn không phải là đội trưởng hoặc thành viên của đội này, không thể đại diện đội đăng ký!")]
    public async Task RegisterTournamentAsync_09() { var (_, _, _, c) = await Tour(TournamentCategoryType.PREMADE_TEAMS); var (_, t) = await Team(await User()); Is(await S.RegisterTournamentAsync((await User()).Id, c, t), 403); }

    [Fact, UT("RegisterTournamentAsync", 'A', "Bảng đội cố định, đội bị khóa", "Đội trưởng đăng ký", "403", "Đội của bạn đang bị Quản trị viên khóa, không thể đăng ký giải đấu.")]
    public async Task RegisterTournamentAsync_10() { var (_, _, _, c) = await Tour(TournamentCategoryType.PREMADE_TEAMS); var (cap, t) = await Team(await User()); await SetTeamLocked(t); Is(await S.RegisterTournamentAsync(cap.Id, c, t), 403); }

    [Fact, UT("RegisterTournamentAsync", 'B', "Bảng đội yêu cầu tối thiểu 3 người, đội có 2", "Đội trưởng đăng ký", "400", "Đội ... chưa đủ số thành viên tối thiểu")]
    public async Task RegisterTournamentAsync_11() { var (_, _, _, c) = await Tour(TournamentCategoryType.PREMADE_TEAMS, minTeam: 3); var (cap, t) = await Team(await User()); Is(await S.RegisterTournamentAsync(cap.Id, c, t), 400); }

    [Fact, UT("RegisterTournamentAsync", 'A', "Bảng ghép đôi ngẫu nhiên", "Truyền teamId", "400", "Bảng đấu ghép đôi ngẫu nhiên bắt buộc phải đăng ký cá nhân! ...")]
    public async Task RegisterTournamentAsync_12() { var (_, _, _, c) = await Tour(TournamentCategoryType.RANDOM_DOUBLES); var (cap, t) = await Team(); Is(await S.RegisterTournamentAsync(cap.Id, c, t), 400, "ghép đôi"); }

    [Fact, UT("RegisterTournamentAsync", 'A', "Giải bị Admin khóa", "Đăng ký", "403", "Giải đấu đang bị Quản trị viên tạm khóa, chưa thể đăng ký.")]
    public async Task RegisterTournamentAsync_13() { var (_, _, _, c) = await Tour(); await using (var db = Db()) { (await db.Tournaments.FindAsync(c))!.IsLocked = true; await db.SaveChangesAsync(); } Is(await S.RegisterTournamentAsync((await User()).Id, c, null), 403); }

    [Fact, UT("RegisterTournamentAsync", 'A', "Bảng đã sinh nhánh (IN_PROGRESS)", "Đăng ký", "400", "Giải đấu không ở trạng thái mở đăng ký ...")]
    public async Task RegisterTournamentAsync_14() { var (_, _, _, c) = await Tour(); await SetStatus(c, TournamentStatus.IN_PROGRESS); Is(await S.RegisterTournamentAsync((await User()).Id, c, null), 400, "mở đăng ký"); }

    [Fact, UT("RegisterTournamentAsync", 'B', "Hạn đăng ký đã qua 1 phút", "Đăng ký", "400", "Đã hết hạn đăng ký giải đấu (...).")]
    public async Task RegisterTournamentAsync_15() { var (_, _, _, c) = await Tour(); await using (var db = Db()) { (await db.Tournaments.FindAsync(c))!.RegistrationDeadline = Now.AddMinutes(-1); await db.SaveChangesAsync(); } Is(await S.RegisterTournamentAsync((await User()).Id, c, null), 400, "hết hạn"); }

    [Fact, UT("RegisterTournamentAsync", 'A', "", "tournamentId không tồn tại", "404", "Giải đấu không tồn tại.")]
    public async Task RegisterTournamentAsync_16() => Is(await S.RegisterTournamentAsync((await User()).Id, Guid.NewGuid(), null), 404);

    [Fact, UT("RegisterTournamentAsync", 'A', "Người chơi chưa làm khảo sát người chơi, bảng đơn đang mở", "Đăng ký", "403", "Vui lòng hoàn thành khảo sát người chơi (môn, trình độ, lịch rảnh) trước khi tham gia.")]
    public async Task RegisterTournamentAsync_17()
    {
        var (_, _, _, c) = await Tour(); var u = await User();
        await using (var db = Db()) { (await db.Accounts.FindAsync(u.Id))!.OnboardingCompletedAt = null; await db.SaveChangesAsync(); }
        var r = await S.RegisterTournamentAsync(u.Id, c, null); Is(r, 403, "khảo sát"); Assert.Equal(ErrorCodes.OnboardingRequired, r.ErrorCode);
    }

    [Fact, UT("RegisterTournamentAsync", 'A', "Đội môn khác với giải (bảng đội)", "teamId", "400", "Đội không cùng môn với giải đấu này.")]
    public async Task RegisterTournamentAsync_18()
    {
        var (cap, t) = await Team(); _ = cap;
        var o = await Owner(); var f = await Facility(o); var other = await Sport(); var name = Uniq("Giải ");
        var created = await S.CreateTournamentAsync(o.Id, new() { FacilityId = f.Id, CategoryId = other.Id, Name = name, StartDate = Now.AddDays(7),
            CategoryType = TournamentCategoryType.PREMADE_TEAMS, MaxParticipants = 4 });
        Is(created, 201); var child = TournamentIdOf(created); await ApproveTournament(child);
        Is(await S.RegisterTournamentAsync(cap.Id, child, t), 400, "không cùng môn");
    }

    [Fact, UT("RegisterTournamentAsync", 'A', "Đội cũ chưa khai môn (bảng đội)", "teamId", "400", "Đội chưa khai môn và trình độ... (ErrorCode TEAM_SPORT_REQUIRED)")]
    public async Task RegisterTournamentAsync_teamNoSport()
    {
        var (cap, t) = await Team();
        await using (var db = Db()) { (await db.Teams.FindAsync(t))!.SportCategoryId = null; await db.SaveChangesAsync(); }
        var o = await Owner(); var f = await Facility(o); var name = Uniq("Giải ");
        var created = await S.CreateTournamentAsync(o.Id, new() { FacilityId = f.Id, CategoryId = (await TeamSport()).Id, Name = name, StartDate = Now.AddDays(7),
            CategoryType = TournamentCategoryType.PREMADE_TEAMS, MaxParticipants = 4 });
        Is(created, 201); var child = TournamentIdOf(created); await ApproveTournament(child);
        var r = await S.RegisterTournamentAsync(cap.Id, child, t); Is(r, 400, "chưa khai môn");
        Assert.Equal(ErrorCodes.TeamSportRequired, r.ErrorCode);
    }

    [Fact, UT("CreateTournamentAsync", 'A', "Môn bóng đá (ScoringRule FOOTBALL)", "CategoryType = SINGLES", "400", "... là môn đồng đội, chỉ thi đấu theo đội (PREMADE_TEAMS).")]
    public async Task CreateTournamentAsync_teamSport()
    {
        var o = await Owner(); var f = await Facility(o); var s = await Sport(scoring: "FOOTBALL");
        Is(await S.CreateTournamentAsync(o.Id, Req(f.Id, s.Id)), 400, "môn đồng đội");
    }

    TournamentCategoryType Teams_ => TournamentCategoryType.PREMADE_TEAMS;

    [Fact, UT("CreateTournamentAsync", 'N', "Môn bóng đá", "PREMADE_TEAMS, không nhập minTeamSize / minTeamSize = 7", "201; đội 5–10 người / 7–14 người")]
    public async Task CreateTournamentAsync_teamSportSquad()
    {
        var s = await Sport(scoring: "FOOTBALL");
        foreach (var (input, min, max) in new (int?, int, int)[] { (null, 5, 10), (7, 7, 14), (11, 11, 15) })
        {
            var o = await Owner(balance: 1_000_000); var f = await Facility(o);
            var r = await S.CreateTournamentAsync(o.Id, new() { FacilityId = f.Id, CategoryId = s.Id, Name = Uniq("Giải "), StartDate = Now.AddDays(7),
                CategoryType = Teams_, MaxParticipants = 4, MinTeamSize = input });
            Is(r, 201);
            await using var db = Db();
            var t = (await db.Tournaments.FindAsync(TournamentIdOf(r)))!;
            Assert.Equal((min, max), (t.MinTeamSize!.Value, t.MaxTeamSize!.Value));
        }
    }

    [Fact, UT("CreateTournamentAsync", 'A', "Môn bóng đá", "PREMADE_TEAMS, minTeamSize = 6", "400", "... chỉ nhận 5, 7, 11.")]
    public async Task CreateTournamentAsync_teamSportInvalidSize()
    {
        var o = await Owner(); var f = await Facility(o); var s = await Sport(scoring: "FOOTBALL");
        Is(await S.CreateTournamentAsync(o.Id, new() { FacilityId = f.Id, CategoryId = s.Id, Name = Uniq("Giải "), StartDate = Now.AddDays(7),
            CategoryType = Teams_, MaxParticipants = 4, MinTeamSize = 6 }), 400, "5, 7, 11");
    }

    [Fact, UT("RegisterTournamentAsync", 'A', "Giải bóng đá sân 5 đã duyệt", "Đội chỉ có đội trưởng (1 người)", "400", "... yêu cầu tối thiểu 5 thành viên mỗi đội.")]
    public async Task RegisterTournamentAsync_footballTeamTooSmall()
    {
        UseSport(await Sport(scoring: "FOOTBALL"));
        var (_, _, _, tour) = await Tour(Teams_);
        var (cap, t) = await Team();
        Is(await S.RegisterTournamentAsync(cap.Id, tour, t), 400, "tối thiểu 5");
    }

    [Fact, UT("CreateTournamentAsync", 'A', "Môn cầu lông (ScoringRule BADMINTON)", "CategoryType = PREMADE_TEAMS, MaxTeamSize = 3", "400", "Nội dung đôi của ... mỗi đội đúng 2 người.")]
    public async Task CreateTournamentAsync_doubles()
    {
        var o = await Owner(); var f = await Facility(o); var s = await Sport(scoring: "BADMINTON");
        Is(await S.CreateTournamentAsync(o.Id, new() { FacilityId = f.Id, CategoryId = s.Id, Name = Uniq("Giải "), StartDate = Now.AddDays(7),
            CategoryType = TournamentCategoryType.PREMADE_TEAMS, MaxParticipants = 4, MaxTeamSize = 3 }), 400, "đúng 2 người");
    }

    /// <summary>Giải đơn cấp độ tier của chủ sân; trả về id giải</summary>
    async Task<(SportCategory sport, Guid tour)> TierTour(string tier, int? minMatches = null)
    {
        var o = await Owner(); var f = await Facility(o); var s = await Sport(); var req = Req(f.Id, s.Id); req.Tier = tier; req.MinRatedMatches = minMatches;
        var created = await S.CreateTournamentAsync(o.Id, req);
        Is(created, 201);
        var id = TournamentIdOf(created); await ApproveTournament(id);
        return (s, id);
    }

    /// <summary>Người chơi khai trình độ và có Elo cá nhân tương ứng (như sau khảo sát toàn diện)</summary>
    async Task Level(Account u, SportCategory s, string level)
    {
        await using var db = Db();
        db.Add(new UserSportProfile { Id = Guid.NewGuid(), UserId = u.Id, SportCategoryId = s.Id, SkillLevel = level });
        await db.SportRatings.Where(r => r.OwnerId == u.Id && r.SportCategoryId == s.Id).ExecuteUpdateAsync(x => x.SetProperty(r => r.Rating, EloRules.StartingRating(level)));
        await db.SaveChangesAsync();
    }

    [Fact, UT("CreateTournamentAsync", 'N', "", "Tier = SEMI_PRO, không nhập điều kiện", "201; lưu mặc định Elo ≥ 1200, ≥ 3 trận giải")]
    public async Task CreateTournamentAsync_tier()
    {
        var (_, c) = await TierTour("semi_pro");
        await using var db = Db(); var t = await db.Tournaments.FindAsync(c);
        Assert.Equal(TournamentTiers.SemiPro, t!.Tier); Assert.Equal(1200, t.MinRating); Assert.Equal(3, t.MinRatedMatches);
    }

    [Fact, UT("CreateTournamentAsync", 'A', "", "Tier = AMATEUR, Purpose = DEVELOPMENT", "400", "Giải phát triển chuyên môn phải từ cấp Bán chuyên (SEMI_PRO) trở lên.")]
    public async Task CreateTournamentAsync_purpose()
    {
        var o = await Owner(); var f = await Facility(o); var s = await Sport(); var req = Req(f.Id, s.Id); req.Purpose = "DEVELOPMENT";
        Is(await S.CreateTournamentAsync(o.Id, req), 400, "phát triển chuyên môn");
    }

    [Fact, UT("CreateTournamentAsync", 'A', "", "Tier = \"LEGEND\"", "400", "Cấp độ giải chỉ nhận: AMATEUR, SEMI_PRO, PRO.")]
    public async Task CreateTournamentAsync_badTier()
    {
        var o = await Owner(); var f = await Facility(o); var s = await Sport(); var req = Req(f.Id, s.Id); req.Tier = "LEGEND";
        Is(await S.CreateTournamentAsync(o.Id, req), 400, "Cấp độ giải");
    }

    [Fact, UT("RegisterTournamentAsync", 'A', "Giải SEMI_PRO (Elo ≥ 1200), người chơi có Elo cá nhân 1000", "Đăng ký bảng đơn", "400", "Giải yêu cầu Elo cá nhân từ 1200 ... Hiện tại: 1000 (0 trận giải).")]
    public async Task RegisterTournamentAsync_elo()
    {
        var (s, c) = await TierTour("SEMI_PRO", 0); var u = await User(); await Level(u, s, "BEGINNER");
        Is(await S.RegisterTournamentAsync(u.Id, c, null), 400, "Hiện tại: 1000");
    }

    [Fact, UT("RegisterTournamentAsync", 'N', "Giải SEMI_PRO, không yêu cầu số trận, người chơi có Elo cá nhân 1400", "Đăng ký bảng đơn", "200")]
    public async Task RegisterTournamentAsync_eloOk()
    {
        var (s, c) = await TierTour("SEMI_PRO", 0); var u = await User(); await Level(u, s, "ADVANCED");
        Is(await S.RegisterTournamentAsync(u.Id, c, null), 200);
    }

    [Fact, UT("RegisterTournamentAsync", 'B', "Giải SEMI_PRO mặc định (≥ 3 trận giải), người chơi Elo 1400 nhưng chưa thi đấu giải nào", "Đăng ký bảng đơn", "400", "... đã thi đấu ít nhất 3 trận giải ...")]
    public async Task RegisterTournamentAsync_eloMatches()
    {
        var (s, c) = await TierTour("SEMI_PRO"); var u = await User(); await Level(u, s, "ADVANCED");
        Is(await S.RegisterTournamentAsync(u.Id, c, null), 400, "ít nhất 3 trận");
    }

    [Fact, UT("RegisterTournamentAsync", 'A', "Người chơi chưa làm khảo sát toàn diện môn của giải (chưa có Elo)", "Đăng ký bảng đơn ao làng", "403", "Bạn chưa có Elo môn này. Vui lòng làm khảo sát toàn diện ...")]
    public async Task RegisterTournamentAsync_noElo()
    {
        var (_, _, s, c) = await Tour(); var u = await User(); await Unrate(u.Id, s.Id);
        var r = await S.RegisterTournamentAsync(u.Id, c, null); Is(r, 403, "khảo sát toàn diện");
        Assert.Equal(ErrorCodes.RatingRequired, r.ErrorCode);
        Assert.Contains(u.Id, (IEnumerable<Guid>)r.ErrorDetail!.GetType().GetProperty("missingUserIds")!.GetValue(r.ErrorDetail)!);
    }

    // ---------------- GetTournamentParticipantsAsync / GetQrTicketAsync / CancelRegistrationAsync / GetMyRegistrationsAsync
    [Fact, UT("GetTournamentParticipantsAsync", 'N', "Giải có 1 người đăng ký", "tournamentId", "200 + danh sách người tham gia", "Success")]
    public async Task GetTournamentParticipantsAsync_01() { var (_, _, _, c) = await Tour(); await S.RegisterTournamentAsync((await User()).Id, c, null); Is(await S.GetTournamentParticipantsAsync(c), 200); }

    [Fact, UT("GetTournamentParticipantsAsync", 'A', "", "tournamentId không tồn tại", "404", "Giải đấu không tồn tại.")]
    public async Task GetTournamentParticipantsAsync_03() => Is(await S.GetTournamentParticipantsAsync(Guid.NewGuid()), 404);

    [Fact, UT("GetQrTicketAsync", 'N', "Người chơi đã đăng ký", "childId", "200 + mã QR vé", "Lấy mã QR vé tham dự thành công.")]
    public async Task GetQrTicketAsync_01() { var (_, _, _, c) = await Tour(); var u = await User(); await S.RegisterTournamentAsync(u.Id, c, null); Is(await S.GetQrTicketAsync(u.Id, c), 200, "QR"); }

    [Fact, UT("GetQrTicketAsync", 'A', "Người chơi chưa đăng ký", "childId", "404", "Bạn chưa đăng ký tham gia giải đấu này hoặc vé đã bị hủy.")]
    public async Task GetQrTicketAsync_02() { var (_, _, _, c) = await Tour(); Is(await S.GetQrTicketAsync((await User()).Id, c), 404); }

    [Fact, UT("CancelRegistrationAsync", 'N', "Đã đăng ký bảng phí 50.000đ, còn trước hạn đăng ký", "Hủy đăng ký", "200; hoàn 50.000đ", "Hủy đăng ký thành công ...")]
    public async Task CancelRegistrationAsync_01() { var (_, _, _, c) = await Tour(fee: 50_000); var u = await User(balance: 500_000); await S.RegisterTournamentAsync(u.Id, c, null); Is(await S.CancelRegistrationAsync(u.Id, c), 200); Assert.Equal(500_000, (await WalletOf(u.Id))[0]); }

    [Fact, UT("CancelRegistrationAsync", 'B', "Đã đăng ký bảng phí 50.000đ, đã quá hạn đăng ký", "Hủy đăng ký", "200; không hoàn lệ phí")]
    public async Task CancelRegistrationAsync_02()
    {
        var (_, _, _, c) = await Tour(fee: 50_000); var u = await User(balance: 500_000); await S.RegisterTournamentAsync(u.Id, c, null);
        await using (var db = Db()) { (await db.Tournaments.FindAsync(c))!.RegistrationDeadline = Now.AddMinutes(-1); await db.SaveChangesAsync(); }
        Is(await S.CancelRegistrationAsync(u.Id, c), 200); Assert.Equal(450_000, (await WalletOf(u.Id))[0]);
    }

    [Fact, UT("CancelRegistrationAsync", 'A', "Bảng đã sinh nhánh (IN_PROGRESS)", "Hủy đăng ký", "400", "Giải đã chốt sổ, không được rút.")]
    public async Task CancelRegistrationAsync_03() { var (_, _, _, c, _, a, _) = await Bracket(); Is(await S.CancelRegistrationAsync(a.Id, c), 400, "Giải đã chốt sổ, không được rút"); }

    [Fact, UT("CancelRegistrationAsync", 'A', "Chưa đăng ký", "Hủy đăng ký", "404", "Không tìm thấy thông tin đăng ký giải đấu của bạn.")]
    public async Task CancelRegistrationAsync_04() { var (_, _, _, c) = await Tour(); Is(await S.CancelRegistrationAsync((await User()).Id, c), 404); }

    [Fact, UT("CancelRegistrationAsync", 'A', "Đội trưởng A đóng 100.000đ đăng ký đội (A, B)", "Thành viên B (không trả tiền) hủy; rồi A hủy", "403 với B; 200 với A, hoàn đúng 100.000đ về ví A, ví B không đổi", "Chỉ đội trưởng hoặc người đã đóng lệ phí mới được hủy đăng ký cho cả đội.")]
    public async Task CancelRegistrationAsync_teamPayer()
    {
        var (_, _, _, c) = await Tour(TournamentCategoryType.PREMADE_TEAMS, fee: 100_000);
        var b = await User(); var (a, team) = await Team(b);
        Is(await S.RegisterTournamentAsync(a.Id, c, team), 200);
        Is(await S.CancelRegistrationAsync(b.Id, c), 403, "đội trưởng");
        Is(await S.CancelRegistrationAsync(a.Id, c), 200);
        Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(a.Id));
        Assert.Equal(new[] { 0m, 0m }, await WalletOf(b.Id));
    }

    [Fact, UT("RemoveParticipantAsync", 'N', "U đóng 50.000đ, đã quá hạn đăng ký", "BTC xóa U, reason = Vi phạm điều lệ", "200; hoàn 50.000đ về ví U, U nhận thông báo kèm lý do")]
    public async Task RemoveParticipantAsync_refund()
    {
        var (o, _, _, c) = await Tour(fee: 50_000); var u = await User(balance: 500_000);
        Is(await S.RegisterTournamentAsync(u.Id, c, null), 200);
        await using (var db = Db()) { (await db.Tournaments.FindAsync(c))!.RegistrationDeadline = Now.AddMinutes(-1); await db.SaveChangesAsync(); }
        Is(await S.RemoveParticipantAsync(o.Id, c, await Pid(c, u.Id), "Vi phạm điều lệ"), 200);
        Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(u.Id));
        await using var db2 = Db();
        Assert.True(await db2.NotificationLogs.AnyAsync(n => n.UserId == u.Id && n.Body.Contains("Vi phạm điều lệ")));
    }

    [Fact, UT("RemoveParticipantAsync", 'A', "Bảng đang mở, có U", "reason rỗng", "400", "Vui lòng nhập lý do xóa người tham gia.")]
    public async Task RemoveParticipantAsync_noReason() { var (o, _, _, c) = await Tour(); var u = await User(); await S.RegisterTournamentAsync(u.Id, c, null); Is(await S.RemoveParticipantAsync(o.Id, c, await Pid(c, u.Id), " "), 400, "lý do"); }

    [Fact, UT("GetMyRegistrationsAsync", 'N', "Người chơi đã đăng ký 1 giải", "userId", "200 + 1 đăng ký", "Success")]
    public async Task GetMyRegistrationsAsync_01() { var (_, _, _, c) = await Tour(); var u = await User(); await S.RegisterTournamentAsync(u.Id, c, null); Is(await S.GetMyRegistrationsAsync(u.Id), 200); }

    // ---------------- AddParticipantAsync (= mời) / InviteAsync / RespondInvitationAsync / RemoveParticipantAsync / CheckInParticipantAsync
    const string Internal = "INTERNAL";
    async Task<Guid> InvitationOf(Guid child, Guid invitee) { await using var db = Db(); return await db.TournamentInvitations.Where(i => i.TournamentId == child && i.InviteeId == invitee).OrderByDescending(i => i.CreatedAt).Select(i => i.Id).FirstAsync(); }
    async Task<string> InvitationStatus(Guid id) { await using var db = Db(); return (await db.TournamentInvitations.FindAsync(id))!.Status; }

    [Fact, UT("AddParticipantAsync", 'N', "Giải nội bộ, bảng đơn đang mở", "Ban tổ chức mời VĐV theo UserId; VĐV chấp nhận", "201 lời mời; chấp nhận → 200, VĐV có trong bảng", "Đã gửi lời mời tới ...")]
    public async Task AddParticipantAsync_01()
    {
        var (o, _, _, c) = await Tour(purpose: Internal); var u = await User();
        Is(await S.AddParticipantAsync(o.Id, c, new() { UserId = u.Id }), 201, "Đã gửi lời mời");
        var inv = await InvitationOf(c, u.Id);
        Is(await S.RespondInvitationAsync(u.Id, inv, true), 200, "Đã nhận lời mời");
        Assert.Equal("ACCEPTED", await InvitationStatus(inv)); await Pid(c, u.Id);
    }

    [Fact, UT("AddParticipantAsync", 'N', "Giải nội bộ, bảng đội cố định", "Mời đội 2 người; đội trưởng chấp nhận", "201; chấp nhận → 2 thành viên vào bảng", "Đã gửi lời mời tới đội '...'.")]
    public async Task AddParticipantAsync_02()
    {
        var (o, _, _, c) = await Tour(TournamentCategoryType.PREMADE_TEAMS, purpose: Internal); var (cap, t) = await Team(await User());
        Is(await S.AddParticipantAsync(o.Id, c, new() { TeamId = t }), 201, "đội");
        Is(await S.RespondInvitationAsync(cap.Id, await InvitationOf(c, cap.Id), true), 200);
        await using var db = Db(); Assert.Equal(2, await db.TournamentParticipants.CountAsync(p => p.TournamentId == c && p.TeamId == t && !p.IsDeleted));
    }

    [Fact, UT("AddParticipantAsync", 'A', "Đã mời U, chưa phản hồi", "Mời U lần 2", "409", "Đã mời ..., đang chờ phản hồi.")]
    public async Task AddParticipantAsync_03() { var (o, _, _, c) = await Tour(purpose: Internal); var u = await User(); await S.AddParticipantAsync(o.Id, c, new() { UserId = u.Id }); Is(await S.AddParticipantAsync(o.Id, c, new() { UserId = u.Id }), 409, "đang chờ"); }

    [Fact, UT("AddParticipantAsync", 'A', "Giải nội bộ", "Phone không tồn tại", "404", "Không tìm thấy vận động viên (vui lòng cung cấp userId hoặc số điện thoại hợp lệ).")]
    public async Task AddParticipantAsync_04() { var (o, _, _, c) = await Tour(purpose: Internal); Is(await S.AddParticipantAsync(o.Id, c, new() { Phone = "0399999991" }), 404); }

    [Fact, UT("AddParticipantAsync", 'A', "Giải nội bộ, bảng đội cố định", "Không truyền TeamId", "400", "Bảng đấu theo đội: vui lòng chọn đội (teamId) để mời.")]
    public async Task AddParticipantAsync_06() { var (o, _, _, c) = await Tour(TournamentCategoryType.PREMADE_TEAMS, purpose: Internal); Is(await S.AddParticipantAsync(o.Id, c, new() { UserId = (await User()).Id }), 400, "teamId"); }

    [Fact, UT("AddParticipantAsync", 'A', "Giải nội bộ, bảng đội cố định", "TeamId không tồn tại", "404", "Đội thi đấu không tồn tại.")]
    public async Task AddParticipantAsync_07() { var (o, _, _, c) = await Tour(TournamentCategoryType.PREMADE_TEAMS, purpose: Internal); Is(await S.AddParticipantAsync(o.Id, c, new() { TeamId = Guid.NewGuid() }), 404); }

    [Fact, UT("AddParticipantAsync", 'A', "Giải nội bộ, bảng đội cố định, đội bị khóa", "TeamId đó", "403", "Đội '...' đang bị Quản trị viên khóa.")]
    public async Task AddParticipantAsync_08() { var (o, _, _, c) = await Tour(TournamentCategoryType.PREMADE_TEAMS, purpose: Internal); var (_, t) = await Team(); await SetTeamLocked(t); Is(await S.AddParticipantAsync(o.Id, c, new() { TeamId = t }), 403); }

    [Fact, UT("AddParticipantAsync", 'A', "Giải nội bộ của người khác", "Mời vận động viên", "403", "Bạn không có quyền quản lý giải đấu này.")]
    public async Task AddParticipantAsync_09() { var (_, _, _, c) = await Tour(purpose: Internal); Is(await S.AddParticipantAsync((await Owner()).Id, c, new() { UserId = (await User()).Id }), 403); }

    [Fact, UT("AddParticipantAsync", 'A', "Bảng đã sinh nhánh", "Mời vận động viên", "400", "Chỉ giải nội bộ mới mời người tham gia... / Bảng đấu không ở trạng thái mở đăng ký.")]
    public async Task AddParticipantAsync_10() { var (o, _, _, c, _, _, _) = await Bracket(); Is(await S.AddParticipantAsync(o.Id, c, new() { UserId = (await User()).Id }), 400); }

    [Fact, UT("AddParticipantAsync", 'A', "", "tournamentId không tồn tại", "404", "Bảng đấu không tồn tại.")]
    public async Task AddParticipantAsync_11() { var o = await Owner(); Is(await S.AddParticipantAsync(o.Id, Guid.NewGuid(), new() { UserId = Guid.NewGuid() }), 404); }

    [Fact, UT("AddParticipantAsync", 'A', "Giải giao lưu (EXCHANGE)", "Ban tổ chức mời / thêm người", "400; người chơi phải tự đăng ký", "Chỉ giải nội bộ mới mời người tham gia. Giải giao lưu: người chơi tự tìm và đăng ký.")]
    public async Task AddParticipantAsync_exchange() { var (o, _, _, c) = await Tour(); Is(await S.AddParticipantAsync(o.Id, c, new() { UserId = (await User()).Id }), 400, "giải nội bộ"); }

    [Fact, UT("AddParticipantAsync", 'A', "Giải nội bộ", "Admin thêm người", "403", "Quản trị viên chỉ theo dõi giải, không thêm người thi đấu.")]
    public async Task AddParticipantAsync_admin() { var (_, _, _, c) = await Tour(purpose: Internal); Is(await S.AddParticipantAsync((await User("Admin")).Id, c, new() { UserId = (await User()).Id }, true), 403); }

    [Fact, UT("RespondInvitationAsync", 'N', "Có lời mời đang chờ", "Từ chối", "200; lời mời DECLINED, không vào bảng", "Đã từ chối lời mời.")]
    public async Task RespondInvitationAsync_decline()
    {
        var (o, _, _, c) = await Tour(purpose: Internal); var u = await User(); await S.InviteAsync(o.Id, c, new() { UserId = u.Id });
        var inv = await InvitationOf(c, u.Id); Is(await S.RespondInvitationAsync(u.Id, inv, false), 200, "từ chối");
        Assert.Equal("DECLINED", await InvitationStatus(inv)); Is(await S.RespondInvitationAsync(u.Id, inv, true), 400, "đã được xử lý");
    }

    [Fact, UT("RespondInvitationAsync", 'A', "Lời mời bảng lệ phí 100.000đ, ví 0đ", "Chấp nhận", "400; lời mời vẫn PENDING để thử lại sau khi nạp tiền", "Số dư ví không đủ...")]
    public async Task RespondInvitationAsync_noBalance()
    {
        var (o, _, _, c) = await Tour(fee: 100_000, purpose: Internal); var u = await User(); await S.InviteAsync(o.Id, c, new() { UserId = u.Id });
        var inv = await InvitationOf(c, u.Id); Is(await S.RespondInvitationAsync(u.Id, inv, true), 400, "Số dư");
        Assert.Equal("PENDING", await InvitationStatus(inv));
    }

    [Fact, UT("RespondInvitationAsync", 'A', "Lời mời của người khác", "Chấp nhận", "404", "Không tìm thấy lời mời.")]
    public async Task RespondInvitationAsync_notMine()
    {
        var (o, _, _, c) = await Tour(purpose: Internal); var u = await User(); await S.InviteAsync(o.Id, c, new() { UserId = u.Id });
        Is(await S.RespondInvitationAsync((await User()).Id, await InvitationOf(c, u.Id), true), 404);
    }

    [Fact, UT("CancelInvitationAsync", 'N', "Lời mời đang chờ", "Ban tổ chức thu hồi", "200; người được mời không chấp nhận được nữa", "Đã thu hồi lời mời.")]
    public async Task CancelInvitationAsync_01()
    {
        var (o, _, _, c) = await Tour(purpose: Internal); var u = await User(); await S.InviteAsync(o.Id, c, new() { UserId = u.Id });
        var inv = await InvitationOf(c, u.Id); Is(await S.CancelInvitationAsync(o.Id, inv), 200);
        Is(await S.RespondInvitationAsync(u.Id, inv, true), 400);
        Assert.Single((await S.GetInvitationsAsync(o.Id, c)).Data!); Assert.Single((await S.GetMyInvitationsAsync(u.Id, "CANCELLED")).Data!);
    }

    [Fact, UT("RegisterTournamentAsync", 'A', "Giải nội bộ, chưa được mời", "Tự đăng ký", "403", "Đây là giải nội bộ, chỉ tham gia được qua lời mời của Ban tổ chức.")]
    public async Task RegisterTournamentAsync_internalNoInvite() { var (_, _, _, c) = await Tour(purpose: Internal); Is(await S.RegisterTournamentAsync((await User()).Id, c, null), 403, "nội bộ"); }

    [Fact, UT("RegisterTournamentAsync", 'N', "Giải nội bộ", "Ban tổ chức tự đăng ký", "200; Ban tổ chức được thi đấu giải nội bộ của mình")]
    public async Task RegisterTournamentAsync_internalOrganizer() { var (o, _, _, c) = await Tour(purpose: Internal); Is(await S.RegisterTournamentAsync(o.Id, c, null), 200); }

    [Fact, UT("RegisterTournamentAsync", 'A', "Giải giao lưu", "Ban tổ chức tự đăng ký", "400", "Ban tổ chức không tự đăng ký thi đấu giải của mình (chỉ giải nội bộ mới cho phép).")]
    public async Task RegisterTournamentAsync_exchangeOrganizer() { var (o, _, _, c) = await Tour(); Is(await S.RegisterTournamentAsync(o.Id, c, null), 400, "Ban tổ chức"); }

    [Fact, UT("GetTournamentsAsync", 'N', "Cơ sở có 1 giải nội bộ", "facilityId", "200; giải nội bộ không hiện công khai")]
    public async Task GetTournamentsAsync_hidesInternal()
    {
        var (_, f, _, _) = await Tour(purpose: Internal); var list = await S.GetTournamentsAsync(f.Id, null, null); Is(list, 200);
        Assert.Empty((System.Collections.IEnumerable)list.Data!);
    }

    [Fact, UT("RemoveParticipantAsync", 'N', "Bảng đang mở, có vận động viên U", "participantId của U", "200", "Đã xóa '...' khỏi danh sách bảng đấu thành công.")]
    public async Task RemoveParticipantAsync_01() { var (o, _, _, c) = await Tour(); var u = await User(); await S.RegisterTournamentAsync(u.Id, c, null); Is(await S.RemoveParticipantAsync(o.Id, c, await Pid(c, u.Id), "Vi phạm điều lệ"), 200, "Đã xóa"); }

    [Fact, UT("RemoveParticipantAsync", 'A', "", "participantId không tồn tại", "404", "Không tìm thấy người tham gia trong bảng đấu này.")]
    public async Task RemoveParticipantAsync_02() { var (o, _, _, c) = await Tour(); Is(await S.RemoveParticipantAsync(o.Id, c, Guid.NewGuid(), "Vi phạm điều lệ"), 404, "người tham gia"); }

    [Fact, UT("RemoveParticipantAsync", 'A', "Bảng đã sinh nhánh", "participantId hợp lệ", "400", "Không thể xóa người tham gia khi giải đấu đã chốt sơ đồ nhánh hoặc đang diễn ra.")]
    public async Task RemoveParticipantAsync_03() { var (o, _, _, c, _, a, _) = await Bracket(); Is(await S.RemoveParticipantAsync(o.Id, c, await Pid(c, a.Id), "Vi phạm điều lệ"), 400); }

    [Fact, UT("RemoveParticipantAsync", 'A', "Bảng của chủ sân khác", "participantId", "403", "Bạn không có quyền quản lý giải đấu của cơ sở này.")]
    public async Task RemoveParticipantAsync_04() { var (_, _, _, c) = await Tour(); Is(await S.RemoveParticipantAsync((await Owner()).Id, c, Guid.NewGuid(), "Vi phạm điều lệ"), 403); }

    [Fact, UT("CheckInParticipantAsync", 'N', "Trận của U đã xếp ca sau 15 phút", "ParticipantId của U", "200; U được điểm danh trận sắp tới", "Điểm danh thành công cho '...'.")]
    public async Task CheckInParticipantAsync_01() { var (o, _, _, c, _, u, _) = await ScheduledBracket(); Is(await S.CheckInParticipantAsync(o.Id, c, new() { ParticipantId = await Pid(c, u.Id) }), 200, "Điểm danh thành công"); }

    [Fact, UT("CheckInParticipantAsync", 'N', "Trận của U đã xếp ca sau 15 phút", "QrCode = Id người tham gia", "200", "Điểm danh thành công cho '...'.")]
    public async Task CheckInParticipantAsync_02() { var (o, _, _, c, _, u, _) = await ScheduledBracket(); Is(await S.CheckInParticipantAsync(o.Id, c, new() { QrCode = (await Pid(c, u.Id)).ToString() }), 200); }

    [Fact, UT("CheckInParticipantAsync", 'A', "U đã được điểm danh trận sắp tới", "Điểm danh lần 2", "400", "Người tham gia này đã được điểm danh cho trận này trước đó.")]
    public async Task CheckInParticipantAsync_03() { var (o, _, _, c, _, u, _) = await ScheduledBracket(); var pid = await Pid(c, u.Id); await S.CheckInParticipantAsync(o.Id, c, new() { ParticipantId = pid }); Is(await S.CheckInParticipantAsync(o.Id, c, new() { ParticipantId = pid }), 400, "trước đó"); }

    [Fact, UT("CheckInParticipantAsync", 'A', "", "Không truyền QrCode và ParticipantId", "400", "Vui lòng cung cấp mã QR vé hoặc ID người tham gia (participantId) hợp lệ để điểm danh.")]
    public async Task CheckInParticipantAsync_04() { var (o, _, _, c) = await Tour(); Is(await S.CheckInParticipantAsync(o.Id, c, new() { QrCode = "rác" }), 400); }

    [Fact, UT("CheckInParticipantAsync", 'A', "", "ParticipantId không tồn tại", "404", "Không tìm thấy thông tin đăng ký hợp lệ trong bảng đấu này.")]
    public async Task CheckInParticipantAsync_05() { var (o, _, _, c) = await Tour(); Is(await S.CheckInParticipantAsync(o.Id, c, new() { ParticipantId = Guid.NewGuid() }), 404); }

    [Fact, UT("CheckInParticipantAsync", 'A', "U đã hủy đăng ký (REFUNDED)", "ParticipantId của U", "400 / 404", "Trạng thái thanh toán của người tham gia là 'REFUNDED', chưa thể điểm danh thi đấu.")]
    public async Task CheckInParticipantAsync_06()
    {
        var (o, _, _, c) = await Tour(fee: 10_000); var u = await User(balance: 100_000); await S.RegisterTournamentAsync(u.Id, c, null); var pid = await Pid(c, u.Id); await S.CancelRegistrationAsync(u.Id, c);
        var r = await S.CheckInParticipantAsync(o.Id, c, new() { ParticipantId = pid }); Assert.True(r.StatusCode is 400 or 404, r.Message);
    }

    [Fact, UT("CheckInParticipantAsync", 'A', "Bảng của chủ sân khác", "ParticipantId", "403", "Bạn không có quyền quản lý giải đấu của cơ sở này.")]
    public async Task CheckInParticipantAsync_07() { var (_, _, _, c) = await Tour(); Is(await S.CheckInParticipantAsync((await Owner()).Id, c, new() { ParticipantId = Guid.NewGuid() }), 403); }

    // ---------------- ExecuteRandomPairingAsync / GenerateBracketAsync
    [Fact, UT("ExecuteRandomPairingAsync", 'N', "Bảng ghép đôi ngẫu nhiên có 4 người", "Chủ sân bốc thăm", "200; tạo 2 đội đôi", "Bốc thăm ghép đôi ngẫu nhiên hoàn tất. Các đội thi đấu đã được tạo thành công.")]
    public async Task ExecuteRandomPairingAsync_01() { var (o, _, _, c) = await Tour(TournamentCategoryType.RANDOM_DOUBLES); for (int i = 0; i < 4; i++) await S.RegisterTournamentAsync((await User()).Id, c, null); Is(await S.ExecuteRandomPairingAsync(c, o.Id), 200, "hoàn tất"); }

    [Fact, UT("ExecuteRandomPairingAsync", 'B', "Bảng ghép đôi có 3 người", "Bốc thăm", "400", "Số lượng người chơi lẻ, không thể ghép đôi hoàn hảo.")]
    public async Task ExecuteRandomPairingAsync_02() { var (o, _, _, c) = await Tour(TournamentCategoryType.RANDOM_DOUBLES); for (int i = 0; i < 3; i++) await S.RegisterTournamentAsync((await User()).Id, c, null); Is(await S.ExecuteRandomPairingAsync(c, o.Id), 400, "lẻ"); }

    [Fact, UT("ExecuteRandomPairingAsync", 'B', "Bảng ghép đôi có 1 người", "Bốc thăm", "400", "Cần tối thiểu 2 người chơi để ghép đôi.")]
    public async Task ExecuteRandomPairingAsync_03() { var (o, _, _, c) = await Tour(TournamentCategoryType.RANDOM_DOUBLES); await S.RegisterTournamentAsync((await User()).Id, c, null); Is(await S.ExecuteRandomPairingAsync(c, o.Id), 400, "tối thiểu 2"); }

    [Fact, UT("ExecuteRandomPairingAsync", 'A', "Bảng đơn (SINGLES)", "Bốc thăm", "400", "Bảng đấu này không phải thể thức ghép đôi ngẫu nhiên (RANDOM_DOUBLES).")]
    public async Task ExecuteRandomPairingAsync_04() { var (o, _, _, c) = await Tour(); Is(await S.ExecuteRandomPairingAsync(c, o.Id), 400, "RANDOM_DOUBLES"); }

    [Fact, UT("ExecuteRandomPairingAsync", 'A', "Bảng của chủ sân khác", "Bốc thăm", "403", "Bạn không có quyền thao tác trên giải đấu của cơ sở này.")]
    public async Task ExecuteRandomPairingAsync_05() { var (_, _, _, c) = await Tour(TournamentCategoryType.RANDOM_DOUBLES); Is(await S.ExecuteRandomPairingAsync(c, (await Owner()).Id), 403); }

    [Fact, UT("ExecuteRandomPairingAsync", 'A', "", "tournamentId không tồn tại", "404", "Giải đấu không tồn tại.")]
    public async Task ExecuteRandomPairingAsync_06() => Is(await S.ExecuteRandomPairingAsync(Guid.NewGuid(), (await Owner()).Id), 404);

    [Fact, UT("GenerateBracketAsync", 'N', "Bảng đơn có 2 người", "Chủ sân sinh nhánh", "200; 1 trận, bảng chuyển IN_PROGRESS", "Chốt sổ và sinh nhánh đấu thành công với 1 trận đấu (2 đấu thủ/đội) ...")]
    public async Task GenerateBracketAsync_01() { var (_, _, _, c, m, _, _) = await Bracket(); Assert.NotEqual(Guid.Empty, m); await using var db = Db(); Assert.Equal(TournamentStatus.IN_PROGRESS, (await db.Tournaments.FindAsync(c))!.Status); }

    [Fact, UT("GenerateBracketAsync", 'B', "Bảng đơn có 1 người", "Sinh nhánh", "400", "Không đủ số lượng VĐV / đội để xếp lịch thi đấu (tối thiểu 2).")]
    public async Task GenerateBracketAsync_02() { var (o, _, _, c) = await Tour(); await S.RegisterTournamentAsync((await User()).Id, c, null); Is(await S.GenerateBracketAsync(c, o.Id), 400, "tối thiểu 2"); }

    [Fact, UT("GenerateBracketAsync", 'A', "Bảng đã sinh nhánh", "Sinh nhánh lần 2", "400", "Giải đấu không ở trạng thái mở đăng ký (đã chốt nhánh hoặc kết thúc).")]
    public async Task GenerateBracketAsync_03() { var (o, _, _, c, _, _, _) = await Bracket(); Is(await S.GenerateBracketAsync(c, o.Id), 400); }

    [Fact, UT("GenerateBracketAsync", 'A', "Bảng của chủ sân khác", "Sinh nhánh", "403", "Bạn không có quyền thao tác trên giải đấu của cơ sở này.")]
    public async Task GenerateBracketAsync_04() { var (_, _, _, c) = await Tour(); Is(await S.GenerateBracketAsync(c, (await Owner()).Id), 403); }

    [Fact, UT("GenerateBracketAsync", 'N', "Bảng của chủ sân khác, 2 người", "Admin sinh nhánh (isAdmin = true)", "200")]
    public async Task GenerateBracketAsync_05() { var (_, _, _, c) = await Tour(); await S.RegisterTournamentAsync((await User()).Id, c, null); await S.RegisterTournamentAsync((await User()).Id, c, null); Is(await S.GenerateBracketAsync(c, (await User("Admin")).Id, true), 200); }

    [Fact, UT("GenerateBracketAsync", 'A', "", "tournamentId không tồn tại", "404", "Giải đấu không tồn tại.")]
    public async Task GenerateBracketAsync_06() => Is(await S.GenerateBracketAsync(Guid.NewGuid(), (await Owner()).Id), 404);

    // ---------------- GetBracketAsync / GetMatchDetailAsync / GetMyMatchesAsync
    [Fact, UT("GetBracketAsync", 'N', "Bảng đã sinh nhánh", "childId", "200 + sơ đồ nhánh", "Success")]
    public async Task GetBracketAsync_01() { var (_, _, _, c, _, _, _) = await Bracket(); Is(await S.GetBracketAsync(c), 200); }

    [Fact, UT("GetBracketAsync", 'B', "Bảng chưa sinh nhánh", "childId", "200 + rỗng", "Success")]
    public async Task GetBracketAsync_02() { var (_, _, _, c) = await Tour(); Is(await S.GetBracketAsync(c), 200); }

    [Fact, UT("GetMatchDetailAsync", 'N', "Trận đấu tồn tại", "matchId, người xem là đấu thủ", "200 + chi tiết trận", "Success")]
    public async Task GetMatchDetailAsync_01() { var (_, _, _, _, m, a, _) = await Bracket(); Is(await S.GetMatchDetailAsync(m, a.Id), 200); }

    [Fact, UT("GetMatchDetailAsync", 'A', "", "matchId không tồn tại", "404", "Trận đấu không tồn tại.")]
    public async Task GetMatchDetailAsync_02() => Is(await S.GetMatchDetailAsync(Guid.NewGuid()), 404);

    [Fact, UT("GetMyMatchesAsync", 'N', "Người chơi có 1 trận", "from/to = null", "200 + 1 trận", "Success")]
    public async Task GetMyMatchesAsync_01() { var (_, _, _, _, _, a, _) = await Bracket(); Is(await S.GetMyMatchesAsync(a.Id, null, null), 200, "Success"); }

    [Fact, UT("GetMyMatchesAsync", 'B', "Người chơi chưa có trận", "from = hôm nay, to = +7 ngày", "200 + rỗng", "Bạn chưa có trận đấu nào")]
    public async Task GetMyMatchesAsync_02() { var u = await User(); Is(await S.GetMyMatchesAsync(u.Id, DateTime.Today, DateTime.Today.AddDays(7)), 200, "chưa có trận"); }

    // ---------------- UpdateScoreAndAdvanceAsync
    [Fact, UT("UpdateScoreAndAdvanceAsync", 'N', "Trận chung kết, giải nhất 200.000đ (chỉ hiển thị)", "ScoreP1 = 3, ScoreP2 = 1", "200; trận FINISHED, bảng FINISHED, không trả thưởng qua ví", "Cập nhật tỉ số thành công. '...' chiến thắng với tỉ số 3-1.")]
    public async Task UpdateScoreAndAdvanceAsync_01()
    {
        var (o, _, _, c, m, _, _) = await Bracket(prize: 200_000);
        Is(await S.UpdateScoreAndAdvanceAsync(o.Id, m, new() { ScoreP1 = 3, ScoreP2 = 1 }), 200, "chiến thắng");
        await using var db = Db(); Assert.Equal(TournamentStatus.FINISHED, (await db.Tournaments.FindAsync(c))!.Status);
        Assert.False(await db.Transactions.AnyAsync(t => t.ReferenceId == c && t.Status.StartsWith("PRIZE_")));
    }

    [Fact, UT("UpdateScoreAndAdvanceAsync", 'B', "Giải cũ giữ quỹ thưởng, giải nhất 100.000đ; đội vô địch 3 thành viên", "Nhập tỉ số chung kết",
        "200; tiền thưởng chia xuống số nguyên 33.333 / 33.333 / 33.334, tổng đúng bằng 100.000")]
    public async Task UpdateScoreAndAdvanceAsync_teamPrizeSplitSumsToFund()
    {
        var (o, _, _, c) = await Tour(TournamentCategoryType.PREMADE_TEAMS, prize: 100_000);
        var (capA, teamA) = await Team(await User(), await User());
        var (capB, teamB) = await Team(await User());
        Is(await S.RegisterTournamentAsync(capA.Id, c, teamA), 200);
        Is(await S.RegisterTournamentAsync(capB.Id, c, teamB), 200);
        Is(await S.GenerateBracketAsync(c, o.Id), 200);
        Guid matchId; bool aIsP1;
        await using (var db = Db())
        {
            (await db.Tournaments.FindAsync(c))!.PrizeFundAmount = 100_000;   // giải tạo trước thay đổi: quỹ thưởng đang giữ trong ví chủ sân
            var w = await db.Wallets.FirstAsync(x => x.UserId == o.Id); w.Balance -= 100_000; w.FrozenBalance += 100_000;
            await db.SaveChangesAsync();
            var m = await db.BracketMatches.Include(x => x.Participant1).FirstAsync(x => x.TournamentId == c);
            matchId = m.Id; aIsP1 = m.Participant1!.TeamId == teamA;
        }
        Is(await S.UpdateScoreAndAdvanceAsync(o.Id, matchId, aIsP1 ? new() { ScoreP1 = 3, ScoreP2 = 1 } : new() { ScoreP1 = 1, ScoreP2 = 3 }), 200);

        await using var db2 = Db();
        var shares = await db2.Transactions.Where(t => t.ReferenceId == c && t.Type == TransactionType.PAYOUT && t.Status == "PRIZE_1ST")
            .Select(t => t.Amount).OrderBy(a => a).ToListAsync();
        Assert.Equal(new[] { 33_333m, 33_333m, 33_334m }, shares);
    }

    [Fact, UT("UpdateScoreAndAdvanceAsync", 'A', "Trận sẵn sàng", "Không nhập điểm", "400", "Vui lòng nhập điểm số các hiệp đấu (Sets hoặc ScoreP1, ScoreP2).")]
    public async Task UpdateScoreAndAdvanceAsync_02() { var (o, _, _, _, m, _, _) = await Bracket(); Is(await S.UpdateScoreAndAdvanceAsync(o.Id, m, new()), 400, "nhập điểm"); }

    [Fact, UT("UpdateScoreAndAdvanceAsync", 'A', "Trận sẵn sàng", "ScoreP1 = 3, ScoreP2 = 1, WinnerId = đấu thủ 2", "400", "Đấu thủ thắng được chỉ định không hợp lệ. Theo tỉ số 3-1, bên chiến thắng phải là '...'.")]
    public async Task UpdateScoreAndAdvanceAsync_03()
    {
        var (o, _, _, _, m, _, _) = await Bracket(); Guid p2; await using (var db = Db()) p2 = (await db.BracketMatches.FindAsync(m))!.Participant2Id!.Value;
        Is(await S.UpdateScoreAndAdvanceAsync(o.Id, m, new() { ScoreP1 = 3, ScoreP2 = 1, WinnerId = p2 }), 400, "không hợp lệ");
    }

    [Fact, UT("UpdateScoreAndAdvanceAsync", 'A', "Chung kết đã kết thúc", "Nhập lại điểm", "400", "Trận Chung kết đã kết thúc và giải đấu đã trao thưởng hoàn tất.")]
    public async Task UpdateScoreAndAdvanceAsync_04() { var (o, _, _, _, m, _, _) = await Bracket(); await S.UpdateScoreAndAdvanceAsync(o.Id, m, new() { ScoreP1 = 3, ScoreP2 = 1 }); Is(await S.UpdateScoreAndAdvanceAsync(o.Id, m, new() { ScoreP1 = 2, ScoreP2 = 3 }), 400, "Chung kết"); }

    [Fact, UT("UpdateScoreAndAdvanceAsync", 'A', "Trận của giải chủ sân khác", "ScoreP1 = 3, ScoreP2 = 1", "403", "Bạn không có quyền cập nhật điểm cho trận đấu của giải cơ sở này.")]
    public async Task UpdateScoreAndAdvanceAsync_05() { var (_, _, _, _, m, _, _) = await Bracket(); Is(await S.UpdateScoreAndAdvanceAsync((await Owner()).Id, m, new() { ScoreP1 = 3, ScoreP2 = 1 }), 403); }

    [Fact, UT("UpdateScoreAndAdvanceAsync", 'A', "Giải bị Admin khóa", "Chủ sân nhập điểm", "403", "Giải đấu đang bị Quản trị viên tạm khóa.")]
    public async Task UpdateScoreAndAdvanceAsync_06() { var (o, _, _, c, m, _, _) = await Bracket(); await using (var db = Db()) { (await db.Tournaments.FindAsync(c))!.IsLocked = true; await db.SaveChangesAsync(); } Is(await S.UpdateScoreAndAdvanceAsync(o.Id, m, new() { ScoreP1 = 3, ScoreP2 = 1 }), 403, "tạm khóa"); }

    [Fact, UT("UpdateScoreAndAdvanceAsync", 'A', "", "matchId không tồn tại", "404", "Trận đấu không tồn tại.")]
    public async Task UpdateScoreAndAdvanceAsync_07() => Is(await S.UpdateScoreAndAdvanceAsync((await Owner()).Id, Guid.NewGuid(), new() { ScoreP1 = 1, ScoreP2 = 0 }), 404);

    // ---------------- AssignMatchCourtAsync
    [Fact, UT("AssignMatchCourtAsync", 'N', "Ca sân trống sau 48 giờ thuộc cơ sở tổ chức", "courtSlotId", "200; ca được giữ cho trận", "Phân sân thi đấu cho trận thành công.")]
    public async Task AssignMatchCourtAsync_01() { var (o, f, s, _, m, _, _) = await Bracket(); var sl = await Slot(await Court(f, s), Hour(48)); Is(await S.AssignMatchCourtAsync(o.Id, m, sl.Id), 200, "thành công"); }

    [Fact, UT("AssignMatchCourtAsync", 'A', "Trận đã được phân ca này", "Phân lại cùng ca", "400", "Trận đấu đã được phân vào ca sân này.")]
    public async Task AssignMatchCourtAsync_02() { var (o, f, s, _, m, _, _) = await Bracket(); var sl = await Slot(await Court(f, s), Hour(48)); await S.AssignMatchCourtAsync(o.Id, m, sl.Id); Is(await S.AssignMatchCourtAsync(o.Id, m, sl.Id), 400, "đã được phân"); }

    [Fact, UT("AssignMatchCourtAsync", 'A', "Ca sân thuộc cơ sở khác", "courtSlotId", "400", "Sân đấu được chọn không thuộc cơ sở tổ chức giải này.")]
    public async Task AssignMatchCourtAsync_03() { var (o, _, _, _, m, _, _) = await Bracket(); var (_, _, c2, _) = await Venue(); var sl = await Slot(c2, Hour(48)); Is(await S.AssignMatchCourtAsync(o.Id, m, sl.Id), 400, "không thuộc"); }

    [Fact, UT("AssignMatchCourtAsync", 'A', "Ca sân thuộc sân con cùng cơ sở nhưng khác môn với giải", "courtSlotId", "400", "Sân đấu được chọn không cùng môn với giải này.")]
    public async Task AssignMatchCourtAsync_wrongSport() { var (o, f, _, _, m, _, _) = await Bracket(); var sl = await Slot(await Court(f, await Sport()), Hour(48)); Is(await S.AssignMatchCourtAsync(o.Id, m, sl.Id), 400, "không cùng môn"); }

    [Fact, UT("AssignMatchCourtAsync", 'A', "Ca sân đã qua", "courtSlotId", "400", "Ca sân đã bắt đầu hoặc đã qua, hãy chọn ca khác.")]
    public async Task AssignMatchCourtAsync_04() { var (o, f, s, _, m, _, _) = await Bracket(); var sl = await Slot(await Court(f, s), Hour(-3)); Is(await S.AssignMatchCourtAsync(o.Id, m, sl.Id), 400, "đã qua"); }

    [Fact, UT("AssignMatchCourtAsync", 'A', "Ca sân đã có khách đặt (Booked)", "courtSlotId", "400", "Ca sân đã có khách đặt ...")]
    public async Task AssignMatchCourtAsync_05() { var (o, f, s, _, m, _, _) = await Bracket(); var sl = await Slot(await Court(f, s), Hour(48), status: CourtSlotStatus.Booked); Is(await S.AssignMatchCourtAsync(o.Id, m, sl.Id), 400); }

    [Fact, UT("AssignMatchCourtAsync", 'A', "", "courtSlotId không tồn tại", "404", "Khung giờ / Sân đấu không tồn tại.")]
    public async Task AssignMatchCourtAsync_06() { var (o, _, _, _, m, _, _) = await Bracket(); Is(await S.AssignMatchCourtAsync(o.Id, m, Guid.NewGuid()), 404); }

    [Fact, UT("AssignMatchCourtAsync", 'A', "Trận đã kết thúc", "courtSlotId", "400", "Trận đấu đã kết thúc, không thể phân sân.")]
    public async Task AssignMatchCourtAsync_07() { var (o, f, s, _, m, _, _) = await Bracket(); await S.UpdateScoreAndAdvanceAsync(o.Id, m, new() { ScoreP1 = 3, ScoreP2 = 1 }); var sl = await Slot(await Court(f, s), Hour(48)); Is(await S.AssignMatchCourtAsync(o.Id, m, sl.Id), 400, "kết thúc"); }

    [Fact, UT("AssignMatchCourtAsync", 'A', "Trận của chủ sân khác", "courtSlotId", "403", "Bạn không có quyền phân sân cho trận đấu của cơ sở này.")]
    public async Task AssignMatchCourtAsync_08() { var (_, _, _, _, m, _, _) = await Bracket(); Is(await S.AssignMatchCourtAsync((await Owner()).Id, m, Guid.NewGuid()), 403); }

    [Fact, UT("AssignMatchCourtAsync", 'A', "", "matchId không tồn tại", "404", "Trận đấu không tồn tại.")]
    public async Task AssignMatchCourtAsync_09() => Is(await S.AssignMatchCourtAsync((await Owner()).Id, Guid.NewGuid(), Guid.NewGuid()), 404, "Trận đấu");

    // ---------------- CancelTournamentAsync / DeleteTournamentAsync
    [Fact, UT("CancelTournamentAsync", 'N', "Giải có quỹ thưởng 300.000đ, 1 người đã đóng phí 50.000đ", "reason = \"Mưa bão\"", "200; hoàn phí người chơi, trả quỹ thưởng cho chủ sân", "Đã hủy giải đấu, hoàn lệ phí cho người tham gia và trả lại quỹ thưởng chưa dùng.")]
    public async Task CancelTournamentAsync_01()
    {
        var (o, _, _, c) = await Tour(fee: 50_000, prize: 300_000); var u = await User(balance: 500_000); await S.RegisterTournamentAsync(u.Id, c, null);
        Is(await S.CancelTournamentAsync(o.Id, c, "Mưa bão"), 200, "Đã hủy giải");
        Assert.Equal(500_000, (await WalletOf(u.Id))[0]); Assert.Equal(new[] { 1_000_000m, 0m }, await WalletOf(o.Id));
    }

    [Fact, UT("CancelTournamentAsync", 'A', "", "reason rỗng", "400", "Vui lòng nhập lý do hủy giải.")]
    public async Task CancelTournamentAsync_02() { var (o, _, _, p) = await Tour(); Is(await S.CancelTournamentAsync(o.Id, p, ""), 400, "lý do"); }

    [Fact, UT("CancelTournamentAsync", 'B', "", "reason 501 ký tự", "400", "Lý do tối đa 500 ký tự.")]
    public async Task CancelTournamentAsync_03() { var (o, _, _, p) = await Tour(); Is(await S.CancelTournamentAsync(o.Id, p, new string('x', 501)), 400, "500"); }

    [Fact, UT("CancelTournamentAsync", 'A', "Giải đã hủy", "Hủy lần 2", "400", "Giải đấu đã bị hủy trước đó.")]
    public async Task CancelTournamentAsync_04() { var (o, _, _, p) = await Tour(); await S.CancelTournamentAsync(o.Id, p, "x"); Is(await S.CancelTournamentAsync(o.Id, p, "x"), 400, "trước đó"); }

    [Fact, UT("CancelTournamentAsync", 'A', "Bảng đã kết thúc", "Hủy bảng", "400", "Giải đấu đã kết thúc, không thể hủy.")]
    public async Task CancelTournamentAsync_05() { var (o, _, _, c, m, _, _) = await Bracket(); await S.UpdateScoreAndAdvanceAsync(o.Id, m, new() { ScoreP1 = 3, ScoreP2 = 1 }); Is(await S.CancelTournamentAsync(o.Id, c, "x"), 400, "kết thúc"); }

    [Fact, UT("CancelTournamentAsync", 'A', "Giải của chủ sân khác", "Hủy", "403", "Bạn không có quyền quản lý giải đấu của cơ sở này.")]
    public async Task CancelTournamentAsync_06() { var (_, _, _, p) = await Tour(); Is(await S.CancelTournamentAsync((await Owner()).Id, p, "x"), 403); }

    [Fact, UT("CancelTournamentAsync", 'N', "Giải của chủ sân khác", "Admin hủy (isAdmin = true)", "200; thông báo chủ sân", "Đã hủy giải đấu ...")]
    public async Task CancelTournamentAsync_07() { var (_, _, _, p) = await Tour(); Is(await S.CancelTournamentAsync((await User("Admin")).Id, p, "Vi phạm", true), 200); }

    [Fact, UT("CancelTournamentAsync", 'A', "", "tournamentId không tồn tại", "404", "Giải đấu không tồn tại.")]
    public async Task CancelTournamentAsync_08() => Is(await S.CancelTournamentAsync((await Owner()).Id, Guid.NewGuid(), "x"), 404);

    [Fact, UT("DeleteTournamentAsync", 'N', "Giải chưa có ai đăng ký, giải thưởng 300.000đ (chỉ hiển thị)", "Chủ sân xóa", "200; ví chủ sân không đổi", "Đã xóa giải đấu.")]
    public async Task DeleteTournamentAsync_01() { var (o, _, _, p) = await Tour(prize: 300_000); Is(await S.DeleteTournamentAsync(o.Id, p), 200, "Đã xóa giải đấu"); Assert.Equal(new[] { 1_000_000m, 0m }, await WalletOf(o.Id)); }

    [Fact, UT("DeleteTournamentAsync", 'A', "Giải đã có người đăng ký", "Chủ sân xóa", "400", "Giải đã có người đăng ký. Hãy hủy giải (hoàn lệ phí cho người chơi) trước khi xóa.")]
    public async Task DeleteTournamentAsync_02() { var (o, _, _, c) = await Tour(); await S.RegisterTournamentAsync((await User()).Id, c, null); Is(await S.DeleteTournamentAsync(o.Id, c), 400, "có người đăng ký"); }

    [Fact, UT("DeleteTournamentAsync", 'A', "Bảng đang thi đấu", "Chủ sân xóa", "400", "Giải đã diễn ra hoặc kết thúc, không thể xóa. Hãy dùng chức năng hủy giải.")]
    public async Task DeleteTournamentAsync_03() { var (o, _, _, c, _, _, _) = await Bracket(); Is(await S.DeleteTournamentAsync(o.Id, c), 400, "đã diễn ra"); }

    [Fact, UT("DeleteTournamentAsync", 'A', "Giải của chủ sân khác", "Xóa", "403", "Bạn không có quyền quản lý giải đấu của cơ sở này.")]
    public async Task DeleteTournamentAsync_04() { var (_, _, _, p) = await Tour(); Is(await S.DeleteTournamentAsync((await Owner()).Id, p), 403); }

    [Fact, UT("DeleteTournamentAsync", 'A', "", "tournamentId không tồn tại", "404", "Giải đấu không tồn tại.")]
    public async Task DeleteTournamentAsync_05() => Is(await S.DeleteTournamentAsync((await Owner()).Id, Guid.NewGuid()), 404);
}

public class TournamentCourtServiceTests(DbFixture fx) : TeamBase(fx)
{
    ITournamentCourtService S => Svc<ITournamentCourtService>();

    async Task<(Account o, Guid tour, Court court, CourtSlot slot)> Setup()
    {
        var (o, f, s, p) = await Tour(); var court = await Court(f, s); var sl = await Slot(court, Hour(48));
        return (o, p, court, sl);
    }

    static DateTime VnDate(CourtSlot s) => VietnamTime.ToVietnam(s.StartTime).Date;

    [Fact, UT("BlockAsync", 'N', "Sân con có 1 ca trống sau 48 giờ", "CourtIds = [sân], DateFrom = ngày của ca", "200; ca chuyển Reserved cho giải", "Đã giữ 1 ca ...")]
    public async Task BlockAsync_01()
    {
        var (o, p, court, sl) = await Setup(); var d = VnDate(sl);
        Is(await S.BlockAsync(o.Id, p, new() { CourtIds = new() { court.Id }, DateFrom = d }), 200);
        await using var db = Db(); Assert.Equal(CourtSlotStatus.Reserved, (await db.CourtSlots.FindAsync(sl.Id))!.Status);
    }

    [Fact, UT("BlockAsync", 'N', "Người chơi tạo giải kèm hợp đồng thuê sân, giải chờ Admin duyệt; cơ sở có 1 ca trống", "Admin (isAdmin = true) giữ ca đã thỏa thuận rồi duyệt giải",
        "200; ca Reserved cho giải; duyệt xong giải APPROVED và vẫn giữ ca")]
    public async Task BlockAsync_adminBeforeApprove()
    {
        var u = await User(); await Verify(u, "APPROVED"); var owner = await Owner(); var f = await Facility(owner); var s = await TeamSport(); var admin = await User("Admin");
        var created = await Tours.CreateTournamentAsync(u.Id, new() { FacilityId = f.Id, CategoryId = s.Id, Name = Uniq("Giải "), StartDate = Now.AddDays(7),
            CategoryType = TournamentCategoryType.SINGLES, MaxParticipants = 4, ContractFileUrl = ContractUrl });
        Is(created, 201); var tour = TournamentIdOf(created);
        var court = await Court(f, s); var sl = await Slot(court, Hour(48));
        Is(await S.BlockAsync(admin.Id, tour, new() { CourtIds = new() { court.Id }, DateFrom = VnDate(sl) }, isAdmin: true), 200);
        await ApproveTournament(tour);
        await using var db = Db();
        var slot = (await db.CourtSlots.FindAsync(sl.Id))!;
        Assert.Equal(CourtSlotStatus.Reserved, slot.Status); Assert.Equal(tour, slot.TournamentId);
        Assert.Equal(TournamentApprovalStatuses.Approved, (await db.Tournaments.FindAsync(tour))!.ApprovalStatus);
    }

    [Fact, UT("CreateBookingAsync (sau BlockAsync)", 'A', "Ca trống vừa được chủ sân giữ cho giải (Reserved)", "Khách đặt đúng ca đó", "400; ca vẫn Reserved và gắn với giải, không tạo đơn", "Ca sân (...) đã có người đặt hoặc đang bảo trì")]
    public async Task BlockAsync_thenBooking()
    {
        var (o, p, court, sl) = await Setup();
        Is(await S.BlockAsync(o.Id, p, new() { CourtIds = new() { court.Id }, DateFrom = VnDate(sl) }), 200);
        var guest = await User(balance: 500_000);
        Is(await Svc<IBookingService>().CreateBookingAsync(guest.Id, new() { CourtSlotId = sl.Id }), 400, "đã có người đặt");
        await using var db = Db(); var slot = (await db.CourtSlots.FindAsync(sl.Id))!;
        Assert.Equal(CourtSlotStatus.Reserved, slot.Status); Assert.Equal(p, slot.TournamentId);
        Assert.False(await db.Bookings.AnyAsync(b => b.CourtSlotId == sl.Id));
        Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(guest.Id));
    }

    [Fact, UT("BlockAsync", 'A', "", "CourtIds rỗng", "400", "Vui lòng chọn ít nhất 1 sân con")]
    public async Task BlockAsync_02() { var (o, p, _, sl) = await Setup(); Is(await S.BlockAsync(o.Id, p, new() { CourtIds = new(), DateFrom = VnDate(sl) }), 400, "ít nhất 1 sân"); }

    [Fact, UT("BlockAsync", 'A', "", "DateFrom = hôm qua", "400", "Không thể giữ sân cho ngày đã qua")]
    public async Task BlockAsync_03() { var (o, p, court, _) = await Setup(); Is(await S.BlockAsync(o.Id, p, new() { CourtIds = new() { court.Id }, DateFrom = VietnamTime.Today.AddDays(-1) }), 400, "đã qua"); }

    [Fact, UT("BlockAsync", 'A', "", "Chỉ có StartTime, thiếu EndTime", "400", "Vui lòng truyền đủ cả StartTime và EndTime")]
    public async Task BlockAsync_04() { var (o, p, court, sl) = await Setup(); Is(await S.BlockAsync(o.Id, p, new() { CourtIds = new() { court.Id }, DateFrom = VnDate(sl), StartTime = TimeSpan.FromHours(8) }), 400, "StartTime và EndTime"); }

    [Fact, UT("BlockAsync", 'A', "", "StartTime 10:00 >= EndTime 09:00", "400", "Khung giờ không hợp lệ ...")]
    public async Task BlockAsync_05() { var (o, p, court, sl) = await Setup(); Is(await S.BlockAsync(o.Id, p, new() { CourtIds = new() { court.Id }, DateFrom = VnDate(sl), StartTime = TimeSpan.FromHours(10), EndTime = TimeSpan.FromHours(9) }), 400, "Khung giờ"); }

    [Fact, UT("BlockAsync", 'A', "", "DateFrom > DateTo", "400", "DateFrom không được lớn hơn DateTo")]
    public async Task BlockAsync_06() { var (o, p, court, sl) = await Setup(); Is(await S.BlockAsync(o.Id, p, new() { CourtIds = new() { court.Id }, DateFrom = VnDate(sl), DateTo = VnDate(sl).AddDays(-1) }), 400, "DateTo"); }

    [Fact, UT("BlockAsync", 'A', "Sân của cơ sở khác", "CourtIds = [sân đó]", "400", "Có sân con không thuộc cơ sở tổ chức giải hoặc đã bị xóa")]
    public async Task BlockAsync_07() { var (o, p, _, sl) = await Setup(); var (_, _, c2, _) = await Venue(); Is(await S.BlockAsync(o.Id, p, new() { CourtIds = new() { c2.Id }, DateFrom = VnDate(sl) }), 400, "không thuộc"); }

    [Fact, UT("BlockAsync", 'A', "Sân con cùng cơ sở nhưng khác môn với giải (vd giải cầu lông, sân bóng đá)", "CourtIds = [sân đó]", "400; không giữ ca nào", "Sân con không cùng môn với giải: ...")]
    public async Task BlockAsync_wrongSport()
    {
        var (o, f, _, p) = await Tour(); var other = await Court(f, await Sport()); var sl = await Slot(other, Hour(48));
        Is(await S.BlockAsync(o.Id, p, new() { CourtIds = new() { other.Id }, DateFrom = VnDate(sl) }), 400, "không cùng môn");
        await using var db = Db();
        Assert.Equal(CourtSlotStatus.Available, (await db.CourtSlots.AsNoTracking().FirstAsync(x => x.Id == sl.Id)).Status);
    }

    [Fact, UT("BlockAsync", 'A', "Giải của chủ sân khác", "Giữ sân", "403", "Bạn không có quyền quản lý sân của giải đấu này")]
    public async Task BlockAsync_08() { var (_, p, court, sl) = await Setup(); Is(await S.BlockAsync((await Owner()).Id, p, new() { CourtIds = new() { court.Id }, DateFrom = VnDate(sl) }), 403); }

    [Fact, UT("BlockAsync", 'A', "Giải đã hủy", "Giữ sân", "400", "Giải đấu đã kết thúc, không thể giữ sân")]
    public async Task BlockAsync_09() { var (o, p, court, sl) = await Setup(); await Tours.CancelTournamentAsync(o.Id, p, "x"); Is(await S.BlockAsync(o.Id, p, new() { CourtIds = new() { court.Id }, DateFrom = VnDate(sl) }), 400); }

    [Fact, UT("BlockAsync", 'B', "Ngày có 1 ca khách đã đặt và 1 ca trống", "Giữ ngày đó", "409; ca đã đặt nằm trong conflicts, không giữ ca nào (ca trống vẫn Available)", "1 ca trong khung giờ đã có khách đặt / giải khác giữ, chưa giữ ca nào ...")]
    public async Task BlockAsync_10()
    {
        var (o, f, s, p) = await Tour(); var court = await Court(f, s); var sl = await Slot(court, Hour(48), status: CourtSlotStatus.Booked);
        var free = await Slot(court, Hour(49));
        var r = await S.BlockAsync(o.Id, p, new() { CourtIds = new() { court.Id }, DateFrom = VnDate(sl) }); Is(r, 409, "chưa giữ ca nào"); Assert.Single(r.Data!.Conflicts);
        await using var db = Db();
        Assert.Equal(CourtSlotStatus.Booked, (await db.CourtSlots.FindAsync(sl.Id))!.Status);
        Assert.Equal(CourtSlotStatus.Available, (await db.CourtSlots.FindAsync(free.Id))!.Status);
    }

    [Fact, UT("BlockAsync", 'A', "", "tournamentId không tồn tại", "404", "Giải đấu không tồn tại")]
    public async Task BlockAsync_11() { var (o, _, court, sl) = await Setup(); Is(await S.BlockAsync(o.Id, Guid.NewGuid(), new() { CourtIds = new() { court.Id }, DateFrom = VnDate(sl) }), 404); }

    [Fact, UT("ReleaseAsync", 'N', "Ca đã giữ cho giải", "CourtIds = [sân], DateFrom = ngày đó", "200; ca trở lại Available")]
    public async Task ReleaseAsync_01()
    {
        var (o, p, court, sl) = await Setup(); var d = VnDate(sl);
        await S.BlockAsync(o.Id, p, new() { CourtIds = new() { court.Id }, DateFrom = d });
        Is(await S.ReleaseAsync(o.Id, p, new() { CourtIds = new() { court.Id }, DateFrom = d }), 200);
        await using var db = Db(); Assert.Equal(CourtSlotStatus.Available, (await db.CourtSlots.FindAsync(sl.Id))!.Status);
    }

    [Fact, UT("ReleaseAsync", 'N', "Ca đã giữ cho giải", "Không truyền ngày / sân (trả toàn bộ)", "200")]
    public async Task ReleaseAsync_02() { var (o, p, court, sl) = await Setup(); await S.BlockAsync(o.Id, p, new() { CourtIds = new() { court.Id }, DateFrom = VnDate(sl) }); Is(await S.ReleaseAsync(o.Id, p, new()), 200); }

    [Fact, UT("ReleaseAsync", 'A', "Giải của chủ sân khác", "Trả sân", "403", "Bạn không có quyền quản lý sân của giải đấu này")]
    public async Task ReleaseAsync_03() { var (_, p, _, _) = await Setup(); Is(await S.ReleaseAsync((await Owner()).Id, p, new()), 403); }

    [Fact, UT("ReleaseAsync", 'A', "", "DateFrom > DateTo", "400", "DateFrom không được lớn hơn DateTo")]
    public async Task ReleaseAsync_04() { var (o, p, _, sl) = await Setup(); Is(await S.ReleaseAsync(o.Id, p, new() { DateFrom = VnDate(sl), DateTo = VnDate(sl).AddDays(-1) }), 400); }

    [Fact, UT("GetScheduleAsync", 'N', "Giải đã giữ 1 ca", "tournamentId", "200 + 1 khối giờ giữ sân", "Success")]
    public async Task GetScheduleAsync_01() { var (o, p, court, sl) = await Setup(); await S.BlockAsync(o.Id, p, new() { CourtIds = new() { court.Id }, DateFrom = VnDate(sl) }); Is(await S.GetScheduleAsync(p), 200, "Success"); }

    [Fact, UT("GetScheduleAsync", 'B', "Giải chưa giữ ca nào", "tournamentId", "200 + rỗng", "Giải chưa xếp sân thi đấu")]
    public async Task GetScheduleAsync_02() { var (_, _, _, p) = await Tour(); Is(await S.GetScheduleAsync(p), 200, "chưa xếp sân"); }

    [Fact, UT("GetScheduleAsync", 'A', "", "tournamentId không tồn tại", "404", "Giải đấu không tồn tại")]
    public async Task GetScheduleAsync_03() => Is(await S.GetScheduleAsync(Guid.NewGuid()), 404);
}

public class AdminTournamentServiceTests(DbFixture fx) : TeamBase(fx)
{
    IAdminTournamentService S => Svc<IAdminTournamentService>();

    [Fact, UT("GetTournamentsAsync", 'N', "Có giải của chủ sân O", "ownerId = O, status = OPEN, isLocked = false", "200 + 1 giải", "Success")]
    public async Task GetTournamentsAsync_01() { var (o, _, _, _) = await Tour(); var r = await S.GetTournamentsAsync(null, "OPEN", null, o.Id, false, 1, 20); Is(r, 200); Assert.Single(r.Data!.Items); }

    [Fact, UT("GetTournamentsAsync", 'A', "", "status = \"DONE\"", "400", "status chỉ nhận: OPEN, IN_PROGRESS, FINISHED, CANCELLED")]
    public async Task GetTournamentsAsync_02() => Is(await S.GetTournamentsAsync(null, "DONE", null, null, null, 1, 20), 400);

    [Fact, UT("GetTournamentsAsync", 'B', "", "keyword không khớp", "200 + rỗng")]
    public async Task GetTournamentsAsync_03() { var r = await S.GetTournamentsAsync(Uniq("zz"), null, null, null, null, 1, 20); Is(r, 200); Assert.Empty(r.Data!.Items); }

    [Fact, UT("GetStatisticsAsync", 'N', "Có giải trong hệ thống", "", "200 + số giải theo trạng thái")]
    public async Task GetStatisticsAsync_01() { await Tour(); Is(await S.GetStatisticsAsync(), 200); }

    [Fact, UT("SetLockAsync", 'N', "Giải đang mở", "locked = true, reason", "200; giải bị khóa")]
    public async Task SetLockAsync_01() { var (_, _, _, p) = await Tour(); var a = await User("Admin"); var r = await S.SetLockAsync(a.Id, p, true, "Nội dung sai"); Is(r, 200); Assert.True(r.Data!.IsLocked); }

    [Fact, UT("SetLockAsync", 'N', "Giải đang bị khóa", "locked = false", "200; mở khóa")]
    public async Task SetLockAsync_02() { var (_, _, _, p) = await Tour(); var a = await User("Admin"); await S.SetLockAsync(a.Id, p, true, "x"); Is(await S.SetLockAsync(a.Id, p, false, null), 200); }

    [Fact, UT("SetLockAsync", 'A', "Giải đã bị khóa", "locked = true", "400", "Giải đã bị khóa")]
    public async Task SetLockAsync_04() { var (_, _, _, p) = await Tour(); var a = await User("Admin"); await S.SetLockAsync(a.Id, p, true, "x"); Is(await S.SetLockAsync(a.Id, p, true, "x"), 400, "đã bị khóa"); }

    [Fact, UT("SetLockAsync", 'A', "", "locked = true, reason rỗng", "400", "Vui lòng nhập lý do khóa giải")]
    public async Task SetLockAsync_05() { var (_, _, _, p) = await Tour(); Is(await S.SetLockAsync((await User("Admin")).Id, p, true, ""), 400, "lý do"); }

    [Fact, UT("SetLockAsync", 'B', "", "reason 501 ký tự", "400", "Lý do tối đa 500 ký tự")]
    public async Task SetLockAsync_06() { var (_, _, _, p) = await Tour(); Is(await S.SetLockAsync((await User("Admin")).Id, p, true, new string('x', 501)), 400, "500"); }

    [Fact, UT("SetLockAsync", 'A', "Giải không bị khóa", "locked = false", "400", "Giải không bị khóa")]
    public async Task SetLockAsync_07() { var (_, _, _, p) = await Tour(); Is(await S.SetLockAsync((await User("Admin")).Id, p, false, null), 400, "không bị khóa"); }

    [Fact, UT("SetLockAsync", 'A', "", "tournamentId không tồn tại", "404", "Giải đấu không tồn tại")]
    public async Task SetLockAsync_08() => Is(await S.SetLockAsync((await User("Admin")).Id, Guid.NewGuid(), true, "x"), 404);

    // ---------------- ReviewRequestAsync
    async Task<Guid> Pending()
    {
        var u = await User(); await Verify(u, "APPROVED"); var o = await Owner(); var f = await Facility(o); var s = await Sport(); var name = Uniq("Giải ");
        var created = await Tours.CreateTournamentAsync(u.Id, new() { FacilityId = f.Id, CategoryId = s.Id, Name = name, StartDate = Now.AddDays(7),
            CategoryType = TournamentCategoryType.SINGLES, MaxParticipants = 4, ContractFileUrl = ContractUrl });
        Is(created, 201);
        return TournamentIdOf(created);
    }

    [Fact, UT("ReviewRequestAsync", 'N', "Yêu cầu tổ chức giải đang chờ duyệt", "approve = true", "200; giải APPROVED", "Đã duyệt yêu cầu tổ chức giải")]
    public async Task ReviewRequestAsync_01()
    {
        var p = await Pending(); var r = await S.ReviewRequestAsync((await User("Admin")).Id, p, true, null); Is(r, 200, "Đã duyệt");
        await using var db = Db(); Assert.Equal(TournamentApprovalStatuses.Approved, (await db.Tournaments.FindAsync(p))!.ApprovalStatus);
    }

    [Fact, UT("ReviewRequestAsync", 'N', "Yêu cầu đang chờ duyệt", "approve = false, reason = \"Thiếu thông tin\"", "200; REJECTED, lưu lý do", "Đã từ chối yêu cầu tổ chức giải")]
    public async Task ReviewRequestAsync_02() { var p = await Pending(); var r = await S.ReviewRequestAsync((await User("Admin")).Id, p, false, "Thiếu thông tin"); Is(r, 200, "từ chối"); Assert.Equal("Thiếu thông tin", r.Data!.ApprovalNote); }

    [Fact, UT("ReviewRequestAsync", 'A', "Yêu cầu đang chờ duyệt", "approve = false, reason rỗng", "400", "Vui lòng nhập lý do từ chối")]
    public async Task ReviewRequestAsync_03() { var p = await Pending(); Is(await S.ReviewRequestAsync((await User("Admin")).Id, p, false, " "), 400, "lý do"); }

    [Fact, UT("ReviewRequestAsync", 'A', "Giải đã được Admin duyệt (APPROVED)", "approve = true lần nữa", "400", "Giải đấu không ở trạng thái chờ duyệt")]
    public async Task ReviewRequestAsync_04() { var (_, _, _, p) = await Tour(); Is(await S.ReviewRequestAsync((await User("Admin")).Id, p, true, null), 400, "chờ duyệt"); }

    [Fact, UT("ReviewRequestAsync", 'A', "", "tournamentId không tồn tại", "404", "Giải đấu không tồn tại")]
    public async Task ReviewRequestAsync_05() => Is(await S.ReviewRequestAsync((await User("Admin")).Id, Guid.NewGuid(), true, null), 404);
}

public class RatingServiceTests(DbFixture fx) : TeamBase(fx)
{
    IRatingService S => Svc<IRatingService>();

    async Task<SportRating?> RatingOf(Guid ownerId, Guid sportId, string type)
    {
        await using var db = Db();
        return await db.SportRatings.AsNoTracking().FirstOrDefaultAsync(r => r.OwnerId == ownerId && r.SportCategoryId == sportId && r.RatingType == type);
    }

    [Fact, UT("ApplyMatchAsync (qua UpdateScoreAndAdvanceAsync)", 'N', "Chung kết đơn, 2 người Elo cá nhân 1000, chưa đánh trận nào", "Người 1 thắng 3-1", "Người 1: 1040, người 2: 960 (K = 40 × 2 cho 5 trận đầu, kỳ vọng 0.5); mỗi người 1 trận")]
    public async Task ApplyMatch_01()
    {
        var (o, _, s, _, m, a, b) = await Bracket();
        Is(await Tours.UpdateScoreAndAdvanceAsync(o.Id, m, new() { ScoreP1 = 3, ScoreP2 = 1 }), 200);
        Assert.Equal(1000, (await RatingOf(a.Id, s.Id, EloRules.Personal))!.Rating);
        await ApplyRatings();
        var ra = await RatingOf(a.Id, s.Id, EloRules.Personal); var rb = await RatingOf(b.Id, s.Id, EloRules.Personal);
        Assert.Equal(1040, ra!.Rating); Assert.Equal(960, rb!.Rating); Assert.Equal(1, ra.RatedMatches);
    }

    [Fact, UT("ApplyMatchAsync (qua UpdateScoreAndAdvanceAsync)", 'B', "Chung kết đơn: người 1 Elo 1000 (tạm tính) gặp người 2 Elo 1400", "Người 1 thắng", "Người 1 được cộng K × 1.5 và bị gắn cờ \"thắng đối thủ hơn 400 Elo\"")]
    public async Task ApplyMatch_upsetFlag()
    {
        var (o, _, s, _, m, a, b) = await Bracket(); await SetElo(b.Id, s.Id, 1400);
        Is(await Tours.UpdateScoreAndAdvanceAsync(o.Id, m, new() { ScoreP1 = 3, ScoreP2 = 0 }), 200);
        await ApplyRatings();
        var ra = await RatingOf(a.Id, s.Id, EloRules.Personal);
        Assert.True(ra!.IsFlagged); Assert.Contains("400", ra.FlagReason); Assert.Equal(1000 + EloRules.Delta(120, EloRules.Expected(1000, 1400)), ra.Rating);
    }

    [Fact, UT("ApplyMatchAsync (qua UpdateScoreAndAdvanceAsync)", 'N', "Bán kết đơn 4 người đã nhập người 1 thắng, chung kết chưa đá", "Sửa tỉ số: người 2 thắng", "Elo lần cũ được hoàn lại: người 2 > 1000, người 1 < 1000, mỗi người vẫn chỉ 1 trận")]
    public async Task ApplyMatch_02()
    {
        var (o, _, s, child) = await Tour(max: 4);
        for (int i = 0; i < 4; i++) Is(await Tours.RegisterTournamentAsync((await User()).Id, child, null), 200);
        Is(await Tours.GenerateBracketAsync(child, o.Id), 200);
        Guid m, p1, p2;
        await using (var db = Db())
        {
            var semi = await db.BracketMatches.Include(x => x.Participant1).Include(x => x.Participant2).FirstAsync(x => x.TournamentId == child && x.MatchIndex == 2);
            m = semi.Id; p1 = semi.Participant1!.UserId!.Value; p2 = semi.Participant2!.UserId!.Value;
        }
        Is(await Tours.UpdateScoreAndAdvanceAsync(o.Id, m, new() { ScoreP1 = 3, ScoreP2 = 1 }), 200);
        await ApplyRatings();
        Is(await Tours.UpdateScoreAndAdvanceAsync(o.Id, m, new() { ScoreP1 = 1, ScoreP2 = 3 }), 200);
        await ApplyRatings();
        var r1 = await RatingOf(p1, s.Id, EloRules.Personal); var r2 = await RatingOf(p2, s.Id, EloRules.Personal);
        Assert.True(r2!.Rating > 1000); Assert.True(r1!.Rating < 1000); Assert.Equal(1, r1.RatedMatches); Assert.Equal(2000, r1.Rating + r2.Rating);
    }

    [Fact, UT("ApplyMatchAsync (qua UpdateScoreAndAdvanceAsync)", 'N', "Chung kết 2 đội 2 người, mọi người Elo cá nhân 1000; không ai check-in (BTC không điểm danh QR)", "Đội 1 thắng", "Fallback: Elo cá nhân cả 2 thành viên đội thắng 1020, đội thua 980 (nửa K)")]
    public async Task ApplyMatch_noCheckInFallback()
    {
        var (o, _, s, child) = await Tour(TournamentCategoryType.PREMADE_TEAMS, max: 2);
        var m1 = await User(); var (c1, t1) = await Team(m1); var m2 = await User(); var (c2, t2) = await Team(m2);
        Is(await Tours.RegisterTournamentAsync(c1.Id, child, t1), 200); Is(await Tours.RegisterTournamentAsync(c2.Id, child, t2), 200);
        Is(await Tours.GenerateBracketAsync(child, o.Id), 200);
        Guid m; Guid winnerTeam; await using (var db = Db()) { var mt = await db.BracketMatches.Include(x => x.Participant1).FirstAsync(x => x.TournamentId == child); m = mt.Id; winnerTeam = mt.Participant1!.TeamId!.Value; }
        var (winCap, winMember, loseCap, loseMember) = winnerTeam == t1 ? (c1, m1, c2, m2) : (c2, m2, c1, m1);
        Is(await Tours.UpdateScoreAndAdvanceAsync(o.Id, m, new() { ScoreP1 = 3, ScoreP2 = 0 }), 200);
        await ApplyRatings();
        foreach (var u in new[] { winCap, winMember }) Assert.Equal(1020, (await RatingOf(u.Id, s.Id, EloRules.Personal))!.Rating);
        foreach (var u in new[] { loseCap, loseMember }) Assert.Equal(980, (await RatingOf(u.Id, s.Id, EloRules.Personal))!.Rating);
    }

    [Fact, UT("ApplyMatchAsync (qua UpdateScoreAndAdvanceAsync)", 'N', "Chung kết 2 đội 2 người, mọi người Elo cá nhân 1000; đội thắng chỉ đội trưởng check-in, đội thua không ai check-in", "Đội 1 thắng", "Elo đội 1040 / 960; đội thắng: chỉ đội trưởng 1020, thành viên giữ 1000; đội thua (0 check-in → fallback cả đội) 980")]
    public async Task ApplyMatch_03()
    {
        var (o, f, s, child) = await Tour(TournamentCategoryType.PREMADE_TEAMS, max: 2);
        var m1 = await User(); var (c1, t1) = await Team(m1); var m2 = await User(); var (c2, t2) = await Team(m2);
        Is(await Tours.RegisterTournamentAsync(c1.Id, child, t1), 200); Is(await Tours.RegisterTournamentAsync(c2.Id, child, t2), 200);
        Is(await Tours.GenerateBracketAsync(child, o.Id), 200);
        // Điểm danh theo trận: trận phải đã xếp ca và trong khung điểm danh
        var sl = await Slot(await Court(f, s), DateTimeOffset.UtcNow.AddMinutes(15), status: CourtSlotStatus.Reserved);
        Guid m; Guid winnerTeam; await using (var db = Db()) { var mt = await db.BracketMatches.Include(x => x.Participant1).FirstAsync(x => x.TournamentId == child); mt.CourtSlotId = sl.Id; await db.SaveChangesAsync(); m = mt.Id; winnerTeam = mt.Participant1!.TeamId!.Value; }
        var (winCap, winMember, loseTeam, loseCap, loseMember) = winnerTeam == t1 ? (c1, m1, t2, c2, m2) : (c2, m2, t1, c1, m1);
        Is(await Tours.CheckInParticipantAsync(o.Id, child, new() { ParticipantId = await Pid(child, winCap.Id) }), 200);
        Is(await Tours.UpdateScoreAndAdvanceAsync(o.Id, m, new() { ScoreP1 = 3, ScoreP2 = 0 }), 200);
        await ApplyRatings();
        Assert.Equal(1040, (await RatingOf(winnerTeam, s.Id, EloRules.Team))!.Rating);
        Assert.Equal(960, (await RatingOf(loseTeam, s.Id, EloRules.Team))!.Rating);
        Assert.Equal(1020, (await RatingOf(winCap.Id, s.Id, EloRules.Personal))!.Rating);
        Assert.Equal(1000, (await RatingOf(winMember.Id, s.Id, EloRules.Personal))!.Rating);
        Assert.Equal(980, (await RatingOf(loseCap.Id, s.Id, EloRules.Personal))!.Rating);
        Assert.Equal(980, (await RatingOf(loseMember.Id, s.Id, EloRules.Personal))!.Rating);
    }

    [Fact, UT("GetMyRatingsAsync", 'N', "Người chơi đã thắng 1 chung kết", "userId", "200 + dòng PERSONAL của môn đó, 1040 = hạng Đồng, Elo tạm tính", "Success")]
    public async Task GetMyRatingsAsync_01()
    {
        var (o, _, s, _, m, a, _) = await Bracket(); await Tours.UpdateScoreAndAdvanceAsync(o.Id, m, new() { ScoreP1 = 3, ScoreP2 = 1 }); await ApplyRatings();
        var r = await S.GetMyRatingsAsync(a.Id); Is(r, 200, "Success");
        var row = Assert.Single(r.Data!, x => x.SportCategoryId == s.Id); Assert.Equal(EloRules.Personal, row.RatingType); Assert.Equal("Đồng", row.Rank); Assert.True(row.IsProvisional);
    }

    [Fact, UT("GetMyRatingsAsync", 'B', "Chưa làm khảo sát toàn diện môn nào", "userId", "200 + rỗng", "Bạn chưa có Elo, hãy làm khảo sát toàn diện của môn bạn chơi")]
    public async Task GetMyRatingsAsync_02() { var r = await S.GetMyRatingsAsync((await User(rated: false)).Id); Is(r, 200, "chưa có Elo"); Assert.Empty(r.Data!); }

    [Fact, UT("GetLeaderboardAsync", 'N', "1 chung kết đơn đã đá", "sportCategoryId, PERSONAL", "200; người thắng đứng đầu")]
    public async Task GetLeaderboardAsync_01()
    {
        var (o, _, s, _, m, a, _) = await Bracket(); await Tours.UpdateScoreAndAdvanceAsync(o.Id, m, new() { ScoreP1 = 3, ScoreP2 = 1 }); await ApplyRatings();
        var r = await S.GetLeaderboardAsync(s.Id, "personal", 1, 20); Is(r, 200);
        Assert.Equal(a.Id, r.Data!.Items.First().OwnerId); Assert.Equal(2, r.Data.TotalItems);
    }

    [Fact, UT("GetLeaderboardAsync", 'A', "", "ratingType = \"MIXED\"", "400", "ratingType chỉ nhận: PERSONAL, TEAM")]
    public async Task GetLeaderboardAsync_02() => Is(await S.GetLeaderboardAsync(Guid.NewGuid(), "MIXED", 1, 20), 400);
}

public class TournamentFormatTests(DbFixture fx) : TeamBase(fx)
{
    ITournamentService S => Tours;

    /// <summary>Bảng đơn n người đã đăng ký (giải ao làng). Trả về (BTC, id bảng)</summary>
    async Task<(Account owner, Guid child)> Registered(int n)
    {
        var (o, _, _, child) = await Tour(max: 16);
        for (int i = 0; i < n; i++) Is(await S.RegisterTournamentAsync((await User()).Id, child, null), 200);
        return (o, child);
    }

    async Task<List<SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments.BracketMatch>> Matches(Guid child)
    {
        await using var db = Db(); return await db.BracketMatches.AsNoTracking().Where(m => m.TournamentId == child).ToListAsync();
    }

    /// <summary>Nhập tỉ số mọi trận đang chờ (đấu thủ 1 thắng 3-1) tới khi không còn trận nào sẵn sàng</summary>
    async Task PlayAll(Account o, Guid child, string stage)
    {
        while (true)
        {
            var next = (await Matches(child)).FirstOrDefault(m => m.Stage == stage && m.Status == "SCHEDULED" && m.Participant1Id != null && m.Participant2Id != null);
            if (next == null) return;
            Is(await S.UpdateScoreAndAdvanceAsync(o.Id, next.Id, new() { ScoreP1 = 3, ScoreP2 = 1 }), 200);
        }
    }

    [Fact, UT("GenerateBracketAsync", 'N', "5 người đăng ký, không chọn thể thức", "format = null", "200; loại trực tiếp khung 8: 7 trận, 3 trận miễn đấu đã có người thắng")]
    public async Task GenerateBracketAsync_byes()
    {
        var (o, c) = await Registered(5);
        Is(await S.GenerateBracketAsync(c, o.Id), 200, "Knockout");
        var ms = await Matches(c);
        Assert.Equal(7, ms.Count); Assert.Equal(3, ms.Count(m => m.Status == "FINISHED" && m.WinnerId != null));
        Assert.Contains(ms, m => m.MatchIndex == 1 && m.RoundName == "Chung kết");
    }

    [Fact, UT("GenerateBracketAsync", 'N', "3 người, loại trực tiếp", "Đá hết các trận", "Giải FINISHED sau chung kết (1 người miễn đấu vòng 1)")]
    public async Task GenerateBracketAsync_byeFinal()
    {
        var (o, c) = await Registered(3);
        Is(await S.GenerateBracketAsync(c, o.Id, false, "KNOCKOUT"), 200);
        await PlayAll(o, c, "KNOCKOUT");
        await using var db = Db(); Assert.Equal(TournamentStatus.FINISHED, (await db.Tournaments.FindAsync(c))!.Status);
    }

    [Fact, UT("GenerateBracketAsync", 'N', "4 người, ROUND_ROBIN", "Đá hết 6 trận vòng tròn", "6 trận GROUP; giải FINISHED; bảng xếp hạng 4 dòng, nhất bảng 3 thắng hoặc theo hiệu số")]
    public async Task GenerateBracketAsync_roundRobin()
    {
        var (o, c) = await Registered(4);
        Is(await S.GenerateBracketAsync(c, o.Id, false, "round_robin"), 200, "RoundRobin");
        Assert.Equal(6, (await Matches(c)).Count(m => m.Stage == "GROUP"));
        await PlayAll(o, c, "GROUP");
        await using (var db = Db()) Assert.Equal(TournamentStatus.FINISHED, (await db.Tournaments.FindAsync(c))!.Status);
        var st = await S.GetStandingsAsync(c); Is(st, 200, "Success");
    }

    [Fact, UT("GenerateBracketAsync", 'N', "6 người, GROUP_KNOCKOUT", "Đá hết vòng bảng", "2 bảng × 3 trận; hết vòng bảng sinh 3 trận loại trực tiếp cho 4 người (nhất + nhì 2 bảng); đá tiếp tới chung kết thì giải FINISHED")]
    public async Task GenerateBracketAsync_groupKnockout()
    {
        var (o, c) = await Registered(6);
        Is(await S.GenerateBracketAsync(c, o.Id, false, "GROUP_KNOCKOUT"), 200);
        Assert.Equal(6, (await Matches(c)).Count(m => m.Stage == "GROUP"));
        await PlayAll(o, c, "GROUP");
        Assert.Equal(3, (await Matches(c)).Count(m => m.Stage == "KNOCKOUT"));
        await PlayAll(o, c, "KNOCKOUT");
        await using var db = Db(); Assert.Equal(TournamentStatus.FINISHED, (await db.Tournaments.FindAsync(c))!.Status);
    }

    [Fact, UT("GenerateBracketAsync", 'A', "2 người", "format = ROUND_ROBIN", "400", "Thể thức vòng tròn cần từ 3 đến 8 đấu thủ / đội.")]
    public async Task GenerateBracketAsync_rrTooFew() { var (o, c) = await Registered(2); Is(await S.GenerateBracketAsync(c, o.Id, false, "ROUND_ROBIN"), 400, "vòng tròn"); }

    [Fact, UT("GenerateBracketAsync", 'A', "4 người", "format = \"SWISS\"", "400", "Thể thức chỉ nhận: KNOCKOUT, ROUND_ROBIN, GROUP_KNOCKOUT.")]
    public async Task GenerateBracketAsync_badFormat() { var (o, c) = await Registered(4); Is(await S.GenerateBracketAsync(c, o.Id, false, "SWISS"), 400, "Thể thức chỉ nhận"); }

    [Fact, UT("UpdateScoreAndAdvanceAsync", 'A', "Vòng bảng đã xong, đã sinh vòng loại trực tiếp", "Sửa tỉ số 1 trận vòng bảng", "400", "Vòng bảng đã kết thúc, không thể sửa tỉ số.")]
    public async Task UpdateScore_groupLocked()
    {
        var (o, c) = await Registered(6);
        Is(await S.GenerateBracketAsync(c, o.Id, false, "GROUP_KNOCKOUT"), 200);
        await PlayAll(o, c, "GROUP");
        var g = (await Matches(c)).First(m => m.Stage == "GROUP");
        Is(await S.UpdateScoreAndAdvanceAsync(o.Id, g.Id, new() { ScoreP1 = 1, ScoreP2 = 3 }), 400, "Vòng bảng đã kết thúc");
    }

    async Task<(Account o, Guid child, SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments.BracketMatch final, SportCategory sport)> Final2()
    {
        var (o, _, sport, child) = await Tour(max: 4);
        for (int i = 0; i < 2; i++) Is(await S.RegisterTournamentAsync((await User()).Id, child, null), 200);
        Is(await S.GenerateBracketAsync(child, o.Id), 200);
        return (o, child, (await Matches(child)).Single(), sport);
    }

    [Fact, UT("UpdateScoreAndAdvanceAsync", 'N', "Chung kết 2 người", "ResultType = WALKOVER, WinnerId = đấu thủ 1, không nhập tỉ số", "200; giải kết thúc; bên bị xử thua bị trừ Elo, bên thắng không được cộng", "... thắng do đối thủ không ra sân")]
    public async Task UpdateScore_walkover()
    {
        var (o, c, m, sport) = await Final2();
        Is(await S.UpdateScoreAndAdvanceAsync(o.Id, m.Id, new() { ResultType = "walkover", WinnerId = m.Participant1Id }), 200, "không ra sân");
        await ApplyRatings();
        await using var db = Db();
        var p1 = await db.TournamentParticipants.FindAsync(m.Participant1Id); var p2 = await db.TournamentParticipants.FindAsync(m.Participant2Id);
        var w = await db.SportRatings.FirstAsync(r => r.OwnerId == p1!.UserId && r.SportCategoryId == sport.Id); Assert.Equal(1000, w.Rating); Assert.Equal(0, w.RatedMatches);
        Assert.True((await db.SportRatings.FirstAsync(r => r.OwnerId == p2!.UserId && r.SportCategoryId == sport.Id)).Rating < 1000);
        Assert.Equal("WALKOVER", (await db.BracketMatches.FindAsync(m.Id))!.ResultType);
    }

    [Fact, UT("UpdateScoreAndAdvanceAsync", 'N', "Chung kết 2 người", "ResultType = RETIRED, WinnerId = đấu thủ 2, tỉ số dở dang 5 - 3", "200; đấu thủ 2 thắng dù đang thua điểm", "... thắng do đối thủ bỏ cuộc")]
    public async Task UpdateScore_retired()
    {
        var (o, _, m, _) = await Final2();
        var r = await S.UpdateScoreAndAdvanceAsync(o.Id, m.Id, new() { ResultType = "RETIRED", WinnerId = m.Participant2Id, ScoreP1 = 5, ScoreP2 = 3 });
        Is(r, 200, "bỏ cuộc");
        await using var db = Db(); Assert.Equal(m.Participant2Id, (await db.BracketMatches.FindAsync(m.Id))!.WinnerId);
    }

    [Fact, UT("UpdateScoreAndAdvanceAsync", 'A', "Chung kết 2 người", "ResultType = WALKOVER, không có WinnerId", "400", "Kết quả không ra sân / bỏ cuộc phải chỉ định đấu thủ thắng ...")]
    public async Task UpdateScore_walkoverNoWinner() { var (o, _, m, _) = await Final2(); Is(await S.UpdateScoreAndAdvanceAsync(o.Id, m.Id, new() { ResultType = "WALKOVER" }), 400, "chỉ định đấu thủ thắng"); }

    [Fact, UT("UpdateScoreAndAdvanceAsync", 'A', "Chung kết 2 người", "ResultType = \"DRAW\"", "400", "Loại kết quả chỉ nhận: NORMAL, WALKOVER, RETIRED.")]
    public async Task UpdateScore_badResultType() { var (o, _, m, _) = await Final2(); Is(await S.UpdateScoreAndAdvanceAsync(o.Id, m.Id, new() { ResultType = "DRAW", ScoreP1 = 1, ScoreP2 = 0 }), 400, "Loại kết quả"); }
}

public class TournamentStaffTests(DbFixture fx) : TeamBase(fx)
{
    ITournamentService S => Tours;
    static AddTournamentStaffRequest Ref(Guid? account = null, string role = "REFEREE") => new() { FullName = "Trọng tài A", Phone = "0912345678", Role = role, AccountId = account };

    [Fact, UT("AddStaffAsync", 'N', "Giải đang mở", "Trọng tài có tài khoản", "201", "Đã thêm nhân sự giải.")]
    public async Task AddStaffAsync_01() { var (o, _, _, p) = await Tour(); Is(await S.AddStaffAsync(o.Id, p, Ref((await User()).Id)), 201, "Đã thêm"); }

    [Fact, UT("AddStaffAsync", 'A', "", "Role = \"COACH\"", "400", "Vai trò chỉ nhận: REFEREE, OTHER.")]
    public async Task AddStaffAsync_02() { var (o, _, _, p) = await Tour(); Is(await S.AddStaffAsync(o.Id, p, Ref(role: "COACH")), 400, "Vai trò"); }

    [Fact, UT("AddStaffAsync", 'A', "Người không phải Ban tổ chức", "Thêm nhân sự", "403")]
    public async Task AddStaffAsync_03() { var (_, _, _, p) = await Tour(); Is(await S.AddStaffAsync((await User()).Id, p, Ref()), 403); }

    [Fact, UT("AddStaffAsync", 'A', "Tài khoản đã có trong danh sách nhân sự", "Thêm lại", "400", "Tài khoản này đã có trong danh sách nhân sự của giải.")]
    public async Task AddStaffAsync_04() { var (o, _, _, p) = await Tour(); var u = await User(); await S.AddStaffAsync(o.Id, p, Ref(u.Id)); Is(await S.AddStaffAsync(o.Id, p, Ref(u.Id)), 400, "đã có"); }

    static AddTournamentStaffRequest ByLogin(string login, string role = "REFEREE") => new() { Role = role, UsernameOrEmail = login };

    async Task<TournamentStaff> StaffOf(Guid root, Guid account) { await using var db = Db(); return await db.TournamentStaffs.SingleAsync(s => s.TournamentId == root && s.AccountId == account && !s.IsDeleted); }

    [Fact, UT("AddStaffAsync", 'N', "Giải đang mở, tài khoản có sẵn", "UsernameOrEmail = username (viết hoa), không nhập họ tên / SĐT", "201; gắn đúng tài khoản, họ tên + SĐT lấy theo tài khoản", "Đã thêm nhân sự giải.")]
    public async Task AddStaffAsync_byUsername()
    {
        var (o, _, _, p) = await Tour(); var u = await User();
        Is(await S.AddStaffAsync(o.Id, p, ByLogin("  " + u.Username.ToUpperInvariant() + " ")), 201, "Đã thêm");
        var s = await StaffOf(p, u.Id);
        Assert.Equal(u.FullName, s.FullName); Assert.Equal(u.Phone, s.Phone); Assert.Equal(TournamentStaffRoles.Referee, s.Role);
    }

    [Fact, UT("AddStaffAsync", 'N', "Giải đang mở, tài khoản có sẵn", "UsernameOrEmail = email", "201; gắn đúng tài khoản; tài khoản được thông báo", "Đã thêm nhân sự giải.")]
    public async Task AddStaffAsync_byEmail()
    {
        var (o, _, _, p) = await Tour(); var u = await User();
        Is(await S.AddStaffAsync(o.Id, p, ByLogin(u.Email, "OTHER")), 201);
        Assert.Equal(TournamentStaffRoles.Other, (await StaffOf(p, u.Id)).Role);
        await using var db = Db();
        Assert.True(await db.NotificationLogs.AnyAsync(n => n.UserId == u.Id && n.Title.Contains("Ban tổ chức giải")));
    }

    [Fact, UT("AddStaffAsync", 'A', "Không có tài khoản nào có username / email này", "UsernameOrEmail = \"khong-ton-tai@ut.vn\"", "404", "Không tìm thấy tài khoản có username / email ...")]
    public async Task AddStaffAsync_unknownLogin()
    {
        var (o, _, _, p) = await Tour();
        Is(await S.AddStaffAsync(o.Id, p, ByLogin(Uniq("khongco") + "@ut.vn")), 404, "Không tìm thấy tài khoản");
        await using var db = Db(); Assert.False(await db.TournamentStaffs.AnyAsync(s => s.TournamentId == p));
    }

    [Fact, UT("AddStaffAsync", 'A', "Tài khoản đã được thêm bằng username", "Thêm lại bằng email của cùng tài khoản", "400", "Tài khoản này đã có trong danh sách nhân sự của giải.")]
    public async Task AddStaffAsync_duplicateByLogin()
    {
        var (o, _, _, p) = await Tour(); var u = await User();
        Is(await S.AddStaffAsync(o.Id, p, ByLogin(u.Username)), 201);
        Is(await S.AddStaffAsync(o.Id, p, ByLogin(u.Email)), 400, "đã có");
    }

    [Fact, UT("GetMyStaffMatchesAsync", 'N', "Người chơi được thêm làm trọng tài bằng username và phân công vào trận", "Lấy trận của tôi, rồi nhập tỉ số",
        "200; có trận được phân công (isAssignedOfficial = true); nhập tỉ số được dù tài khoản chỉ là Player")]
    public async Task GetMyStaffMatches_assignedReferee()
    {
        var (o, _, _, c, m, _, _) = await Bracket(); var referee = await User();
        Is(await S.AddStaffAsync(o.Id, c, ByLogin(referee.Username)), 201);
        Is(await S.SetMatchOfficialsAsync(o.Id, m, new() { StaffIds = new() { (await StaffOf(c, referee.Id)).Id } }), 200);

        var r = await S.GetMyStaffMatchesAsync(referee.Id);
        Is(r, 200);
        var item = Assert.Single((List<StaffMatchResponse>)r.Data!);
        Assert.Equal(m, item.MatchId); Assert.True(item.IsAssignedOfficial); Assert.Equal(c, item.TournamentId); Assert.Equal(TournamentStaffRoles.Referee, item.StaffRole);

        Is(await S.UpdateScoreAndAdvanceAsync(referee.Id, m, new() { ScoreP1 = 3, ScoreP2 = 1 }), 200);
    }

    [Fact, UT("GetMyStaffMatchesAsync", 'B', "Tài khoản không là nhân sự của giải nào / chỉ là nhân sự vai trò OTHER", "Lấy trận của tôi", "200; danh sách rỗng", "Bạn chưa là trọng tài / người nhập điểm của giải nào")]
    public async Task GetMyStaffMatches_notStaff()
    {
        var (o, _, _, c, _, _, _) = await Bracket(); var other = await User();
        Is(await S.AddStaffAsync(o.Id, c, ByLogin(other.Username, "OTHER")), 201);
        foreach (var u in new[] { other, await User() })
        {
            var r = await S.GetMyStaffMatchesAsync(u.Id);
            Is(r, 200, "chưa là trọng tài"); Assert.Empty((List<StaffMatchResponse>)r.Data!);
        }
    }

    [Fact, UT("AddStaffAsync + UpdateScoreAndAdvanceAsync", 'A', "Vai trò SCORER đã gộp vào REFEREE", "Thêm nhân sự Role = SCORER rồi nhập tỉ số", "400 khi thêm; người đó không nhập được tỉ số (403)", "Vai trò chỉ nhận: REFEREE, CHECKIN, OTHER.")]
    public async Task UpdateScore_scorerRoleRemoved()
    {
        var (o, _, _, c, m, _, _) = await Bracket(); var scorer = await User();
        Is(await S.AddStaffAsync(o.Id, c, Ref(scorer.Id, "SCORER")), 400, "REFEREE, CHECKIN, OTHER");
        Is(await S.UpdateScoreAndAdvanceAsync(scorer.Id, m, new() { ScoreP1 = 3, ScoreP2 = 1 }), 403);
    }

    [Fact, UT("UpdateScoreAndAdvanceAsync", 'A', "Nhân sự vai trò OTHER có tài khoản", "Nhập tỉ số chung kết", "403")]
    public async Task UpdateScore_otherStaff()
    {
        var (o, _, _, c, m, _, _) = await Bracket(); var staff = await User();
        Is(await S.AddStaffAsync(o.Id, c, Ref(staff.Id, "OTHER")), 201);
        Is(await S.UpdateScoreAndAdvanceAsync(staff.Id, m, new() { ScoreP1 = 3, ScoreP2 = 1 }), 403);
    }

    [Fact, UT("UpdateScoreAndAdvanceAsync", 'A', "Trọng tài của giải nhưng không được phân công trận chung kết", "Nhập tỉ số chung kết", "403",
        "Chỉ Ban tổ chức, Quản trị viên và trọng tài được phân công trận này mới được ghi điểm.")]
    public async Task UpdateScore_unassignedReferee()
    {
        var (o, _, _, c, m, _, _) = await Bracket(); var referee = await User();
        Is(await S.AddStaffAsync(o.Id, c, Ref(referee.Id)), 201);
        Is(await S.UpdateScoreAndAdvanceAsync(referee.Id, m, new() { ScoreP1 = 3, ScoreP2 = 1 }), 403, "được phân công");
    }

    [Fact, UT("GetBracketAsync + GetMatchDetailAsync", 'N', "Trận chung kết đã phân công 1 trọng tài", "Xem sơ đồ và chi tiết trận (trọng tài / người lạ xem)",
        "200; officials có trọng tài đó; canScore = true với trọng tài, false với người lạ")]
    public async Task Officials_inBracketAndDetail()
    {
        var (o, _, _, c, m, _, _) = await Bracket(); var referee = await User();
        Is(await S.AddStaffAsync(o.Id, c, Ref(referee.Id)), 201);
        var staffId = (await StaffOf(c, referee.Id)).Id;
        Is(await S.SetMatchOfficialsAsync(o.Id, m, new() { StaffIds = new() { staffId } }), 200);

        var bracket = await S.GetBracketAsync(c); Is(bracket, 200);
        var row = ((System.Collections.IEnumerable)bracket.Data!).Cast<object>().Single(x => (Guid)x.GetType().GetProperty("Id")!.GetValue(x)! == m);
        var officials = (List<MatchOfficialResponse>)row.GetType().GetProperty("Officials")!.GetValue(row)!;
        Assert.Equal(staffId, Assert.Single(officials).StaffId);

        var detail = (MatchDetailResponse)(await S.GetMatchDetailAsync(m, referee.Id)).Data!;
        Assert.Equal(referee.Id, Assert.Single(detail.Officials).AccountId); Assert.True(detail.CanScore);
        Assert.False(((MatchDetailResponse)(await S.GetMatchDetailAsync(m, (await User()).Id)).Data!).CanScore);
    }

    [Fact, UT("UpdateScoreAndAdvanceAsync", 'A', "Người chơi không thuộc nhân sự giải", "Nhập tỉ số", "403")]
    public async Task UpdateScore_stranger() { var (_, _, _, _, m, _, _) = await Bracket(); Is(await S.UpdateScoreAndAdvanceAsync((await User()).Id, m, new() { ScoreP1 = 3, ScoreP2 = 1 }), 403); }

    [Fact, UT("AutoScheduleAsync", 'N', "Bảng 4 người đã sinh nhánh (2 trận bán kết), 2 ca sân giữ cho giải, 2 trọng tài", "Xếp lịch tự động", "200; 2 trận có ca, mỗi trận 1 trọng tài", "Đã xếp lịch 2 trận.")]
    public async Task AutoScheduleAsync_01()
    {
        var (o, f, s, c) = await Tour(max: 4);
        for (int i = 0; i < 4; i++) Is(await S.RegisterTournamentAsync((await User()).Id, c, null), 200);
        Is(await S.GenerateBracketAsync(c, o.Id), 200);
        var court = await Court(f, s);
        foreach (var h in new[] { 48, 50 })
        {
            var sl = await Slot(court, Hour(h), status: CourtSlotStatus.Reserved);
            await using var db = Db(); (await db.CourtSlots.FindAsync(sl.Id))!.TournamentId = c; await db.SaveChangesAsync();
        }
        Is(await S.AddStaffAsync(o.Id, c, Ref()), 201); Is(await S.AddStaffAsync(o.Id, c, new() { FullName = "Trọng tài B", Phone = "0912345679", Role = "REFEREE" }), 201);
        Is(await S.AutoScheduleAsync(o.Id, c), 200, "Đã xếp lịch 2 trận");
        await using var db2 = Db();
        var semis = await db2.BracketMatches.Where(m => m.TournamentId == c && m.MatchIndex > 1).ToListAsync();
        Assert.All(semis, m => Assert.NotNull(m.CourtSlotId));
        Assert.Equal(2, await db2.MatchOfficials.CountAsync(x => semis.Select(m => m.Id).Contains(x.BracketMatchId)));
    }

    [Fact, UT("AutoScheduleAsync", 'B', "2 trận bán kết, chỉ 1 ca sân", "Xếp lịch tự động", "200; 1 trận có ca, 1 trận chờ", "... còn 1 trận chưa có ca phù hợp ...")]
    public async Task AutoScheduleAsync_02()
    {
        var (o, f, s, c) = await Tour(max: 4);
        for (int i = 0; i < 4; i++) Is(await S.RegisterTournamentAsync((await User()).Id, c, null), 200);
        Is(await S.GenerateBracketAsync(c, o.Id), 200);
        var sl = await Slot(await Court(f, s), Hour(48), status: CourtSlotStatus.Reserved);
        await using (var db = Db()) { (await db.CourtSlots.FindAsync(sl.Id))!.TournamentId = c; await db.SaveChangesAsync(); }
        Is(await S.AutoScheduleAsync(o.Id, c), 200, "còn 1 trận");
    }

    [Fact, UT("SetMatchOfficialsAsync", 'A', "Nhân sự vai trò OTHER", "Phân công làm trọng tài trận", "400", "Chỉ phân công được trọng tài (vai trò REFEREE) ...")]
    public async Task SetMatchOfficialsAsync_01()
    {
        var (o, _, _, c, m, _, _) = await Bracket();
        Is(await S.AddStaffAsync(o.Id, c, Ref(role: "OTHER")), 201);
        Guid staffId; await using (var db = Db()) staffId = await db.TournamentStaffs.Where(x => x.TournamentId == c).Select(x => x.Id).FirstAsync();
        Is(await S.SetMatchOfficialsAsync(o.Id, m, new() { StaffIds = new() { staffId } }), 400, "REFEREE");
    }
}

public class TournamentJobTests(DbFixture fx) : TeamBase(fx)
{
    ITournamentService S => Tours;

    /// <summary>Bảng đơn phí 50.000đ, 1 người đã đăng ký, hạn đăng ký đã qua</summary>
    async Task<(Account owner, Guid child, Account player)> Short()
    {
        var (o, _, _, c) = await Tour(fee: 50_000); var u = await User(balance: 500_000);
        Is(await S.RegisterTournamentAsync(u.Id, c, null), 200);
        await using var db = Db(); (await db.Tournaments.FindAsync(c))!.RegistrationDeadline = Now.AddMinutes(-1); await db.SaveChangesAsync();
        return (o, c, u);
    }

    [Fact, UT("ProcessDueAsync", 'N', "Bảng hết hạn đăng ký, 1/2 đấu thủ", "Chạy job", "Bảng chờ Ban tổ chức quyết định (hạn 24 giờ), chưa hủy")]
    public async Task ProcessDue_shortfall()
    {
        var (_, c, _) = await Short();
        Assert.True(await S.ProcessDueAsync(Now) >= 1);
        await using var db = Db(); var t = await db.Tournaments.FindAsync(c);
        Assert.NotNull(t!.CloseDecisionDueAt); Assert.Equal(TournamentStatus.OPEN, t.Status);
    }

    [Fact, UT("ProcessDueAsync", 'N', "Bảng thiếu người, đã quá hạn quyết định 24 giờ", "Chạy job", "Bảng tự hủy, người đã đăng ký được hoàn 100% lệ phí")]
    public async Task ProcessDue_autoCancel()
    {
        var (_, c, u) = await Short();
        await S.ProcessDueAsync(Now);
        await using (var db = Db()) { (await db.Tournaments.FindAsync(c))!.CloseDecisionDueAt = Now.AddMinutes(-1); await db.SaveChangesAsync(); }
        await S.ProcessDueAsync(Now);
        await using var db2 = Db(); Assert.Equal(TournamentStatus.CANCELLED, (await db2.Tournaments.FindAsync(c))!.Status);
        Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(u.Id));
    }

    [Fact, UT("DecideRegistrationAsync", 'A', "Bảng thiếu người chờ quyết định, mới 1 đấu thủ", "Decision = CONTINUE", "400", "Cần ít nhất 2 đấu thủ / đội để thi đấu.")]
    public async Task DecideRegistration_continueTooFew() { var (o, c, _) = await Short(); await S.ProcessDueAsync(Now); Is(await S.DecideRegistrationAsync(o.Id, c, new() { Decision = "CONTINUE" }), 400, "ít nhất 2"); }

    [Fact, UT("DecideRegistrationAsync", 'N', "Bảng thiếu người chờ quyết định", "Decision = EXTEND, NewDeadline = 2 ngày sau", "200; nhận đăng ký tiếp", "Đã gia hạn đăng ký tới ...")]
    public async Task DecideRegistration_extend()
    {
        var (o, c, _) = await Short(); await S.ProcessDueAsync(Now);
        Is(await S.DecideRegistrationAsync(o.Id, c, new() { Decision = "EXTEND", NewDeadline = Now.AddDays(2) }), 200, "gia hạn");
        Is(await S.RegisterTournamentAsync((await User(balance: 500_000)).Id, c, null), 200);
    }

    [Fact, UT("DecideRegistrationAsync", 'A', "Bảng chưa hết hạn đăng ký", "Decision = CANCEL", "400", "Bảng đấu không ở trạng thái chờ quyết định ...")]
    public async Task DecideRegistration_notPending() { var (o, _, _, c) = await Tour(); Is(await S.DecideRegistrationAsync(o.Id, c, new() { Decision = "CANCEL" }), 400, "chờ quyết định"); }

    [Fact, UT("ProcessDueAsync", 'N', "Chung kết đã xếp ca bắt đầu 20 phút trước, chỉ đấu thủ 1 đã điểm danh trận", "Chạy job", "Đấu thủ 2 bị xử thua (WALKOVER), trừ 10 Fair Play; giải kết thúc")]
    public async Task ProcessDue_walkover()
    {
        var (o, _, _, c, m, p1, p2) = await ScheduledBracket(startMinutes: -20);
        Is(await S.CheckInParticipantAsync(o.Id, c, new() { ParticipantId = await Pid(c, p1.Id) }), 200);
        Assert.True(await S.ProcessDueAsync(Now) >= 1);
        await using var db2 = Db();
        var match = await db2.BracketMatches.FindAsync(m);
        Assert.Equal("WALKOVER", match!.ResultType); Assert.Equal(TournamentStatus.FINISHED, (await db2.Tournaments.FindAsync(c))!.Status);
        Assert.Equal(90m, (await db2.Accounts.FindAsync(p2.Id))!.FairPlayScore);
    }

    [Fact, UT("ScanQrCodeAsync", 'A', "Vé giải, trận của người này xếp ca sau 3 giờ", "Chủ sân quét vé", "400", "Chưa tới giờ check-in: mở từ 45 phút trước trận (...).")]
    public async Task Scan_tooEarly()
    {
        var (o, f, s, c, m, p1, _) = await Bracket();
        var sl = await Slot(await Court(f, s), Hour(3), status: CourtSlotStatus.Reserved);
        string qr;
        await using (var db = Db())
        {
            (await db.BracketMatches.FindAsync(m))!.CourtSlotId = sl.Id; await db.SaveChangesAsync();
            qr = ((SEP490_SPORTNEXUS_BE.Services.ResponseModel.TournamentQrTicketResponse)(await Svc<ITournamentService>().GetQrTicketAsync(p1.Id, c)).Data!).QrCode!;
        }
        Is(await Svc<ICheckInService>().ScanQrCodeAsync(o.Id, f.Id, qr), 400, "Chưa tới giờ check-in");
    }
}

public class MatchReportTests(DbFixture fx) : TeamBase(fx)
{
    IReportService R => Svc<IReportService>();

    async Task<(Guid match, Account p1, Account p2)> Played()
    {
        var (o, _, _, _, m, p1, p2) = await Bracket();
        Is(await Tours.UpdateScoreAndAdvanceAsync(o.Id, m, new() { ScoreP1 = 3, ScoreP2 = 1 }), 200);
        return (m, p1, p2);
    }

    static CreateReportRequest Req(Guid match) => new() { TargetType = "MATCH", TargetObjectId = match, Reason = "WRONG_MATCH_RESULT", Description = "Nhập ngược tỉ số" };

    [Fact, UT("CreateReportAsync", 'N', "Trận chung kết vừa có kết quả", "Người thua khiếu nại (TargetType = MATCH)", "201", "Gửi đơn báo cáo / khiếu nại thành công.")]
    public async Task CreateReport_match() { var (m, _, p2) = await Played(); Is(await R.CreateReportAsync(p2.Id, Req(m)), 201); }

    [Fact, UT("CreateReportAsync", 'A', "Trận đã có kết quả", "Người không thi đấu trận đó khiếu nại", "403", "Chỉ người thi đấu trận này mới được khiếu nại kết quả.")]
    public async Task CreateReport_matchStranger() { var (m, _, _) = await Played(); Is(await R.CreateReportAsync((await User()).Id, Req(m)), 403, "Chỉ người thi đấu"); }

    [Fact, UT("CreateReportAsync", 'B', "Trận kết thúc 16 phút trước (hạn 15 phút)", "Người thua khiếu nại", "400", "Đã quá hạn khiếu nại kết quả trận (15 phút sau khi trận kết thúc).")]
    public async Task CreateReport_matchLate()
    {
        var (m, _, p2) = await Played();
        await using (var db = Db()) { (await db.BracketMatches.FindAsync(m))!.FinishedAt = DateTimeOffset.UtcNow.AddMinutes(-16); await db.SaveChangesAsync(); }
        Is(await R.CreateReportAsync(p2.Id, Req(m)), 400, "quá hạn");
    }
}
