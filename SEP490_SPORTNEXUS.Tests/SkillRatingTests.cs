using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.Implementations;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Bộ câu trả lời mẫu cho khảo sát toàn diện</summary>
internal static class Answers
{
    public static Dictionary<string, string> Of(string years, string freq, string session, string context, string coaching, string level, string best, string recent, string self) => new()
    {
        ["YEARS"] = years, ["FREQUENCY"] = freq, ["SESSION"] = session, ["CONTEXT"] = context, ["COACHING"] = coaching,
        ["TOURNAMENT_LEVEL"] = level, ["BEST_RESULT"] = best, ["RECENT_TOURNAMENTS"] = recent, ["SELF_LEVEL"] = self
    };

    public static Dictionary<string, int> Tech(params int[] s) => s.Select((v, i) => (v, i)).ToDictionary(x => $"TECH_{x.i + 1}", x => x.v);

    /// <summary>29 điểm → Elo 1174</summary>
    public static Dictionary<string, string> Mid() => Of("1_3Y", "TWO_THREE", "1_2H", "CLUB", "NONE", "LOCAL", "PARTICIPATED", "ONE_TWO", "INTERMEDIATE");
    /// <summary>Kết hợp Tech(5,5,5,5,5): 95 điểm → Elo 1570</summary>
    public static Dictionary<string, string> Max() => Of("OVER_5Y", "FOUR_PLUS", "OVER_2H", "TEAM_TRAINING", "LONG", "NATIONAL", "CHAMPION", "SIX_PLUS", "PROFESSIONAL");
    /// <summary>Kết hợp Tech(4,4,4,4,4): mới chơi nhưng tự nhận giỏi, 12 điểm → Elo 1072, 3 cờ mâu thuẫn</summary>
    public static Dictionary<string, string> Inflated() => Of("UNDER_6M", "RARELY", "UNDER_1H", "FRIENDS", "NONE", "NONE", "NONE", "ZERO", "PROFESSIONAL");
}

public class SkillAssessmentRulesTests
{
    [Fact, UT("Score", 'N', "", "Câu trả lời trung bình, tự chấm kỹ thuật 1", "29 điểm, Elo 1174, không cờ")]
    public void Score_01()
    {
        var r = SkillAssessmentRules.Score(Answers.Mid(), Answers.Tech(1, 1, 1, 1, 1), "BADMINTON");
        Assert.Equal(29, r.Score); Assert.Equal(1174, r.ComputedRating); Assert.Empty(r.Flags);
    }

    [Fact, UT("Score", 'B', "", "Mọi câu ở mức cao nhất, tự chấm 5 mọi kỹ thuật", "95 điểm (kỹ thuật × 0.8), Elo 1570, cờ \"Tự chấm tối đa\"")]
    public void Score_max()
    {
        var r = SkillAssessmentRules.Score(Answers.Max(), Answers.Tech(5, 5, 5, 5, 5), "BADMINTON");
        Assert.Equal(95, r.Score); Assert.Equal(1570, r.ComputedRating); Assert.Contains(r.Flags, f => f.Contains("tối đa"));
    }

    [Fact, UT("Score", 'A', "", "Mới chơi dưới 6 tháng, chưa đánh giải nhưng tự nhận giỏi và chấm kỹ thuật 4", "12 điểm, Elo 1072, 3 cờ mâu thuẫn")]
    public void Score_inflated()
    {
        var r = SkillAssessmentRules.Score(Answers.Inflated(), Answers.Tech(4, 4, 4, 4, 4), "BADMINTON");
        Assert.Equal(12, r.Score); Assert.Equal(1072, r.ComputedRating); Assert.Equal(3, r.Flags.Count);
    }

    [Fact, UT("Validate", 'A', "", "Chưa từng đánh giải nhưng khai vô địch", "Báo lỗi mâu thuẫn")]
    public void Validate_contradiction()
    {
        var a = Answers.Mid(); a["TOURNAMENT_LEVEL"] = "NONE"; a["BEST_RESULT"] = "CHAMPION";
        Assert.Contains("chưa từng đánh giải", SkillAssessmentRules.Validate(a, Answers.Tech(1, 1, 1, 1, 1), "BADMINTON"));
    }

    [Fact, UT("Validate", 'A', "", "Thiếu điểm kỹ thuật TECH_5", "Báo lỗi kỹ thuật")]
    public void Validate_missingTechnique() => Assert.Contains("TECH_5", SkillAssessmentRules.Validate(Answers.Mid(), Answers.Tech(1, 1, 1, 1), "TENNIS"));

    [Fact, UT("TechniquesOf", 'N', "", "Môn bóng đá", "5 kỹ thuật bóng đá, có \"Dứt điểm\"")]
    public void TechniquesOf_01() { var t = SkillAssessmentRules.TechniquesOf("FOOTBALL"); Assert.Equal(5, t.Count); Assert.Contains(t, x => x.Text == "Dứt điểm"); }

    [Fact, UT("KFactor", 'N', "", "Trận thường, 4 trận (5 trận đầu)", "35 × 2 = 70")]
    public void KFactor_early() => Assert.Equal(70, EloRules.KFactor(false, 4));

    [Fact, UT("LevelOf", 'B', "", "1099 / 1100 / 1500", "BEGINNER / INTERMEDIATE / PROFESSIONAL")]
    public void LevelOf_01() { Assert.Equal("BEGINNER", EloRules.LevelOf(1099)); Assert.Equal("INTERMEDIATE", EloRules.LevelOf(1100)); Assert.Equal("PROFESSIONAL", EloRules.LevelOf(1500)); }
}

public class SkillRatingServiceTests(DbFixture fx) : TeamBase(fx)
{
    ISkillRatingService S => Svc<ISkillRatingService>();

    async Task<SportRating?> Personal(Guid userId, Guid sportId)
    {
        await using var db = Db();
        return await db.SportRatings.AsNoTracking().FirstOrDefaultAsync(r => r.OwnerType == EloRules.OwnerUser && r.OwnerId == userId && r.SportCategoryId == sportId && r.RatingType == EloRules.Personal);
    }

    async Task<(Account user, Guid sport)> Fresh() { var s = await Sport(); return (await User(rated: false), s.Id); }

    [Fact, UT("GetFormAsync", 'N', "Người chơi chưa làm khảo sát môn này", "sportCategoryId", "200; 9 câu chung + 5 kỹ thuật, được làm (BlockedReason = null)", "Success")]
    public async Task GetFormAsync_01()
    {
        var (u, s) = await Fresh(); var r = await S.GetFormAsync(u.Id, s); Is(r, 200);
        Assert.Equal(14, r.Data!.Questions.Count); Assert.Null(r.Data.BlockedReason); Assert.Null(r.Data.Current);
    }

    [Fact, UT("SubmitAsync", 'N', "Chưa có Elo môn này", "Câu trả lời trung bình (29 điểm)", "201; Elo cá nhân 1174, trình độ môn INTERMEDIATE")]
    public async Task SubmitAsync_01()
    {
        var (u, s) = await Fresh();
        Is(await S.SubmitAsync(u.Id, s, new() { Answers = Answers.Mid(), Techniques = Answers.Tech(1, 1, 1, 1, 1) }), 201, "1174");
        Assert.Equal(1174, (await Personal(u.Id, s))!.Rating);
        await using var db = Db(); Assert.Equal("INTERMEDIATE", (await db.UserSportProfiles.FirstAsync(p => p.UserId == u.Id && p.SportCategoryId == s)).SkillLevel);
    }

    [Fact, UT("SubmitAsync", 'B', "Chưa có Elo", "Điểm cao nhất (1570), không gửi bằng chứng", "201; Elo khởi đầu bị giới hạn 1400, nhắc gửi bằng chứng", "... cần gửi bằng chứng thành tích ...")]
    public async Task SubmitAsync_capNoEvidence()
    {
        var (u, s) = await Fresh();
        var r = await S.SubmitAsync(u.Id, s, new() { Answers = Answers.Max(), Techniques = Answers.Tech(5, 5, 5, 5, 5) }); Is(r, 201, "bằng chứng");
        Assert.Equal(1400, (await Personal(u.Id, s))!.Rating); Assert.Equal("NONE", r.Data!.EvidenceStatus);
    }

    [Fact, UT("ReviewAssessmentAsync", 'N', "Khảo sát 1570 điểm có bằng chứng, đang giữ 1400 chờ duyệt", "Admin duyệt", "200; Elo cá nhân lên 1570")]
    public async Task ReviewAssessmentAsync_approve()
    {
        var (u, s) = await Fresh();
        var r = await S.SubmitAsync(u.Id, s, new() { Answers = Answers.Max(), Techniques = Answers.Tech(5, 5, 5, 5, 5), EvidenceUrls = new() { "https://img.ut.vn/cup.jpg" } });
        Is(r, 201); Assert.Equal("PENDING", r.Data!.EvidenceStatus);
        Is(await S.ReviewAssessmentAsync((await User("Admin")).Id, r.Data.Id, new() { Approve = true }), 200);
        Assert.Equal(1570, (await Personal(u.Id, s))!.Rating);
    }

    [Fact, UT("ReviewAssessmentAsync", 'A', "Khảo sát không có bằng chứng chờ duyệt", "Admin duyệt", "400", "Khảo sát này không có bằng chứng chờ duyệt.")]
    public async Task ReviewAssessmentAsync_notPending()
    {
        var (u, s) = await Fresh(); var r = await S.SubmitAsync(u.Id, s, new() { Answers = Answers.Mid(), Techniques = Answers.Tech(1, 1, 1, 1, 1) });
        Is(await S.ReviewAssessmentAsync((await User("Admin")).Id, r.Data!.Id, new() { Approve = true }), 400, "không có bằng chứng");
    }

    [Fact, UT("GetMyAssessmentsAsync", 'N', "Đã làm 2 lần (lần đầu cách đây 100 ngày)", "history = true", "200 + 2 lần, mới nhất trước; history = false: 1 lần")]
    public async Task GetMyAssessmentsAsync_history()
    {
        var (u, s) = await Fresh(); var req = new SubmitSkillAssessmentRequest { Answers = Answers.Mid(), Techniques = Answers.Tech(1, 1, 1, 1, 1) };
        Is(await S.SubmitAsync(u.Id, s, req), 201);
        await using (var db = Db()) { foreach (var a in db.SkillAssessments.Where(x => x.UserId == u.Id)) a.CreatedAt = a.CreatedAt.AddDays(-100); await db.SaveChangesAsync(); }
        Is(await S.SubmitAsync(u.Id, s, req), 201);
        var all = (await S.GetMyAssessmentsAsync(u.Id, true, s)).Data!; Assert.Equal(2, all.Count); Assert.True(all[0].CreatedAt > all[1].CreatedAt);
        Assert.Single((await S.GetMyAssessmentsAsync(u.Id)).Data!);
    }

    [Fact, UT("GetAssessmentsAsync", 'N', "Người chơi làm khảo sát không có bằng chứng", "evidenceStatus = ALL, userId", "200 + 1 khảo sát (mặc định PENDING thì không thấy)")]
    public async Task GetAssessmentsAsync_all()
    {
        var (u, s) = await Fresh(); Is(await S.SubmitAsync(u.Id, s, new() { Answers = Answers.Mid(), Techniques = Answers.Tech(1, 1, 1, 1, 1) }), 201);
        Assert.Single((await S.GetAssessmentsAsync("ALL", u.Id)).Data!);
        Assert.Empty((await S.GetAssessmentsAsync(null, u.Id)).Data!);
    }

    [Fact, UT("SubmitAsync", 'A', "Đã làm khảo sát môn này hôm nay", "Làm lại", "400", "Mỗi môn chỉ làm lại khảo sát sau 90 ngày ...")]
    public async Task SubmitAsync_retake()
    {
        var (u, s) = await Fresh(); var req = new SubmitSkillAssessmentRequest { Answers = Answers.Mid(), Techniques = Answers.Tech(1, 1, 1, 1, 1) };
        Is(await S.SubmitAsync(u.Id, s, req), 201); Is(await S.SubmitAsync(u.Id, s, req), 400, "90 ngày");
    }

    [Fact, UT("SubmitAsync", 'A', "Đã có 3 trận giải tính Elo", "Làm khảo sát", "400", "Bạn đã có trận giải tính Elo ...")]
    public async Task SubmitAsync_rated()
    {
        var u = await User(); var s = await Sport(); await SetElo(u.Id, s.Id, 1200, 3);
        Is(await S.SubmitAsync(u.Id, s.Id, new() { Answers = Answers.Mid(), Techniques = Answers.Tech(1, 1, 1, 1, 1) }), 400, "trận giải");
    }

    [Fact, UT("SubmitAsync", 'B', "Chưa có Elo", "Mới chơi, chưa đánh giải nhưng tự nhận giỏi", "201; Elo 1072, hồ sơ Elo bị gắn cờ mâu thuẫn")]
    public async Task SubmitAsync_inflated()
    {
        var (u, s) = await Fresh();
        Is(await S.SubmitAsync(u.Id, s, new() { Answers = Answers.Inflated(), Techniques = Answers.Tech(4, 4, 4, 4, 4) }), 201, "mâu thuẫn");
        var r = await Personal(u.Id, s); Assert.Equal(1072, r!.Rating); Assert.True(r.IsFlagged);
    }

    [Fact, UT("SubmitAsync", 'A', "", "Thiếu câu SELF_LEVEL", "400", "Câu \"Bạn tự đánh giá trình độ của mình?\" chỉ nhận ...")]
    public async Task SubmitAsync_invalid()
    {
        var (u, s) = await Fresh(); var a = Answers.Mid(); a.Remove("SELF_LEVEL");
        Is(await S.SubmitAsync(u.Id, s, new() { Answers = a, Techniques = Answers.Tech(1, 1, 1, 1, 1) }), 400, "tự đánh giá");
    }

    /// <summary>Chung kết 2 đội 2 người đã có kết quả. Trả về (trận, người bị đánh giá ở đội thắng, đồng đội, 2 đối thủ, môn)</summary>
    async Task<(Guid match, Account target, Account mate, Account opp1, Account opp2, Guid sport)> TeamFinal()
    {
        var (o, _, s, _, child) = await Tour(TournamentCategoryType.PREMADE_TEAMS, max: 2);
        var m1 = await User(); var (c1, t1) = await Team(m1); var m2 = await User(); var (c2, t2) = await Team(m2);
        Is(await Tours.RegisterTournamentAsync(c1.Id, child, t1), 200); Is(await Tours.RegisterTournamentAsync(c2.Id, child, t2), 200);
        Is(await Tours.GenerateBracketAsync(child, o.Id), 200);
        Guid m, winner; await using (var db = Db()) { var mt = await db.BracketMatches.Include(x => x.Participant1).FirstAsync(x => x.TournamentId == child); m = mt.Id; winner = mt.Participant1!.TeamId!.Value; }
        Is(await Tours.UpdateScoreAndAdvanceAsync(o.Id, m, new() { ScoreP1 = 3, ScoreP2 = 0 }), 200);
        return winner == t1 ? (m, c1, m1, c2, m2, s.Id) : (m, c2, m2, c1, m1, s.Id);
    }

    [Fact, UT("SubmitFeedbackAsync", 'N', "Chung kết đội 2v2 đã đá", "Đồng đội + 2 đối thủ cùng đánh giá HIGHER cho 1 người", "Lượt 1, 2: 201, Elo chưa đổi; lượt 3: Elo +50 và gắn cờ")]
    public async Task SubmitFeedbackAsync_threeHigher()
    {
        var (m, target, mate, o1, o2, s) = await TeamFinal(); int before = (await Personal(target.Id, s))!.Rating;
        Is(await S.SubmitFeedbackAsync(mate.Id, new() { RevieweeId = target.Id, ContextId = m, Verdict = "higher" }), 201);
        Is(await S.SubmitFeedbackAsync(o1.Id, new() { RevieweeId = target.Id, ContextId = m, Verdict = "HIGHER" }), 201);
        Assert.Equal(before, (await Personal(target.Id, s))!.Rating);
        Is(await S.SubmitFeedbackAsync(o2.Id, new() { RevieweeId = target.Id, ContextId = m, Verdict = "HIGHER" }), 201);
        var r = await Personal(target.Id, s); Assert.Equal(before + 50, r!.Rating); Assert.True(r.IsFlagged);
    }

    [Fact, UT("SubmitFeedbackAsync", 'B', "Chung kết đội 2v2 đã đá", "2 người nói HIGHER, 1 người nói ACCURATE", "Elo không đổi (HIGHER không nhiều hơn tổng ý khác)")]
    public async Task SubmitFeedbackAsync_mixed()
    {
        var (m, target, mate, o1, o2, s) = await TeamFinal(); int before = (await Personal(target.Id, s))!.Rating;
        await S.SubmitFeedbackAsync(mate.Id, new() { RevieweeId = target.Id, ContextId = m, Verdict = "HIGHER" });
        await S.SubmitFeedbackAsync(o1.Id, new() { RevieweeId = target.Id, ContextId = m, Verdict = "HIGHER" });
        await S.SubmitFeedbackAsync(o2.Id, new() { RevieweeId = target.Id, ContextId = m, Verdict = "ACCURATE" });
        Assert.Equal(before, (await Personal(target.Id, s))!.Rating);
    }

    [Fact, UT("SubmitFeedbackAsync", 'A', "Người không thi đấu trong trận", "Đánh giá 1 người trong trận", "403", "Chỉ người thi đấu trong trận mới được đánh giá trình độ nhau.")]
    public async Task SubmitFeedbackAsync_stranger()
    {
        var (m, target, _, _, _, _) = await TeamFinal();
        Is(await S.SubmitFeedbackAsync((await User()).Id, new() { RevieweeId = target.Id, ContextId = m, Verdict = "LOWER" }), 403);
    }

    [Fact, UT("SubmitFeedbackAsync", 'A', "Người đánh giá có Fair Play 40", "Đánh giá đối thủ", "403", "Điểm Fair Play dưới 50 nên đánh giá trình độ của bạn không được ghi nhận.")]
    public async Task SubmitFeedbackAsync_lowFairPlay()
    {
        var (m, target, _, o1, _, _) = await TeamFinal();
        await using (var db = Db()) await db.Accounts.Where(a => a.Id == o1.Id).ExecuteUpdateAsync(x => x.SetProperty(a => a.FairPlayScore, 40m));
        Is(await S.SubmitFeedbackAsync(o1.Id, new() { RevieweeId = target.Id, ContextId = m, Verdict = "LOWER" }), 403, "Fair Play");
    }

    [Fact, UT("SubmitFeedbackAsync", 'A', "Đã đánh giá người này trong trận", "Đánh giá lần 2", "409")]
    public async Task SubmitFeedbackAsync_duplicate()
    {
        var (m, target, mate, _, _, _) = await TeamFinal(); var req = new SkillFeedbackRequest { RevieweeId = target.Id, ContextId = m, Verdict = "ACCURATE" };
        Is(await S.SubmitFeedbackAsync(mate.Id, req), 201); Is(await S.SubmitFeedbackAsync(mate.Id, req), 409);
    }

    [Fact, UT("SubmitFeedbackAsync", 'A', "", "Verdict = \"MAYBE\"", "400", "Đánh giá chỉ nhận: LOWER, ACCURATE, HIGHER.")]
    public async Task SubmitFeedbackAsync_badVerdict() => Is(await S.SubmitFeedbackAsync((await User()).Id, new() { RevieweeId = Guid.NewGuid(), ContextId = Guid.NewGuid(), Verdict = "MAYBE" }), 400);

    [Fact, UT("PenalizeAsync", 'N', "Người chơi Elo 1000, Fair Play 100", "Admin phạt khai gian, Elo mới 1500", "200; Elo 1500, Fair Play 80, khảo sát môn bị khóa")]
    public async Task PenalizeAsync_01()
    {
        var u = await User(); var s = await Sport(); var r = await Personal(u.Id, s.Id);
        Is(await S.PenalizeAsync((await User("Admin")).Id, r!.Id, new() { NewRating = 1500, Reason = "Khai thấp để đánh giải ao làng" }), 200);
        var after = await Personal(u.Id, s.Id); Assert.Equal(1500, after!.Rating); Assert.True(after.IsAssessmentLocked);
        await using (var db = Db()) Assert.Equal(80m, (await db.Accounts.FindAsync(u.Id))!.FairPlayScore);
        Is(await S.SubmitAsync(u.Id, s.Id, new() { Answers = Answers.Mid(), Techniques = Answers.Tech(1, 1, 1, 1, 1) }), 400, "khóa");
    }

    [Fact, UT("PenalizeAsync", 'A', "", "Không nhập lý do", "400", "Vui lòng nhập lý do (tối đa 500 ký tự).")]
    public async Task PenalizeAsync_noReason()
    {
        var u = await User(); var s = await Sport(); var r = await Personal(u.Id, s.Id);
        Is(await S.PenalizeAsync((await User("Admin")).Id, r!.Id, new() { Reason = " " }), 400, "lý do");
    }

    [Fact, UT("ClearFlagAsync", 'N', "Hồ sơ Elo bị gắn cờ", "Admin bỏ cờ, rồi bỏ lần 2", "200; lần 2: 400", "Hồ sơ Elo này không bị gắn cờ.")]
    public async Task ClearFlagAsync_01()
    {
        var (u, s) = await Fresh(); await S.SubmitAsync(u.Id, s, new() { Answers = Answers.Inflated(), Techniques = Answers.Tech(4, 4, 4, 4, 4) });
        var r = await Personal(u.Id, s); var admin = (await User("Admin")).Id;
        Assert.Contains(((await S.GetFlaggedAsync()).Data!), x => x.RatingId == r!.Id);
        Is(await S.ClearFlagAsync(admin, r!.Id, null), 200); Is(await S.ClearFlagAsync(admin, r.Id, null), 400, "không bị gắn cờ");
    }
}

/// <summary>Admin quản lý bộ câu hỏi khảo sát toàn diện (lớp riêng vì sửa câu hỏi ảnh hưởng mọi khảo sát trong DB test)</summary>
public class SkillQuestionTests(DbFixture fx) : TeamBase(fx)
{
    ISkillRatingService S => Svc<ISkillRatingService>();

    async Task<(Account user, Guid sport)> Fresh() { var s = await Sport(); return (await User(rated: false), s.Id); }

    static SkillQuestionRequest Choice(string code, params (string Value, string Label, int Points)[] options) => new()
    {
        Code = code, Text = "Câu " + code, Type = "SINGLE_CHOICE", OrderIndex = 99,
        Options = options.Select(o => new SkillQuestionOptionRequest { Value = o.Value, Label = o.Label, Points = o.Points }).ToList()
    };

    [Fact, UT("CreateQuestionAsync", 'N', "A đã làm khảo sát (29/100 điểm, Elo 1174)", "Admin thêm câu chung EQUIPMENT (0 / 20 điểm); B làm khảo sát chọn 20 điểm", "201; form có 15 câu; A giữ Elo 1174; B: 49/120 → 41 điểm → Elo 1246, phiên bản form tăng", "Đã thêm câu hỏi...")]
    public async Task CreateQuestionAsync_affectsNewOnly()
    {
        var admin = await User("Admin"); var (a, sa) = await Fresh();
        var ra = await S.SubmitAsync(a.Id, sa, new() { Answers = Answers.Mid(), Techniques = Answers.Tech(1, 1, 1, 1, 1) }); Is(ra, 201, "1174");
        var created = await S.CreateQuestionAsync(admin.Id, Choice("EQUIPMENT", ("NONE", "Chưa có dụng cụ riêng", 0), ("OWN", "Có dụng cụ chuyên nghiệp", 20)));
        Is(created, 201);
        try
        {
            var (b, sb) = await Fresh();
            Assert.Equal(15, (await S.GetFormAsync(b.Id, sb)).Data!.Questions.Count);
            var ans = Answers.Mid(); ans["EQUIPMENT"] = "OWN";
            var rb = await S.SubmitAsync(b.Id, sb, new() { Answers = ans, Techniques = Answers.Tech(1, 1, 1, 1, 1) }); Is(rb, 201, "1246");
            await using var db = Db();
            var oldA = await db.SkillAssessments.FirstAsync(x => x.UserId == a.Id); Assert.Equal(1174, oldA.AssignedRating);
            Assert.True((await db.SkillAssessments.FirstAsync(x => x.UserId == b.Id)).FormVersion > oldA.FormVersion);
            var (c, sc) = await Fresh();
            Is(await S.SubmitAsync(c.Id, sc, new() { Answers = Answers.Mid(), Techniques = Answers.Tech(1, 1, 1, 1, 1) }), 400, "EQUIPMENT");
        }
        finally { Is(await S.DeleteQuestionAsync(admin.Id, created.Data!.Id), 200); }
        var (d, sd) = await Fresh(); Assert.Equal(14, (await S.GetFormAsync(d.Id, sd)).Data!.Questions.Count);
    }

    [Fact, UT("UpdateQuestionAsync", 'N', "Câu kỹ thuật GENERIC TECH_1", "Đổi nội dung, maxPoints = 10", "200; form hiện nội dung mới", "Đã sửa câu hỏi...")]
    public async Task UpdateQuestionAsync_01()
    {
        var admin = await User("Admin");
        var q = (await S.GetQuestionsAsync("GENERIC")).Data!.Questions.First(x => x.Code == "TECH_1");
        var req = new SkillQuestionRequest { Code = "TECH_1", Text = "Kỹ thuật cơ bản (sửa)", Type = "SCALE_1_5", ScoringRule = "GENERIC", MaxPoints = 10, OrderIndex = q.OrderIndex };
        Is(await S.UpdateQuestionAsync(admin.Id, q.Id, req), 200);
        try
        {
            var (u, s) = await Fresh();
            Assert.Contains((await S.GetFormAsync(u.Id, s)).Data!.Questions, x => x.Code == "TECH_1" && x.Question.Contains("(sửa)"));
        }
        finally { req.Text = q.Text; req.MaxPoints = q.MaxPoints; Is(await S.UpdateQuestionAsync(admin.Id, q.Id, req), 200); }
    }

    [Fact, UT("CreateQuestionAsync", 'A', "Đã có câu chung YEARS", "Mã YEARS; câu 1 đáp án; câu SCALE_1_5 không có maxPoints; loại sai", "400", "Mã câu \"YEARS\" đã có... / cần từ 2 đến 10 đáp án / cần điểm tối đa / Loại câu chỉ nhận...")]
    public async Task CreateQuestionAsync_invalid()
    {
        var admin = await User("Admin");
        Is(await S.CreateQuestionAsync(admin.Id, Choice("YEARS", ("A", "a", 0), ("B", "b", 1))), 400, "đã có");
        Is(await S.CreateQuestionAsync(admin.Id, Choice("ONE_OPT", ("A", "a", 0))), 400, "2 đến 10");
        Is(await S.CreateQuestionAsync(admin.Id, new() { Code = "SC", Text = "x", Type = "SCALE_1_5" }), 400, "điểm tối đa");
        Is(await S.CreateQuestionAsync(admin.Id, new() { Code = "SC", Text = "x", Type = "TEXT" }), 400, "Loại câu");
        Is(await S.DeleteQuestionAsync(admin.Id, Guid.NewGuid()), 404);
    }
}
