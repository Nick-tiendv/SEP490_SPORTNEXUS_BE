using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.Implementations;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Admin chỉnh toàn bộ công thức Elo, xem trước ảnh hưởng, và đặt tay Elo từng người / đội</summary>
[Collection(RuntimeSettingsCollection.Name)]
public class EloConfigTests(DbFixture fx) : TeamBase(fx), IDisposable
{
    readonly HashSet<string> _keys = new();

    public void Dispose()
    {
        using (var db = Db()) db.SystemSettings.Where(s => _keys.Contains(s.Key)).ExecuteDelete();
        RuntimeSettings.Load(null, new Dictionary<string, string>());
    }

    ISystemSettingService Settings => Svc<ISystemSettingService>();
    ISkillRatingService Skill => Svc<ISkillRatingService>();
    IRatingService Ratings => Svc<IRatingService>();

    async Task Set(params (string Key, decimal Value)[] values)
    {
        var admin = await User("Admin"); _keys.UnionWith(values.Select(v => v.Key));
        Is(await Settings.UpdateAsync(admin.Id, new() { Values = values.ToDictionary(v => v.Key, v => v.Value) }), 200);
    }

    async Task<SportRating> Personal(Guid userId, Guid sportId)
    {
        await using var db = Db();
        return await db.SportRatings.AsNoTracking().FirstAsync(r => r.OwnerType == EloRules.OwnerUser && r.OwnerId == userId && r.SportCategoryId == sportId && r.RatingType == EloRules.Personal);
    }

    /// <summary>Chung kết 2 người đều 1000 Elo; đấu thủ 1 thắng (2 - 0 hoặc do đối thủ không ra sân), đã tính Elo. Trả Elo sau trận (thắng, thua) và môn</summary>
    async Task<(int Winner, int Loser, Guid Sport, Guid LoserId)> PlayFinal(bool walkover)
    {
        var (o, _, sport, tour) = await Tour(max: 4);
        for (int i = 0; i < 2; i++) Is(await Tours.RegisterTournamentAsync((await User()).Id, tour, null), 200);
        Is(await Tours.GenerateBracketAsync(tour, o.Id), 200);
        BracketMatch m; Guid p1, p2;
        await using (var db = Db())
        {
            m = await db.BracketMatches.AsNoTracking().SingleAsync(x => x.TournamentId == tour);
            p1 = (await db.TournamentParticipants.FindAsync(m.Participant1Id))!.UserId!.Value; p2 = (await db.TournamentParticipants.FindAsync(m.Participant2Id))!.UserId!.Value;
        }
        Is(await Tours.UpdateScoreAndAdvanceAsync(o.Id, m.Id, walkover ? new() { ResultType = "WALKOVER", WinnerId = m.Participant1Id } : new() { ScoreP1 = 2, ScoreP2 = 0 }), 200);
        await ApplyRatings();
        return ((await Personal(p1, sport.Id)).Rating, (await Personal(p2, sport.Id)).Rating, sport.Id, p2);
    }

    [Fact, UT("Definitions", 'N', "Admin chưa chỉnh gì", "", "Mặc định đúng bằng số cũ trong code: thang 400, 1000 - 1600, hạng 1100 / 1300 / 1500 / 1700, Bán chuyên 1200 + 3 trận, Chuyên nghiệp 1500 + 10 trận")]
    public void Defaults_matchOldConstants()
    {
        var old = new Dictionary<string, decimal>
        {
            [SettingKeys.EloScale] = 400, [SettingKeys.EloStartMin] = 1000, [SettingKeys.EloStartMax] = 1600, [SettingKeys.EloFloor] = 0,
            [SettingKeys.EloRankSilver] = 1100, [SettingKeys.EloRankGold] = 1300, [SettingKeys.EloRankPlatinum] = 1500, [SettingKeys.EloRankDiamond] = 1700,
            [SettingKeys.EloWalkoverWinnerPercent] = 0, [SettingKeys.EloWalkoverLoserPercent] = 100, [SettingKeys.EloLeaderboardMinMatches] = 1,
            [SettingKeys.EloSemiProMinRating] = 1200, [SettingKeys.EloSemiProMinMatches] = 3, [SettingKeys.EloProMinRating] = 1500, [SettingKeys.EloProMinMatches] = 10,
            [SettingKeys.SkillOverclaimTechniquePercent] = 50, [SettingKeys.SkillPerfectTechniquePercent] = 80, [SettingKeys.SkillOverclaimLevelMaxPoints] = 3, [SettingKeys.SkillOverclaimResultMaxPoints] = 1
        };
        foreach (var (key, value) in old) Assert.True(value == RuntimeSettings.Get(key), key);
        Assert.Equal(new[] { 1000, 1200, 1400, 1600, 1000 }, new[] { "BEGINNER", "intermediate", "ADVANCED", "PROFESSIONAL", "?" }.Select(EloRules.StartingRating));
        Assert.Equal(new[] { "BEGINNER", "INTERMEDIATE", "INTERMEDIATE", "ADVANCED", "ADVANCED", "PROFESSIONAL", "PROFESSIONAL" }, new[] { 1099, 1100, 1299, 1300, 1499, 1500, 1700 }.Select(EloRules.LevelOf));
        Assert.Equal(new[] { "Đồng", "Bạc", "Vàng", "Bạch kim", "Bạch kim", "Kim cương" }, new[] { 1099, 1299, 1300, 1500, 1699, 1700 }.Select(EloRules.Rank));
    }

    [Theory, UT("UpdateAsync", 'A', "", "Mốc hạng không tăng dần / khoảng khởi đầu ngược / trần chưa duyệt ngoài khoảng / mức thấp nhất cao hơn Elo khởi đầu / Chuyên nghiệp dễ hơn Bán chuyên", "400, không lưu")]
    [InlineData("tăng dần", SettingKeys.EloRankSilver, 1300, null, 0)]
    [InlineData("khởi đầu thấp nhất phải nhỏ hơn", SettingKeys.EloStartMin, 1600, null, 0)]
    [InlineData("chưa duyệt bằng chứng", SettingKeys.EloStartMax, 1350, null, 0)]
    [InlineData("Mức Elo thấp nhất", SettingKeys.EloFloor, 1001, null, 0)]
    [InlineData("Chuyên nghiệp", SettingKeys.EloProMinRating, 1300, SettingKeys.EloSemiProMinRating, 1400)]
    public async Task InvalidCombination_400(string message, string key1, int value1, string? key2, int value2)
    {
        var values = new Dictionary<string, decimal> { [key1] = value1 }; if (key2 != null) values[key2] = value2;
        Is(await Settings.UpdateAsync((await User("Admin")).Id, new() { Values = values }), 400, message);
        Assert.Equal(RuntimeSettings.DefaultOf(key1), RuntimeSettings.Get(key1));
    }

    [Fact, UT("UpdateAsync (mốc hạng)", 'N', "A Elo 1150 (hồ sơ INTERMEDIATE), B 1150 ở môn khác chưa có hồ sơ môn, đội Elo 1150, C có hồ sơ môn nhưng chưa có Elo",
        "Admin nâng mốc Bạc lên 1200", "Hạng, trình độ của A và đội xuống BEGINNER; C giữ trình độ tự khai")]
    public async Task RankThresholds_resyncLevels()
    {
        var (cap, team) = await Team(); var sport = await TeamSport(); var c = await User(); await Unrate(c.Id, sport.Id);
        await SetElo(cap.Id, sport.Id, 1150);
        await using (var db = Db())
        {
            db.UserSportProfiles.AddRange(new UserSportProfile { Id = Guid.NewGuid(), UserId = cap.Id, SportCategoryId = sport.Id, SkillLevel = "INTERMEDIATE" },
                new UserSportProfile { Id = Guid.NewGuid(), UserId = c.Id, SportCategoryId = sport.Id, SkillLevel = "ADVANCED" });
            await db.SportRatings.Where(r => r.OwnerId == team).ExecuteUpdateAsync(x => x.SetProperty(r => r.Rating, 1150));
            await db.Teams.Where(t => t.Id == team).ExecuteUpdateAsync(x => x.SetProperty(t => t.SkillLevel, "INTERMEDIATE"));
            await db.SaveChangesAsync();
        }
        await Set((SettingKeys.EloRankSilver, 1200));
        Assert.Equal("Đồng", (await Ratings.GetUserProfileAsync(cap.Id)).Data!.Sports.Single(s => s.SportCategoryId == sport.Id).Rank);
        await using var after = Db();
        Assert.Equal("BEGINNER", (await after.UserSportProfiles.SingleAsync(p => p.UserId == cap.Id)).SkillLevel);
        Assert.Equal("BEGINNER", (await after.Teams.FindAsync(team))!.SkillLevel);
        Assert.Equal("ADVANCED", (await after.UserSportProfiles.SingleAsync(p => p.UserId == c.Id)).SkillLevel);
    }

    [Fact, UT("ProcessPendingRatingsAsync", 'N', "Mức Elo thấp nhất 990; 2 người 1000 Elo", "Đánh chung kết", "Người thua chỉ bị trừ tới 990, lịch sử ghi đúng -10")]
    public async Task Floor_stopsLoss()
    {
        await Set((SettingKeys.EloFloor, 990));
        var (winner, loser, sport, loserId) = await PlayFinal(walkover: false);
        Assert.True(winner > 1010); Assert.Equal(990, loser);
        var ratingId = (await Personal(loserId, sport)).Id;
        await using var db = Db(); Assert.Equal(-10, (await db.SportRatingHistories.SingleAsync(h => h.SportRatingId == ratingId)).Delta);
    }

    [Fact, UT("ProcessPendingRatingsAsync", 'N', "Không ra sân: bên thắng cộng 50% K, bên thua không trừ", "Xử thắng chung kết", "Bên thắng +20 (nửa của 40), bên thua giữ 1000")]
    public async Task Walkover_percents()
    {
        await Set((SettingKeys.EloWalkoverWinnerPercent, 50), (SettingKeys.EloWalkoverLoserPercent, 0));
        var (winner, loser, _, _) = await PlayFinal(walkover: true);
        Assert.Equal((1020, 1000), (winner, loser));
    }

    [Fact, UT("GetLeaderboardAsync", 'N', "A đã đấu 2 trận, B 1 trận", "Admin đặt tối thiểu 2 trận", "Bảng xếp hạng chỉ có A; B chưa có thứ hạng")]
    public async Task Leaderboard_minMatches()
    {
        var s = await Sport(); var a = await User(); var b = await User(); await SetElo(a.Id, s.Id, 1200, 2); await SetElo(b.Id, s.Id, 1500, 1);
        await Set((SettingKeys.EloLeaderboardMinMatches, 2));
        Assert.Equal(new[] { a.Id }, (await Ratings.GetLeaderboardAsync(s.Id, null, 1, 20)).Data!.Items.Select(i => i.OwnerId));
        Assert.Null((await Ratings.GetMyRatingsAsync(b.Id)).Data!.Single(r => r.SportCategoryId == s.Id).Position);
    }

    [Fact, UT("CreateTournamentAsync", 'N', "Admin đặt Bán chuyên 1250 Elo, 4 trận", "Tạo giải SEMI_PRO không nhập điều kiện Elo", "Giải nhận 1250 Elo, 4 trận")]
    public async Task TierDefaults_fromSettings()
    {
        await Set((SettingKeys.EloSemiProMinRating, 1250), (SettingKeys.EloSemiProMinMatches, 4));
        var o = await Owner(balance: 1_000_000); var f = await Facility(o); var s = await Sport();
        var r = await Tours.CreateTournamentAsync(o.Id, new() { FacilityId = f.Id, CategoryId = s.Id, Name = Uniq("Giải "), StartDate = Now.AddDays(7), MaxParticipants = 4, Tier = "SEMI_PRO" }); Is(r, 201);
        await using var db = Db(); var t = (await db.Tournaments.FindAsync(TournamentIdOf(r)))!;
        Assert.Equal((1250, 4), (t.MinRating!.Value, t.MinRatedMatches!.Value));
    }

    [Fact, UT("SkillAssessmentRules.Score", 'N', "Khoảng khởi đầu 800 - 1800; tự chấm tối đa kỹ thuật giữ 100%", "Trả lời mức cao nhất, kỹ thuật 5", "100 điểm, Elo 1800")]
    public async Task Assessment_usesSettings()
    {
        await Set((SettingKeys.EloStartMin, 800), (SettingKeys.EloStartMax, 1800), (SettingKeys.SkillPerfectTechniquePercent, 100));
        var r = SkillAssessmentRules.Score(Answers.Max(), Answers.Tech(5, 5, 5, 5, 5), "BADMINTON");
        Assert.Equal((100, 1800), (r.Score, r.ComputedRating));
        Assert.Equal(new[] { 800, 1133, 1466, 1800 }, new[] { "BEGINNER", "INTERMEDIATE", "ADVANCED", "PROFESSIONAL" }.Select(EloRules.StartingRating));
    }

    // ---------------- Xem trước
    [Fact, UT("PreviewEloAsync", 'N', "1 người 1150, 1 đội 1000", "Xem trước mốc Bạc 1200 và thang 200; key không thuộc nhóm Elo; tổ hợp sai", "Đếm đúng số người đổi hạng, không lưu gì; 400; 400")]
    public async Task Preview_countsWithoutSaving()
    {
        var (cap, _) = await Team(); var sport = await TeamSport(); await SetElo(cap.Id, sport.Id, 1150);
        var now = await Settings.PreviewEloAsync(null); Is(now, 200); Assert.Equal((0, 0), (now.Data!.PlayersChanged, now.Data.TeamsChanged));
        Assert.Equal((50, 18, 18), (now.Data.Samples[0].FavoriteWinPercent, now.Data.Samples[0].FavoriteWinDelta, now.Data.Samples[0].UnderdogWinDelta));
        Assert.Equal(91, now.Data.Samples.Single(s => s.Gap == 400).FavoriteWinPercent);

        var r = await Settings.PreviewEloAsync(new() { Values = new() { [SettingKeys.EloRankSilver] = 1200, [SettingKeys.EloScale] = 200 } }); Is(r, 200);
        await using (var db = Db())
        {
            var personal = await db.SportRatings.Where(x => x.RatingType == EloRules.Personal).Select(x => x.Rating).ToListAsync();
            Assert.Equal(personal.Count(x => x is >= 1100 and < 1200), r.Data!.PlayersChanged); Assert.True(r.Data.PlayersChanged >= 1);
            Assert.Equal((personal.Count(x => x < 1100), personal.Count(x => x < 1200)), (r.Data.Ranks[0].PlayersBefore, r.Data.Ranks[0].PlayersAfter));
        }
        Assert.Equal(new[] { 0, 1200, 1300, 1500, 1700 }, r.Data!.Ranks.Select(x => x.From));
        Assert.Equal(99, r.Data.Samples.Single(s => s.Gap == 400).FavoriteWinPercent);
        Assert.Equal((1100m, 400m), (RuntimeSettings.Get(SettingKeys.EloRankSilver), RuntimeSettings.Get(SettingKeys.EloScale)));

        Is(await Settings.PreviewEloAsync(new() { Values = new() { [SettingKeys.WalletMinDeposit] = 20_000 } }), 400, "không thuộc nhóm Elo");
        Is(await Settings.PreviewEloAsync(new() { Values = new() { [SettingKeys.EloRankSilver] = 1300 } }), 400, "tăng dần");
    }

    // ---------------- Admin đặt tay Elo
    [Fact, UT("SetRatingAsync", 'N', "Người chơi Elo 1000, có hồ sơ môn BEGINNER", "Admin đặt 1350 kèm lý do", "200; Elo 1350 hạng Vàng, trình độ ADVANCED, Fair Play giữ nguyên; có lịch sử, nhật ký, thông báo")]
    public async Task SetRating_player()
    {
        var admin = await User("Admin"); var u = await User(); var s = await Sport(); var r = await Personal(u.Id, s.Id);
        await Add(new UserSportProfile { Id = Guid.NewGuid(), UserId = u.Id, SportCategoryId = s.Id, SkillLevel = "BEGINNER" });
        var res = await Skill.SetRatingAsync(admin.Id, r.Id, new() { Rating = 1350, Reason = "Nhập kết quả giải tỉnh" }); Is(res, 200, "1000 → 1350");
        Assert.Equal((1350, "Vàng", u.FullName), (res.Data!.Rating, res.Data.Rank, res.Data.OwnerName));
        var history = await Skill.GetRatingHistoryAsync(r.Id); Is(history, 200);
        var h = Assert.Single(history.Data!.Items); Assert.Equal(("ADMIN", 1000, 1350, 350, "Nhập kết quả giải tỉnh"), (h.Source, h.RatingBefore, h.RatingAfter, h.Delta, h.Reason));
        await using var db = Db();
        Assert.Equal("ADVANCED", (await db.UserSportProfiles.SingleAsync(p => p.UserId == u.Id && p.SportCategoryId == s.Id)).SkillLevel);
        Assert.Equal(100m, (await db.Accounts.FindAsync(u.Id))!.FairPlayScore); Assert.False((await Personal(u.Id, s.Id)).IsAssessmentLocked);
        Assert.True(await db.AuditLogs.AnyAsync(a => a.UserId == admin.Id && a.Action == SkillRatingService.SetRatingAction));
        Assert.True(await db.NotificationLogs.AnyAsync(n => n.UserId == u.Id && n.Body.Contains("1000 → 1350") && n.Body.Contains("Nhập kết quả giải tỉnh")));
    }

    [Fact, UT("SetRatingAsync", 'N', "Đội 2 người", "Admin đặt Elo đội 1500", "200; trình độ đội PROFESSIONAL; cả 2 thành viên nhận thông báo; Elo cá nhân giữ nguyên")]
    public async Task SetRating_team()
    {
        var m = await User(); var (cap, team) = await Team(m); var sport = await TeamSport(); SportRating r;
        await using (var db = Db()) r = await db.SportRatings.AsNoTracking().SingleAsync(x => x.OwnerId == team && x.RatingType == EloRules.Team);
        Is(await Skill.SetRatingAsync((await User("Admin")).Id, r.Id, new() { Rating = 1500, Reason = "Đội tuyển trường" }), 200, "Khi đội đổi thành viên");
        await using var after = Db();
        Assert.Equal("PROFESSIONAL", (await after.Teams.FindAsync(team))!.SkillLevel);
        foreach (var id in new[] { cap.Id, m.Id }) Assert.True(await after.NotificationLogs.AnyAsync(n => n.UserId == id && n.Body.Contains("1500")));
        Assert.Equal(1000, (await Personal(cap.Id, sport.Id)).Rating);
    }

    [Fact, UT("SetRatingAsync", 'A', "Người chơi Elo 1000", "Thiếu lý do / thiếu Elo / 3001 / dưới mức thấp nhất / bằng Elo hiện tại / id sai", "400, 400, 400, 400, 400, 404")]
    public async Task SetRating_invalid()
    {
        await Set((SettingKeys.EloFloor, 500));
        var admin = (await User("Admin")).Id; var u = await User(); var s = await Sport(); var id = (await Personal(u.Id, s.Id)).Id;
        Is(await Skill.SetRatingAsync(admin, id, new() { Rating = 1200, Reason = " " }), 400, "lý do");
        Is(await Skill.SetRatingAsync(admin, id, new() { Reason = "x" }), 400, "từ 500 đến 3000");
        Is(await Skill.SetRatingAsync(admin, id, new() { Rating = 3001, Reason = "x" }), 400);
        Is(await Skill.SetRatingAsync(admin, id, new() { Rating = 499, Reason = "x" }), 400);
        Is(await Skill.SetRatingAsync(admin, id, new() { Rating = 1000, Reason = "x" }), 400, "đã là 1000");
        Is(await Skill.SetRatingAsync(admin, Guid.NewGuid(), new() { Rating = 1200, Reason = "x" }), 404);
    }

    [Fact, UT("GetRatingsAsync", 'N', "A (1400), B (1200) và 1 đội cùng môn", "Lọc theo môn; ownerType USER / TEAM / sai; tìm theo tên, email", "Elo cao trước; lọc đúng loại; 400; đúng 1 người")]
    public async Task Ratings_filterAndSearch()
    {
        var (cap, team) = await Team(); var sport = await TeamSport(); var b = await User(); await SetElo(cap.Id, sport.Id, 1400); await SetElo(b.Id, sport.Id, 1200);
        var users = await Skill.GetRatingsAsync(null, sport.Id, "user", pageSize: 100); Is(users, 200);
        Assert.Equal(new[] { cap.Id, b.Id }, users.Data!.Items.Take(2).Select(x => x.OwnerId));
        var t = Assert.Single((await Skill.GetRatingsAsync(null, sport.Id, "TEAM")).Data!.Items); Assert.Equal((team, (string?)null), (t.OwnerId, t.OwnerEmail)); Assert.NotNull(t.OwnerName);
        Is(await Skill.GetRatingsAsync(null, sport.Id, "CLUB"), 400);
        Assert.Equal(b.Id, Assert.Single((await Skill.GetRatingsAsync(b.Email!.ToUpper(), sport.Id, null)).Data!.Items).OwnerId);
        Assert.Contains((await Skill.GetRatingsAsync(b.FullName, sport.Id, null)).Data!.Items, x => x.OwnerId == b.Id && x.OwnerEmail == b.Email);
    }
}
