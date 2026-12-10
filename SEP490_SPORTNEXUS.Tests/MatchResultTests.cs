using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.System;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Kết quả hòa vòng bảng bóng đá và thời điểm tính Elo (sau hạn khiếu nại)</summary>
public class MatchResultTests(DbFixture fx) : TeamBase(fx)
{
    async Task<List<BracketMatch>> Matches(Guid child) { await using var db = Db(); return await db.BracketMatches.AsNoTracking().Where(m => m.TournamentId == child).ToListAsync(); }

    async Task<SportRating?> TeamRating(Guid teamId) { await using var db = Db(); return await db.SportRatings.AsNoTracking().FirstOrDefaultAsync(r => r.OwnerId == teamId && r.RatingType == EloRules.Team); }

    /// <summary>Giải bóng đá n đội 5 người (đăng ký theo đội, sân 5), thể thức format. Trả về (BTC, bảng, các đội)</summary>
    async Task<(Account o, Guid child, List<Guid> teams)> Football(int teams, string format)
    {
        UseSport(await Sport(scoring: "FOOTBALL"));
        var (o, _, _, child) = await Tour(TournamentCategoryType.PREMADE_TEAMS, max: 8);
        var ids = new List<Guid>();
        for (int i = 0; i < teams; i++) { var (cap, t) = await Team(await User(), await User(), await User(), await User()); Is(await Tours.RegisterTournamentAsync(cap.Id, child, t), 200); ids.Add(t); }
        Is(await Tours.GenerateBracketAsync(child, o.Id, false, format), 200);
        return (o, child, ids);
    }

    async Task<Guid> TeamOf(Guid participantId) { await using var db = Db(); return (await db.TournamentParticipants.FindAsync(participantId))!.TeamId!.Value; }

    [Fact, UT("UpdateScoreAndAdvanceAsync", 'N', "Vòng tròn bóng đá 3 đội", "Trận vòng bảng 1 - 1, không luân lưu", "200; trận DRAW, không bên thắng; bảng xếp hạng: mỗi đội 1 trận hòa, 1 điểm", "... Hai bên hòa 1 - 1 (hòa).")]
    public async Task UpdateScore_draw()
    {
        var (o, child, _) = await Football(3, "ROUND_ROBIN");
        var m = (await Matches(child)).First(x => x.Stage == "GROUP");
        Is(await Tours.UpdateScoreAndAdvanceAsync(o.Id, m.Id, new() { ScoreP1 = 1, ScoreP2 = 1 }), 200, "hòa");
        var after = (await Matches(child)).First(x => x.Id == m.Id);
        Assert.Null(after.WinnerId); Assert.Equal(MatchResultTypes.Draw, after.ResultType); Assert.Equal("FINISHED", after.Status);
        var st = await Tours.GetStandingsAsync(child); Is(st, 200);
        var json = System.Text.Json.JsonSerializer.Serialize(st.Data);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(json, "\"Drawn\":1").Count);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(json, "\"Drawn\":1,\"Lost\":0,\"Points\":1").Count);
    }

    [Fact, UT("ApplyMatchAsync (qua ProcessPendingRatingsAsync)", 'N', "Trận vòng bảng bóng đá hòa, 2 đội cùng Elo 1000", "Hết hạn khiếu nại", "Elo 2 đội giữ 1000 (hòa đúng kỳ vọng), mỗi đội tính 1 trận")]
    public async Task ApplyRatings_draw()
    {
        var (o, child, _) = await Football(3, "ROUND_ROBIN");
        var m = (await Matches(child)).First(x => x.Stage == "GROUP");
        Is(await Tours.UpdateScoreAndAdvanceAsync(o.Id, m.Id, new() { ScoreP1 = 2, ScoreP2 = 2 }), 200);
        await ApplyRatings();
        var a = await TeamRating(await TeamOf(m.Participant1Id!.Value)); var b = await TeamRating(await TeamOf(m.Participant2Id!.Value));
        Assert.Equal(1000, a!.Rating); Assert.Equal(1000, b!.Rating); Assert.Equal(1, a.RatedMatches);
    }

    [Fact, UT("UpdateScoreAndAdvanceAsync", 'A', "Chung kết (loại trực tiếp) bóng đá", "Tỉ số 1 - 1, không luân lưu", "400", "Tổng tỉ số đang hòa (1 - 1). Vui lòng nhập kết quả loạt sút luân lưu ...")]
    public async Task UpdateScore_knockoutDraw()
    {
        var (o, child, _) = await Football(2, "KNOCKOUT");
        var m = (await Matches(child)).Single();
        Is(await Tours.UpdateScoreAndAdvanceAsync(o.Id, m.Id, new() { ScoreP1 = 1, ScoreP2 = 1 }), 400, "luân lưu");
    }

    [Fact, UT("UpdateScoreAndAdvanceAsync", 'A', "Vòng tròn bóng đá", "Tỉ số 0 - 0 nhưng có WinnerId", "400", "Tỉ số hòa nên trận không có đấu thủ thắng (bỏ WinnerId).")]
    public async Task UpdateScore_drawWithWinner()
    {
        var (o, child, _) = await Football(3, "ROUND_ROBIN");
        var m = (await Matches(child)).First(x => x.Stage == "GROUP");
        Is(await Tours.UpdateScoreAndAdvanceAsync(o.Id, m.Id, new() { ScoreP1 = 0, ScoreP2 = 0, WinnerId = m.Participant1Id }), 400, "không có đấu thủ thắng");
    }

    [Fact, UT("UpdateScoreAndAdvanceAsync", 'B', "Vòng tròn môn cầu lông (tính theo ván)", "Nhập 1 ván 21 - 21", "400 (môn tính ván không có hòa)")]
    public async Task UpdateScore_noDrawBadminton()
    {
        UseSport(await Sport(scoring: "BADMINTON"));
        var (o, _, _, child) = await Tour(max: 8);
        for (int i = 0; i < 3; i++) Is(await Tours.RegisterTournamentAsync((await User()).Id, child, null), 200);
        Is(await Tours.GenerateBracketAsync(child, o.Id, false, "ROUND_ROBIN"), 200);
        var m = (await Matches(child)).First(x => x.Stage == "GROUP");
        Assert.Equal(400, (await Tours.UpdateScoreAndAdvanceAsync(o.Id, m.Id, new() { ScoreP1 = 21, ScoreP2 = 21 })).StatusCode);
    }

    [Fact, UT("ProcessPendingRatingsAsync", 'N', "Chung kết đơn vừa nhập tỉ số", "Chạy job 10 phút sau, rồi 16 phút sau", "10 phút: Elo chưa đổi (đang trong hạn khiếu nại 15 phút); 16 phút: người thắng 1040")]
    public async Task ProcessPendingRatingsAsync_window()
    {
        var (o, _, s, _, m, a, _) = await Bracket();
        Is(await Tours.UpdateScoreAndAdvanceAsync(o.Id, m, new() { ScoreP1 = 3, ScoreP2 = 1 }), 200);
        Assert.Equal(0, await Tours.ProcessPendingRatingsAsync(DateTimeOffset.UtcNow.AddMinutes(10)));
        await using (var db = Db()) Assert.Equal(1000, (await db.SportRatings.FirstAsync(r => r.OwnerId == a.Id && r.SportCategoryId == s.Id)).Rating);
        Assert.Equal(1, await ApplyRatings());
        await using (var db = Db()) Assert.Equal(1040, (await db.SportRatings.FirstAsync(r => r.OwnerId == a.Id && r.SportCategoryId == s.Id)).Rating);
        Assert.Equal(0, await ApplyRatings());
    }

    [Fact, UT("ProcessPendingRatingsAsync", 'B', "Chung kết đơn có khiếu nại kết quả đang chờ xử lý", "Chạy job sau hạn khiếu nại; rồi Admin bác khiếu nại và chạy lại", "Lần 1: Elo chưa đổi; lần 2: Elo được tính")]
    public async Task ProcessPendingRatingsAsync_openComplaint()
    {
        var (o, _, s, _, m, a, b) = await Bracket();
        Is(await Tours.UpdateScoreAndAdvanceAsync(o.Id, m, new() { ScoreP1 = 3, ScoreP2 = 1 }), 200);
        var report = await Add(new SystemReport { Id = Guid.NewGuid(), ReporterId = b.Id, TargetType = ReportTargetType.MATCH, TargetObjectId = m, Reason = "WRONG_MATCH_RESULT", Description = "Sai tỉ số" });
        Assert.Equal(0, await ApplyRatings());
        await using (var db = Db()) await db.SystemReports.Where(r => r.Id == report.Id).ExecuteUpdateAsync(x => x.SetProperty(r => r.Status, ReportStatus.REJECTED));
        Assert.Equal(1, await ApplyRatings());
        await using (var db = Db()) Assert.Equal(1040, (await db.SportRatings.FirstAsync(r => r.OwnerId == a.Id && r.SportCategoryId == s.Id)).Rating);
    }

    [Fact, UT("ProcessPendingRatingsAsync", 'N', "Elo đã tính cho kết quả cũ", "Sửa tỉ số đổi bên thắng, chạy job", "Elo cũ được hoàn ngay khi sửa; sau hạn khiếu nại tính lại theo kết quả mới")]
    public async Task ProcessPendingRatingsAsync_edit()
    {
        var (o, _, s, child) = await Tour(max: 4);
        for (int i = 0; i < 4; i++) Is(await Tours.RegisterTournamentAsync((await User()).Id, child, null), 200);
        Is(await Tours.GenerateBracketAsync(child, o.Id), 200);
        var semi = (await Matches(child)).First(x => x.MatchIndex == 2);
        Guid p1, p2; await using (var db = Db()) { p1 = (await db.TournamentParticipants.FindAsync(semi.Participant1Id))!.UserId!.Value; p2 = (await db.TournamentParticipants.FindAsync(semi.Participant2Id))!.UserId!.Value; }
        Is(await Tours.UpdateScoreAndAdvanceAsync(o.Id, semi.Id, new() { ScoreP1 = 3, ScoreP2 = 1 }), 200); await ApplyRatings();
        Is(await Tours.UpdateScoreAndAdvanceAsync(o.Id, semi.Id, new() { ScoreP1 = 1, ScoreP2 = 3 }), 200);
        await using (var db = Db()) Assert.Equal(1000, (await db.SportRatings.FirstAsync(r => r.OwnerId == p1 && r.SportCategoryId == s.Id)).Rating);
        await ApplyRatings();
        await using (var db = Db()) Assert.True((await db.SportRatings.FirstAsync(r => r.OwnerId == p2 && r.SportCategoryId == s.Id)).Rating > 1000);
    }
}

/// <summary>Đơn sân của kèo LFG bị Admin hủy với tỉ lệ hoàn dưới 100% sau khi người chơi đã check-in kèo</summary>
public class LfgPartialRefundTests(DbFixture fx) : LfgBase(fx)
{
    async Task<Guid> BookingOf(Guid card) { await using var db = Db(); return await db.LfgCards.Where(c => c.Id == card).Select(c => c.BookingId).FirstAsync(); }

    [Fact, UT("AdminCancelBookingAsync", 'N', "Kèo sân 150.000đ: người chơi đã check-in (50.000đ thành phần góp tiền sân), chủ kèo 100.000đ", "Admin hủy đơn, hoàn 0%", "Người chơi hoàn đủ 50.000đ; chủ kèo không được hoàn")]
    public async Task AdminCancel_zero()
    {
        var (h, card, sl) = await Card(); var p = await Joined(card); await Move(sl.Id, -3, -2);
        await Svc<ILfgSettlementService>().ReleaseDueAsync(Now);
        Is(await Svc<IBookingService>().AdminCancelBookingAsync((await User("Admin")).Id, await BookingOf(card), new() { RefundPercentage = 0 }), 200);
        Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(p.Id));
        Assert.Equal(new[] { 900_000m, 0m }, await WalletOf(h.Id));
    }

    [Fact, UT("AdminCancelBookingAsync", 'N', "Như trên", "Admin hủy đơn, hoàn 50% (75.000đ)", "Người chơi hoàn đủ 50.000đ; chủ kèo được 25.000đ còn lại")]
    public async Task AdminCancel_half()
    {
        var (h, card, sl) = await Card(); var p = await Joined(card); await Move(sl.Id, -3, -2);
        await Svc<ILfgSettlementService>().ReleaseDueAsync(Now);
        Is(await Svc<IBookingService>().AdminCancelBookingAsync((await User("Admin")).Id, await BookingOf(card), new() { RefundPercentage = 50 }), 200);
        Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(p.Id));
        Assert.Equal(new[] { 925_000m, 0m }, await WalletOf(h.Id));
    }

    [Fact, UT("AdminCancelBookingAsync", 'N', "Đơn sân thường (không phải kèo), 1 người trả 100.000đ", "Admin hủy, hoàn 50%", "Hoàn 50.000đ như cũ (không ảnh hưởng)")]
    public async Task AdminCancel_normalBooking()
    {
        var (_, _, c, _) = await Venue(); var u = await User(balance: 500_000); var sl = await Slot(c, Hour(72));
        var r = await Svc<IBookingService>().CreateBookingAsync(u.Id, new() { CourtSlotId = sl.Id }); Is(r, 201);
        Guid bookingId; await using (var db = Db()) bookingId = await db.Bookings.Where(b => b.CourtSlotId == sl.Id).Select(b => b.Id).FirstAsync();
        Is(await Svc<IBookingService>().AdminCancelBookingAsync((await User("Admin")).Id, bookingId, new() { RefundPercentage = 50 }), 200);
        Assert.Equal(new[] { 450_000m, 0m }, await WalletOf(u.Id));
    }
}
