using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.MasterData;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Luật của thể thức thi đấu (không cần DB): kiểm tra cấu hình, thời lượng, tỉ số theo thể thức</summary>
public class SportFormatRulesTests
{
    static readonly string[] Rules = { "BADMINTON", "TENNIS", "PICKLEBALL", "FOOTBALL", "BASKETBALL" };

    static SportScoringRules.Profile Legacy(string rule) => SportScoringRules.Resolve(rule, null);

    static SportFormat Format(string rule, string namePart) =>
        SportFormatRules.Defaults(Guid.NewGuid(), rule).First(f => f.Name.Contains(namePart));

    static SportFormatSnapshot Snap(string rule, string namePart) =>
        SportFormatRules.Snapshot(Format(rule, namePart), rule, rule, Legacy(rule));

    static SportScoringRules.Profile Profile(string rule, string namePart) => SportFormatRules.ToProfile(Snap(rule, namePart), Legacy(rule));

    static SportScoringRules.Result Eval(SportScoringRules.Profile p, int? t1, int? t2, params (int, int)[] periods) =>
        SportScoringRules.Evaluate(p, periods, t1, t2);

    [Fact, UT("Defaults / Validate", 'N', "5 môn có mẫu", "", "Mọi thể thức mẫu hợp lệ, mỗi môn đúng 1 mặc định; môn khác không có mẫu")]
    public void Defaults_valid_oneDefaultPerSport()
    {
        foreach (var rule in Rules)
        {
            var formats = SportFormatRules.Defaults(Guid.NewGuid(), rule);
            Assert.NotEmpty(formats);
            Assert.Single(formats, f => f.IsDefault);
            foreach (var f in formats) Assert.Null(SportFormatRules.Validate(f, Legacy(rule)));
        }
        Assert.Empty(SportFormatRules.Defaults(Guid.NewGuid(), "VOLLEYBALL"));
    }

    [Fact, UT("EstimateMinutes", 'N', "Thể thức mẫu", "Sân 7 / sân 11 / cầu lông đơn / bóng rổ 5x5",
        "66 = 2x(25+3)+10; 160 = 2x(45+5)+15 + 15 + 2x15; 64 = 3x20+2x2; 68 = 4x10+3x2 + 2 + 4x5")]
    public void EstimateMinutes_byFormat()
    {
        Assert.Equal(66, Snap("FOOTBALL", "Sân 7").EstimatedMatchMinutes);
        Assert.Equal(160, Snap("FOOTBALL", "Sân 11").EstimatedMatchMinutes);
        Assert.Equal(64, Snap("BADMINTON", "Đơn").EstimatedMatchMinutes);
        Assert.Equal(68, Snap("BASKETBALL", "5x5").EstimatedMatchMinutes);
        Assert.Contains("Thắng 2 trong 3 ván", Snap("BADMINTON", "Đơn").Summary);
        Assert.Contains("bù giờ tối đa 5 phút", Snap("FOOTBALL", "Sân 11").Summary);
    }

    [Theory, UT("Evaluate (thể thức cầu lông 3 ván 21, trần 30)", 'N', "", "21-19 21-10 / 20-22 30-29 21-5", "Hợp lệ, bên thắng đúng")]
    [InlineData(21, 19, 21, 10, 0, 0, 1)]
    [InlineData(20, 22, 30, 29, 21, 5, 1)]
    public void Badminton_valid(int a1, int b1, int a2, int b2, int a3, int b3, int winner)
    {
        var periods = new List<(int, int)> { (a1, b1), (a2, b2) };
        if (a3 + b3 > 0) periods.Add((a3, b3));
        var r = SportScoringRules.Evaluate(Profile("BADMINTON", "Đơn"), periods, null, null);
        Assert.Null(r.Error); Assert.Equal(winner, r.WinnerSide);
    }

    [Theory, UT("Evaluate (thể thức cầu lông 3 ván 21)", 'A', "", "22-21 / 31-29 / 21-10 + 21-10 + 21-10 / chỉ 1 ván", "Lỗi")]
    [InlineData("cách biệt 2", 21, 20)]
    [InlineData("tối đa 30", 31, 29)]
    public void Badminton_invalidGame(string msg, int a, int b)
    {
        var r = Eval(Profile("BADMINTON", "Đơn"), null, null, (a, b), (21, 0));
        Assert.Contains(msg, r.Error);
    }

    [Fact, UT("Evaluate (thể thức cầu lông 3 ván 21)", 'A', "", "Thắng 2 ván rồi còn nhập ván 3 / chỉ nhập 1 ván", "Lỗi: trận đã kết thúc / chưa đủ 2 ván")]
    public void Badminton_setsToWin()
    {
        var p = Profile("BADMINTON", "Đơn");
        Assert.Contains("đã kết thúc", Eval(p, null, null, (21, 1), (21, 2), (5, 21)).Error);
        Assert.Contains("chưa bên nào thắng đủ 2", Eval(p, null, null, (21, 1)).Error);
        // Thể thức 1 ván: 1 ván là đủ
        Assert.Null(Eval(Profile("BADMINTON", "1 ván"), null, null, (21, 1)).Error);
    }

    [Theory, UT("Evaluate (tennis set 6 game, tie-break 7-6)", 'N', "", "6-4 / 7-5 / 7-6 hợp lệ; 6-5 / 8-6 lỗi", "")]
    [InlineData(6, 4, true)]
    [InlineData(7, 5, true)]
    [InlineData(7, 6, true)]
    [InlineData(6, 5, false)]
    [InlineData(8, 6, false)]
    public void Tennis_games(int a, int b, bool ok)
    {
        var r = Eval(Profile("TENNIS", "Đơn - 3 set"), null, null, (a, b), (6, 0));
        Assert.Equal(ok, r.Error == null);
    }

    [Fact, UT("Evaluate (pickleball 11 điểm, không trần)", 'N', "", "13-11 hợp lệ, 12-11 lỗi", "")]
    public void Pickleball_noCap()
    {
        var p = Profile("PICKLEBALL", "Đôi");
        Assert.Null(Eval(p, null, null, (13, 11), (11, 0)).Error);
        Assert.NotNull(Eval(p, null, null, (12, 11), (11, 0)).Error);
    }

    [Fact, UT("Evaluate (bóng đá sân 11: 2 hiệp, 2 hiệp phụ, luân lưu)", 'N', "Trận loại trực tiếp",
        "1-1 sau 2 hiệp / thêm 2 hiệp phụ 0-0 + luân lưu 4-3 / hiệp phụ 1-0 / hiệp phụ khi không hòa / luân lưu ngay sau hiệp chính / 1 hiệp phụ hòa rồi luân lưu",
        "Lỗi / thắng luân lưu / thắng hiệp phụ / lỗi / lỗi / lỗi")]
    public void Football_extraTimeThenPenalty()
    {
        var p = Profile("FOOTBALL", "Sân 11");
        Assert.Contains("hiệp phụ", Eval(p, null, null, (1, 0), (0, 1)).Error);
        Assert.Contains("đá hiệp phụ trước khi đá luân lưu", Eval(p, 4, 3, (1, 0), (0, 1)).Error);
        var pen = Eval(p, 4, 3, (1, 0), (0, 1), (0, 0), (0, 0));
        Assert.Null(pen.Error); Assert.Equal(1, pen.WinnerSide);
        var extra = Eval(p, null, null, (1, 0), (0, 1), (0, 1));
        Assert.Null(extra.Error); Assert.Equal(2, extra.WinnerSide);
        Assert.Contains("Chỉ đá hiệp phụ khi hòa", Eval(p, null, null, (2, 0), (0, 1), (0, 0)).Error);
        Assert.Contains("nhập đủ 2 hiệp phụ", Eval(p, 4, 3, (1, 0), (0, 1), (0, 0)).Error);
        Assert.Contains("đủ 2 hiệp chính", Eval(p, null, null, (3, 0)).Error);
    }

    [Fact, UT("Evaluate (vòng bảng, groupDraw)", 'N', "Bóng đá sân 7 (vòng bảng được hòa)", "1-1 sau 2 hiệp / hòa có nhập hiệp phụ", "Hòa (WinnerSide 0) / lỗi")]
    public void Football_groupDraw()
    {
        var p = Profile("FOOTBALL", "Sân 7");
        Assert.True(p.AllowDrawInGroupStage); Assert.Equal(3, p.WinPoints); Assert.Equal(1, p.DrawPoints);
        var r = SportScoringRules.Evaluate(p, new[] { (1, 0), (0, 1) }, null, null, groupDraw: true);
        Assert.Null(r.Error); Assert.Equal(0, r.WinnerSide);
        Assert.NotNull(SportScoringRules.Evaluate(p, new[] { (1, 0), (0, 1), (0, 0) }, null, null, groupDraw: true).Error);
    }

    [Fact, UT("Evaluate (bóng rổ 5x5: 4 hiệp, tối đa 4 hiệp phụ, không luân lưu)", 'N', "", "Hòa sau 4 hiệp / thêm 1 hiệp phụ thắng / luân lưu",
        "Lỗi cần hiệp phụ / thắng / lỗi")]
    public void Basketball_overtime()
    {
        var p = Profile("BASKETBALL", "5x5");
        Assert.Contains("hiệp phụ", Eval(p, null, null, (20, 20), (20, 20), (20, 20), (20, 20)).Error);
        var r = Eval(p, null, null, (20, 20), (20, 20), (20, 20), (20, 20), (10, 8));
        Assert.Null(r.Error); Assert.Equal(1, r.WinnerSide);
        Assert.NotNull(Eval(p, 3, 2, (20, 20), (20, 20), (20, 20), (20, 20)).Error);
    }

    [Theory, UT("Validate", 'A', "", "Bóng đá không hiệp phụ, không luân lưu / cầu lông 0 ván / trần ≤ điểm thắng / điểm hòa ≥ điểm thắng / có người tối thiểu > số người mỗi bên", "Lỗi")]
    [InlineData("FOOTBALL", "luân lưu")]
    [InlineData("BADMINTON", "Số ván cần thắng")]
    [InlineData("PICKLEBALL", "Điểm trần")]
    [InlineData("BASKETBALL", "khi hòa")]
    [InlineData("TENNIS", "tối thiểu có mặt")]
    public void Validate_invalid(string rule, string msg)
    {
        var f = SportFormatRules.Defaults(Guid.NewGuid(), rule)[0];
        switch (rule)
        {
            case "FOOTBALL": f.ExtraTimePeriods = 0; f.ExtraTimeMinutes = null; f.PenaltyShootout = false; break;
            case "BADMINTON": f.SetsToWin = 0; break;
            case "PICKLEBALL": f.PointCap = 11; break;
            case "BASKETBALL": f.DrawPoints = 2; break;
            case "TENNIS": f.MinPlayersPresent = 2; break;
        }
        Assert.Contains(msg, SportFormatRules.Validate(f, Legacy(rule)));
    }

    [Fact, UT("Serialize / Parse / MinPresent / NoShowWait / CheckInOpenBeforeMinutes", 'N', "", "Bản chụp sân 7 (5 người tối thiểu); JSON hỏng; null",
        "Đọc lại đúng; JSON hỏng = null; không thể thức dùng cấu hình chung")]
    public void Snapshot_roundTrip_andCheckInOverrides()
    {
        var f = Format("FOOTBALL", "Sân 7"); f.NoShowWaitMinutes = 25;
        var json = SportFormatRules.Serialize(SportFormatRules.Snapshot(f, "Bóng đá", "FOOTBALL", Legacy("FOOTBALL")));
        var back = SportFormatRules.Parse(json)!;
        Assert.Equal(7, back.PlayersPerSide); Assert.Equal(2, back.RegularPeriods); Assert.Equal("TOTAL_SCORE", back.ScoringMode);
        Assert.Equal(5, SportFormatRules.MinPresent(json));
        Assert.Equal(TimeSpan.FromMinutes(25), SportFormatRules.NoShowWait(json));
        Assert.Equal(TournamentRules.CheckInOpenBeforeMinutes, SportFormatRules.CheckInOpenBeforeMinutes(json));
        Assert.Null(SportFormatRules.Parse("{not json"));
        Assert.Equal(1, SportFormatRules.MinPresent(null));
        Assert.Equal(TournamentRules.MatchNoShowWait, SportFormatRules.NoShowWait(null));
    }
}

/// <summary>Admin cấu hình thể thức; Ban tổ chức chọn khi tạo giải; giải áp dụng thể thức đã chụp</summary>
public class SportFormatServiceTests(DbFixture fx) : TeamBase(fx)
{
    ISportFormatService F => Svc<ISportFormatService>();

    async Task<List<SportFormat>> FormatsOf(Guid sportId) { await using var db = Db(); return await db.SportFormats.AsNoTracking().Where(f => f.SportCategoryId == sportId).ToListAsync(); }

    static SportFormatRequest Req(SportFormat f, string? name = null) => new()
    {
        Name = name ?? f.Name, IsDefault = f.IsDefault, IsActive = f.IsActive, DisplayOrder = f.DisplayOrder, PlayersPerSide = f.PlayersPerSide,
        SetsToWin = f.SetsToWin, PointsToWin = f.PointsToWin, DecidingSetPoints = f.DecidingSetPoints, WinByTwo = f.WinByTwo, PointCap = f.PointCap,
        RegularPeriods = f.RegularPeriods, ExtraTimePeriods = f.ExtraTimePeriods, ExtraTimeMinutes = f.ExtraTimeMinutes, PenaltyShootout = f.PenaltyShootout,
        AllowDrawInGroupStage = f.AllowDrawInGroupStage, MaxPointsPerPeriod = f.MaxPointsPerPeriod, WinPoints = f.WinPoints, DrawPoints = f.DrawPoints,
        PeriodMinutes = f.PeriodMinutes, BreakBetweenPeriodsMinutes = f.BreakBetweenPeriodsMinutes, MaxStoppageMinutes = f.MaxStoppageMinutes,
        MinPlayersPresent = f.MinPlayersPresent, CheckInOpenBeforeMinutes = f.CheckInOpenBeforeMinutes, NoShowWaitMinutes = f.NoShowWaitMinutes
    };

    async Task<SportCategory> SportWithFormats(string rule)
    {
        var s = await Sport(scoring: rule);
        await F.EnsureDefaultsAsync();
        return s;
    }

    [Fact, UT("EnsureDefaultsAsync", 'N', "Môn bóng đá chưa có thể thức", "Gọi 2 lần", "Lần 1 tạo 3 thể thức mẫu (sân 7 mặc định); lần 2 không tạo thêm cho môn này")]
    public async Task EnsureDefaults_seedsOnce()
    {
        var s = await SportWithFormats("FOOTBALL");
        var formats = await FormatsOf(s.Id);
        Assert.Equal(3, formats.Count);
        Assert.Contains("Sân 7", formats.Single(f => f.IsDefault).Name);
        await F.EnsureDefaultsAsync();
        Assert.Equal(3, (await FormatsOf(s.Id)).Count);
    }

    [Fact, UT("GetFormatsAsync", 'N', "Môn cầu lông có 3 thể thức, ẩn 1", "Người xem / Admin", "Người xem thấy 2 (mặc định đầu tiên, có Scoring); Admin thấy 3")]
    public async Task GetFormats_publicHidesInactive()
    {
        var s = await SportWithFormats("BADMINTON");
        var hidden = (await FormatsOf(s.Id)).First(f => !f.IsDefault);
        var req = Req(hidden); req.IsActive = false;
        Is(await F.UpdateAsync(s.Id, hidden.Id, req, null), 200);
        var pub = await F.GetFormatsAsync(s.Id, false); Is(pub, 200);
        Assert.Equal(2, pub.Data!.Count());
        Assert.True(pub.Data!.First().IsDefault);
        Assert.Equal(2, pub.Data!.First().Scoring!.SetsToWin);
        Assert.Equal(3, (await F.GetFormatsAsync(s.Id, true)).Data!.Count());
        Is(await F.GetFormatsAsync(Guid.NewGuid(), false), 404);
    }

    [Fact, UT("GetAllSportCategoriesAsync / GetSportsAsync", 'N', "Bóng đá có 3 thể thức (ẩn 1), cầu lông có 3, 1 môn không có mẫu",
        "Danh sách môn công khai / của Admin", "Mỗi môn kèm thể thức của riêng môn: công khai bóng đá 2 (mặc định đầu), cầu lông 3 kiểu ván, môn khác rỗng; Admin thấy cả thể thức ẩn")]
    public async Task SportsList_includesOwnFormats()
    {
        var football = await SportWithFormats("FOOTBALL");
        var badminton = await SportWithFormats("BADMINTON");
        var other = await Sport(scoring: "VOLLEYBALL");
        var hidden = (await FormatsOf(football.Id)).First(f => !f.IsDefault);
        var req = Req(hidden); req.IsActive = false;
        Is(await F.UpdateAsync(football.Id, hidden.Id, req, null), 200);

        var pub = (await Svc<IMasterDataService>().GetAllSportCategoriesAsync()).Data!.ToList();
        var fb = pub.Single(s => s.Id == football.Id);
        Assert.Equal(2, fb.Formats.Count);
        Assert.True(fb.Formats[0].IsDefault);
        Assert.All(fb.Formats, f => Assert.Equal("TOTAL_SCORE", f.ScoringMode));
        var bd = pub.Single(s => s.Id == badminton.Id);
        Assert.Equal(3, bd.Formats.Count);
        Assert.All(bd.Formats, f => { Assert.Equal("SETS", f.ScoringMode); Assert.Null(f.RegularPeriods); });
        Assert.Empty(pub.Single(s => s.Id == other.Id).Formats);

        var admin = (await Svc<IAdminMasterDataService>().GetSportsAsync(false)).Data!.Single(s => s.Id == football.Id);
        Assert.Equal(3, admin.Formats.Count);
        Assert.Contains(admin.Formats, f => !f.IsActive);
    }

    [Fact, UT("CreateAsync / UpdateAsync / DeleteAsync", 'N', "Môn bóng đá có thể thức mẫu",
        "Thêm thể thức sai (0 hiệp) / thêm 'Sân 5 hiệp 30 phút' mặc định / trùng tên / bỏ mặc định thể thức mặc định / xóa thể thức mặc định / xóa thể thức khác",
        "400; 201, thể thức cũ hết mặc định, ghi AuditLog; 400; 400; 400; 200")]
    public async Task Crud_rules()
    {
        var s = await SportWithFormats("FOOTBALL");
        var admin = await User("Admin");
        var baseFormat = (await FormatsOf(s.Id)).Single(f => f.Name.StartsWith("Sân 5"));
        var bad = Req(baseFormat, "Sai"); bad.RegularPeriods = 0;
        Is(await F.CreateAsync(s.Id, bad, admin.Id), 400, "hiệp chính");

        var req = Req(baseFormat, "Sân 5 - 2 hiệp x 30 phút"); req.PeriodMinutes = 30; req.IsDefault = true;
        var created = await F.CreateAsync(s.Id, req, admin.Id); Is(created, 201);
        Assert.Equal(2 * (30 + 2) + 5, created.Data!.EstimatedMatchMinutes);
        var all = await FormatsOf(s.Id);
        Assert.Single(all, f => f.IsDefault);
        Assert.True(all.Single(f => f.Id == created.Data.Id).IsDefault);
        await using (var db = Db()) Assert.True(await db.AuditLogs.AnyAsync(a => a.UserId == admin.Id && a.Action == AuditTrail.CreateSportFormat));

        Is(await F.CreateAsync(s.Id, req, admin.Id), 400, "đã có thể thức");
        var unset = Req(all.Single(f => f.IsDefault)); unset.IsDefault = false;
        Is(await F.UpdateAsync(s.Id, created.Data.Id, unset, admin.Id), 400, "mặc định");
        Is(await F.DeleteAsync(s.Id, created.Data.Id, admin.Id), 400, "mặc định");
        Is(await F.DeleteAsync(s.Id, baseFormat.Id, admin.Id), 200);
        Assert.Equal(3, (await F.GetFormatsAsync(s.Id, true)).Data!.Count());
    }

    [Fact, UT("CreateTournamentAsync", 'N', "Môn bóng đá có thể thức mẫu", "Giải đội không chọn thể thức, không nhập minTeamSize",
        "201; giải chụp thể thức mặc định sân 7, số người đá chính 7; chi tiết giải trả SportFormat + Scoring 2 hiệp chính")]
    public async Task CreateTournament_defaultFormatSnapshot()
    {
        UseSport(await SportWithFormats("FOOTBALL"));
        var (_, _, s, tour) = await Tour(TournamentCategoryType.PREMADE_TEAMS);
        await using var db = Db();
        var t = await db.Tournaments.AsNoTracking().FirstAsync(x => x.Id == tour);
        Assert.NotNull(t.SportFormatId);
        Assert.Equal(7, t.MinTeamSize);
        var snap = SportFormatRules.Parse(t.SportFormatJson)!;
        Assert.Contains("Sân 7", snap.Name);
        var detail = await Tours.GetTournamentDetailAsync(tour);
        var data = (SEP490_SPORTNEXUS_BE.Services.ResponseModel.TournamentDetailResponse)detail.Data!;
        Assert.Equal(2, data.Scoring!.RegularPeriods);
        Assert.Contains("Sân 7", data.SportFormat!.Name);
    }

    [Fact, UT("CreateTournamentAsync", 'A', "Môn bóng đá có thể thức mẫu",
        "Chọn thể thức sân 5 nhưng minTeamSize 7 / chọn thể thức của môn khác / chọn thể thức đã xóa", "400")]
    public async Task CreateTournament_invalidFormat()
    {
        var s = await SportWithFormats("FOOTBALL");
        var other = await SportWithFormats("BASKETBALL");
        var formats = await FormatsOf(s.Id);
        var five = formats.Single(f => f.Name.StartsWith("Sân 5"));
        var o = await Owner(balance: 1_000_000); var fac = await Facility(o);
        CreateTournamentRequest R(Guid formatId, int? minTeam) => new()
        {
            FacilityId = fac.Id, CategoryId = s.Id, Name = Uniq("Giải "), StartDate = Now.AddDays(7), CategoryType = TournamentCategoryType.PREMADE_TEAMS,
            MaxParticipants = 4, MinTeamSize = minTeam, SportFormatId = formatId
        };
        Is(await Tours.CreateTournamentAsync(o.Id, R(five.Id, 7)), 400, "không khớp");
        Is(await Tours.CreateTournamentAsync(o.Id, R((await FormatsOf(other.Id))[0].Id, null)), 400, "không thuộc môn");
        Is(await F.DeleteAsync(s.Id, five.Id, null), 200);
        Is(await Tours.CreateTournamentAsync(o.Id, R(five.Id, null)), 400, "không tồn tại");
    }

    [Fact, UT("UpdateScoreAndAdvanceAsync", 'N', "Giải cầu lông đơn theo thể thức mặc định (thắng 2 trong 3 ván 21)",
        "Nhập 1 ván 21-10 / nhập 21-10, 21-12; Admin sửa thể thức sau khi tạo giải", "400 chưa đủ 2 ván; 200; giải vẫn theo bản chụp")]
    public async Task Score_followsSnapshot()
    {
        var s = await SportWithFormats("BADMINTON");
        UseSport(s);
        var (o, _, _, _, match, _, _) = await Bracket();
        // Admin đổi thể thức mặc định thành 1 ván sau khi giải đã tạo: giải giữ luật lúc tạo
        var def = (await FormatsOf(s.Id)).Single(f => f.IsDefault);
        var req = Req(def); req.SetsToWin = 1;
        Is(await F.UpdateAsync(s.Id, def.Id, req, null), 200);
        Is(await Tours.UpdateScoreAndAdvanceAsync(o.Id, match, new() { ScoreP1 = 21, ScoreP2 = 10 }), 400, "chưa bên nào thắng đủ 2");
        Is(await Tours.UpdateScoreAndAdvanceAsync(o.Id, match, new()
        {
            Sets = new() { new() { SetNumber = 1, ScoreP1 = 21, ScoreP2 = 10 }, new() { SetNumber = 2, ScoreP1 = 21, ScoreP2 = 12 } }
        }), 200);
    }
}
