using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.MasterData;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Admin thêm môn mới và đặt quy tắc riêng: cách tính điểm, loại môn, số người mỗi đội theo thể thức</summary>
public class AdminSportConfigTests(DbFixture fx) : TeamBase(fx)
{
    IAdminMasterDataService Md => Svc<IAdminMasterDataService>();
    ISportFormatService F => Svc<ISportFormatService>();

    async Task<SEP490_SPORTNEXUS_BE.Services.ResponseModel.SportCategoryResponse> Public(Guid id) =>
        (await Svc<IMasterDataService>().GetAllSportCategoriesAsync()).Data!.Single(s => s.Id == id);

    async Task<SportCategory> Created(SportCategoryRequest req)
    {
        var r = await Md.CreateSportAsync(req, (await User("Admin")).Id); Is(r, 201);
        await using var db = Db(); return await db.SportCategories.AsNoTracking().FirstAsync(s => s.Id == r.Data!.Id);
    }

    static SportFormatRequest Hiep(string name, int players) => new()
    {
        Name = name, PlayersPerSide = players, RegularPeriods = 2, PeriodMinutes = 20, MaxPointsPerPeriod = 99, WinPoints = 3, DrawPoints = 1, PenaltyShootout = true
    };

    Task<SEP490_SPORTNEXUS_BE.Services.ResponseModel.ApiResponse<object?>> NewTour(Account o, Facility f, Guid sport, int? minTeam) => Tours.CreateTournamentAsync(o.Id, new()
    {
        FacilityId = f.Id, CategoryId = sport, Name = Uniq("Giải "), StartDate = Now.AddDays(7), CategoryType = TournamentCategoryType.PREMADE_TEAMS, MaxParticipants = 4, MinTeamSize = minTeam
    });

    // ---------------- Cách tính điểm
    [Fact, UT("CreateSportAsync", 'A', "Tên môn hệ thống không nhận ra", "Không gửi scoringRule / gửi AUTO; rồi gửi GENERIC_SETS", "400, 400 (yêu cầu chọn cách tính điểm); 201")]
    public async Task UnknownSport_mustChooseRule()
    {
        var name = Uniq("Đá cầu ");
        Is(await Md.CreateSportAsync(new() { Name = name }), 400, "chọn cách tính điểm");
        Is(await Md.CreateSportAsync(new() { Name = name, ScoringRule = "AUTO" }), 400, "GENERIC_TOTAL");
        var r = await Md.CreateSportAsync(new() { Name = name, ScoringRule = "GENERIC_SETS" }); Is(r, 201);
        Assert.Equal(("INDIVIDUAL", true), (r.Data!.SportType, r.Data.SportTypeAuto));
    }

    [Fact, UT("CreateSportAsync", 'N', "Tên môn hệ thống nhận ra", "Chỉ gửi tên (như form web hiện tại)", "201; tự nhận cách tính điểm và loại môn")]
    public async Task KnownSport_nameOnly()
    {
        var r = await Md.CreateSportAsync(new() { Name = Uniq("Cầu lông ") }); Is(r, 201);
        Assert.Equal(("BADMINTON", "RACKET", 2), (r.Data!.ScoringRule, r.Data.SportType, r.Data.MaxTeamMembers));
        Assert.Equal(new[] { 1, 2 }, r.Data.AllowedTeamSizes);
    }

    [Fact, UT("UpdateSportAsync", 'B', "Môn lạ tạo từ trước, chưa chọn cách tính điểm", "Chỉ sửa mô tả; đổi sang tên lạ khác; đổi tên kèm cách tính điểm", "200; 400; 200")]
    public async Task OldUnknownSport_descriptionStillEditable()
    {
        var s = await Sport();
        Is(await Md.UpdateSportAsync(s.Id, new() { Name = s.Name, RulesDescription = "Mô tả mới" }), 200);
        Is(await Md.UpdateSportAsync(s.Id, new() { Name = s.Name + " mới" }), 400, "chọn cách tính điểm");
        Is(await Md.UpdateSportAsync(s.Id, new() { Name = s.Name + " mới", ScoringRule = "GENERIC_TOTAL" }), 200);
    }

    // ---------------- Loại môn
    [Fact, UT("CreateSportAsync / UpdateSportAsync", 'N', "Môn lạ", "sportType = TEAM; sửa không gửi sportType; gửi AUTO; gửi sai", "Lưu TEAM; giữ nguyên; về tự nhận (INDIVIDUAL); 400")]
    public async Task SportType_setKeepReset()
    {
        var admin = await User("Admin");
        var r = await Md.CreateSportAsync(new() { Name = Uniq("Kéo co "), ScoringRule = "GENERIC_SETS", SportType = "team" }, admin.Id); Is(r, 201);
        Assert.Equal(("TEAM", false, true), (r.Data!.SportType, r.Data.SportTypeAuto, r.Data.IsTeamSport));
        r = await Md.UpdateSportAsync(r.Data.Id, new() { Name = r.Data.Name, RulesDescription = "x" }, admin.Id); Is(r, 200); Assert.Equal("TEAM", r.Data!.SportType);
        Is(await Md.UpdateSportAsync(r.Data.Id, new() { Name = r.Data.Name, SportType = "SOLO" }, admin.Id), 400, "Loại môn chỉ nhận");
        r = await Md.UpdateSportAsync(r.Data.Id, new() { Name = r.Data.Name, SportType = "AUTO" }, admin.Id); Is(r, 200);
        Assert.Equal(("INDIVIDUAL", true), (r.Data!.SportType, r.Data.SportTypeAuto));
        await using var db = Db(); var id = r.Data.Id;
        Assert.Contains(await db.NotificationBroadcasts.Where(b => b.CreatedById == admin.Id).Select(b => b.Body).ToListAsync(), b => b.Contains("loại môn"));
        Assert.Null((await db.SportCategories.FindAsync(id))!.SportType);
    }

    [Fact, UT("UpdateSportAsync / SportFormatService.CreateAsync", 'A', "Môn bóng chuyền có thể thức 6 người; môn cầu lông", "Đổi bóng chuyền sang RACKET; thêm thể thức 3 người cho cầu lông", "400; 400")]
    public async Task RacketSport_onlySinglesOrDoubles()
    {
        var volley = await Created(new() { Name = Uniq("Bóng chuyền ") });
        Is(await Md.UpdateSportAsync(volley.Id, new() { Name = volley.Name, SportType = "RACKET" }), 400, "đơn hoặc đôi");
        var badminton = await Created(new() { Name = Uniq("Cầu lông ") });
        Is(await F.CreateAsync(badminton.Id, new() { Name = "Ba người", PlayersPerSide = 3, SetsToWin = 2, PointsToWin = 21, PeriodMinutes = 20 }, null), 400, "môn vợt");
    }

    // ---------------- Số người mỗi đội theo thể thức Admin tạo
    [Fact, UT("AllowedTeamSizes / CreateTournamentAsync", 'N', "Môn bóng đá (5, 7, 11)", "Tạo giải 6 người trước và sau khi Admin thêm thể thức 6 người; ẩn thể thức rồi tạo lại",
        "400; 201; 400. Danh sách môn công khai có thêm 6 rồi bỏ")]
    public async Task AdminFormat_addsTeamSize()
    {
        var sport = await Created(new() { Name = Uniq("Bóng đá ") }); var o = await Owner(balance: 1_000_000); var f = await Facility(o);
        Is(await NewTour(o, f, sport.Id, 6), 400, "5, 7, 11");
        var added = await F.CreateAsync(sport.Id, Hiep("Sân 6", 6), null); Is(added, 201);
        Assert.Equal(new[] { 5, 6, 7, 11 }, (await Public(sport.Id)).AllowedTeamSizes);
        Is(await NewTour(o, f, sport.Id, 6), 201);

        var hide = Hiep("Sân 6", 6); hide.IsActive = false;
        Is(await F.UpdateAsync(sport.Id, added.Data!.Id, hide, null), 200);
        Is(await NewTour(o, f, sport.Id, 6), 400);
        Assert.Equal(new[] { 5, 7, 11 }, (await Public(sport.Id)).AllowedTeamSizes);
    }

    [Fact, UT("CreateTournamentAsync", 'A', "Môn lạ loại TEAM, chưa có số người ở đâu", "Không nhập minTeamSize; nhập 16; nhập 4", "400 (yêu cầu nhập); 400; 201")]
    public async Task UnknownTeamSport_needsStarters()
    {
        var sport = await Created(new() { Name = Uniq("Kéo co "), ScoringRule = "GENERIC_SETS", SportType = "TEAM" }); var o = await Owner(balance: 1_000_000); var f = await Facility(o);
        Is(await NewTour(o, f, sport.Id, null), 400, "minTeamSize");
        Is(await NewTour(o, f, sport.Id, 16), 400, "từ 1 đến 15");
        Is(await NewTour(o, f, sport.Id, 4), 201);
    }

    [Fact, UT("UpdateSportAsync / CreateTournamentAsync", 'N', "Môn bóng đá", "Admin đặt tối đa 18 người; tạo giải sân 7; gửi 0 để bỏ giới hạn", "Đội tối đa 18, giải nhận 7 - 18 người; bỏ giới hạn thì về 15")]
    public async Task SportMaxTeamSize_appliesAndClears()
    {
        var sport = await Created(new() { Name = Uniq("Bóng đá ") }); var o = await Owner(balance: 1_000_000); var f = await Facility(o);
        Assert.Equal(15, (await Public(sport.Id)).MaxTeamMembers);
        Is(await Md.UpdateSportAsync(sport.Id, new() { Name = sport.Name, MaxTeamSize = 18 }), 200);
        Assert.Equal(18, (await Public(sport.Id)).MaxTeamMembers);
        var tour = await NewTour(o, f, sport.Id, 7); Is(tour, 201);
        await using (var db = Db()) { var t = (await db.Tournaments.FindAsync(TournamentIdOf(tour)))!; Assert.Equal((7, 18), (t.MinTeamSize!.Value, t.MaxTeamSize!.Value)); }

        Is(await Md.UpdateSportAsync(sport.Id, new() { Name = sport.Name }), 200);
        Assert.Equal(18, (await Public(sport.Id)).MaxTeamSize);
        var cleared = await Md.UpdateSportAsync(sport.Id, new() { Name = sport.Name, MaxTeamSize = 0 }); Is(cleared, 200);
        Assert.Null(cleared.Data!.MaxTeamSize); Assert.Equal(15, cleared.Data.MaxTeamMembers);
    }

    [Fact, UT("CreateTeamAsync", 'A', "Admin đặt môn tối đa 3 người mỗi đội", "Tạo đội mời 3 người (+ đội trưởng = 4); mời 2 người", "400; 201")]
    public async Task SportMaxTeamSize_limitsTeams()
    {
        var sport = await Created(new() { Name = Uniq("Bóng ném "), ScoringRule = "GENERIC_TOTAL", MaxTeamSize = 3 }); var cap = await User();
        var ids = new List<Guid>(); for (int i = 0; i < 3; i++) ids.Add((await User()).Id);
        Is(await Teams.CreateTeamAsync(cap.Id, new() { Name = Uniq("Đội "), SportCategoryId = sport.Id, MemberAccountIds = ids }), 400, "tối đa 3");
        Is(await Teams.CreateTeamAsync(cap.Id, new() { Name = Uniq("Đội "), SportCategoryId = sport.Id, MemberAccountIds = ids.Take(2).ToList() }), 201);
    }

    // ---------------- Thể thức có sẵn
    [Theory, UT("CreateSportAsync", 'N', "", "Thêm bóng chuyền / bóng bàn / môn lạ tính theo hiệp thắng / môn lạ tính tổng điểm", "Có sẵn thể thức, đúng 1 mặc định, có thời lượng trận để xếp lịch")]
    [InlineData("Bóng chuyền ", null, 3)]
    [InlineData("Bóng bàn ", null, 3)]
    [InlineData("Đá cầu ", "GENERIC_SETS", 1)]
    [InlineData("Bóng ném ", "GENERIC_TOTAL", 1)]
    public async Task NewSport_hasStarterFormats(string name, string? rule, int count)
    {
        var sport = await Created(new() { Name = Uniq(name), ScoringRule = rule });
        var formats = (await Public(sport.Id)).Formats;
        Assert.Equal(count, formats.Count); Assert.Single(formats, x => x.IsDefault);
        Assert.All(formats, x => Assert.True(x.EstimatedMatchMinutes > 0, x.Name));
    }

    [Fact, UT("EnsureDefaultsAsync", 'B', "Môn dùng luật chung và môn bóng chuyền tạo từ trước, chưa có thể thức", "Khởi động hệ thống", "Bóng chuyền được thêm thể thức; môn dùng luật chung giữ nguyên cách nhập tỉ số cũ")]
    public async Task EnsureDefaults_skipsGeneric()
    {
        var generic = await Sport(); var volley = await Sport(scoring: "VOLLEYBALL");
        await F.EnsureDefaultsAsync();
        Assert.Empty((await Public(generic.Id)).Formats);
        Assert.Equal(new[] { 2, 6 }, (await Public(volley.Id)).AllowedTeamSizes);
    }
}
