using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Trận không có trọng tài: 2 bên tự báo và xác nhận tỉ số; nhập tỉ số cùng lúc; % thắng theo Elo</summary>
public class MatchScoreReportTests(DbFixture fx) : TeamBase(fx)
{
    static UpdateMatchScoreRequest Score(int p1, int p2) => new() { ScoreP1 = p1, ScoreP2 = p2 };

    async Task<BracketMatch> Match(Guid id) { await using var db = Db(); return await db.BracketMatches.AsNoTracking().Include(m => m.Scores).FirstAsync(m => m.Id == id); }
    async Task<List<MatchScoreSubmission>> Reports(Guid match) { await using var db = Db(); return await db.MatchScoreSubmissions.AsNoTracking().Where(s => s.BracketMatchId == match).OrderBy(s => s.CreatedAt).ToListAsync(); }
    /// <summary>Chi tiết trận; người xem là đấu thủ thì quyền báo / trả lời tỉ số ở "trận của tôi" phải trùng với chi tiết trận</summary>
    async Task<MatchDetailResponse> Detail(Guid match, Guid? viewer = null)
    {
        var d = (MatchDetailResponse)(await Tours.GetMatchDetailAsync(match, viewer)).Data!;
        if (viewer != null && ((List<MyMatchResponse>)(await Tours.GetMyMatchesAsync(viewer.Value, null, null)).Data!).SingleOrDefault(x => x.MatchId == match) is { } mine)
            Assert.Equal((d.CanReportScore, d.CanRespondScore), (mine.CanReportScore, mine.CanRespondScore));
        return d;
    }
    async Task<bool> Notified(Guid user, string title) { await using var db = Db(); return await db.NotificationLogs.AnyAsync(n => n.UserId == user && n.Title == title); }

    /// <summary>Trận đang diễn ra (bắt đầu 10 phút trước) trên ca giữ cho giải, những người trong present đã điểm danh trận</summary>
    async Task Start(Guid match, SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities.Facility fac, SEP490_SPORTNEXUS_BE.Repositories.Entities.MasterData.SportCategory sport, params Guid[] present)
    {
        var slot = await Slot(await Court(fac, sport), DateTimeOffset.UtcNow.AddMinutes(-10), status: CourtSlotStatus.Reserved);
        await using var db = Db();
        var m = (await db.BracketMatches.FindAsync(match))!;
        m.CourtSlotId = slot.Id;
        foreach (var user in present)
        {
            var pid = await db.TournamentParticipants.Where(p => p.TournamentId == m.TournamentId && p.UserId == user && !p.IsDeleted).Select(p => p.Id).FirstAsync();
            db.CheckInLogs.Add(new() { Id = Guid.NewGuid(), TournamentParticipantId = pid, BracketMatchId = match, FacilityId = fac.Id });
        }
        await db.SaveChangesAsync();
    }

    /// <summary>Giải loại trực tiếp 4 người, bán kết đang đá, 2 bên đã điểm danh</summary>
    async Task<(Account o, Guid tour, Guid semi, Guid p1, Guid p2)> LiveSemi()
    {
        var (o, f, s, tour) = await Tour(max: 4);
        for (int i = 0; i < 4; i++) Is(await Tours.RegisterTournamentAsync((await User()).Id, tour, null), 200);
        Is(await Tours.GenerateBracketAsync(tour, o.Id), 200);
        await using var db = Db();
        var m = await db.BracketMatches.Where(x => x.TournamentId == tour && x.MatchIndex == 2)
            .Select(x => new { x.Id, U1 = x.Participant1!.UserId!.Value, U2 = x.Participant2!.UserId!.Value }).FirstAsync();
        await Start(m.Id, f, s, m.U1, m.U2);
        return (o, tour, m.Id, m.U1, m.U2);
    }

    async Task<BracketMatch> Final(Guid tour) { await using var db = Db(); return await db.BracketMatches.AsNoTracking().FirstAsync(m => m.TournamentId == tour && m.MatchIndex == 1); }

    [Fact, UT("ReportScoreAsync", 'N', "Bán kết không trọng tài, 2 bên đã điểm danh", "Bên 1 gửi 3 - 1, bên 2 xác nhận",
        "200, 200; sau khi gửi trận PENDING_CONFIRM và chưa ai lên vòng sau; xác nhận xong trận FINISHED, bên 1 vào chung kết", "Đã gửi tỉ số, chờ đối thủ xác nhận.")]
    public async Task Report_thenConfirm()
    {
        var (o, tour, m, p1, p2) = await LiveSemi();
        Is(await Tours.ReportScoreAsync(p1, m, Score(3, 1)), 200, "chờ đối thủ xác nhận");
        Assert.Equal("PENDING_CONFIRM", (await Match(m)).Status);
        Assert.Null((await Final(tour)).Participant1Id);
        Assert.True(await Notified(p2, "Xác nhận tỉ số trận đấu"));

        var seen = await Detail(m, p2);
        Assert.True(seen.CanRespondScore);
        var report = Assert.Single(seen.ScoreReports);
        Assert.Equal("PENDING", report.Status); Assert.Equal(report.CreatedAt.AddMinutes(5), report.ConfirmDeadline);
        Assert.False((await Detail(m, p1)).CanRespondScore);

        Is(await Tours.ConfirmScoreReportAsync(p2, m), 200, "thành công");
        var after = await Match(m);
        Assert.Equal("FINISHED", after.Status); Assert.Equal(after.Participant1Id, after.WinnerId); Assert.False(after.ScoredByReferee);
        Assert.Equal((3, 1), (Assert.Single(after.Scores).ScoreP1, after.Scores.First().ScoreP2));
        Assert.Equal(after.Participant1Id, (await Final(tour)).Participant1Id);
        var row = Assert.Single(await Reports(m));
        Assert.Equal(("CONFIRMED", (Guid?)p2), (row.Status, row.RespondedById));
        // Khiếu nại 15 phút giữ nguyên
        Is(await Svc<IReportService>().CreateReportAsync(p2, new() { TargetType = "MATCH", TargetObjectId = m, Reason = "WRONG_MATCH_RESULT", Description = "Sai" }), 201);
    }

    [Fact, UT("GetMyMatchesAsync", 'N', "Bán kết không trọng tài, 2 bên đã điểm danh; bán kết kia chưa xếp giờ", "Lấy trận của tôi trước khi báo tỉ số, sau khi bên 1 báo, sau khi bên 2 phản đối",
        "canReportScore / canRespondScore: (có, không) → bên 2 (có, có) → (không, không); trận chưa tới giờ (không, không); thông báo về trận có matchId, cả bản đẩy realtime")]
    public async Task MyMatches_scoreFlags_andNoticeMatchId()
    {
        var (o, tour, m, p1, p2) = await LiveSemi();
        async Task Flags(Guid user, bool report, bool respond) { var d = await Detail(m, user); Assert.Equal((report, respond), (d.CanReportScore, d.CanRespondScore)); }
        await Flags(p1, true, false); await Flags(p2, true, false);
        Guid other; await using (var db = Db()) other = await db.BracketMatches.Where(x => x.TournamentId == tour && x.MatchIndex == 3).Select(x => x.Participant1!.UserId!.Value).FirstAsync();
        var waiting = Assert.Single((List<MyMatchResponse>)(await Tours.GetMyMatchesAsync(other, null, null)).Data!); Assert.Equal((false, false), (waiting.CanReportScore, waiting.CanRespondScore));

        Is(await Tours.ReportScoreAsync(p1, m, Score(3, 1)), 200);
        await Flags(p1, true, false); await Flags(p2, true, true);
        async Task<NotificationResponse> Notice(Guid user, string title) => (await Svc<INotificationService>().GetMyNotificationsAsync(user, new())).Data!.Items.Single(n => n.Title == title);
        var ask = await Notice(p2, "Xác nhận tỉ số trận đấu"); Assert.Equal((tour, m), (ask.ReferenceId!.Value, ask.MatchId!.Value));
        Assert.Contains(Fx.Fakes.Pusher.Notices, x => x.User == p2 && x.Notice.Id == ask.Id && x.Notice.MatchId == m);
        Assert.Null((await Notice(p2, "Đăng ký giải đấu thành công")).MatchId);

        Is(await Tours.DisputeScoreReportAsync(p2, m, "Sai tỉ số"), 200);
        await Flags(p1, false, false); await Flags(p2, false, false);
        Assert.Equal(m, (await Notice(o.Id, "Hai bên không khớp tỉ số")).MatchId); Assert.Equal(m, (await Notice(p1, "Tỉ số chờ Ban tổ chức chốt")).MatchId);
    }

    [Fact, UT("ReportScoreAsync", 'N', "Bên 1 đã gửi 3 - 1", "Bên 2 cũng gửi 3 - 1", "200; chốt luôn, không cần bấm xác nhận")]
    public async Task Report_bothSame_closes()
    {
        var (_, _, m, p1, p2) = await LiveSemi();
        Is(await Tours.ReportScoreAsync(p1, m, Score(3, 1)), 200);
        Is(await Tours.ReportScoreAsync(p2, m, new() { Sets = new() { new() { ScoreP1 = 3, ScoreP2 = 1 } } }), 200);
        Assert.Equal("FINISHED", (await Match(m)).Status);
        Assert.Equal("CONFIRMED", Assert.Single(await Reports(m)).Status);
    }

    [Fact, UT("ReportScoreAsync", 'A', "Bên 1 đã gửi 3 - 1", "Bên 2 gửi 1 - 3; rồi 2 bên thao tác tiếp; rồi Ban tổ chức nhập 3 - 2",
        "Chuyển Ban tổ chức (2 tỉ số DISPUTED), 2 bên không gửi / xác nhận được nữa, quá hạn không tự chốt; Ban tổ chức nhập thì trận FINISHED", "Tỉ số bạn gửi khác tỉ số đối thủ đã gửi. ...")]
    public async Task Report_different_organizerDecides()
    {
        var (o, _, m, p1, p2) = await LiveSemi();
        Is(await Tours.ReportScoreAsync(p1, m, Score(3, 1)), 200);
        Is(await Tours.ReportScoreAsync(p2, m, Score(1, 3)), 200, "khác tỉ số đối thủ");
        Assert.All(await Reports(m), r => Assert.Equal("DISPUTED", r.Status));
        Assert.True(await Notified(o.Id, "Hai bên không khớp tỉ số"));
        Assert.Equal(2, (await Detail(m, o.Id)).ScoreReports.Count);
        Is(await Tours.ReportScoreAsync(p2, m, Score(3, 1)), 400, "Ban tổ chức");
        Is(await Tours.ConfirmScoreReportAsync(p1, m), 400, "Không có tỉ số nào");
        await Tours.ProcessScoreReportsAsync(DateTimeOffset.UtcNow.AddHours(1));
        Assert.Equal("PENDING_CONFIRM", (await Match(m)).Status);
        Is(await Tours.UpdateScoreAndAdvanceAsync(o.Id, m, Score(3, 2)), 200);
        Assert.Equal("FINISHED", (await Match(m)).Status);
        Assert.All(await Reports(m), r => Assert.Equal("CLOSED", r.Status));
        Assert.Empty((await Detail(m, p1)).ScoreReports);
    }

    [Fact, UT("DisputeScoreReportAsync", 'N', "Bên 1 đã gửi 3 - 1", "Bên 2 phản đối thiếu lý do; rồi có lý do; rồi đổi ý xác nhận", "400; 200, Ban tổ chức nhận thông báo; 400", "Đã phản đối tỉ số. ...")]
    public async Task Dispute()
    {
        var (o, _, m, p1, p2) = await LiveSemi();
        Is(await Tours.ReportScoreAsync(p1, m, Score(3, 1)), 200);
        Is(await Tours.DisputeScoreReportAsync(p2, m, " "), 400, "lý do");
        Is(await Tours.DisputeScoreReportAsync(p1, m, "x"), 400, "Không có tỉ số nào");
        Is(await Tours.DisputeScoreReportAsync(p2, m, "Tôi thắng"), 200, "Đã phản đối");
        Assert.Equal("Tôi thắng", Assert.Single((await Detail(m, o.Id)).ScoreReports).DisputeReason);
        Assert.True(await Notified(o.Id, "Hai bên không khớp tỉ số"));
        Is(await Tours.ConfirmScoreReportAsync(p2, m), 400);
        Assert.Equal("PENDING_CONFIRM", (await Match(m)).Status);
    }

    [Fact, UT("ReportScoreAsync", 'B', "Bên 1 đã gửi 3 - 1, chưa ai trả lời", "Bên 1 gửi lại 3 - 2, bên 2 xác nhận", "Tỉ số cũ CLOSED, kết quả 3 - 2")]
    public async Task Report_resend_replacesOld()
    {
        var (_, _, m, p1, p2) = await LiveSemi();
        Is(await Tours.ReportScoreAsync(p1, m, Score(3, 1)), 200);
        Is(await Tours.ReportScoreAsync(p1, m, Score(3, 2)), 200);
        Is(await Tours.ConfirmScoreReportAsync(p2, m), 200);
        Assert.Equal(new[] { "CLOSED", "CONFIRMED" }, (await Reports(m)).Select(r => r.Status));
        Assert.Equal(2, Assert.Single((await Match(m)).Scores).ScoreP2);
    }

    [Fact, UT("ProcessScoreReportsAsync", 'B', "Bán kết: bên 1 đã gửi 3 - 1, bên 2 không trả lời", "Chạy job sau 4 phút, rồi sau 6 phút", "4 phút: chưa chốt; 6 phút: trận FINISHED, tỉ số AUTO_CONFIRMED")]
    public async Task Timeout_autoConfirms()
    {
        var (_, tour, m, p1, _) = await LiveSemi();
        Is(await Tours.ReportScoreAsync(p1, m, Score(3, 1)), 200);
        await Tours.ProcessScoreReportsAsync(DateTimeOffset.UtcNow.AddMinutes(4));
        Assert.Equal("PENDING_CONFIRM", (await Match(m)).Status);
        await Tours.ProcessScoreReportsAsync(DateTimeOffset.UtcNow.AddMinutes(6));
        var after = await Match(m);
        Assert.Equal("FINISHED", after.Status); Assert.Equal(after.WinnerId, (await Final(tour)).Participant1Id);
        var row = Assert.Single(await Reports(m));
        Assert.Equal("AUTO_CONFIRMED", row.Status); Assert.Null(row.RespondedById);
    }

    [Fact, UT("ProcessScoreReportsAsync", 'B', "Chung kết: bên 1 đã gửi 3 - 1, bên 2 không trả lời", "Chạy job sau 6 phút 2 lần; rồi bên 2 xác nhận muộn",
        "Không tự chốt, Ban tổ chức nhận thông báo 1 lần; xác nhận muộn vẫn được: giải FINISHED")]
    public async Task Timeout_final_waitsOrganizer()
    {
        var (o, f, s, tour, m, p1, p2) = await Bracket();
        await Start(m, f, s, p1.Id, p2.Id);
        Is(await Tours.ReportScoreAsync(p1.Id, m, Score(3, 1)), 200);
        await Tours.ProcessScoreReportsAsync(DateTimeOffset.UtcNow.AddMinutes(6));
        await Tours.ProcessScoreReportsAsync(DateTimeOffset.UtcNow.AddMinutes(7));
        Assert.Equal("PENDING_CONFIRM", (await Match(m)).Status);
        Assert.Equal("EXPIRED", Assert.Single((await Detail(m)).ScoreReports).Status);
        await using (var db = Db()) Assert.Equal(1, await db.NotificationLogs.CountAsync(n => n.UserId == o.Id && n.Title == "Trận đấu chờ Ban tổ chức chốt tỉ số"));
        Is(await Tours.ConfirmScoreReportAsync(p2.Id, m), 200);
        await using (var db = Db()) Assert.Equal(TournamentStatus.FINISHED, (await db.Tournaments.FindAsync(tour))!.Status);
    }

    [Fact, UT("ReportScoreAsync", 'A', "Trận đang đá", "Người ngoài; đối thủ chưa điểm danh; trận có trọng tài; kết quả bỏ cuộc; tỉ số hòa", "403; 400; 400; 400; 400")]
    public async Task Report_rejected()
    {
        var (o, f, s, tour, m, p1, p2) = await Bracket();
        await Start(m, f, s, p1.Id);
        Is(await Tours.ReportScoreAsync((await User()).Id, m, Score(3, 1)), 403, "đội trưởng");
        // Đối thủ vắng: không được tự báo rồi chờ tự chốt, việc xử vắng do job xử thua lo
        Is(await Tours.ReportScoreAsync(p1.Id, m, Score(3, 1)), 400, "Cả hai bên phải điểm danh");
        Assert.False((await Detail(m, p1.Id)).CanReportScore);
        await Start(m, f, s, p2.Id);
        Assert.True((await Detail(m, p1.Id)).CanReportScore);
        Is(await Tours.ReportScoreAsync(p1.Id, m, new() { ResultType = "RETIRED", WinnerId = await Pid(tour, p1.Id) }), 400, "do Ban tổ chức nhập");
        Is(await Tours.ReportScoreAsync(p1.Id, m, Score(2, 2)), 400);
        await using (var db = Db())
        {
            var staff = new TournamentStaff { Id = Guid.NewGuid(), TournamentId = tour, FullName = "Trọng tài", Phone = Phone(), Role = TournamentStaffRoles.Referee };
            db.AddRange(staff, new MatchOfficial { Id = Guid.NewGuid(), BracketMatchId = m, TournamentStaffId = staff.Id });
            await db.SaveChangesAsync();
        }
        Is(await Tours.ReportScoreAsync(p1.Id, m, Score(3, 1)), 400, "có trọng tài");
        Assert.Empty(await Reports(m));
    }

    [Fact, UT("ReportScoreAsync", 'A', "Trận 15 phút nữa mới bắt đầu, 2 bên đã điểm danh", "Bên 1 gửi tỉ số", "400", "Chưa tới giờ thi đấu của trận.")]
    public async Task Report_beforeStart()
    {
        var (o, _, _, tour, m, p1, p2) = await ScheduledBracket();
        foreach (var p in new[] { p1, p2 }) Is(await Tours.CheckInParticipantAsync(o.Id, tour, new() { ParticipantId = await Pid(tour, p.Id) }), 200);
        Is(await Tours.ReportScoreAsync(p1.Id, m, Score(3, 1)), 400, "Chưa tới giờ");
    }

    [Fact, UT("ReportScoreAsync", 'N', "Giải đội: đội trưởng và 1 thành viên đều đã điểm danh", "Thành viên gửi; đội trưởng gửi; đội trưởng đội kia xác nhận", "403; 200; 200")]
    public async Task Report_team_captainOnly()
    {
        UseSport(await Sport(scoring: "FOOTBALL"));
        var (o, f, s, tour) = await Tour(TournamentCategoryType.PREMADE_TEAMS, max: 4);
        var members = new List<Account>(); var caps = new List<Account>();
        for (int i = 0; i < 2; i++)
        {
            var first = await User();
            var (cap, t) = await Team(first, await User(), await User(), await User());
            Is(await Tours.RegisterTournamentAsync(cap.Id, tour, t), 200); members.Add(first); caps.Add(cap);
        }
        Is(await Tours.GenerateBracketAsync(tour, o.Id, false, "KNOCKOUT"), 200);
        var m = (await Final(tour)).Id;
        await Start(m, f, s, caps[0].Id, caps[1].Id, members[0].Id);
        Is(await Tours.ReportScoreAsync(members[0].Id, m, Score(3, 1)), 403, "đội trưởng");
        Is(await Tours.ReportScoreAsync(caps[0].Id, m, Score(3, 1)), 200);
        Is(await Tours.ConfirmScoreReportAsync(caps[1].Id, m), 200);
        Assert.Equal("FINISHED", (await Match(m)).Status);
    }

    [Fact, UT("ProcessDueAsync", 'B', "Trận quá giờ, 2 bên đã điểm danh, đang chờ xác nhận tỉ số", "Chạy job giải đấu 20 phút sau", "Không xử thua vắng mặt; trận vẫn PENDING_CONFIRM")]
    public async Task PendingConfirm_notWalkover()
    {
        var (_, _, m, p1, _) = await LiveSemi();
        Is(await Tours.ReportScoreAsync(p1, m, Score(3, 1)), 200);
        await Tours.ProcessDueAsync(DateTimeOffset.UtcNow.AddMinutes(20));
        Assert.Equal("PENDING_CONFIRM", (await Match(m)).Status);
    }

    [Fact, UT("UpdateScoreAndAdvanceAsync", 'A', "Trận đang có tỉ số chờ xác nhận ở chung kết", "Ban tổ chức sửa tỉ số bán kết", "400 (vòng sau đã đá)")]
    public async Task EditPreviousRound_whileNextPendingConfirm()
    {
        var (o, tour, semi, _, _) = await LiveSemi();
        Is(await Tours.UpdateScoreAndAdvanceAsync(o.Id, semi, Score(3, 1)), 200);
        await using (var db = Db()) { (await db.BracketMatches.FirstAsync(m => m.TournamentId == tour && m.MatchIndex == 1)).Status = "PENDING_CONFIRM"; await db.SaveChangesAsync(); }
        Is(await Tours.UpdateScoreAndAdvanceAsync(o.Id, semi, Score(1, 3)), 400, "vòng đấu tiếp theo");
    }

    /// <summary>
    /// Giữ khóa dòng giải để cả 2 lượt nhập cùng đọc trận khi chưa có kết quả rồi mới xếp hàng chờ khóa: lượt sau không được ghi đè lượt trước
    /// </summary>
    [Fact, UT("UpdateScoreAndAdvanceAsync", 'B', "Bán kết chưa có kết quả", "Ban tổ chức nhập 3 - 1 và 1 - 3 cùng lúc", "1 lượt 200, 1 lượt 409; kết quả là của lượt 200", "Trận đấu vừa được người khác cập nhật kết quả. ...")]
    public async Task ConcurrentScores_noOverwrite()
    {
        var (o, tour, semi, _, _) = await LiveSemi();
        var results = await WhileTourLocked(tour, 2,
            () => Tours.UpdateScoreAndAdvanceAsync(o.Id, semi, Score(3, 1)),
            () => Tours.UpdateScoreAndAdvanceAsync(o.Id, semi, Score(1, 3)));
        Assert.Equal(new[] { 200, 409 }, results.Select(r => r.StatusCode).Order());
        var m = await Match(semi);
        Assert.Equal(results[0].StatusCode == 200 ? m.Participant1Id : m.Participant2Id, m.WinnerId);
        Assert.Single(m.Scores);
        Assert.Equal(m.WinnerId, (await Final(tour)).Participant1Id);
    }

    [Fact, UT("ConfirmScoreReportAsync", 'B', "Bên 1 đã gửi 3 - 1", "Bên 2 bấm xác nhận và phản đối cùng lúc", "Chỉ 1 thao tác 200, thao tác kia 409; trạng thái khớp thao tác thắng")]
    public async Task ConcurrentConfirmAndDispute()
    {
        var (_, tour, m, p1, p2) = await LiveSemi();
        Is(await Tours.ReportScoreAsync(p1, m, Score(3, 1)), 200);
        var results = await WhileTourLocked(tour, 2, () => Tours.ConfirmScoreReportAsync(p2, m), () => Tours.DisputeScoreReportAsync(p2, m, "Sai"));
        Assert.Equal(new[] { 200, 409 }, results.Select(r => r.StatusCode).Order());
        bool confirmed = results[0].StatusCode == 200;
        Assert.Equal(confirmed ? "FINISHED" : "PENDING_CONFIRM", (await Match(m)).Status);
        Assert.Equal(confirmed ? "CONFIRMED" : "DISPUTED", Assert.Single(await Reports(m)).Status);
    }

    /// <summary>Khóa dòng giải, chạy các thao tác tới khi đủ số lượt đang chờ khóa đó trong DB, rồi mới nhả khóa</summary>
    async Task<ApiResponse<object?>[]> WhileTourLocked(Guid tour, int waiters, params Func<Task<ApiResponse<object?>>>[] actions)
    {
        await using var db = Db();
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Tournaments\" WHERE \"Id\" = {tour} FOR UPDATE");
        var tasks = actions.Select(a => Task.Run(a)).ToArray();
        await using var probe = Db();
        for (int i = 0; ; i++)
        {
            int waiting = await probe.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock'").SingleAsync();
            if (waiting >= waiters) break;
            Assert.True(i < 100, $"Chỉ có {waiting} lượt chờ khóa");
            await Task.Delay(50);
        }
        await tx.RollbackAsync();
        return await Task.WhenAll(tasks);
    }

    [Fact, UT("GetMatchDetailAsync", 'N', "Chung kết: bên 1 Elo 1200 (12 trận), bên 2 Elo 1000 (3 trận)", "Xem trận trước và sau khi có kết quả, tính Elo",
        "Trước: 76% - 24%, độ tin cậy thấp; sau khi tính Elo vẫn 1200 / 1000 và 76% - 24%; sơ đồ trả cùng số")]
    public async Task Prediction_staysPreMatch()
    {
        var (o, _, s, tour, m, p1, p2) = await Bracket();
        await using (var db = Db())
        {
            var r1 = await db.SportRatings.FirstAsync(r => r.OwnerId == p1.Id && r.SportCategoryId == s.Id); r1.Rating = 1200; r1.RatedMatches = 12;
            var r2 = await db.SportRatings.FirstAsync(r => r.OwnerId == p2.Id && r.SportCategoryId == s.Id); r2.RatedMatches = 3;
            await db.SaveChangesAsync();
        }
        var before = (await Detail(m)).Prediction!;
        Assert.Equal((1200, 12, 76), (before.Participant1Elo, before.Participant1RatedMatches, before.Participant1WinPercent));
        Assert.Equal((1000, 3, 24), (before.Participant2Elo, before.Participant2RatedMatches, before.Participant2WinPercent));
        Assert.True(before.IsLowConfidence);

        Is(await Tours.UpdateScoreAndAdvanceAsync(o.Id, m, Score(1, 3)), 200);
        await ApplyRatings();
        await using (var db = Db()) Assert.NotEqual(1200, (await db.SportRatings.FirstAsync(r => r.OwnerId == p1.Id && r.SportCategoryId == s.Id)).Rating);
        var after = (await Detail(m)).Prediction!;
        Assert.Equal((1200, 76, 1000, 24), (after.Participant1Elo, after.Participant1WinPercent, after.Participant2Elo, after.Participant2WinPercent));
        var bracket = System.Text.Json.JsonSerializer.Serialize((await Tours.GetBracketAsync(tour)).Data);
        Assert.Contains("\"Participant1WinPercent\":76", bracket);
    }

    [Fact, UT("GetMatchDetailAsync", 'B', "Chung kết chưa đủ 2 đấu thủ; trận xử thua không ra sân; giải đội", "Xem trận", "prediction = null; null; dùng Elo đội")]
    public async Task Prediction_edgeCases()
    {
        var (o, tour, semi, _, _) = await LiveSemi();
        Assert.Null((await Detail((await Final(tour)).Id)).Prediction);
        Assert.Equal(50, (await Detail(semi)).Prediction!.Participant1WinPercent);
        Is(await Tours.UpdateScoreAndAdvanceAsync(o.Id, semi, new() { ResultType = "WALKOVER", WinnerId = (await Match(semi)).Participant1Id }), 200);
        Assert.Null((await Detail(semi)).Prediction);

        UseSport(await Sport(scoring: "FOOTBALL"));
        var (o2, _, s2, teamTour) = await Tour(TournamentCategoryType.PREMADE_TEAMS, max: 4);
        for (int i = 0; i < 2; i++) { var (cap, t) = await Team(await User(), await User(), await User(), await User()); Is(await Tours.RegisterTournamentAsync(cap.Id, teamTour, t), 200); }
        Is(await Tours.GenerateBracketAsync(teamTour, o2.Id, false, "KNOCKOUT"), 200);
        var final = await Final(teamTour);
        await using (var db = Db())
        {
            var team1 = (await db.TournamentParticipants.FindAsync(final.Participant1Id))!.TeamId;
            var r = await db.SportRatings.FirstOrDefaultAsync(x => x.OwnerId == team1 && x.RatingType == EloRules.Team);
            if (r == null) db.SportRatings.Add(r = new() { Id = Guid.NewGuid(), OwnerType = EloRules.OwnerTeam, OwnerId = team1!.Value, SportCategoryId = s2.Id, RatingType = EloRules.Team });
            r.Rating = 1400; await db.SaveChangesAsync();
        }
        var p = (await Detail(final.Id)).Prediction!;
        Assert.Equal((1400, 1000), (p.Participant1Elo, p.Participant2Elo));
        Assert.Equal(91, p.Participant1WinPercent);
    }
}
