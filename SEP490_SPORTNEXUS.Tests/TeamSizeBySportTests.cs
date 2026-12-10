using SEP490_SPORTNEXUS_BE.Services.IServices;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Số thành viên tối đa của đội theo môn: môn vợt 2 (đôi), bóng đá 15, bóng rổ 10, môn khác 20</summary>
public class TeamSizeBySportTests(DbFixture fx) : TeamBase(fx)
{
    ITeamService S => Teams;

    [Fact, UT("CreateTeamAsync", 'A', "Môn cầu lông", "Tạo đội kèm 2 người được mời (tổng 3)", "400", "Đội môn này chỉ được tối đa 2 thành viên (bao gồm đội trưởng).")]
    public async Task Badminton_createWithThree_rejected()
    {
        var sport = await Sport(scoring: "BADMINTON"); var cap = await User();
        var r = await S.CreateTeamAsync(cap.Id, new() { Name = Uniq("Đội "), SportCategoryId = sport.Id, MemberAccountIds = new() { (await User()).Id, (await User()).Id } });
        Is(r, 400, "tối đa 2");
    }

    [Fact, UT("InviteMemberAsync / AcceptInvitationAsync", 'A', "Đội cầu lông 1 người", "Mời A (chờ), mời thêm B; A chấp nhận; mời C",
        "201; 400 (đã đủ suất tính cả lời mời chờ); 200; 400 (đã đủ 2 người)")]
    public async Task Badminton_inviteBeyondTwo_rejected()
    {
        var sport = await Sport(scoring: "BADMINTON"); var cap = await User(); var a = await User(); var b = await User(); var c = await User();
        var team = await S.CreateTeamAsync(cap.Id, new() { Name = Uniq("Đội "), SportCategoryId = sport.Id }); Is(team, 201);
        var inv = await S.InviteMemberAsync(cap.Id, team.Data!.Id, new() { AccountId = a.Id }); Is(inv, 201);
        Is(await S.InviteMemberAsync(cap.Id, team.Data.Id, new() { AccountId = b.Id }), 400, "lời mời chờ");
        Is(await S.AcceptInvitationAsync(a.Id, inv.Data!.Id), 200);
        Is(await S.InviteMemberAsync(cap.Id, team.Data.Id, new() { AccountId = c.Id }), 400, "đủ tối đa 2");
    }

    [Fact, UT("CreateTeamAsync", 'B', "Môn bóng đá", "Tạo đội kèm 14 người (tổng 15); tạo đội kèm 15 người (tổng 16)", "201; 400", "Đội môn này chỉ được tối đa 15 thành viên (bao gồm đội trưởng).")]
    public async Task Football_maxFifteen()
    {
        var sport = await Sport(scoring: "FOOTBALL");
        var people = new List<Guid>(); for (int i = 0; i < 15; i++) people.Add((await User()).Id);
        Is(await S.CreateTeamAsync((await User()).Id, new() { Name = Uniq("Đội "), SportCategoryId = sport.Id, MemberAccountIds = people.Take(14).ToList() }), 201);
        Is(await S.CreateTeamAsync((await User()).Id, new() { Name = Uniq("Đội "), SportCategoryId = sport.Id, MemberAccountIds = people }), 400, "tối đa 15");
    }
}
