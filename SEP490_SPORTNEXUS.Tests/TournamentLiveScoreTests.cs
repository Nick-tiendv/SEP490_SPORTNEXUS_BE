using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Đợt 4: ghi điểm trực tiếp, hoàn tác, chốt trận, thẻ đỏ</summary>
public class TournamentLiveScoreTests(DbFixture fx) : OpsBase(fx)
{
    async Task<LiveScoreResponse> Point(Guid by, Guid match, int side, int? value = null)
    {
        var r = await Tours.AddLiveEventAsync(by, match, new() { Type = "POINT", Side = side, Value = value }); Is(r, 200);
        return (LiveScoreResponse)r.Data!;
    }
    async Task<LiveScoreResponse> Points(Guid by, Guid match, int side, int count) { LiveScoreResponse s = null!; for (int i = 0; i < count; i++) s = await Point(by, match, side); return s; }
    async Task<LiveScoreResponse> Live(Guid match, Guid? viewer = null) => (LiveScoreResponse)(await Tours.GetLiveScoreAsync(match, viewer)).Data!;
    bool Published(Guid tour, string name) => Fx.Fakes.Live.Events.Any(e => e.Tournament == tour && e.Event == name);

    [Fact, UT("AddLiveEventAsync", 'N', "Trận cầu lông (3 ván, 21 điểm)", "Bấm 21-19, 21-0 cho bên 1, bấm thêm, hoàn tác, bấm lại rồi chốt", "Ván tự sang ván mới; đủ 2 ván thì báo hết trận và không nhận điểm nữa; hoàn tác mở lại; chốt ra 2 - 0")]
    public async Task Badminton_fullMatch()
    {
        UseSport(await Sport(scoring: "BADMINTON"));
        var (o, _, _, t, m, p1, _) = await ScheduledBracket(-1);
        var s = await Points(o.Id, m, 1, 20); Assert.Equal((1, (int?)1, "IN_PLAY"), (s.CurrentPeriod, s.Server, s.LiveState));
        s = await Points(o.Id, m, 2, 19); Assert.Equal((2, 0, 0), (s.Server, s.Score1, s.Score2));
        s = await Point(o.Id, m, 1); Assert.Equal((2, 1, 0), (s.CurrentPeriod, s.Score1, s.Score2));
        Assert.Equal((21, 19), (s.Periods[0].ScoreP1, s.Periods[0].ScoreP2));
        s = await Points(o.Id, m, 1, 21); Assert.True(s.MatchOver && s.CanFinish); Assert.Equal((2, 2), (s.Score1, s.CurrentPeriod));
        Is(await Tours.AddLiveEventAsync(o.Id, m, new() { Type = "POINT", Side = 2 }), 400, "đã đủ điểm kết thúc");
        Is(await Tours.UndoLiveEventAsync(o.Id, m), 200);
        s = await Live(m, p1.Id); Assert.False(s.MatchOver || s.CanFinish); Assert.Equal((20, 1), (s.Periods[1].ScoreP1, s.Score1));
        Is(await Tours.FinishLiveAsync(o.Id, m), 400);
        Assert.Equal("SCHEDULED", (await Match(m)).Status);
        await Point(o.Id, m, 1);
        Is(await Tours.FinishLiveAsync(o.Id, m), 200);
        var match = await Match(m);
        Assert.Equal("FINISHED", match.Status); Assert.Equal(match.Participant1Id, match.WinnerId); Assert.NotNull(match.StartedAt);
        Assert.Equal(new[] { (21, 19), (21, 0) }, match.Scores.OrderBy(x => x.SetNumber).Select(x => (x.ScoreP1, x.ScoreP2)));
        s = await Live(m, p1.Id); Assert.Equal(("FINISHED", (int?)1, 2, 0), (s.Status, s.WinnerSide, s.Score1, s.Score2));
        Assert.True(Published(t, TournamentLiveEvents.LiveScore)); Assert.True(Published(t, TournamentLiveEvents.MatchStarted));
        Is(await Tours.AddLiveEventAsync(o.Id, m, new() { Type = "POINT", Side = 2 }), 400);
    }

    [Fact, UT("AddLiveEventAsync", 'A', "2 máy cùng ghi điểm 1 trận, cùng thấy lastSequence = 1", "Gửi cùng lúc 6 lượt; người ngoài gửi 1 lượt", "Đúng 1 lượt được nhận, 5 lượt trả 409 kèm tỉ số mới; người ngoài 403")]
    public async Task Concurrent_onlyOneAccepted()
    {
        UseSport(await Sport(scoring: "BADMINTON"));
        var (o, _, _, _, m, p1, _) = await ScheduledBracket(-1);
        Is(await Tours.AddLiveEventAsync(p1.Id, m, new() { Type = "POINT", Side = 1 }), 403);
        var s = await Point(o.Id, m, 1); Assert.Equal(1, s.LastSequence);
        var res = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Task.Run(() => Tours.AddLiveEventAsync(o.Id, m, new() { Type = "POINT", Side = 1, LastSequence = 1 }))));
        Assert.Equal(1, res.Count(r => r.StatusCode == 200)); Assert.Equal(5, res.Count(r => r.StatusCode == 409));
        Assert.All(res, r => Assert.Equal(2, ((LiveScoreResponse)r.Data!).LastSequence));
        Assert.Equal(2, (await Live(m, p1.Id)).Periods[0].ScoreP1);
    }

    [Fact, UT("AddLiveEventAsync", 'A', "Môn tính ván không có mốc điểm", "Hết hiệp khi 1 - 1; ghi 2 điểm 1 lần; loại lạ; thiếu bên; trọng tài của trận ghi điểm", "400; 400; 400; 400; 200")]
    public async Task GenericSets_validation()
    {
        UseSport(await Sport(scoring: "GENERIC_SETS"));
        var (o, _, _, t, m, _, _) = await ScheduledBracket(-1);
        await Point(o.Id, m, 1); await Point(o.Id, m, 2);
        Is(await Tours.AddLiveEventAsync(o.Id, m, new() { Type = "PERIOD_END" }), 400);
        Is(await Tours.AddLiveEventAsync(o.Id, m, new() { Type = "POINT", Side = 1, Value = 2 }), 400, "1 điểm");
        Is(await Tours.AddLiveEventAsync(o.Id, m, new() { Type = "XYZ", Side = 1 }), 400, "Loại sự kiện");
        Is(await Tours.AddLiveEventAsync(o.Id, m, new() { Type = "POINT" }), 400, "chọn bên");
        var referee = await User(); var staff = await Referee(o, t, referee);
        Is(await Tours.AddLiveEventAsync(referee.Id, m, new() { Type = "POINT", Side = 1 }), 403);
        Is(await Tours.SetMatchOfficialsAsync(o.Id, m, new() { StaffIds = new() { staff } }), 200);
        Is(await Tours.AddLiveEventAsync(referee.Id, m, new() { Type = "POINT", Side = 1 }), 200);
        Is(await Tours.AddLiveEventAsync(o.Id, m, new() { Type = "PERIOD_END" }), 200);
        Is(await Tours.FinishLiveAsync(referee.Id, m), 200);
        Assert.Equal(new[] { (2, 1) }, (await Match(m)).Scores.Select(x => (x.ScoreP1, x.ScoreP2)));
    }

    [Fact, UT("AddLiveEventAsync", 'N', "Bán kết bóng đá đội, 4 đội", "Cầu thủ A ghi bàn phút 10, nhận thẻ đỏ phút 40; người ngoài đội ghi bàn; hết hiệp 1; đội trưởng nhận thẻ đỏ rồi hoàn tác; chốt; Ban tổ chức sửa tỉ số; điểm danh A ở chung kết", "Dòng thời gian có tên A; 400; chốt 1 - 0; A bị trừ 5 Fair Play đúng 1 lần, đội trưởng không bị trừ; A bị chặn điểm danh chung kết, đồng đội vẫn điểm danh được")]
    public async Task Football_goalAndRedCard()
    {
        UseSport(await Sport(scoring: "FOOTBALL"));
        var (o, f, s, t) = await Tour(TournamentCategoryType.PREMADE_TEAMS, minTeam: 5); var members = new Dictionary<Guid, (Account cap, Account mate)>();
        for (int i = 0; i < 4; i++) { var mate = await User(); var (cap, team) = await Team((await Players(3)).Prepend(mate).ToArray()); members[team] = (cap, mate); Is(await Tours.RegisterTournamentAsync(cap.Id, t, team), 200); }
        Is(await Tours.GenerateBracketAsync(t, o.Id, format: "KNOCKOUT"), 200);
        var court = await Court(f, s); var slots = await Hold(court, t, Min(-30), 3);
        var semis = (await Matches(t)).Where(m => m.MatchIndex > 1).ToList(); var a = semis[0];
        var (capA, mateA) = members[a.Participant1!.TeamId!.Value]; var capB = members[a.Participant2!.TeamId!.Value].cap;
        await Edit(a.Id, m => m.CourtSlotId = slots[0].Id);
        Is(await Tours.AddLiveEventAsync(o.Id, a.Id, new() { Type = "POINT", Side = 1, PlayerId = capB.Id, Minute = 10 }), 400, "không thuộc bên");
        Is(await Tours.AddLiveEventAsync(o.Id, a.Id, new() { Type = "POINT", Side = 1, PlayerId = mateA.Id, Minute = 10 }), 200);
        Is(await Tours.AddLiveEventAsync(o.Id, a.Id, new() { Type = "RED_CARD", Side = 1, Minute = 40 }), 400, "nhận thẻ đỏ");
        Is(await Tours.AddLiveEventAsync(o.Id, a.Id, new() { Type = "RED_CARD", Side = 1, PlayerId = mateA.Id, Minute = 40 }), 200);
        Is(await Tours.AddLiveEventAsync(o.Id, a.Id, new() { Type = "PERIOD_END" }), 200);
        var live = await Live(a.Id);
        Assert.Equal((1, 0, 2), (live.Score1, live.Score2, live.CurrentPeriod));
        Assert.Equal(new[] { ("POINT", (int?)10, mateA.FullName), ("RED_CARD", 40, mateA.FullName) }, live.Timeline.Select(x => (x.Type, x.Minute, x.PlayerName!)));
        Is(await Tours.AddLiveEventAsync(o.Id, a.Id, new() { Type = "RED_CARD", Side = 1, PlayerId = capA.Id, Minute = 50 }), 200); Is(await Tours.UndoLiveEventAsync(o.Id, a.Id), 200);
        async Task<decimal> FairPlay(Guid user) { await using var db = Db(); return (await db.Accounts.FindAsync(user))!.FairPlayScore; }
        Assert.Equal(100m, await FairPlay(mateA.Id));
        Is(await Tours.FinishLiveAsync(o.Id, a.Id), 200);
        Assert.Equal((95m, 100m), (await FairPlay(mateA.Id), await FairPlay(capA.Id))); Assert.True(await Notified(mateA.Id, "Bạn bị trừ điểm Fair Play")); Assert.False(await Notified(capA.Id, "Bạn bị trừ điểm Fair Play"));
        Is(await Tours.UpdateScoreAndAdvanceAsync(o.Id, a.Id, new() { ScoreP1 = 2, ScoreP2 = 0 }), 200); Assert.Equal(95m, await FairPlay(mateA.Id));
        Is(await Tours.UpdateScoreAndAdvanceAsync(o.Id, semis[1].Id, new() { ScoreP1 = 2, ScoreP2 = 0 }), 200);
        var final = (await Matches(t)).Single(m => m.MatchIndex == 1);
        await Edit(final.Id, m => m.CourtSlotId = slots[1].Id);
        async Task<Guid> Row(Guid user) { await using var db = Db(); return await db.TournamentParticipants.Where(p => p.TournamentId == t && p.UserId == user).Select(p => p.Id).FirstAsync(); }
        Is(await Tours.CheckInParticipantAsync(o.Id, t, new() { ParticipantId = await Row(mateA.Id) }), 400, "thẻ đỏ");
        Is(await Tours.CheckInParticipantAsync(o.Id, t, new() { ParticipantId = await Row(capA.Id) }), 200);
    }

    [Fact, UT("GetLiveMatchesAsync", 'N', "1 trận công khai và 1 trận giải nội bộ đều đang đá", "Khách xem danh sách trực tiếp và từng trận", "Danh sách có trận công khai, không có trận nội bộ; trận nội bộ 404 với khách")]
    public async Task PublicList()
    {
        var (o, _, _, t, m, _, _) = await ScheduledBracket(-1); await Point(o.Id, m, 1);
        var p = await Players(2); var (o2, _, _, t2) = await Tour(purpose: "INTERNAL");
        await using (var db = Db())
        {
            foreach (var x in p) db.TournamentParticipants.Add(new TournamentParticipant { Id = Guid.NewGuid(), TournamentId = t2, UserId = x.Id, PaymentStatus = PaymentStatus.PAID });
            await db.SaveChangesAsync();
        }
        Is(await Tours.GenerateBracketAsync(t2, o2.Id), 200);
        var m2 = (await Matches(t2))[0].Id; await Point(o2.Id, m2, 1);
        var list = (List<LiveScoreResponse>)(await Tours.GetLiveMatchesAsync()).Data!;
        Assert.Contains(list, x => x.MatchId == m); Assert.DoesNotContain(list, x => x.MatchId == m2);
        Assert.Single((List<LiveScoreResponse>)(await Tours.GetLiveMatchesAsync(t)).Data!);
        Is(await Tours.GetLiveScoreAsync(m2), 404); Is(await Tours.GetLiveScoreAsync(m2, p[0].Id), 200); Is(await Tours.GetLiveScoreAsync(m), 200);
    }
}
