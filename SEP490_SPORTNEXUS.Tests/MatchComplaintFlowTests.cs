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
        var staff = new TournamentStaff { Id = Guid.NewGuid(), TournamentId = m.Tournament.ParentTournamentId ?? m.TournamentId, FullName = "Trọng tài", Phone = Phone(), Role = TournamentStaffRoles.Referee, AccountId = u.Id };
        db.TournamentStaffs.Add(staff);
        db.MatchOfficials.Add(new MatchOfficial { Id = Guid.NewGuid(), BracketMatchId = match, TournamentStaffId = staff.Id });
        await db.SaveChangesAsync();
        return u;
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

    [Fact, UT("DecideMatchComplaintAsync", 'A', "Khiếu nại đã chuyển Admin", "Ban tổ chức quyết định lại", "400", "Khiếu nại đã được chuyển Admin phân xử, Ban tổ chức không thể thay đổi quyết định.")]
    public async Task Decide_afterEscalation()
    {
        var (o, _, p2, rep) = await Complaint();
        Is(await R.DecideMatchComplaintAsync(o.Id, rep, new() { Decision = "REJECT", Note = "x" }), 200);
        Is(await R.EscalateMatchComplaintAsync(p2.Id, rep, new() { Reason = "Không đồng ý" }), 200);
        Is(await R.DecideMatchComplaintAsync(o.Id, rep, new() { Decision = "ACCEPT", Note = "Đổi ý" }), 400, "chuyển Admin");
    }
}
