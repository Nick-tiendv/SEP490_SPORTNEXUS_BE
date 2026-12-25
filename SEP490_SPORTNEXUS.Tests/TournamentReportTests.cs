using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Đợt 5: chấm trọng tài, thẻ thành tích, báo cáo vận hành, ngày hội đa môn</summary>
public class TournamentReportTests(DbFixture fx) : OpsBase(fx)
{
    async Task Finish(Guid organizer, Guid match, int side = 1) => Is(await Tours.UpdateScoreAndAdvanceAsync(organizer, match, new() { ScoreP1 = side == 1 ? 3 : 1, ScoreP2 = side == 1 ? 1 : 3 }), 200);
    /// <summary>Đá hết giải loại trực tiếp 4 người: winner thắng cả 2 trận</summary>
    async Task PlayAll(Guid organizer, Guid tour, Guid winner)
    {
        foreach (var i in new[] { 2, 3, 1 }) { var m = (await Matches(tour)).Single(x => x.MatchIndex == i); await Finish(organizer, m.Id, m.Participant2!.UserId == winner ? 2 : 1); }
    }

    [Fact, UT("RateRefereeAsync", 'N', "Trận có trọng tài R (Fair Play 90), vừa xong", "Người ngoài chấm; 2 sao không lý do; 2 người chấm 5 và 4 sao; sửa phiếu; hết hạn chạy job 2 lần", "400; 400; 200; R được cộng điểm đúng 1 lần theo trung bình 4,5 sao")]
    public async Task RefereeRating()
    {
        var (o, _, _, t, m, p1, p2) = await ScheduledBracket(-30); var r = await User(fairPlay: 90); var staff = await Referee(o, t, r);
        Is(await Tours.SetMatchOfficialsAsync(o.Id, m, new() { StaffIds = new() { staff } }), 200);
        Is(await Tours.RateRefereeAsync(p1.Id, m, new() { StaffId = staff, Score = 5 }), 400, "khi trận đã kết thúc");
        await Finish(o.Id, m);
        Is(await Tours.RateRefereeAsync(o.Id, m, new() { StaffId = staff, Score = 5 }), 400, "Chỉ người thi đấu"); Is(await Tours.RateRefereeAsync(p1.Id, m, new() { StaffId = staff, Score = 2 }), 400, "lý do");
        Is(await Tours.RateRefereeAsync(p1.Id, m, new() { StaffId = Guid.NewGuid(), Score = 5 }), 400, "không bắt chính"); Is(await Tours.RateRefereeAsync(p1.Id, m, new() { StaffId = staff, Score = 6 }), 400);
        Is(await Tours.RateRefereeAsync(p1.Id, m, new() { StaffId = staff, Score = 1, Comment = "Bấm nhầm" }), 200); Is(await Tours.RateRefereeAsync(p1.Id, m, new() { StaffId = staff, Score = 5 }), 200);
        Is(await Tours.RateRefereeAsync(p2.Id, m, new() { StaffId = staff, Score = 4 }), 200);
        async Task<decimal> Score() { await using var db = Db(); return (await db.Accounts.FindAsync(r.Id))!.FairPlayScore; }
        await Tours.ProcessDueAsync(Now); Assert.Equal(90m, await Score());
        await Edit(m, x => x.FinishedAt = Now.AddHours(-25));
        await Tours.ProcessDueAsync(Now); await Tours.ProcessDueAsync(Now); Assert.Equal(92m, await Score());
        Is(await Tours.RateRefereeAsync(p2.Id, m, new() { StaffId = staff, Score = 5 }), 400, "Đã quá 24 giờ"); Assert.False(Prop<bool>((await Tours.GetMatchRefereesAsync(p1.Id, m)).Data, "canRate"));
        var item = Assert.Single(((OperationsReportResponse)(await Tours.GetOperationsReportAsync(o.Id, t)).Data!).Referees); Assert.Equal((2, 4.5, 1), (item.Ratings, item.AverageScore!.Value, item.Matches));
    }

    [Fact, UT("GetAthleteCardAsync", 'N', "4 người, A Elo 1200 thắng 1 người 1800 ở bán kết rồi vô địch", "Xem thẻ của A khi Elo chưa tính, tính Elo, xem lại; xem thẻ người thua chung kết", "Hạng 1, 2 trận thắng, Elo chờ tính; sau đó Elo tăng, trận bất ngờ nhất là trận hạ người 1800; người thua chung kết là á quân")]
    public async Task AthleteCard()
    {
        var p = await Players(4); var sport = (await TeamSport()).Id;
        await using (var db = Db())
        {
            for (int i = 0; i < 4; i++) { var id = p[i].Id; (await db.SportRatings.FirstAsync(r => r.OwnerId == id && r.SportCategoryId == sport)).Rating = i == 0 ? 1200 : 1800; }
            await db.SaveChangesAsync();
        }
        var (o, _, _, t) = await Draw(null, p); await PlayAll(o.Id, t, p[0].Id);
        async Task<AthleteCardResponse> Card(Guid user) => (AthleteCardResponse)(await Tours.GetAthleteCardAsync(t, user)).Data!;
        var card = await Card(p[0].Id); Assert.Equal((1, "Vô địch", 2, 2, true), (card.Rank, card.Achievement, card.Played, card.Won, card.EloPending)); Assert.Null(card.EloBefore);
        await Tours.ProcessDueAsync(Now.AddDays(3));
        card = await Card(p[0].Id); Assert.False(card.EloPending); Assert.Equal(1200, card.EloBefore); Assert.True(card.EloAfter > 1200);
        Assert.Equal(600, card.BestUpset!.OpponentEloGap); Assert.All(card.Matches, m => Assert.Equal(("WIN", 1, 0), (m.Result, m.MyScore, m.OpponentScore)));
        var final = (await Matches(t)).Single(m => m.MatchIndex == 1); var second = await Card((final.Participant1!.UserId == p[0].Id ? final.Participant2 : final.Participant1)!.UserId!.Value);
        Assert.Equal((2, "Á quân", 1, 1), (second.Rank, second.Achievement, second.Won, second.Lost));
        Is(await Tours.GetAthleteCardAsync(t, o.Id), 404);
    }

    [Fact, UT("GetOperationsReportAsync", 'N', "2 bán kết lịch 60 phút trên 1 sân: trận 1 đúng giờ đá 30 phút, trận 2 trễ 20 phút đá 40 phút; sân giữ 180 phút; Ban tổ chức có 1 giải trước", "Xem báo cáo; người khác xem", "Trễ trung bình 10 phút, sân dùng 70 / 180 phút, có số liệu giải trước; 403")]
    public async Task OperationsReport()
    {
        var p = await Players(4); var (o, f, s, t) = await Draw(null, p); var c = await Court(f, s); var start = Min(-300); var slots = await Hold(c, t, start, 3);
        var semis = (await Matches(t)).Where(m => m.MatchIndex > 1).ToList();
        for (int i = 0; i < 2; i++) { int k = i; await Edit(semis[i].Id, m => { m.CourtSlotId = slots[k].Id; m.StartedAt = slots[k].StartTime.AddMinutes(20 * k); }); await Finish(o.Id, semis[i].Id); await Edit(semis[i].Id, m => m.FinishedAt = m.StartedAt!.Value.AddMinutes(30 + 10 * k)); }
        await using (var db = Db())
        {
            var current = (await db.Tournaments.FindAsync(t))!;
            var old = db.Entry(current).CurrentValues.Clone().ToObject() as SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments.Tournament;
            old!.Id = Guid.NewGuid(); old.Name = Uniq("Giải trước "); old.StartDate = Now.AddDays(-60); old.EndDate = Now.AddDays(-59); old.Status = TournamentStatus.FINISHED; db.Tournaments.Add(old); await db.SaveChangesAsync();
        }
        var r = (OperationsReportResponse)(await Tours.GetOperationsReportAsync(o.Id, t)).Data!;
        Assert.Equal((4, 2, 0), (r.Summary.Competitors, r.Summary.PlayedMatches, r.Summary.Walkovers)); Assert.Equal((10d, 20d, 35d), (r.Summary.AverageDelayMinutes!.Value, r.Summary.MaxDelayMinutes!.Value, r.Summary.AverageMatchMinutes!.Value));
        var court = Assert.Single(r.Courts); Assert.Equal((180, 70, 2, 38.9), (court.HeldMinutes, court.UsedMinutes, court.Matches, court.UsePercent)); Assert.Equal(f.Name, Assert.Single(r.Facilities).FacilityName);
        Assert.StartsWith("Giải trước", r.Previous!.TournamentName);
        Is(await Tours.GetOperationsReportAsync(p[0].Id, t), 403); Is(await Tours.GetOperationsReportAsync(p[0].Id, t, true), 200);
    }

    [Fact, UT("GetFestivalAsync", 'N', "Ngày hội có 2 giải 2 môn, A đấu cả 2; A, B thuộc Khoa X, C Khoa Y", "Thêm giải, xếp đơn vị, đá xong 2 giải (A vô địch giải 1, C vô địch giải 2), xem trang ngày hội", "Tổng sắp đúng số huy chương, A trong danh sách đa môn; giải của người khác 403; người ngoài sửa 403")]
    public async Task Festival_medalTable()
    {
        var p = await Players(7); var a = p[0]; var c = p[2]; var (o, _, _, t1) = await Draw(null, a, p[1], c, p[3]);
        UseSport(await Sport()); var (other, _, _, t2) = await Tour();
        await using (var db = Db()) { (await db.Tournaments.FindAsync(t2))!.OrganizerId = o.Id; await db.SaveChangesAsync(); }
        foreach (var x in new[] { a, c, p[4], p[5] }) Is(await Tours.RegisterTournamentAsync(x.Id, t2, null), 200);
        Is(await Tours.CreateFestivalAsync(o.Id, new() { Name = " " }), 400);
        var r = await Tours.CreateFestivalAsync(o.Id, new() { Name = "Hội thao FPT", StartDate = Now, EndDate = Now.AddDays(3) }); Is(r, 201); var id = Prop<Guid>(r.Data, "Id");
        Is(await Tours.SetFestivalTournamentAsync(other.Id, id, t1, true), 403); Is(await Tours.SetFestivalTournamentAsync(o.Id, id, t1, true), 200); Is(await Tours.SetFestivalTournamentAsync(o.Id, id, t2, true), 200); Is(await Tours.SetFestivalTournamentAsync(o.Id, id, t1, true), 400);
        var (_, _, _, foreign) = await Tour(); Is(await Tours.SetFestivalTournamentAsync(o.Id, id, foreign, true), 403, "do Ban tổ chức");
        Is(await Tours.SetFestivalUnitsAsync(o.Id, id, new() { new() { AccountId = p[6].Id, UnitName = "Khoa X" } }), 400, "chưa đăng ký"); Is(await Tours.SetFestivalUnitsAsync(a.Id, id, new() { new() { AccountId = a.Id, UnitName = "Khoa X" } }), 403);
        Is(await Tours.SetFestivalUnitsAsync(o.Id, id, new() { new() { AccountId = a.Id, UnitName = "Khoa X" }, new() { AccountId = p[1].Id, UnitName = "khoa x" }, new() { AccountId = c.Id, UnitName = "Khoa Y" }, new() { AccountId = p[3].Id, UnitName = "Khoa Z" } }), 200);
        Is(await Tours.SetFestivalUnitsAsync(o.Id, id, new() { new() { AccountId = p[3].Id } }), 200);
        await PlayAll(o.Id, t1, a.Id); Is(await Tours.GenerateBracketAsync(t2, o.Id), 200); await PlayAll(o.Id, t2, c.Id);

        var fest = (FestivalResponse)(await Tours.GetFestivalAsync(id)).Data!;
        Assert.Equal((2, 6, false), (fest.Tournaments.Count, fest.Athletes, fest.CanManage));
        // Mỗi giải 1 vàng, 1 bạc, 2 đồng
        Assert.Equal((2, 2, 4), (fest.Medals.Sum(m => m.Gold), fest.Medals.Sum(m => m.Silver), fest.Medals.Sum(m => m.Bronze)));
        Assert.Equal(new[] { "Khoa X", "Khoa Y" }, fest.Medals.Where(m => m.Gold == 1).Select(m => m.UnitName).OrderBy(x => x)); Assert.DoesNotContain(fest.Medals, m => m.UnitName == "Khoa Z" || m.UnitName == "khoa x");
        Assert.Equal("Chưa xếp đơn vị", fest.Medals.Last().UnitName);
        Assert.Equal(new[] { a.Id, c.Id }.OrderBy(x => x), fest.MultiSportAthletes.Select(x => x.UserId).OrderBy(x => x)); Assert.All(fest.MultiSportAthletes, x => Assert.Equal((2, 2), (x.Tournaments, x.Medals)));
        Is(await Tours.DeleteFestivalAsync(a.Id, id), 403); Is(await Tours.DeleteFestivalAsync(o.Id, id), 200); Is(await Tours.GetFestivalAsync(id), 404); Is(await Tours.GetDrawAsync(t1), 200);
    }

    [Fact, UT("GenerateBracketAsync", 'N', "Ngày hội, 4 người trong 1 giải: 2 người Khoa X, 2 người Khoa Y", "Xếp đơn vị rồi sinh sơ đồ", "Vòng 1 không ai gặp người cùng đơn vị")]
    public async Task Festival_unitsSeparatedInDraw()
    {
        var p = await Players(4); var (o, _, _, t) = await Tour(); foreach (var x in p) Is(await Tours.RegisterTournamentAsync(x.Id, t, null), 200);
        var id = Prop<Guid>((await Tours.CreateFestivalAsync(o.Id, new() { Name = "Hội thao" })).Data, "Id"); Is(await Tours.SetFestivalTournamentAsync(o.Id, id, t, true), 200);
        Is(await Tours.SetFestivalUnitsAsync(o.Id, id, p.Select((x, i) => new SEP490_SPORTNEXUS_BE.Services.RequestModel.FestivalUnitItem { AccountId = x.Id, UnitName = i < 2 ? "Khoa X" : "Khoa Y" }).ToList()), 200);
        Is(await Tours.GenerateBracketAsync(t, o.Id), 200); var x1 = new HashSet<Guid?> { p[0].Id, p[1].Id };
        Assert.All((await Matches(t)).Where(m => m.MatchIndex > 1), m => Assert.True(x1.Contains(m.Participant1!.UserId) != x1.Contains(m.Participant2!.UserId)));
    }
}
