using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Đợt 4: trung tâm sự cố, ngưng sân, lùi lịch sân</summary>
public class TournamentIncidentTests(DbFixture fx) : OpsBase(fx)
{
    async Task<List<TournamentIncidentResponse>> Incidents(Guid organizer, Guid tour, bool all = false) => (List<TournamentIncidentResponse>)(await Tours.GetIncidentsAsync(organizer, tour, all)).Data!;
    async Task<int> Notices(Guid user, string title) { await using var db = Db(); return await db.NotificationLogs.CountAsync(n => n.UserId == user && n.Title == title); }

    [Fact, UT("ProcessIncidentsAsync", 'N', "Trận đã tới giờ 15 phút, chưa ai điểm danh", "Quét 2 lần, xem danh sách, điểm danh 2 bên, xem lại", "1 sự cố LATE_CHECKIN, Ban tổ chức nhận 1 thông báo; điểm danh xong sự cố tự đóng; người khác xem 403")]
    public async Task LateCheckIn_openedOnce_thenResolved()
    {
        var (o, _, _, t, m, p1, p2) = await ScheduledBracket(-15);
        await Tours.ProcessIncidentsAsync(DateTimeOffset.UtcNow); await Tours.ProcessIncidentsAsync(DateTimeOffset.UtcNow);
        var i = Assert.Single(await Incidents(o.Id, t));
        Assert.Equal(("LATE_CHECKIN", (Guid?)m), (i.Type, i.MatchId)); Assert.Contains("WALKOVER", i.Actions); Assert.Contains(p1.FullName, i.Message); Assert.Contains(p2.FullName, i.Message);
        Assert.Equal(1, await Notices(o.Id, "Sự cố giải đấu"));
        await using (var db = Db()) Assert.Equal(m, (await db.NotificationLogs.SingleAsync(n => n.UserId == o.Id && n.Title == "Sự cố giải đấu")).MatchId);
        Is(await Tours.GetIncidentsAsync(p1.Id, t), 403);
        foreach (var p in new[] { p1, p2 }) Is(await Tours.CheckInParticipantAsync(o.Id, t, new() { ParticipantId = await Pid(t, p.Id) }), 200);
        Assert.Empty(await Incidents(o.Id, t)); Assert.NotNull(Assert.Single(await Incidents(o.Id, t, true)).ResolvedAt);
        Assert.Contains(Fx.Fakes.Live.Events, e => e.Tournament == t && e.Event == TournamentLiveEvents.IncidentsChanged);
    }

    [Fact, UT("GetIncidentsAsync", 'N', "Trận dự kiến 60 phút bắt đầu từ 100 phút trước, chưa có kết quả", "Xem sự cố; nhập kết quả rồi xem lại", "OVERRUN; hết sự cố")]
    public async Task Overrun()
    {
        var (o, _, _, t, m, _, _) = await ScheduledBracket(-100);
        await Edit(m, x => x.StartedAt = DateTimeOffset.UtcNow.AddMinutes(-80));
        Assert.Empty(await Incidents(o.Id, t));
        await Edit(m, x => x.StartedAt = DateTimeOffset.UtcNow.AddMinutes(-95));
        Assert.Equal("OVERRUN", Assert.Single(await Incidents(o.Id, t)).Type);
        Is(await Tours.UpdateScoreAndAdvanceAsync(o.Id, m, new() { ScoreP1 = 2, ScoreP2 = 1 }), 200);
        Assert.Empty(await Incidents(o.Id, t));
    }

    [Fact, UT("GetIncidentsAsync", 'N', "2 bên báo tỉ số khác nhau; sau đó có khiếu nại sau khi Ban tổ chức nhập", "Xem sự cố từng lúc", "SCORE_DISPUTE; COMPLAINT")]
    public async Task ScoreDispute_thenComplaint()
    {
        var (o, _, _, t, m, p1, p2) = await ScheduledBracket(-20);
        foreach (var p in new[] { p1, p2 }) Is(await Tours.CheckInParticipantAsync(o.Id, t, new() { ParticipantId = await Pid(t, p.Id) }), 200);
        Is(await Tours.ReportScoreAsync(p1.Id, m, new() { ScoreP1 = 3, ScoreP2 = 1 }), 200); Is(await Tours.ReportScoreAsync(p2.Id, m, new() { ScoreP1 = 1, ScoreP2 = 3 }), 200);
        var i = Assert.Single(await Incidents(o.Id, t)); Assert.Equal("SCORE_DISPUTE", i.Type); Assert.Equal(new[] { "ENTER_SCORE" }, i.Actions);
        Is(await Tours.UpdateScoreAndAdvanceAsync(o.Id, m, new() { ScoreP1 = 3, ScoreP2 = 1 }), 200);
        Is(await Svc<IReportService>().CreateReportAsync(p2.Id, new() { TargetType = "MATCH", TargetObjectId = m, Reason = "WRONG_MATCH_RESULT", Description = "Sai tỉ số" }), 201);
        Assert.Equal("COMPLAINT", Assert.Single(await Incidents(o.Id, t)).Type);
    }

    [Fact, UT("GetIncidentsAsync", 'N', "Bán kết 1 có 2 tỉ số không khớp; sau đó bán kết 2 quá giờ chưa điểm danh", "Xem sự cố", "SCORE_DISPUTE đứng trên LATE_CHECKIN dù cũ hơn")]
    public async Task Disputes_listedFirst()
    {
        var p = await Players(4); var (o, f, s, t) = await Draw(null, p); var semis = (await Matches(t)).Where(m => m.MatchIndex > 1).ToList();
        var now = await Hold(await Court(f, s), t, Min(-20), 1); var other = await Hold(await Court(f, s), t, Min(-20), 1);
        await Edit(semis[0].Id, m => m.CourtSlotId = now[0].Id); Guid a = semis[0].Participant1!.UserId!.Value, b = semis[0].Participant2!.UserId!.Value;
        foreach (var x in new[] { a, b }) Is(await Tours.CheckInParticipantAsync(o.Id, t, new() { ParticipantId = await Pid(t, x) }), 200);
        Is(await Tours.ReportScoreAsync(a, semis[0].Id, new() { ScoreP1 = 3, ScoreP2 = 1 }), 200); Is(await Tours.ReportScoreAsync(b, semis[0].Id, new() { ScoreP1 = 1, ScoreP2 = 3 }), 200);
        Assert.Equal("SCORE_DISPUTE", Assert.Single(await Incidents(o.Id, t)).Type);
        await Edit(semis[1].Id, m => m.CourtSlotId = other[0].Id);
        Assert.Equal(new[] { "SCORE_DISPUTE", "LATE_CHECKIN" }, (await Incidents(o.Id, t)).Select(i => i.Type));
    }

    [Fact, UT("CloseCourtAsync", 'N', "4 người, 2 bán kết trên sân 1, sân 2 trống; sân 1 hỏng", "Ngưng sân 1; người khác ngưng; mở lại; ngưng sân không thuộc giải", "2 trận chuyển sang sân 2 đúng thứ tự, đấu thủ được báo; 403; 200; 400")]
    public async Task CloseCourt_movesMatches()
    {
        var p = await Players(4); var (o, f, s, t) = await Draw(null, p); var c1 = await Court(f, s); var c2 = await Court(f, s); var h = Hour(5);
        await Hold(c1, t, h, 3); await Hold(c2, t, h, 5);
        var semis = (await Matches(t)).Where(m => m.MatchIndex > 1).ToList();
        for (int i = 0; i < 2; i++) Is(await Tours.ScheduleMatchTimeAsync(o.Id, semis[i].Id, c1.Id, h.AddMinutes(60 * i), h.AddMinutes(60 * i + 60)), 200);
        await using (var db = Db()) { (await db.Courts.FindAsync(c1.Id))!.Status = "MAINTENANCE"; await db.SaveChangesAsync(); }
        var lost = Assert.Single(await Incidents(o.Id, t)); Assert.Equal(("COURT_LOST", (Guid?)c1.Id), (lost.Type, lost.CourtId)); Assert.Contains("CLOSE_COURT", lost.Actions);
        await using (var db = Db()) { (await db.Courts.FindAsync(c1.Id))!.Status = "ACTIVE"; await db.SaveChangesAsync(); }

        Is(await Tours.CloseCourtAsync(p[0].Id, t, c1.Id), 403);
        Is(await Tours.CloseCourtAsync(o.Id, t, (await Court(f, s)).Id), 400, "không nằm trong");
        Is(await Tours.CloseCourtAsync(o.Id, t, c1.Id), 200, "2 trận đổi lịch");
        var after = (await Matches(t)).ToDictionary(m => m.Id);
        Assert.All(semis, m => Assert.Equal(c2.Id, after[m.Id].CourtSlot!.CourtId));
        Assert.Equal(new DateTimeOffset?[] { h, h.AddMinutes(60) }, semis.Select(m => after[m.Id].StartTime));
        Assert.All(semis, m => Assert.NotNull(after[m.Id].PlannedStartTime));
        Assert.Empty(await Incidents(o.Id, t));
        // Đang ngưng: không xếp trận lên sân 1 được; mở lại thì được
        Is(await Tours.ScheduleMatchTimeAsync(o.Id, semis[0].Id, c1.Id, h, h.AddMinutes(60)), 400, "tạm ngưng");
        Is(await Tours.ReopenCourtAsync(o.Id, t, c1.Id), 200); Is(await Tours.ReopenCourtAsync(o.Id, t, c1.Id), 400);
        Is(await Tours.ScheduleMatchTimeAsync(o.Id, semis[0].Id, c1.Id, h, h.AddMinutes(60)), 200);
    }

    [Fact, UT("ShiftCourtAsync", 'N', "2 bán kết nối nhau trên 1 sân từ 5 giờ nữa; sân chỉ dùng được lại sau đó 30 phút", "Lùi lịch sân; lùi về quá khứ; lùi quá giờ giữ sân", "Cả 2 trận lùi, giữ thứ tự, đấu thủ được báo; 400; trận không còn chỗ được báo")]
    public async Task ShiftCourt()
    {
        var p = await Players(4); var (o, f, s, t) = await Draw(null, p); var c = await Court(f, s); var h = Hour(5); await Hold(c, t, h, 4);
        var semis = (await Matches(t)).Where(m => m.MatchIndex > 1).ToList();
        for (int i = 0; i < 2; i++) Is(await Tours.ScheduleMatchTimeAsync(o.Id, semis[i].Id, c.Id, h.AddMinutes(60 * i), h.AddMinutes(60 * i + 60)), 200);
        Is(await Tours.ShiftCourtAsync(o.Id, t, c.Id, DateTimeOffset.UtcNow.AddHours(-1)), 400, "tương lai");
        Is(await Tours.ShiftCourtAsync(o.Id, t, c.Id, h.AddMinutes(30)), 200, "2 trận đổi lịch");
        var after = (await Matches(t)).ToDictionary(m => m.Id);
        Assert.True(after[semis[0].Id].StartTime >= h.AddMinutes(30)); Assert.True(after[semis[1].Id].StartTime >= after[semis[0].Id].EndTime);
        Is(await Tours.ShiftCourtAsync(o.Id, t, c.Id, h.AddMinutes(170)), 200, "1 trận đổi lịch, 1 trận chưa có chỗ");
        // Trận không còn chỗ thì bỏ giờ, không bị xếp ngược về lúc sân đang hỏng
        Assert.Single((await Matches(t)).Where(m => m.MatchIndex > 1 && m.CourtSlotId == null)); Assert.True(await Notified(p[0].Id, "Trận đấu đổi lịch"));
    }
}
