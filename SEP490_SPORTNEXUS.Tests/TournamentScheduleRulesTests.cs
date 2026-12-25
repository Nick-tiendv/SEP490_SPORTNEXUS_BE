using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.MasterData;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Dữ liệu dùng chung cho các test điều hành giải (xếp lịch, tự điều phối, sự cố, livescore...)</summary>
public abstract class OpsBase(DbFixture fx) : TeamBase(fx)
{
    /// <summary>count ca liền nhau dài minutes phút trên court, giữ cho giải tour</summary>
    protected async Task<List<CourtSlot>> Hold(Court court, Guid tour, DateTimeOffset start, int count, int minutes = 60)
    {
        var slots = new List<CourtSlot>();
        for (int i = 0; i < count; i++) slots.Add(await Slot(court, start.AddMinutes(i * minutes), minutes, status: CourtSlotStatus.Reserved));
        await using var db = Db();
        foreach (var s in slots) (await db.CourtSlots.FindAsync(s.Id))!.TournamentId = tour;
        await db.SaveChangesAsync();
        return slots;
    }

    /// <summary>Giải đơn đã sinh sơ đồ với đúng những người trong players</summary>
    protected async Task<(Account o, Facility f, SportCategory s, Guid tour)> Draw(string? format, params Account[] players)
    {
        var (o, f, s, tour) = await Tour(max: Math.Max(4, players.Length));
        foreach (var p in players) Is(await Tours.RegisterTournamentAsync(p.Id, tour, null), 200);
        Is(await Tours.GenerateBracketAsync(tour, o.Id, format: format), 200);
        return (o, f, s, tour);
    }

    protected async Task<Account[]> Players(int count) { var list = new List<Account>(); for (int i = 0; i < count; i++) list.Add(await User()); return list.ToArray(); }

    protected async Task<List<BracketMatch>> Matches(Guid tour)
    {
        await using var db = Db();
        return await db.BracketMatches.AsNoTracking().Include(m => m.CourtSlot).ThenInclude(s => s!.Court).Include(m => m.Participant1).Include(m => m.Participant2).Include(m => m.Scores)
            .Where(m => m.TournamentId == tour && !m.IsDeleted).OrderBy(m => m.MatchIndex).ToListAsync();
    }
    protected async Task<BracketMatch> Match(Guid id) { await using var db = Db(); return await db.BracketMatches.AsNoTracking().Include(m => m.CourtSlot).Include(m => m.Scores).FirstAsync(m => m.Id == id); }
    protected async Task Edit(Guid match, Action<BracketMatch> change) { await using var db = Db(); change((await db.BracketMatches.FindAsync(match))!); await db.SaveChangesAsync(); }
    protected async Task<bool> Notified(Guid user, string title) { await using var db = Db(); return await db.NotificationLogs.AnyAsync(n => n.UserId == user && n.Title == title); }
    protected static T Prop<T>(object? data, string name) => (T)data!.GetType().GetProperty(name)!.GetValue(data)!;
    protected async Task<Guid> Referee(Account organizer, Guid tour, Account? account = null)
    {
        var a = account ?? await User();
        Is(await Tours.AddStaffAsync(organizer.Id, tour, new() { AccountId = a.Id, Role = "REFEREE" }), 201);
        await using var db = Db();
        return await db.TournamentStaffs.Where(x => x.TournamentId == tour && x.AccountId == a.Id).Select(x => x.Id).FirstAsync();
    }
}

/// <summary>Đợt 2: trùng giờ và giờ nghỉ theo người trên mọi giải, danh sách xung đột, xếp cả vòng sau, sức chứa sân</summary>
public class TournamentScheduleRulesTests(DbFixture fx) : OpsBase(fx)
{
    async Task<List<TournamentConflictResponse>> Conflicts(Guid organizer, Guid tour) => (List<TournamentConflictResponse>)(await Tours.GetScheduleConflictsAsync(organizer, tour)).Data!;

    [Fact, UT("ScheduleMatchTimeAsync", 'A', "Người A đăng ký 2 giải khác nhau, trận giải 1 lúc 8h - 9h", "Đặt trận giải 2 của A lúc 8h30 (sân khác, giải khác)", "400, nêu tên người và giải bị trùng", "Đấu thủ / đội của trận đã có trận khác trong khung ...")]
    public async Task Schedule_samePlayer_otherTournament_rejected()
    {
        var p = await Players(3);
        var (o1, f1, s, t1) = await Draw(null, p[0], p[1]); var (o2, f2, _, t2) = await Draw(null, p[0], p[2]);
        var c1 = await Court(f1, s); var c2 = await Court(f2, s); var h = Hour(48);
        await Hold(c1, t1, h, 2); await Hold(c2, t2, h, 4);
        var m1 = (await Matches(t1))[0].Id; var m2 = (await Matches(t2))[0].Id;
        Is(await Tours.ScheduleMatchTimeAsync(o1.Id, m1, c1.Id, h, h.AddMinutes(60)), 200);
        Is(await Tours.ScheduleMatchTimeAsync(o2.Id, m2, c2.Id, h.AddMinutes(30), h.AddMinutes(90)), 400, p[0].FullName);
        // Cùng khung giờ qua đường phân cả ca cũng bị chặn
        Is(await Tours.AssignMatchCourtAsync(o2.Id, m2, (await Hold(await Court(f2, s), t2, h, 1))[0].Id), 400, "đã có trận khác");
        Assert.Null((await Match(m2)).CourtSlotId);
        // Hết trùng nhưng nghỉ 5 phút: xếp được, có cảnh báo
        var r = await Tours.ScheduleMatchTimeAsync(o2.Id, m2, c2.Id, h.AddMinutes(65), h.AddMinutes(120));
        Is(r, 200, "chỉ nghỉ 5 phút");
        Assert.Single(Prop<List<string>>(r.Data, "warnings"));
        var c = Assert.Single(await Conflicts(o2.Id, t2));
        Assert.Equal(("SHORT_REST", "WARNING", (Guid?)m1), (c.Type, c.Severity, c.RelatedMatchId));
    }

    [Fact, UT("ScheduleMatchTimeAsync", 'A', "A là thành viên đội ở giải đồng đội và cũng đánh đơn ở giải khác", "Xếp 2 trận cùng giờ", "400")]
    public async Task Schedule_teamMember_alsoPlaysSingles_rejected()
    {
        var a = await User(); var other = await User();
        var (cap1, team1) = await Team(a); var (cap2, team2) = await Team(await User());
        var (o, f, s, doubles) = await Tour(TournamentCategoryType.PREMADE_TEAMS);
        Is(await Tours.RegisterTournamentAsync(cap1.Id, doubles, team1), 200); Is(await Tours.RegisterTournamentAsync(cap2.Id, doubles, team2), 200);
        Is(await Tours.GenerateBracketAsync(doubles, o.Id), 200);
        var (o2, f2, _, singles) = await Draw(null, a, other);
        var c1 = await Court(f, s); var c2 = await Court(f2, s); var h = Hour(48);
        await Hold(c1, doubles, h, 1); await Hold(c2, singles, h, 1);
        Is(await Tours.ScheduleMatchTimeAsync(o.Id, (await Matches(doubles))[0].Id, c1.Id, h, h.AddMinutes(60)), 200);
        Is(await Tours.ScheduleMatchTimeAsync(o2.Id, (await Matches(singles))[0].Id, c2.Id, h, h.AddMinutes(60)), 400, a.FullName);
    }

    [Fact, UT("AutoScheduleAsync", 'N', "A có trận 8h - 8h30 ở giải khác; giải này giữ sân từ 8h", "matchMinutes = 30, minRestMinutes = 15", "200; trận của A bắt đầu 8h45 (sau trận kia + 15 phút nghỉ)")]
    public async Task AutoSchedule_waitsForOtherTournament()
    {
        var p = await Players(3);
        var (o1, f1, s, t1) = await Draw(null, p[0], p[1]); var (o2, f2, _, t2) = await Draw(null, p[0], p[2]);
        var c1 = await Court(f1, s); var c2 = await Court(f2, s); var h = Hour(48);
        await Hold(c1, t1, h, 1); await Hold(c2, t2, h, 3);
        Is(await Tours.ScheduleMatchTimeAsync(o1.Id, (await Matches(t1))[0].Id, c1.Id, h, h.AddMinutes(30)), 200);
        Is(await Tours.AutoScheduleAsync(o2.Id, t2, false, 30, minRestMinutes: 15), 200, "Đã xếp lịch 1 trận");
        Assert.Equal(h.AddMinutes(45), (await Matches(t2))[0].StartTime);
        Is(await Tours.AutoScheduleAsync(o2.Id, t2, false, 30, minRestMinutes: 500), 400, "minRestMinutes");
    }

    [Fact, UT("ScheduleMatchTimeAsync", 'N', "2 giải ở 2 cơ sở cách nhau khoảng 11 km (tốc độ 25 km/h)", "2 trận của A cách nhau 30 phút", "200 kèm cảnh báo: cần 20 phút nghỉ + thời gian di chuyển")]
    public async Task Schedule_travelBetweenFacilities_warns()
    {
        var p = await Players(3);
        var (o1, f1, s, t1) = await Draw(null, p[0], p[1]); var (o2, f2, _, t2) = await Draw(null, p[0], p[2]);
        await using (var db = Db()) { (await db.Facilities.FindAsync(f2.Id))!.Location = new NetTopologySuite.Geometries.Point(105.85, 21.13) { SRID = 4326 }; await db.SaveChangesAsync(); }
        var c1 = await Court(f1, s); var c2 = await Court(f2, s); var h = Hour(48);
        await Hold(c1, t1, h, 1); await Hold(c2, t2, h, 4);
        Is(await Tours.ScheduleMatchTimeAsync(o1.Id, (await Matches(t1))[0].Id, c1.Id, h, h.AddMinutes(30)), 200);
        // 0,1 độ vĩ ≈ 11,1 km × 1,3 / 25 km/h ≈ 35 phút, cộng 20 phút nghỉ = 55 phút
        var r = await Tours.ScheduleMatchTimeAsync(o2.Id, (await Matches(t2))[0].Id, c2.Id, h.AddMinutes(60), h.AddMinutes(90));
        Is(r, 200, "cần tối thiểu 55 phút");
        Is(await Tours.ScheduleMatchTimeAsync(o2.Id, (await Matches(t2))[0].Id, c2.Id, h.AddMinutes(85), h.AddMinutes(115)), 200);
        Assert.Empty(await Conflicts(o2.Id, t2));
    }

    [Fact, UT("AutoScheduleAsync", 'N', "Loại trực tiếp 4 người, giữ 1 sân 4 giờ", "matchMinutes = 30, includeLaterRounds = true", "200; chung kết có giờ dự kiến sau khi cả 2 bán kết xong + 20 phút nghỉ; không có xung đột")]
    public async Task AutoSchedule_laterRounds()
    {
        var (o, f, s, t) = await Draw(null, await Players(4)); var c = await Court(f, s); var h = Hour(48);
        await Hold(c, t, h, 4);
        var r = await Tours.AutoScheduleAsync(o.Id, t, false, 30, includeLaterRounds: true);
        Is(r, 200, "Đã xếp lịch 3 trận"); Assert.Equal(1, Prop<int>(r.Data, "tentative"));
        var final = (await Matches(t)).Single(m => m.MatchIndex == 1);
        Assert.Equal((h.AddMinutes(80), "PENDING"), (final.StartTime!.Value, final.Status));
        Assert.Empty(await Conflicts(o.Id, t));
        // Kéo chung kết lên trước bán kết: báo lỗi thứ tự vòng
        await Edit(final.Id, m => { m.StartTime = h.AddMinutes(40); m.EndTime = h.AddMinutes(70); });
        var types = (await Conflicts(o.Id, t)).Select(x => x.Type).ToList();
        Assert.Contains("ROUND_ORDER", types); Assert.Contains("COURT_OVERLAP", types);
    }

    [Fact, UT("GetScheduleConflictsAsync", 'N', "Trận đã xếp trên sân, sau đó sân bị đặt bảo trì", "Gọi danh sách xung đột", "200; COURT_NOT_HELD mức ERROR; người ngoài 403, giải không tồn tại 404")]
    public async Task Conflicts_courtLost_andPermissions()
    {
        var (o, f, s, t) = await Draw(null, await Players(2)); var c = await Court(f, s); var h = Hour(48);
        await Hold(c, t, h, 1);
        Is(await Tours.AutoScheduleAsync(o.Id, t, false, 30), 200);
        Assert.Empty(await Conflicts(o.Id, t));
        await using (var db = Db()) { (await db.Courts.FindAsync(c.Id))!.Status = CourtStatuses.Maintenance; await db.SaveChangesAsync(); }
        var x = Assert.Single(await Conflicts(o.Id, t));
        Assert.Equal(("COURT_NOT_HELD", "ERROR"), (x.Type, x.Severity));
        Is(await Tours.GetScheduleConflictsAsync((await User()).Id, t), 403); Is(await Tours.GetScheduleConflictsAsync(o.Id, Guid.NewGuid()), 404);
        Is(await Tours.GetScheduleConflictsAsync((await User("Admin")).Id, t, true), 200);
    }

    [Fact, UT("SetMatchOfficialsAsync / AutoScheduleAsync", 'A', "Trọng tài R cùng đội (thật) với 1 đấu thủ của trận", "Phân công R; rồi xếp lịch tự động khi có thêm trọng tài khác", "400; xếp tự động chọn người không dính xung đột lợi ích")]
    public async Task Referee_conflictOfInterest()
    {
        var a = await User(); var b = await User(); var mate = await User();
        var (_, _) = await Team(a, mate);
        var (o, f, s, t) = await Draw(null, a, b); var c = await Court(f, s);
        await Hold(c, t, Hour(48), 1);
        var biased = await Referee(o, t, mate); var m = (await Matches(t))[0].Id;
        Is(await Tours.SetMatchOfficialsAsync(o.Id, m, new() { StaffIds = new() { biased } }), 400, "cùng đội");
        var neutral = await Referee(o, t);
        Is(await Tours.AutoScheduleAsync(o.Id, t, false, 30), 200);
        await using var db = Db();
        Assert.Equal(neutral, (await db.MatchOfficials.SingleAsync(x => x.BracketMatchId == m)).TournamentStaffId);
    }

    [Fact, UT("AutoScheduleAsync", 'N', "Vòng tròn 4 người (6 trận), 2 sân, 3 trọng tài", "Xếp lịch tự động", "200; mỗi trọng tài bắt đúng 2 trận")]
    public async Task Referee_balanced()
    {
        var (o, f, s, t) = await Draw("ROUND_ROBIN", await Players(4));
        for (int i = 0; i < 2; i++) await Hold(await Court(f, s), t, Hour(48), 5);
        for (int i = 0; i < 3; i++) await Referee(o, t);
        Is(await Tours.AutoScheduleAsync(o.Id, t, false, 30), 200, "Đã xếp lịch 6 trận");
        await using var db = Db();
        var counts = await db.MatchOfficials.Where(x => x.BracketMatch.TournamentId == t).GroupBy(x => x.TournamentStaffId).Select(g => g.Count()).ToListAsync();
        Assert.Equal(new[] { 2, 2, 2 }, counts);
        Assert.Empty(await Conflicts(o.Id, t));
    }

    [Fact, UT("EstimateCapacity", 'N', "", "32 người, 30 phút / trận, đang giữ 12 giờ, loại trực tiếp", "31 trận = 15,5 giờ, thiếu 3,5 giờ; 1 người / thể thức lạ / thiếu phút trận: 400")]
    public void Capacity_example()
    {
        var c = (TournamentCapacityResponse)Tours.EstimateCapacity(32, 30, 720, "KNOCKOUT").Data!;
        Assert.Equal((31, 930, 210, false), (c.MatchCount, c.RequiredMinutes, c.MissingMinutes, c.Enough));
        Assert.Contains("15,5 giờ", c.Message); Assert.Contains("thiếu 3,5 giờ", c.Message);
        Is(Tours.EstimateCapacity(1, 30, 0), 400); Is(Tours.EstimateCapacity(8, null, 0), 400); Is(Tours.EstimateCapacity(8, 30, 0, "ABC"), 400);
    }

    [Theory, UT("GetCapacityAsync", 'N', "Giải thật n người đã sinh vòng bảng rồi đá hết vòng bảng", "Đếm số trận trong DB", "Bằng đúng số trận công thức tính ra")]
    [InlineData(6)]
    [InlineData(9)]
    public async Task Capacity_matchesRealBracket(int n)
    {
        var (o, _, _, t) = await Draw("GROUP_KNOCKOUT", await Players(n));
        foreach (var m in await Matches(t)) Is(await Tours.UpdateScoreAndAdvanceAsync(o.Id, m.Id, new() { ScoreP1 = 3, ScoreP2 = 1 }), 200);
        Assert.Equal(TournamentCapacity.GroupKnockoutMatches(n), (await Matches(t)).Count);
    }

    [Fact, UT("GetCapacityAsync", 'N', "Giải 4 suất đang mở đăng ký, giữ 1 giờ sân", "matchMinutes = 30", "200; cần 3 trận = 90 phút, thiếu 30 phút; người ngoài 403")]
    public async Task Capacity_ofTournament()
    {
        var (o, f, s, t) = await Tour(max: 4); await Hold(await Court(f, s), t, Hour(24 * 7), 1);
        var c = (TournamentCapacityResponse)(await Tours.GetCapacityAsync(o.Id, t, null, 30, "KNOCKOUT")).Data!;
        Assert.Equal((4, 3, 60, 30), (c.Competitors, c.MatchCount, c.HeldMinutes, c.MissingMinutes));
        Is(await Tours.GetCapacityAsync((await User()).Id, t, null, 30), 403);
    }
}
