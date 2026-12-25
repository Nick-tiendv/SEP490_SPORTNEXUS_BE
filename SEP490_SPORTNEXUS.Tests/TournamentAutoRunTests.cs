using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Đợt 3: tự điều phối sân (Auto-Run)</summary>
public class TournamentAutoRunTests(DbFixture fx) : OpsBase(fx)
{
    async Task<AutoRunBoardResponse> Board(Guid organizer, Guid tour) => (AutoRunBoardResponse)(await Tours.GetAutoRunBoardAsync(organizer, tour)).Data!;
    Task<int> Job(double afterMinutes = 0) => Tours.ProcessAutoRunAsync(DateTimeOffset.UtcNow.AddMinutes(afterMinutes));
    bool Published(Guid tour, string name, Guid match) => Fx.Fakes.Live.Events.Any(e => e.Tournament == tour && e.Event == name && Prop<Guid>(e.Payload, "matchId") == match);

    /// <summary>Giải đang đá, courts sân đã giữ từ 30 phút trước trong 5 giờ, bật Auto-Run với trận 30 phút</summary>
    async Task<(Account o, Guid tour, List<Court> courts)> Running(string mode, int courts, string? format, params Account[] players)
    {
        var (o, f, s, t) = await Draw(format, players);
        var list = new List<Court>();
        for (int i = 0; i < courts; i++) { var c = await Court(f, s); await Hold(c, t, Min(-30), 5); list.Add(c); }
        Is(await Tours.SetAutoRunAsync(o.Id, t, mode, 30), 200);
        return (o, t, list);
    }
    Task Finish(Guid organizer, Guid match) => Task.Run(async () => Is(await Tours.UpdateScoreAndAdvanceAsync(organizer, match, new() { ScoreP1 = 3, ScoreP2 = 1 }), 200));

    [Fact, UT("ProcessAutoRunAsync", 'N', "AUTO, loại trực tiếp 4 người, 2 sân trống", "Chạy job; chạy lại lần nữa", "2 bán kết được gọi ra 2 sân, bắt đầu sau 10 phút, dài 30 phút; 2 bên nhận thông báo, có sự kiện matchCalled; lần 2 không gọi gì thêm")]
    public async Task Auto_callsBothSemis()
    {
        var (o, t, courts) = await Running("AUTO", 2, null, await Players(4));
        await Job();
        var semis = (await Matches(t)).Where(m => m.MatchIndex > 1).ToList();
        Assert.All(semis, m => { Assert.NotNull(m.CalledAt); Assert.Equal(30, (m.EndTime - m.StartTime)!.Value.TotalMinutes); Assert.InRange((m.StartTime!.Value - DateTimeOffset.UtcNow).TotalMinutes, 9, 11.1); });
        Assert.Equal(2, semis.Select(m => m.CourtSlot!.CourtId).Distinct().Count());
        Assert.True(await Notified(semis[0].Participant1!.UserId!.Value, "Mời ra sân thi đấu"));
        Assert.True(Published(t, TournamentLiveEvents.MatchCalled, semis[0].Id));
        await Job();
        Assert.Equal(semis.Select(m => m.StartTime), (await Matches(t)).Where(m => m.MatchIndex > 1).Select(m => m.StartTime));
        var b = await Board(o.Id, t);
        Assert.All(b.Courts, c => Assert.Equal("BUSY", c.State)); Assert.Empty(b.Queue); Assert.Equal(3, b.RemainingMatches); Assert.Equal(0, b.UnplacedMatches);
    }

    [Fact, UT("GetMyStaffMatchesAsync", 'N', "AUTO, 1 sân, trọng tài được phân công 2 bán kết", "Xem trận tôi làm nhân sự trước khi gọi, sau khi gọi, sau khi bắt đầu, sau khi có kết quả",
        "liveState: READY → CALLED → IN_PLAY → null, chung kết chưa đủ 2 bên null; thông báo gọi trận của đấu thủ và trọng tài có matchId")]
    public async Task StaffMatches_liveState()
    {
        var (o, t, _) = await Running("AUTO", 1, null, await Players(4)); var a = await User(); var referee = await Referee(o, t, a);
        foreach (var x in (await Matches(t)).Where(x => x.MatchIndex > 1)) Is(await Tours.SetMatchOfficialsAsync(o.Id, x.Id, new() { StaffIds = new() { referee } }), 200);
        async Task<Dictionary<Guid, string?>> States() => ((List<StaffMatchResponse>)(await Tours.GetMyStaffMatchesAsync(a.Id)).Data!).ToDictionary(x => x.MatchId, x => x.LiveState);
        Assert.Equal(new[] { null, "READY", "READY" }, (await States()).Values.OrderBy(x => x));

        await Job();
        var m = (await Matches(t)).Single(x => x.CalledAt != null); Assert.Equal("CALLED", (await States())[m.Id]);
        await using (var db = Db())
            foreach (var (user, title) in new[] { (m.Participant1!.UserId!.Value, "Mời ra sân thi đấu"), (a.Id, "Trận bạn bắt chính sắp bắt đầu") })
                Assert.Equal(m.Id, (await db.NotificationLogs.SingleAsync(n => n.UserId == user && n.Title == title)).MatchId);
        Is(await Tours.StartMatchAsync(a.Id, m.Id), 200); Assert.Equal("IN_PLAY", (await States())[m.Id]);
        await Finish(o.Id, m.Id); Assert.Null((await States())[m.Id]);
    }

    [Fact, UT("ProcessAutoRunAsync", 'N', "2 bán kết vừa xong", "Chạy job ngay; chạy lại sau 25 phút", "Lần 1 chưa gọi chung kết vì đấu thủ chưa nghỉ đủ 20 phút; lần 2 gọi chung kết")]
    public async Task Auto_waitsForRest_thenFinal()
    {
        var (o, t, _) = await Running("AUTO", 2, null, await Players(4));
        await Job();
        foreach (var m in (await Matches(t)).Where(m => m.MatchIndex > 1)) { await Finish(o.Id, m.Id); Assert.True(Published(t, TournamentLiveEvents.CourtFreed, m.Id)); }
        await Job();
        var final = (await Matches(t)).Single(m => m.MatchIndex == 1);
        Assert.Equal(("SCHEDULED", (DateTimeOffset?)null), (final.Status, final.CalledAt));
        var item = Assert.Single((await Board(o.Id, t)).Queue);
        Assert.False(item.Ready); Assert.Contains("cần tối thiểu 20 phút", item.Reason); Assert.InRange((item.ReadyAt!.Value - DateTimeOffset.UtcNow).TotalMinutes, 19, 20.1);
        await Job(25);
        Assert.NotNull((await Match(final.Id)).CalledAt);
    }

    [Fact, UT("ProcessAutoRunAsync", 'N', "Vòng tròn 3 người, 2 sân trống", "Chạy job", "Chỉ gọi 1 trận vì 2 trận còn lại đều có người đang đá; sân còn lại FREE, hàng chờ nói rõ lý do")]
    public async Task Auto_neverCallsBusyPlayer()
    {
        var (o, t, _) = await Running("AUTO", 2, "ROUND_ROBIN", await Players(3));
        await Job(); await Job();
        Assert.Single((await Matches(t)).Where(m => m.CalledAt != null));
        var b = await Board(o.Id, t);
        Assert.Equal(new[] { "BUSY", "FREE" }, b.Courts.Select(c => c.State).OrderBy(x => x));
        Assert.Equal(2, b.Queue.Count); Assert.All(b.Queue, q => { Assert.False(q.Ready); Assert.Contains("đang có trận", q.Reason); Assert.NotNull(q.PredictedStart); });
    }

    [Fact, UT("CallMatchAsync", 'N', "MANUAL, 1 sân, 3 trận dự kiến nối nhau; Ban tổ chức gọi trận thứ 3 trước", "Gọi trận 3 vào sân", "200; trận 1, 2 lùi ra sau trận 3 theo đúng thứ tự, giữ lại giờ dự kiến ban đầu; gọi tiếp trận khác vào sân đang bận: 400")]
    public async Task Call_shiftsQueueOnCourt()
    {
        var (o, f, s, t) = await Draw("ROUND_ROBIN", await Players(4)); var c = await Court(f, s); await Hold(c, t, Min(-30), 6);
        Is(await Tours.AutoScheduleAsync(o.Id, t, false, 30, Min(15), minRestMinutes: 0), 200);
        Is(await Tours.SetAutoRunAsync(o.Id, t, "MANUAL", 30), 200);
        var before = (await Matches(t)).OrderBy(m => m.StartTime).ToList();
        Is(await Tours.CallMatchAsync(o.Id, before[2].Id, c.Id), 200, c.Name);
        var after = (await Matches(t)).ToDictionary(m => m.Id);
        var called = after[before[2].Id];
        Assert.Equal(before[2].StartTime, called.PlannedStartTime);
        Assert.Equal(called.EndTime, after[before[0].Id].StartTime); Assert.Equal(before[0].StartTime, after[before[0].Id].PlannedStartTime);
        Assert.Equal(after[before[0].Id].EndTime, after[before[1].Id].StartTime);
        Assert.True(after.Values.All(a => after.Values.All(b => a.Id == b.Id || a.EndTime <= b.StartTime || b.EndTime <= a.StartTime)));
        Is(await Tours.CallMatchAsync(o.Id, before[0].Id, c.Id), 400, "đang có trận");
        Is(await Tours.CallMatchAsync(o.Id, before[2].Id), 400, "đã được gọi");
        await Job();
        Assert.Single((await Matches(t)).Where(m => m.CalledAt != null));
    }

    [Fact, UT("ProcessAutoRunAsync", 'N', "SUGGEST, 1 sân trống, 2 trận chờ", "Chạy job 2 lần; Ban tổ chức bấm gọi trận được đề xuất", "Đề xuất đúng 1 trận, báo Ban tổ chức, không tự gọi; gọi xong bỏ đề xuất")]
    public async Task Suggest_thenApprove()
    {
        var (o, t, courts) = await Running("SUGGEST", 1, null, await Players(4));
        await Job(); await Job();
        var m = Assert.Single((await Matches(t)).Where(x => x.SuggestedCourtId != null));
        Assert.Equal(courts[0].Id, m.SuggestedCourtId); Assert.Null(m.CalledAt);
        Assert.True(await Notified(o.Id, "Đề xuất gọi trận"));
        Assert.Single(Fx.Fakes.Live.Events.Where(e => e.Tournament == t && e.Event == TournamentLiveEvents.MatchSuggested));
        Assert.Equal(m.Id, Assert.Single((await Board(o.Id, t)).Courts).SuggestedMatchId);
        Is(await Tours.CallMatchAsync(o.Id, m.Id), 200);
        var called = await Match(m.Id);
        Assert.NotNull(called.CalledAt); Assert.Null(called.SuggestedCourtId);
    }

    [Fact, UT("UncallMatchAsync", 'N', "AUTO, 1 sân, trận A vừa được gọi", "Thu hồi trận A rồi chạy job", "200; trận A về hàng chờ, job gọi trận B; hết 15 phút tạm hoãn A gọi lại được")]
    public async Task Uncall_holdsMatch()
    {
        var (o, t, _) = await Running("AUTO", 1, null, await Players(4));
        await Job();
        var a = Assert.Single((await Matches(t)).Where(m => m.CalledAt != null));
        Is(await Tours.UncallMatchAsync(o.Id, a.Id), 200); Is(await Tours.UncallMatchAsync(o.Id, a.Id), 400, "chưa được gọi");
        Assert.True(await Notified(a.Participant1!.UserId!.Value, "Trận đấu tạm hoãn"));
        await Job();
        var b = Assert.Single((await Matches(t)).Where(m => m.CalledAt != null));
        Assert.NotEqual(a.Id, b.Id);
        await Finish(o.Id, b.Id); await Job(16);
        Assert.NotNull((await Match(a.Id)).CalledAt);
    }

    [Fact, UT("ProcessAutoRunAsync / CallMatchAsync", 'N', "AUTO, trận dự kiến 3 giờ nữa, cho gọi sớm tối đa 30 phút", "Chạy job; rồi Ban tổ chức tự gọi", "Job không gọi, lý do chưa tới giờ; gọi tay được kèm lưu ý")]
    public async Task Auto_respectsEarlyLimit()
    {
        var (o, f, s, t) = await Draw(null, await Players(2)); var c = await Court(f, s); await Hold(c, t, Min(-30), 6);
        var m = (await Matches(t))[0].Id;
        Is(await Tours.ScheduleMatchTimeAsync(o.Id, m, c.Id, Min(180), Min(210)), 200);
        Is(await Tours.SetAutoRunAsync(o.Id, t, "AUTO", 30), 200);
        await Job();
        Assert.Null((await Match(m)).CalledAt);
        Assert.Contains("Chưa tới giờ", Assert.Single((await Board(o.Id, t)).Queue).Reason);
        Is(await Tours.CallMatchAsync(o.Id, m), 200, "Lưu ý");
    }

    [Fact, UT("ProcessAutoRunAsync / CallMatchAsync", 'A', "A có trận ở giải khác trong 20 phút nữa", "Job và gọi tay trận của A ở giải này", "Job không gọi; gọi tay 400 nêu trận bị trùng")]
    public async Task Call_blockedByOtherTournament()
    {
        var p = await Players(3);
        var (o2, f2, s, t2) = await Draw(null, p[0], p[2]); var c2 = await Court(f2, s); await Hold(c2, t2, Min(-30), 4);
        Is(await Tours.ScheduleMatchTimeAsync(o2.Id, (await Matches(t2))[0].Id, c2.Id, Min(20), Min(50)), 200);
        var (o, t, _) = await Running("AUTO", 1, null, p[0], p[1]);
        await Job();
        var m = (await Matches(t))[0];
        Assert.Null(m.CalledAt);
        Is(await Tours.CallMatchAsync(o.Id, m.Id), 400, p[0].FullName);
    }

    [Fact, UT("SetAutoRunAsync", 'A', "", "Chế độ lạ; thiếu matchMinutes; người ngoài; gọi trận khi chưa bật", "400, 400, 403, 400")]
    public async Task Settings_validation()
    {
        var (o, _, _, t) = await Draw(null, await Players(2)); var m = (await Matches(t))[0].Id;
        Is(await Tours.CallMatchAsync(o.Id, m), 400, "bật điều phối");
        Is(await Tours.SetAutoRunAsync(o.Id, t, "FAST", 30), 400); Is(await Tours.SetAutoRunAsync(o.Id, t, "AUTO", null), 400, "matchMinutes"); Is(await Tours.SetAutoRunAsync(o.Id, t, "AUTO", 2), 400);
        Is(await Tours.SetAutoRunAsync((await User()).Id, t, "AUTO", 30), 403);
        Is(await Tours.GetAutoRunBoardAsync((await User()).Id, t), 403);
        Is(await Tours.SetAutoRunAsync(o.Id, t, "auto", 30), 200); Is(await Tours.CallMatchAsync(o.Id, m), 400, "Không còn sân trống");
        Is(await Tours.CallMatchAsync((await User()).Id, m), 403);
        Is(await Tours.SetAutoRunAsync(o.Id, t, "OFF", null), 200);
        Assert.Equal("OFF", (await Board(o.Id, t)).Mode);
    }

    [Fact, UT("SetAutoRunAsync", 'N', "Bật AUTO giữa giải khi trận 1 đã tới giờ trên sân duy nhất", "Chạy job", "Trận đang đá được giữ nguyên trên sân, không gọi trận khác đè lên")]
    public async Task TurnOn_keepsRunningMatch()
    {
        var (o, f, s, t) = await Draw(null, await Players(4)); var c = await Court(f, s); var slots = await Hold(c, t, Min(-30), 5);
        var running = (await Matches(t)).First(m => m.MatchIndex == 2).Id;
        await Edit(running, m => { m.CourtSlotId = slots[0].Id; m.StartTime = Min(-20); m.EndTime = Min(10); });
        Is(await Tours.SetAutoRunAsync(o.Id, t, "AUTO", 30), 200); await Job();
        var all = await Matches(t);
        Assert.Equal(running, Assert.Single(all.Where(m => m.CalledAt != null)).Id);
        Assert.Equal(Min(-20).ToUnixTimeSeconds(), all.Single(m => m.Id == running).StartTime!.Value.ToUnixTimeSeconds(), 61d);
    }

    [Fact, UT("ProcessDueAsync", 'N', "Giải bật Auto-Run, trận chưa gọi đã quá giờ dự kiến 40 phút, 1 bên đã điểm danh", "Job xử thua vắng mặt", "Không xử thua trận chưa gọi; giải không bật Auto-Run thì vẫn xử như cũ")]
    public async Task NoShow_onlyAfterCall()
    {
        var (o, f, s, t) = await Draw(null, await Players(2)); var c = await Court(f, s); var slots = await Hold(c, t, Min(-60), 5);
        var m = (await Matches(t))[0];
        await Edit(m.Id, x => { x.CourtSlotId = slots[0].Id; x.StartTime = Min(-40); x.EndTime = Min(-10); });
        await Add(new CheckInLog { Id = Guid.NewGuid(), TournamentParticipantId = m.Participant1Id, BracketMatchId = m.Id, FacilityId = f.Id });
        await using (var db = Db()) { (await db.Tournaments.FindAsync(t))!.AutoRunMode = "MANUAL"; await db.SaveChangesAsync(); }
        await Tours.ProcessDueAsync(DateTimeOffset.UtcNow);
        Assert.Equal("SCHEDULED", (await Match(m.Id)).Status);
        await using (var db = Db()) { (await db.Tournaments.FindAsync(t))!.AutoRunMode = null; await db.SaveChangesAsync(); }
        await Tours.ProcessDueAsync(DateTimeOffset.UtcNow);
        Assert.Equal(("FINISHED", "WALKOVER"), ((await Match(m.Id)).Status, (await Match(m.Id)).ResultType));
    }

    [Fact, UT("StartMatchAsync", 'N', "Trọng tài được phân công trận; người ngoài", "Bấm bắt đầu 2 lần; sửa tỉ số bán kết khi chung kết đã bắt đầu", "200 rồi 400; người ngoài 403; sửa tỉ số vòng trước 400")]
    public async Task Start_marksActualTime()
    {
        var (o, t, _) = await Running("MANUAL", 2, null, await Players(4));
        var referee = await User(); var staff = await Referee(o, t, referee);
        var semis = (await Matches(t)).Where(m => m.MatchIndex > 1).ToList();
        Is(await Tours.SetMatchOfficialsAsync(o.Id, semis[0].Id, new() { StaffIds = new() { staff } }), 200);
        Is(await Tours.StartMatchAsync((await User()).Id, semis[0].Id), 403);
        Is(await Tours.StartMatchAsync(referee.Id, semis[0].Id), 200); Is(await Tours.StartMatchAsync(referee.Id, semis[0].Id), 400, "đã bắt đầu");
        Assert.Equal("IN_PLAY", ((MatchDetailResponse)(await Tours.GetMatchDetailAsync(semis[0].Id)).Data!).LiveState);
        foreach (var m in semis) await Finish(o.Id, m.Id);
        var final = (await Matches(t)).Single(m => m.MatchIndex == 1);
        Is(await Tours.UpdateScoreAndAdvanceAsync(o.Id, semis[1].Id, new() { ScoreP1 = 1, ScoreP2 = 3 }), 200);
        Is(await Tours.StartMatchAsync(o.Id, final.Id), 200);
        Is(await Tours.UpdateScoreAndAdvanceAsync(o.Id, semis[1].Id, new() { ScoreP1 = 3, ScoreP2 = 1 }), 400, "vòng đấu tiếp theo");
    }

    [Fact, UT("CallMatchAsync", 'N', "Trọng tài R của trận 2 đang bắt trận 1 chưa xong; còn trọng tài khác rảnh", "Gọi trận 2 ra sân khác", "200; trận 2 đổi sang trọng tài rảnh")]
    public async Task Call_replacesBusyReferee()
    {
        var (o, t, courts) = await Running("MANUAL", 2, null, await Players(4));
        var busy = await Referee(o, t);
        var semis = (await Matches(t)).Where(m => m.MatchIndex > 1).ToList();
        foreach (var m in semis) Is(await Tours.SetMatchOfficialsAsync(o.Id, m.Id, new() { StaffIds = new() { busy } }), 200);
        Is(await Tours.CallMatchAsync(o.Id, semis[0].Id), 200);
        var free = await Referee(o, t);
        Is(await Tours.CallMatchAsync(o.Id, semis[1].Id), 200);
        await using var db = Db();
        Assert.Equal(free, (await db.MatchOfficials.SingleAsync(x => x.BracketMatchId == semis[1].Id)).TournamentStaffId);
        Assert.Equal(busy, (await db.MatchOfficials.SingleAsync(x => x.BracketMatchId == semis[0].Id)).TournamentStaffId);
    }

    [Fact, UT("ProcessAutoRunAsync", 'B', "Sân chỉ còn giữ 20 phút, trận dài 30 phút", "Chạy job", "Không gọi; sân CLOSED, báo 1 trận không còn đủ giờ sân")]
    public async Task Auto_notEnoughHeldTime()
    {
        var (o, f, s, t) = await Draw(null, await Players(2)); await Hold(await Court(f, s), t, Min(-30), 1, 50);
        Is(await Tours.SetAutoRunAsync(o.Id, t, "AUTO", 30), 200); await Job();
        var b = await Board(o.Id, t);
        Assert.Equal("CLOSED", Assert.Single(b.Courts).State); Assert.Equal(1, b.UnplacedMatches);
        Assert.Null((await Matches(t))[0].CalledAt);
    }

    [Fact, UT("ProcessAutoRunAsync / CallMatchAsync", 'B', "1 sân trống, 2 trận sẵn sàng", "4 lượt job và 2 lượt gọi tay chạy cùng lúc", "Đúng 1 trận được gọi lên sân")]
    public async Task Concurrent_callsOneMatchPerCourt()
    {
        var (o, t, courts) = await Running("AUTO", 1, null, await Players(4));
        var ids = (await Matches(t)).Where(m => m.MatchIndex > 1).Select(m => m.Id).ToList();
        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => Job())).Concat(ids.Select(id => Task.Run(async () => { await Tours.CallMatchAsync(o.Id, id, courts[0].Id); return 0; }))));
        Assert.Single((await Matches(t)).Where(m => m.CalledAt != null));
    }
}
