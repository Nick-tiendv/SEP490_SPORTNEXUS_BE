using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Khiếu nại trận: biên bản trọng tài → Ban tổ chức quyết định → chuyển Admin; Elo chờ tới khi Admin đóng</summary>
public class MatchComplaintFlowTests(DbFixture fx) : TeamBase(fx)
{
    IReportService R => Svc<IReportService>();

    /// <summary>Chung kết đã có kết quả, người thua khiếu nại. Trả về (BTC, trận, người khiếu nại, id khiếu nại)</summary>
    async Task<(Account organizer, Guid match, Account reporter, Guid report)> Complaint()
    {
        var (o, _, _, _, m, _, p2) = await Bracket();
        Is(await Tours.UpdateScoreAndAdvanceAsync(o.Id, m, new() { ScoreP1 = 3, ScoreP2 = 1 }), 200);
        var r = await R.CreateReportAsync(p2.Id, new() { TargetType = "MATCH", TargetObjectId = m, Reason = "WRONG_MATCH_RESULT", Description = "Nhập ngược tỉ số" });
        Is(r, 201);
        return (o, m, p2, r.Data!.Id);
    }

    /// <summary>Phân công 1 tài khoản làm trọng tài của trận</summary>
    async Task<Account> Referee(Guid match)
    {
        var u = await User();
        await using var db = Db();
        var m = await db.BracketMatches.Include(x => x.Tournament).FirstAsync(x => x.Id == match);
        var staff = new TournamentStaff { Id = Guid.NewGuid(), TournamentId = m.TournamentId, FullName = "Trọng tài", Phone = Phone(), Role = TournamentStaffRoles.Referee, AccountId = u.Id };
        db.TournamentStaffs.Add(staff);
        db.MatchOfficials.Add(new MatchOfficial { Id = Guid.NewGuid(), BracketMatchId = match, TournamentStaffId = staff.Id });
        await db.SaveChangesAsync();
        return u;
    }

    /// <summary>Giải loại trực tiếp 4 người: trả về BTC và 1 trận bán kết (sửa được tỉ số khi chung kết chưa đá)</summary>
    async Task<(Account organizer, Guid semi)> Semi()
    {
        var (o, _, _, c) = await Tour(max: 4);
        for (int i = 0; i < 4; i++) Is(await Tours.RegisterTournamentAsync((await User()).Id, c, null), 200);
        Is(await Tours.GenerateBracketAsync(c, o.Id), 200);
        await using var db = Db();
        return (o, await db.BracketMatches.Where(m => m.TournamentId == c && m.Participant1Id != null && m.Participant2Id != null).Select(m => m.Id).FirstAsync());
    }

    [Fact, UT("UpdateScoreAndAdvanceAsync", 'A', "Trọng tài được phân công đã nhập tỉ số bán kết", "Ban tổ chức sửa / trọng tài nhập lại",
        "400, 400; trận đánh dấu scoredByReferee", "Tỉ số trận này do trọng tài nhập nên không thể cập nhật hay sửa...")]
    public async Task RefereeScore_lockedForOrganizerAndReferee()
    {
        var (o, m) = await Semi(); var referee = await Referee(m);
        Is(await Tours.UpdateScoreAndAdvanceAsync(referee.Id, m, new() { ScoreP1 = 3, ScoreP2 = 1 }), 200);
        Is(await Tours.UpdateScoreAndAdvanceAsync(o.Id, m, new() { ScoreP1 = 1, ScoreP2 = 3 }), 400, "do trọng tài nhập");
        Is(await Tours.UpdateScoreAndAdvanceAsync(referee.Id, m, new() { ScoreP1 = 1, ScoreP2 = 3 }), 400, "do trọng tài nhập");
        var detail = await Tours.GetMatchDetailAsync(m, o.Id);
        Assert.True(((SEP490_SPORTNEXUS_BE.Services.ResponseModel.MatchDetailResponse)detail.Data!).ScoredByReferee);
    }

    [Fact, UT("UpdateScoreAndAdvanceAsync", 'N', "Ban tổ chức đã nhập tỉ số bán kết, chung kết chưa đá", "Ban tổ chức sửa tỉ số", "200 (như cũ)")]
    public async Task OrganizerScore_stillEditable()
    {
        var (o, m) = await Semi();
        Is(await Tours.UpdateScoreAndAdvanceAsync(o.Id, m, new() { ScoreP1 = 3, ScoreP2 = 1 }), 200);
        Is(await Tours.UpdateScoreAndAdvanceAsync(o.Id, m, new() { ScoreP1 = 1, ScoreP2 = 3 }), 200);
    }

    [Fact, UT("UpdateScoreAndAdvanceAsync", 'N', "Trọng tài đã nhập tỉ số bán kết", "Quản trị viên sửa tỉ số", "200")]
    public async Task RefereeScore_adminCanEdit()
    {
        var (_, m) = await Semi(); var referee = await Referee(m);
        Is(await Tours.UpdateScoreAndAdvanceAsync(referee.Id, m, new() { ScoreP1 = 3, ScoreP2 = 1 }), 200);
        Is(await Tours.UpdateScoreAndAdvanceAsync((await User("Admin")).Id, m, new() { ScoreP1 = 1, ScoreP2 = 3 }, isAdmin: true), 200);
    }

    [Fact, UT("ResolveMatchComplaintAsync", 'N', "Trọng tài đã nhập tỉ số bán kết, đấu thủ khiếu nại", "Ban tổ chức xử lý UPDATE_SCORE", "200; tỉ số được sửa qua khiếu nại")]
    public async Task RefereeScore_fixedViaComplaint()
    {
        var (o, m) = await Semi(); var referee = await Referee(m);
        Is(await Tours.UpdateScoreAndAdvanceAsync(referee.Id, m, new() { ScoreP1 = 3, ScoreP2 = 1 }), 200);
        Guid loserUser; await using (var db = Db())
        {
            var x = await db.BracketMatches.Include(b => b.Participant2).FirstAsync(b => b.Id == m);
            loserUser = x.Participant2!.UserId!.Value;
        }
        var r = await R.CreateReportAsync(loserUser, new() { TargetType = "MATCH", TargetObjectId = m, Reason = "WRONG_MATCH_RESULT", Description = "Nhập ngược tỉ số" });
        Is(r, 201);
        Is(await Tours.ResolveMatchComplaintAsync(o.Id, r.Data!.Id, new() { Action = "UPDATE_SCORE", Score = new() { ScoreP1 = 1, ScoreP2 = 3 } }), 200);
    }

    async Task Edit(Guid report, Action<SEP490_SPORTNEXUS_BE.Repositories.Entities.System.SystemReport> change)
    {
        await using var db = Db(); var r = await db.SystemReports.FindAsync(report); change(r!); await db.SaveChangesAsync();
    }

    [Fact, UT("SubmitRefereeNoteAsync", 'N', "Khiếu nại trận đang mở, tài khoản được phân công trọng tài trận", "Note = biên bản", "200; lưu biên bản + người gửi; BTC nhận thông báo", "Đã gửi biên bản trọng tài.")]
    public async Task RefereeNote_assignedReferee()
    {
        var (o, m, _, rep) = await Complaint(); var referee = await Referee(m);
        var r = await R.SubmitRefereeNoteAsync(referee.Id, rep, new() { Note = "Đấu thủ 2 nhận thẻ vàng hiệp 2, tỉ số 3-1 đúng." });
        Is(r, 200, "biên bản");
        Assert.Equal(referee.Id, r.Data!.RefereeUserId); Assert.NotNull(r.Data.RefereeSubmittedAt); Assert.Contains("thẻ vàng", r.Data.RefereeNote);
        await using var db = Db();
        Assert.True(await db.NotificationLogs.AnyAsync(n => n.UserId == o.Id && n.ReferenceId == rep && n.Title.Contains("biên bản trọng tài")));
    }

    [Fact, UT("SubmitRefereeNoteAsync", 'A', "Khiếu nại trận đang mở", "Ban tổ chức (không phải trọng tài của trận) gửi biên bản", "403", "Chỉ trọng tài được phân công cho trận này mới được gửi biên bản.")]
    public async Task RefereeNote_notReferee() { var (o, _, _, rep) = await Complaint(); Is(await R.SubmitRefereeNoteAsync(o.Id, rep, new() { Note = "x" }), 403, "trọng tài"); }

    [Fact, UT("DecideMatchComplaintAsync", 'N', "Khiếu nại trận đang mở", "Ban tổ chức Decision = REJECT", "200; đơn REJECTED, ghi kết luận + thời điểm quyết định", "Đã bác khiếu nại, giữ nguyên kết quả trận.")]
    public async Task Decide_reject()
    {
        var (o, _, _, rep) = await Complaint();
        var r = await R.DecideMatchComplaintAsync(o.Id, rep, new() { Decision = "REJECT", Note = "Biên bản trọng tài xác nhận tỉ số đúng" });
        Is(r, 200, "bác");
        Assert.Equal(nameof(ReportStatus.REJECTED), r.Data!.Status); Assert.NotNull(r.Data.OrganizerDecidedAt);
    }

    [Fact, UT("DecideMatchComplaintAsync", 'A', "Khiếu nại trận đang mở", "Người không phải Ban tổ chức quyết định", "403", "Chỉ Ban tổ chức của giải mới được quyết định khiếu nại trận.")]
    public async Task Decide_notOrganizer() { var (_, _, _, rep) = await Complaint(); Is(await R.DecideMatchComplaintAsync((await User()).Id, rep, new() { Decision = "ACCEPT", Note = "x" }), 403); }

    [Fact, UT("EscalateMatchComplaintAsync", 'N', "Ban tổ chức vừa bác khiếu nại", "Người khiếu nại chuyển Admin",
        "200; đơn chờ Admin; Elo của trận chưa tính; Admin đóng xong thì lần chạy sau tính Elo", "Đã chuyển khiếu nại lên Admin phân xử.")]
    public async Task Escalate_afterDecision_holdsEloUntilAdminCloses()
    {
        var (o, m, p2, rep) = await Complaint(); var admin = await User("Admin");
        Is(await R.DecideMatchComplaintAsync(o.Id, rep, new() { Decision = "REJECT", Note = "Giữ nguyên" }), 200);
        var r = await R.EscalateMatchComplaintAsync(p2.Id, rep, new() { Reason = "Video cho thấy bóng ra ngoài" });
        Is(r, 200, "chuyển khiếu nại lên Admin");
        Assert.True(r.Data!.IsEscalatedToAdmin); Assert.Equal(nameof(ReportStatus.OWNER_RESPONDED), r.Data.Status);
        await using (var db = Db()) Assert.True(await db.NotificationLogs.AnyAsync(n => n.UserId == admin.Id && n.ReferenceId == rep));

        await Tours.ProcessPendingRatingsAsync(Now.AddHours(1));
        await using (var db = Db()) Assert.Null((await db.BracketMatches.FindAsync(m))!.RatingAppliedAt);

        Is(await R.AdminResolveReportAsync(admin.Id, rep, new() { Decision = "REJECT", AdminNote = "Đồng ý với Ban tổ chức" }), 200);
        await using (var db = Db()) Assert.NotNull((await db.SystemReports.FindAsync(rep))!.EscalationClosedAt);
        await Tours.ProcessPendingRatingsAsync(Now.AddHours(1));
        await using (var db = Db()) Assert.NotNull((await db.BracketMatches.FindAsync(m))!.RatingAppliedAt);
    }

    [Fact, UT("EscalateMatchComplaintAsync", 'B', "Ban tổ chức ra quyết định 25 giờ trước", "Người khiếu nại chuyển Admin", "400", "Đã quá 24 giờ kể từ khi Ban tổ chức ra quyết định")]
    public async Task Escalate_decisionTooOld()
    {
        var (o, _, p2, rep) = await Complaint();
        Is(await R.DecideMatchComplaintAsync(o.Id, rep, new() { Decision = "REJECT", Note = "Giữ nguyên" }), 200);
        await Edit(rep, r => r.OrganizerDecidedAt = Now.AddHours(-25));
        Is(await R.EscalateMatchComplaintAsync(p2.Id, rep, new() { Reason = "x" }), 400, "quá 24 giờ");
    }

    [Fact, UT("EscalateMatchComplaintAsync", 'B', "Ban tổ chức chưa xử lý, khiếu nại mới gửi", "Chuyển Admin ngay", "400; quá 24 giờ chưa xử lý thì chuyển được (đơn PENDING)", "Ban tổ chức còn thời hạn xử lý")]
    public async Task Escalate_organizerSilent()
    {
        var (_, _, p2, rep) = await Complaint();
        Is(await R.EscalateMatchComplaintAsync(p2.Id, rep, new() { Reason = "Ban tổ chức không trả lời" }), 400, "còn thời hạn");
        await Edit(rep, r => r.CreatedAt = Now.AddHours(-25));
        var r = await R.EscalateMatchComplaintAsync(p2.Id, rep, new() { Reason = "Ban tổ chức không trả lời" });
        Is(r, 200); Assert.Equal(nameof(ReportStatus.PENDING), r.Data!.Status);
    }

    [Fact, UT("EscalateMatchComplaintAsync", 'A', "Ban tổ chức đã quyết định", "Người không phải người khiếu nại chuyển Admin", "403", "Chỉ người khiếu nại mới được yêu cầu Admin phân xử.")]
    public async Task Escalate_notReporter()
    {
        var (o, _, _, rep) = await Complaint();
        Is(await R.DecideMatchComplaintAsync(o.Id, rep, new() { Decision = "REJECT", Note = "x" }), 200);
        Is(await R.EscalateMatchComplaintAsync(o.Id, rep, new() { Reason = "x" }), 403);
    }

    [Fact, UT("ResolveMatchComplaintAsync", 'N', "Khiếu nại trận đang mở", "BTC đóng bằng resolve (KEEP_SCORE)",
        "200; ghi nhận là quyết định của BTC (không phải Admin); người khiếu nại vẫn chuyển Admin được; danh sách khiếu nại hiện kết luận", "Đã giữ nguyên tỉ số và đóng khiếu nại.")]
    public async Task OrganizerResolve_stillEscalatable()
    {
        var (o, _, p2, rep) = await Complaint();
        Guid tour; await using (var db = Db()) tour = (await db.BracketMatches.FindAsync((await db.SystemReports.FindAsync(rep))!.TargetObjectId))!.TournamentId;
        Is(await Tours.ResolveMatchComplaintAsync(o.Id, rep, new() { Action = "KEEP_SCORE", Note = "Tỉ số đúng" }), 200);
        await using (var db = Db())
        {
            var r = (await db.SystemReports.FindAsync(rep))!;
            Assert.Equal(ReportStatus.REJECTED, r.Status); Assert.NotNull(r.OrganizerDecidedAt); Assert.Null(r.ResolvedByAdminId); Assert.Null(r.AdminNote);
        }
        var list = (List<SEP490_SPORTNEXUS_BE.Services.ResponseModel.MatchComplaintResponse>)(await Tours.GetMatchComplaintsAsync(o.Id, tour, "ALL")).Data!;
        Assert.Equal("Tỉ số đúng", list.Single(c => c.Id == rep).ResolutionNote);
        Is(await R.EscalateMatchComplaintAsync(p2.Id, rep, new() { Reason = "Không đồng ý" }), 200);
    }

    [Fact, UT("ResolveMatchComplaintAsync", 'A', "Khiếu nại đã chuyển Admin", "BTC đóng bằng resolve", "400", "Khiếu nại đã được chuyển Admin phân xử, Ban tổ chức không thể thay đổi quyết định.")]
    public async Task OrganizerResolve_afterEscalation_rejected()
    {
        var (o, _, p2, rep) = await Complaint();
        Is(await R.DecideMatchComplaintAsync(o.Id, rep, new() { Decision = "REJECT", Note = "x" }), 200);
        Is(await R.EscalateMatchComplaintAsync(p2.Id, rep, new() { Reason = "Không đồng ý" }), 200);
        Is(await Tours.ResolveMatchComplaintAsync(o.Id, rep, new() { Action = "KEEP_SCORE" }), 400, "chuyển Admin");
    }

    [Fact, UT("ResolveMatchComplaintAsync", 'N', "Khiếu nại đã chuyển Admin", "Admin đóng bằng resolve (KEEP_SCORE)", "200; ghi nhận Admin đã đóng yêu cầu phân xử; job sau tính Elo của trận")]
    public async Task AdminResolve_closesEscalation_releasesElo()
    {
        var (o, m, p2, rep) = await Complaint(); var admin = await User("Admin");
        Is(await R.DecideMatchComplaintAsync(o.Id, rep, new() { Decision = "REJECT", Note = "x" }), 200);
        Is(await R.EscalateMatchComplaintAsync(p2.Id, rep, new() { Reason = "Không đồng ý" }), 200);
        Is(await Tours.ResolveMatchComplaintAsync(admin.Id, rep, new() { Action = "KEEP_SCORE", Note = "Đồng ý với BTC" }, isAdmin: true), 200);
        await using (var db = Db())
        {
            var r = (await db.SystemReports.FindAsync(rep))!;
            Assert.NotNull(r.EscalationClosedAt); Assert.Equal(admin.Id, r.ResolvedByAdminId);
        }
        await Tours.ProcessPendingRatingsAsync(Now.AddHours(1));
        await using (var db = Db()) Assert.NotNull((await db.BracketMatches.FindAsync(m))!.RatingAppliedAt);
    }

    [Fact, UT("GetMatchComplaintsAsync", 'N', "Giải có 1 khiếu nại trận đang mở", "BTC / Admin lấy danh sách (mặc định OPEN), người ngoài lấy",
        "200 có khiếu nại; sau khi đóng thì OPEN rỗng, ALL vẫn có; người ngoài 403")]
    public async Task GetMatchComplaints_openFilterAndAccess()
    {
        var (o, m, _, rep) = await Complaint(); var admin = await User("Admin");
        Guid tour; await using (var db = Db()) tour = (await db.BracketMatches.FindAsync(m))!.TournamentId;
        List<SEP490_SPORTNEXUS_BE.Services.ResponseModel.MatchComplaintResponse> List(SEP490_SPORTNEXUS_BE.Services.ResponseModel.ApiResponse<object?> r) => (List<SEP490_SPORTNEXUS_BE.Services.ResponseModel.MatchComplaintResponse>)r.Data!;

        Assert.Equal(m, List(await Tours.GetMatchComplaintsAsync(o.Id, tour, null)).Single(c => c.Id == rep).MatchId);
        Assert.Contains(List(await Tours.GetMatchComplaintsAsync(admin.Id, tour, null, isAdmin: true)), c => c.Id == rep);
        Is(await Tours.GetMatchComplaintsAsync((await User()).Id, tour, null), 403);

        Is(await Tours.ResolveMatchComplaintAsync(o.Id, rep, new() { Action = "KEEP_SCORE" }), 200);
        Assert.Empty(List(await Tours.GetMatchComplaintsAsync(o.Id, tour, "OPEN")));
        Assert.Contains(List(await Tours.GetMatchComplaintsAsync(o.Id, tour, "ALL")), c => c.Id == rep);
    }

    [Fact, UT("ResolveMatchComplaintAsync", 'N', "Khiếu nại trận đang mở (chưa chuyển Admin)", "BTC đóng bằng KEEP_SCORE, chạy job Elo",
        "Khi khiếu nại còn mở: Elo chưa tính; đóng xong: lần chạy job sau hết hạn khiếu nại tính Elo theo tỉ số cũ")]
    public async Task OrganizerKeepScore_releasesElo()
    {
        var (o, m, p2, rep) = await Complaint();
        await ApplyRatings();
        await using (var db = Db()) Assert.Null((await db.BracketMatches.FindAsync(m))!.RatingAppliedAt);

        Is(await Tours.ResolveMatchComplaintAsync(o.Id, rep, new() { Action = "KEEP_SCORE" }), 200, "giữ nguyên tỉ số");
        Assert.True(await ApplyRatings() >= 1);
        await using (var db = Db())
        {
            var match = await db.BracketMatches.Include(x => x.Tournament).FirstAsync(x => x.Id == m);
            Assert.NotNull(match.RatingAppliedAt);
            // Người khiếu nại thua theo tỉ số cũ 3 - 1: bị trừ Elo
            Assert.True((await db.SportRatings.FirstAsync(r => r.OwnerId == p2.Id && r.OwnerType == SEP490_SPORTNEXUS_BE.Services.Helpers.EloRules.OwnerUser
                && r.RatingType == SEP490_SPORTNEXUS_BE.Services.Helpers.EloRules.Personal && r.SportCategoryId == match.Tournament.CategoryId)).Rating < 1000);
        }
    }

    /// <summary>Bảng 4 người: bán kết (MatchIndex 2) đã có kết quả đấu thủ 1 thắng 3 - 1, đấu thủ 2 khiếu nại</summary>
    async Task<(Account organizer, Guid child, Guid semi, Guid p1, Guid p2, Account reporter, Guid report, Guid sport)> SemiComplaint()
    {
        var (o, _, sport, child) = await Tour(max: 4);
        for (int i = 0; i < 4; i++) Is(await Tours.RegisterTournamentAsync((await User()).Id, child, null), 200);
        Is(await Tours.GenerateBracketAsync(child, o.Id), 200);
        BracketMatch semi; await using (var db = Db()) semi = await db.BracketMatches.Include(x => x.Participant2).FirstAsync(x => x.TournamentId == child && x.MatchIndex == 2);
        Is(await Tours.UpdateScoreAndAdvanceAsync(o.Id, semi.Id, new() { ScoreP1 = 3, ScoreP2 = 1 }), 200);
        var reporter = semi.Participant2!.UserId!.Value;
        var r = await R.CreateReportAsync(reporter, new() { TargetType = "MATCH", TargetObjectId = semi.Id, Reason = "WRONG_MATCH_RESULT", Description = "Nhập ngược tỉ số" });
        Is(r, 201);
        await using var db2 = Db();
        return (o, child, semi.Id, semi.Participant1Id!.Value, semi.Participant2Id!.Value, (await db2.Accounts.FindAsync(reporter))!, r.Data!.Id, sport.Id);
    }

    [Fact, UT("ResolveMatchComplaintAsync", 'N', "Khiếu nại bán kết đang mở, đấu thủ 1 đã được đẩy vào chung kết", "BTC đóng bằng UPDATE_SCORE, tỉ số mới 1 - 3",
        "200; đơn RESOLVED_NO_REFUND; đấu thủ 2 thắng và thay chỗ ở chung kết; Elo tính theo tỉ số mới 15 phút sau khi sửa", "Đã sửa tỉ số và đóng khiếu nại.")]
    public async Task OrganizerUpdateScore_changesWinnerAndElo()
    {
        var (o, child, semi, p1, p2, reporter, rep, sport) = await SemiComplaint();
        Is(await Tours.ResolveMatchComplaintAsync(o.Id, rep, new() { Action = "UPDATE_SCORE", Score = new() { ScoreP1 = 1, ScoreP2 = 3 }, Note = "Đã xem lại biên bản" }), 200, "sửa tỉ số");

        await using (var db = Db())
        {
            var r = (await db.SystemReports.FindAsync(rep))!;
            Assert.Equal(ReportStatus.RESOLVED_NO_REFUND, r.Status); Assert.Equal("Đã xem lại biên bản", r.OrganizerDecisionNote);
            Assert.Equal(p2, (await db.BracketMatches.FindAsync(semi))!.WinnerId);
            var final = await db.BracketMatches.FirstAsync(x => x.TournamentId == child && x.MatchIndex == 1);
            Assert.Equal(p2, final.Participant1Id);
        }

        // Sửa tỉ số mở lại hạn khiếu nại 15 phút: chưa tính Elo trước hạn
        await Tours.ProcessPendingRatingsAsync(Now.AddMinutes(5));
        await using (var db = Db()) Assert.Null((await db.BracketMatches.FindAsync(semi))!.RatingAppliedAt);

        await ApplyRatings();
        await using (var db = Db())
        {
            Assert.NotNull((await db.BracketMatches.FindAsync(semi))!.RatingAppliedAt);
            int Elo(Guid pid) => db.SportRatings.First(x => x.OwnerType == SEP490_SPORTNEXUS_BE.Services.Helpers.EloRules.OwnerUser && x.RatingType == SEP490_SPORTNEXUS_BE.Services.Helpers.EloRules.Personal
                && x.SportCategoryId == sport && x.OwnerId == db.TournamentParticipants.Where(p => p.Id == pid).Select(p => p.UserId!.Value).First()).Rating;
            Assert.True(Elo(p2) > 1000); Assert.True(Elo(p1) < 1000);
        }
        await using (var db = Db()) Assert.True(await db.NotificationLogs.AnyAsync(n => n.UserId == reporter.Id && n.Title.Contains("Khiếu nại kết quả trận đã được xử lý")));
    }

    [Fact, UT("ResolveMatchComplaintAsync", 'A', "Khiếu nại trận đang mở", "Action = UPDATE_SCORE, không gửi score / Action = \"ACCEPT\"", "400",
        "Vui lòng nhập tỉ số mới (score) khi sửa tỉ số. / Hành động chỉ nhận: KEEP_SCORE, UPDATE_SCORE.")]
    public async Task Resolve_badInput()
    {
        var (o, _, _, rep) = await Complaint();
        Is(await Tours.ResolveMatchComplaintAsync(o.Id, rep, new() { Action = "UPDATE_SCORE" }), 400, "tỉ số mới");
        Is(await Tours.ResolveMatchComplaintAsync(o.Id, rep, new() { Action = "ACCEPT" }), 400, "KEEP_SCORE, UPDATE_SCORE");
        Is(await Tours.ResolveMatchComplaintAsync((await User()).Id, rep, new() { Action = "KEEP_SCORE" }), 403);
    }

    [Fact, UT("DecideMatchComplaintAsync", 'A', "Khiếu nại đã chuyển Admin", "Ban tổ chức quyết định lại", "400", "Khiếu nại đã được chuyển Admin phân xử, Ban tổ chức không thể thay đổi quyết định.")]
    public async Task Decide_afterEscalation()
    {
        var (o, _, p2, rep) = await Complaint();
        Is(await R.DecideMatchComplaintAsync(o.Id, rep, new() { Decision = "REJECT", Note = "x" }), 200);
        Is(await R.EscalateMatchComplaintAsync(p2.Id, rep, new() { Reason = "Không đồng ý" }), 200);
        Is(await R.DecideMatchComplaintAsync(o.Id, rep, new() { Decision = "ACCEPT", Note = "Đổi ý" }), 400, "chuyển Admin");
    }
}
