using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.MasterData;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Đợt 5: giải ở nhiều cơ sở (chủ cơ sở phụ duyệt, tiền thuê, xếp trận, trả ca)</summary>
public class TournamentFacilityTests(DbFixture fx) : OpsBase(fx)
{
    static readonly DateTimeOffset Start = Hour(168);

    /// <summary>Giải 4 người (Ban tổ chức ví 1.000.000đ) và cơ sở phụ của người khác có n ca trống 100.000đ</summary>
    async Task<(Account o, Guid tour, Account partner, Facility f2, Court court, List<CourtSlot> slots, Account[] players)> Setup(int count = 3, DateTimeOffset? at = null)
    {
        var p = await Players(4); var (o, _, s, t) = await Draw(null, p); var partner = await Owner(); var f2 = await Facility(partner); var c = await Court(f2, s);
        var slots = new List<CourtSlot>(); for (int i = 0; i < count; i++) slots.Add(await Slot(c, (at ?? Start).AddMinutes(60 * i), 60, price: 100_000));
        await using var db = Db(); var tour = (await db.Tournaments.FindAsync(t))!; tour.StartDate = slots[0].StartTime.AddHours(-1); tour.EndDate = slots[^1].EndTime.AddDays(1); await db.SaveChangesAsync();
        return (o, t, partner, f2, c, slots, p);
    }
    async Task<Guid> Request(Account o, Guid tour, Facility f, List<CourtSlot> slots)
    {
        var r = await Tours.RequestFacilityAsync(o.Id, tour, new() { FacilityId = f.Id, CourtSlotIds = slots.Select(s => s.Id).ToList(), Note = "Thêm sân" }); Is(r, 201);
        return Prop<Guid>(r.Data, "Id");
    }
    async Task<List<(CourtSlotStatus, Guid?)>> States(List<CourtSlot> slots) { await using var db = Db(); var ids = slots.Select(s => s.Id).ToList(); return (await db.CourtSlots.Where(s => ids.Contains(s.Id)).OrderBy(s => s.StartTime).ToListAsync()).Select(s => (s.Status, s.TournamentId)).ToList(); }

    [Fact, UT("RequestFacilityAsync", 'N', "Giải đã duyệt; cơ sở phụ của người khác có 3 ca trống 100.000đ", "Xin thuê 3 ca; xếp trận trước khi đồng ý; người khác đồng ý; chủ cơ sở đồng ý; xếp trận", "Giữ 300.000đ; 400; 403; 200; xếp được trận sang cơ sở phụ, lịch của đấu thủ hiện đúng cơ sở")]
    public async Task Request_approve_schedule()
    {
        var (o, t, partner, f2, c, slots, p) = await Setup();
        var semi = (await Matches(t)).First(m => m.MatchIndex > 1);
        var id = await Request(o, t, f2, slots);
        Assert.Equal(new[] { 700_000m, 300_000m }, await WalletOf(o.Id)); Assert.All(await States(slots), x => Assert.Equal((CourtSlotStatus.Reserved, (Guid?)t), x));
        Assert.True(await Notified(partner.Id, "Có giải đấu muốn thuê sân của bạn"));
        Is(await Tours.RequestFacilityAsync(o.Id, t, new() { FacilityId = f2.Id, CourtSlotIds = slots.Select(s => s.Id).ToList() }), 400, "Đã có yêu cầu");
        Is(await Tours.ScheduleMatchTimeAsync(o.Id, semi.Id, c.Id, slots[0].StartTime, slots[0].EndTime), 400, "không thuộc cơ sở");
        var inbox = Assert.Single((List<TournamentFacilityResponse>)(await Tours.GetFacilityRequestsAsync(partner.Id, "pending")).Data!); Assert.Equal((id, 3, "Thêm sân"), (inbox.Id, inbox.Slots.Count, inbox.RequestNote));
        Assert.Empty((List<TournamentFacilityResponse>)(await Tours.GetFacilitiesAsync(t)).Data!);
        Is(await Tours.RespondFacilityAsync(o.Id, id, true, null), 403); Is(await Tours.RespondFacilityAsync(partner.Id, id, true, null), 200); Is(await Tours.RespondFacilityAsync(partner.Id, id, false, "Đổi ý"), 400, "đã được xử lý");
        Is(await Tours.WithdrawFacilityAsync(o.Id, id), 400);
        Is(await Tours.ScheduleMatchTimeAsync(o.Id, semi.Id, c.Id, slots[0].StartTime, slots[0].EndTime), 200);
        var mine = Assert.Single((List<MyMatchResponse>)(await Tours.GetMyMatchesAsync(semi.Participant1!.UserId!.Value, null, null)).Data!, m => m.MatchId == semi.Id); Assert.Equal((f2.Id, f2.Name), (mine.FacilityId, mine.FacilityName));
        var publicRow = Assert.Single((List<TournamentFacilityResponse>)(await Tours.GetFacilitiesAsync(t)).Data!); Assert.Null(publicRow.RequestNote); Assert.All(publicRow.Slots, s => Assert.Null(s.Price));
        var list = await Tours.GetMyTournamentsAsync(partner.Id, true); Is(list, 200); Assert.Contains(((IEnumerable<object>)list.Data!).Cast<MyTournamentOwnerResponse>(), x => x.Id == t && x.CourtRentHeld == 300_000);
    }

    [Fact, UT("GetBracketAsync + GetScheduleAsync + GetMatchDetailAsync", 'N', "Bán kết 1 ở cơ sở phụ, bán kết 2 ở cơ sở chính, chung kết chưa xếp sân", "Xem sơ đồ, lịch sân, chi tiết trận",
        "facilityName đúng cơ sở của sân từng trận và từng khung giờ giữ sân; trận chưa xếp sân thì null")]
    public async Task FacilityName_perMatchCourt()
    {
        var (o, t, partner, f2, c, slots, _) = await Setup(); Is(await Tours.RespondFacilityAsync(partner.Id, await Request(o, t, f2, slots), true, null), 200);
        var c1 = await MainCourt(t); await Hold(c1, t, Start, 2);
        string main; await using (var db = Db()) main = await db.Tournaments.Where(x => x.Id == t).Select(x => x.Facility.Name).FirstAsync();
        var all = await Matches(t); Guid final = all.Single(m => m.MatchIndex == 1).Id, s1 = all.Single(m => m.MatchIndex == 2).Id, s2 = all.Single(m => m.MatchIndex == 3).Id;
        Is(await Tours.ScheduleMatchTimeAsync(o.Id, s1, c.Id, slots[0].StartTime, slots[0].EndTime), 200); Is(await Tours.ScheduleMatchTimeAsync(o.Id, s2, c1.Id, Start, Start.AddMinutes(60)), 200);

        var bracket = ((System.Collections.IEnumerable)(await Tours.GetBracketAsync(t)).Data!).Cast<object>().ToDictionary(x => Prop<Guid>(x, "Id"), x => Prop<string?>(x, "FacilityName"));
        Assert.Equal((null, f2.Name, main), (bracket[final], bracket[s1], bracket[s2]));
        var schedule = (await Svc<ITournamentCourtService>().GetScheduleAsync(t)).Data!;
        Assert.Equal((f2.Name, main), (schedule.Matches.Single(m => m.MatchId == s1).FacilityName, schedule.Matches.Single(m => m.MatchId == s2).FacilityName));
        Assert.Equal(2, schedule.Blocks.Count); Assert.All(schedule.Blocks, b => Assert.Equal(b.CourtId == c.Id ? f2.Name : main, b.FacilityName));
        async Task<string?> Name(Guid match) => ((MatchDetailResponse)(await Tours.GetMatchDetailAsync(match)).Data!).FacilityName;
        Assert.Equal((null, f2.Name, main), (await Name(final), await Name(s1), await Name(s2)));
    }

    [Fact, UT("RespondFacilityAsync", 'N', "Yêu cầu đang chờ", "Từ chối không lý do; từ chối có lý do; gửi lại rồi rút; gửi lại rồi quá hạn", "400; mỗi lần đều trả ca và hoàn đủ 300.000đ")]
    public async Task Reject_withdraw_expire_refundAll()
    {
        var (o, t, partner, f2, _, slots, _) = await Setup();
        async Task Returned() { Assert.Equal(new[] { 1_000_000m, 0m }, await WalletOf(o.Id)); Assert.All(await States(slots), x => Assert.Equal((CourtSlotStatus.Available, (Guid?)null), x)); }
        var id = await Request(o, t, f2, slots);
        Is(await Tours.RespondFacilityAsync(partner.Id, id, false, " "), 400, "lý do"); Is(await Tours.RespondFacilityAsync(partner.Id, id, false, "Bận sửa sân"), 200); await Returned();
        id = await Request(o, t, f2, slots); Is(await Tours.WithdrawFacilityAsync(partner.Id, id), 403); Is(await Tours.WithdrawFacilityAsync(o.Id, id), 200); await Returned();
        id = await Request(o, t, f2, slots);
        await using (var db = Db()) { (await db.TournamentFacilities.FindAsync(id))!.RespondBy = Now.AddMinutes(-1); await db.SaveChangesAsync(); }
        Is(await Tours.RespondFacilityAsync(partner.Id, id, true, null), 400, "quá hạn");
        await Tours.ProcessDueAsync(Now); await Returned(); Assert.True(await Notified(o.Id, "Cơ sở phụ không trả lời kịp"));
        Assert.Equal(new[] { "EXPIRED", "WITHDRAWN", "REJECTED" }, ((List<TournamentFacilityResponse>)(await Tours.GetFacilitiesAsync(t, o.Id)).Data!).Select(x => x.Status));
    }

    [Fact, UT("RequestFacilityAsync", 'A', "Ca đã có khách đặt; ví không đủ; ca ngoài ngày giải; cơ sở chính; không phải Ban tổ chức", "Gửi yêu cầu", "409, 400, 400, 400, 403; ví và ca giữ nguyên")]
    public async Task Request_invalid_nothingHeld()
    {
        var (o, t, partner, f2, c, slots, p) = await Setup(); var ids = slots.Select(s => s.Id).ToList();
        Task<ApiResponse<object?>> Send(Guid who, Guid f, params Guid[] s) => Tours.RequestFacilityAsync(who, t, new() { FacilityId = f, CourtSlotIds = s.ToList() });
        Is(await Send(p[0].Id, f2.Id, ids[0]), 403); Is(await Send(o.Id, f2.Id), 400, "ít nhất 1 ca"); Is(await Send(o.Id, Guid.NewGuid(), ids[0]), 404);
        await using (var db = Db()) Is(await Send(o.Id, (await db.Tournaments.FindAsync(t))!.FacilityId, ids[0]), 400, "cơ sở chính");
        var far = await Slot(c, Start.AddDays(20), 60, price: 100_000); Is(await Send(o.Id, f2.Id, far.Id), 400, "ngoài thời gian giải");
        var expensive = await Slot(c, slots[^1].EndTime, 60, price: 5_000_000); Is(await Send(o.Id, f2.Id, ids[0], expensive.Id), 400, "Số dư không đủ");
        await using (var db = Db()) { (await db.CourtSlots.FindAsync(ids[1]))!.Status = CourtSlotStatus.Booked; await db.SaveChangesAsync(); }
        Is(await Send(o.Id, f2.Id, ids.ToArray()), 409, "1 ca");
        Assert.Equal(new[] { 1_000_000m, 0m }, await WalletOf(o.Id)); Assert.Equal((CourtSlotStatus.Available, (Guid?)null), (await States(slots))[0]);
    }

    [Fact, UT("ProcessDueAsync", 'N', "Giải của chủ sân thuê 2 ca ở cơ sở phụ, ca 1 đã qua giờ", "Chạy job; Ban tổ chức tự trả ca; hủy giải", "Tiền ca 1 về chủ cơ sở phụ (trừ phí); không tự trả ca đã thuê để lấy lại 100%; hủy giải thì hoàn theo mốc hủy, ca mở lại, chủ cơ sở phụ được báo")]
    public async Task Payout_noSelfRelease_cancel()
    {
        var (o, t, partner, f2, c, slots, _) = await Setup(2);
        Is(await Tours.RespondFacilityAsync(partner.Id, await Request(o, t, f2, slots), true, null), 200);
        await using (var db = Db()) { var s = (await db.CourtSlots.FindAsync(slots[0].Id))!; s.StartTime = Min(-120); s.EndTime = Min(-60); await db.SaveChangesAsync(); }
        await Tours.ProcessDueAsync(Now);
        var earned = (await WalletOf(partner.Id))[0]; Assert.InRange(earned, 80_000m, 100_000m); Assert.Equal(new[] { 800_000m, 100_000m }, await WalletOf(o.Id));
        Is(await Svc<ITournamentCourtService>().ReleaseAsync(o.Id, t, new() { CourtIds = new() { c.Id } }), 400, "đã thuê");
        Is(await Tours.CancelTournamentAsync(o.Id, t, "Mưa bão"), 200);
        var after = await WalletOf(o.Id); Assert.Equal(0, after[1]); Assert.InRange(after[0], 800_000m, 900_000m);
        Assert.Equal((CourtSlotStatus.Available, (Guid?)null), (await States(slots)).Last()); Assert.True(await Notified(partner.Id, "Giải đấu thuê sân của bạn đã bị hủy"));
    }

    [Fact, UT("CancelTournamentAsync", 'N', "Yêu cầu cơ sở phụ đang chờ trả lời", "Hủy giải", "Hoàn 100%, yêu cầu WITHDRAWN, chủ cơ sở phụ không trả lời được nữa")]
    public async Task Cancel_withPendingRequest()
    {
        var (o, t, partner, f2, _, slots, _) = await Setup(2, Hour(30)); var id = await Request(o, t, f2, slots);
        Is(await Tours.CancelTournamentAsync(o.Id, t, "Không đủ nhân sự"), 200);
        Assert.Equal(new[] { 1_000_000m, 0m }, await WalletOf(o.Id)); Is(await Tours.RespondFacilityAsync(partner.Id, id, true, null), 400);
    }

    /// <summary>Sân con mới ở cơ sở chính của giải</summary>
    async Task<Court> MainCourt(Guid tour) { await using var db = Db(); var t = (await db.Tournaments.FindAsync(tour))!; return await Court((await db.Facilities.FindAsync(t.FacilityId))!, (await db.SportCategories.FindAsync(t.CategoryId))!); }

    [Fact, UT("GetOperationsReportAsync", 'N', "Mỗi cơ sở 1 trận bán kết đã đá; cơ sở phụ có 2 ca thuê 100.000đ, ca 1 đã qua giờ", "Chủ cơ sở phụ xem trước / sau khi đồng ý; người ngoài xem; Ban tổ chức xem; giải do người ngoài tổ chức, chủ cơ sở chính xem", "403 rồi chỉ thấy 1 trận, sân và tiền thuê của cơ sở mình; 403; thấy đủ 2 cơ sở; chỉ thấy cơ sở chính")]
    public async Task Report_facilityOwnerSeesOwnPart()
    {
        var (o, t, partner, f2, c, slots, p) = await Setup(2); var main = await MainCourt(t); var mainSlot = (await Hold(main, t, Min(-120), 1))[0];
        async Task<OperationsReportResponse> Report(Guid who) { var r = await Tours.GetOperationsReportAsync(who, t); Is(r, 200); return (OperationsReportResponse)r.Data!; }
        var id = await Request(o, t, f2, slots);
        Is(await Tours.GetOperationsReportAsync(partner.Id, t), 403); Is(await Tours.RespondFacilityAsync(partner.Id, id, true, null), 200);
        await using (var db = Db()) { var s = (await db.CourtSlots.FindAsync(slots[0].Id))!; s.StartTime = Min(-120); s.EndTime = Min(-60); await db.SaveChangesAsync(); }
        var semis = (await Matches(t)).Where(m => m.MatchIndex > 1).ToList();
        foreach (var (m, slot) in semis.Zip(new[] { slots[0], mainSlot })) { Is(await Tours.UpdateScoreAndAdvanceAsync(o.Id, m.Id, new() { ScoreP1 = 3, ScoreP2 = 1 }), 200); await Edit(m.Id, x => x.CourtSlotId = slot.Id); }
        await Tours.ProcessDueAsync(Now);

        var part = await Report(partner.Id); var f = Assert.Single(part.Facilities);
        Assert.Equal((1, 1, 4, 200_000m), (part.Summary.PlayedMatches, part.Summary.TotalMatches, part.Summary.Competitors, part.Summary.RentPaid)); Assert.Equal(c.Id, Assert.Single(part.Courts).CourtId);
        Assert.Equal((f2.Id, 120, 60, 200_000m, (decimal?)(await WalletOf(partner.Id))[0]), (f.FacilityId, f.HeldMinutes, f.UsedMinutes, f.RentPaid, f.RentReceived)); Assert.True(f.RentReceived > 0);
        Assert.Null(part.Previous); Assert.Empty(part.Referees); Assert.Empty(part.Incidents);
        Is(await Tours.GetOperationsReportAsync(p[0].Id, t), 403);
        var full = await Report(o.Id); Assert.Equal((2, 2), (full.Summary.PlayedMatches, full.Facilities.Count)); Assert.All(full.Facilities, x => Assert.Null(x.RentReceived));
        await using (var db = Db()) { (await db.Tournaments.FindAsync(t))!.OrganizerId = p[0].Id; await db.SaveChangesAsync(); }
        var own = await Report(o.Id); Assert.Equal((1, main.Id, main.FacilityId), (own.Summary.PlayedMatches, Assert.Single(own.Courts).CourtId, Assert.Single(own.Facilities).FacilityId));
    }

    [Fact, UT("GetMyMatchesAsync", 'N', "A đá bán kết 8h ở cơ sở chính, chung kết 10h ở cơ sở phụ cách khoảng 4,4 km đường chim bay", "A xem lịch; chung kết dời sang hôm sau; cơ sở phụ thiếu tọa độ", "Chung kết có nhắc di chuyển 5,8 km, 14 phút, xuất phát trước 9h36; bán kết không có; hôm sau hoặc thiếu tọa độ thì không nhắc")]
    public async Task MyMatches_travelHint()
    {
        var day = VietnamTime.ToVietnam(Now).Date.AddDays(7); var ten = VietnamTime.ToUtc(day, TimeSpan.FromHours(10));
        var (o, t, _, f2, c, slots, p) = await Setup(1, ten); var main = await MainCourt(t); var eight = await Slot(main, ten.AddHours(-2)); var tomorrow = await Slot(c, ten.AddDays(1));
        async Task Move(double? lat) { await using var db = Db(); (await db.Facilities.FindAsync(f2.Id))!.Location = lat == null ? null : new NetTopologySuite.Geometries.Point(105.85, lat.Value) { SRID = 4326 }; await db.SaveChangesAsync(); }
        await Move(21.07);
        var semi = (await Matches(t)).First(m => m.MatchIndex > 1); var a = semi.Participant1!.UserId!.Value; Is(await Tours.UpdateScoreAndAdvanceAsync(o.Id, semi.Id, new() { ScoreP1 = 3, ScoreP2 = 1 }), 200);
        var final = (await Matches(t)).Single(m => m.MatchIndex == 1); await Edit(semi.Id, m => m.CourtSlotId = eight.Id); await Edit(final.Id, m => m.CourtSlotId = slots[0].Id);
        async Task<List<MatchTravelResponse?>> Travel() => ((List<MyMatchResponse>)(await Tours.GetMyMatchesAsync(a, null, null)).Data!).Where(m => m.TournamentId == t).Select(m => m.Travel).ToList();
        var hints = await Travel(); Assert.Equal(2, hints.Count); Assert.Null(hints[0]);
        Assert.Equal((semi.Id, 5.8, 14, ten.AddMinutes(-24)), (hints[1]!.FromMatchId, hints[1]!.DistanceKm, hints[1]!.TravelMinutes, hints[1]!.DepartBy));
        await Move(null); Assert.All(await Travel(), Assert.Null);
        await Move(21.07); await Edit(final.Id, m => m.CourtSlotId = tomorrow.Id); Assert.All(await Travel(), Assert.Null);
    }

    [Fact, UT("GetIncidentsAsync", 'N', "2 trận xếp ở cơ sở phụ, cơ sở phụ bị Admin khóa", "Xem sự cố", "COURT_LOST: sân ở cơ sở phụ không dùng được")]
    public async Task PartnerLocked_courtLost()
    {
        var (o, t, partner, f2, c, slots, _) = await Setup();
        Is(await Tours.RespondFacilityAsync(partner.Id, await Request(o, t, f2, slots), true, null), 200);
        Is(await Tours.ScheduleMatchTimeAsync(o.Id, (await Matches(t)).First(m => m.MatchIndex > 1).Id, c.Id, slots[0].StartTime, slots[0].EndTime), 200);
        await using (var db = Db()) { (await db.Facilities.FindAsync(f2.Id))!.IsLocked = true; await db.SaveChangesAsync(); }
        Assert.Equal("COURT_LOST", Assert.Single((List<TournamentIncidentResponse>)(await Tours.GetIncidentsAsync(o.Id, t)).Data!).Type);
    }
}
