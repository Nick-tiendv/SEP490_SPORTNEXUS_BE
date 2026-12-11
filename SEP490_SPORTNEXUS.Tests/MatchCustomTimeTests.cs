using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.MasterData;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Ban tổ chức tự đặt giờ trận trong phần sân đã giữ (giờ không cần khớp ca) và tự xếp lịch theo phút</summary>
public class MatchCustomTimeTests(DbFixture fx) : TeamBase(fx)
{
    ITournamentService S => Tours;

    /// <summary>count ca liền nhau dài minutes phút trên court, giữ cho giải tour (khung giờ giải)</summary>
    async Task<List<CourtSlot>> Block(Court court, Guid tour, DateTimeOffset start, int count, int minutes = 60)
    {
        var slots = new List<CourtSlot>();
        for (int i = 0; i < count; i++) slots.Add(await Slot(court, start.AddMinutes(i * minutes), minutes, status: CourtSlotStatus.Reserved));
        await using var db = Db();
        foreach (var s in slots) (await db.CourtSlots.FindAsync(s.Id))!.TournamentId = tour;
        await db.SaveChangesAsync();
        return slots;
    }

    /// <summary>Giải loại trực tiếp 4 người đã sinh sơ đồ: 2 trận bán kết đủ 2 đấu thủ</summary>
    async Task<(Account o, Facility f, SportCategory s, Guid c, List<Guid> semis)> Semis()
    {
        var (o, f, s, c) = await Tour(max: 4);
        for (int i = 0; i < 4; i++) Is(await S.RegisterTournamentAsync((await User()).Id, c, null), 200);
        Is(await S.GenerateBracketAsync(c, o.Id), 200);
        await using var db = Db();
        var semis = await db.BracketMatches.Where(m => m.TournamentId == c && m.Participant1Id != null && m.Participant2Id != null).Select(m => m.Id).ToListAsync();
        Assert.Equal(2, semis.Count);
        return (o, f, s, c, semis);
    }

    async Task<(DateTimeOffset? Start, DateTimeOffset? End, Guid? SlotId)> TimeOf(Guid match)
    {
        await using var db = Db();
        var m = await db.BracketMatches.AsNoTracking().FirstAsync(x => x.Id == match);
        return (m.StartTime, m.EndTime, m.CourtSlotId);
    }

    [Fact, UT("ScheduleMatchTimeAsync", 'N', "Giải giữ 2 ca 60 phút liền nhau trên 1 sân", "Trận 8h15 - 9h05 (trải qua 2 ca)", "200; trận lưu giờ tự đặt, gắn ca chứa giờ bắt đầu", "Đặt giờ thi đấu cho trận thành công.")]
    public async Task Schedule_spansHeldSlots()
    {
        var (o, f, s, c, m, _, _) = await Bracket();
        var court = await Court(f, s); var h = Hour(48);
        var slots = await Block(court, c, h, 2);
        Is(await S.ScheduleMatchTimeAsync(o.Id, m, court.Id, h.AddMinutes(15), h.AddMinutes(65)), 200, "thành công");
        var (start, end, slotId) = await TimeOf(m);
        Assert.Equal(h.AddMinutes(15), start); Assert.Equal(h.AddMinutes(65), end); Assert.Equal(slots[0].Id, slotId);
    }

    [Fact, UT("ScheduleMatchTimeAsync", 'A', "Giải giữ 2 ca (2 giờ)", "Trận kéo quá phần sân đã giữ / đặt vào ca chưa giữ", "400", "Khung ... chưa nằm trọn trong các ca giải đã giữ / Ban tổ chức đã đặt...")]
    public async Task Schedule_outsideHeld_rejected()
    {
        var (o, f, s, c, m, _, _) = await Bracket();
        var court = await Court(f, s); var h = Hour(48);
        await Block(court, c, h, 2);
        Is(await S.ScheduleMatchTimeAsync(o.Id, m, court.Id, h.AddMinutes(90), h.AddMinutes(150)), 400, "chưa nằm trọn");
        var free = await Court(f, s); await Slot(free, h, 120);
        Is(await S.ScheduleMatchTimeAsync(o.Id, m, free.Id, h, h.AddMinutes(30)), 400, "chưa nằm trọn");
    }

    [Fact, UT("ScheduleMatchTimeAsync", 'A', "", "Giờ kết thúc trước giờ bắt đầu / giờ bắt đầu đã qua", "400")]
    public async Task Schedule_invalidTimes_rejected()
    {
        var (o, f, s, c, m, _, _) = await Bracket();
        var court = await Court(f, s); var h = Hour(48);
        await Block(court, c, h, 2);
        Is(await S.ScheduleMatchTimeAsync(o.Id, m, court.Id, h.AddMinutes(30), h), 400, "Thời lượng trận");
        Is(await S.ScheduleMatchTimeAsync(o.Id, m, court.Id, DateTimeOffset.UtcNow.AddMinutes(-10), DateTimeOffset.UtcNow.AddMinutes(20)), 400, "tương lai");
    }

    [Fact, UT("ScheduleMatchTimeAsync", 'N', "Giải giữ 1 ca 120 phút", "2 trận nối nhau trong cùng ca; rồi dời trận 2 chồng lên trận 1", "200, 200; rồi 400", "... trùng giờ với trận khác trên ...")]
    public async Task Schedule_twoMatchesOneSlot_noOverlap()
    {
        var (o, f, s, c, semis) = await Semis();
        var court = await Court(f, s); var h = Hour(48);
        await Block(court, c, h, 1, 120);
        Is(await S.ScheduleMatchTimeAsync(o.Id, semis[0], court.Id, h, h.AddMinutes(50)), 200);
        Is(await S.ScheduleMatchTimeAsync(o.Id, semis[1], court.Id, h.AddMinutes(50), h.AddMinutes(100)), 200);
        Is(await S.ScheduleMatchTimeAsync(o.Id, semis[1], court.Id, h.AddMinutes(30), h.AddMinutes(80)), 400, "trùng giờ");
    }

    [Fact, UT("AssignMatchCourtAsync", 'A', "Trận khác đã tự đặt giờ trong ca", "Phân trận theo cả ca đó", "400")]
    public async Task AssignWholeSlot_overTimedMatch_rejected()
    {
        var (o, f, s, c, semis) = await Semis();
        var court = await Court(f, s); var h = Hour(48);
        var slots = await Block(court, c, h, 1);
        Is(await S.ScheduleMatchTimeAsync(o.Id, semis[0], court.Id, h.AddMinutes(10), h.AddMinutes(40)), 200);
        Is(await S.AssignMatchCourtAsync(o.Id, semis[1], slots[0].Id), 400);
    }

    [Fact, UT("CheckInParticipantAsync", 'A', "Ca giữ bắt đầu sau 10 phút, trận tự đặt giờ sau 100 phút", "BTC điểm danh", "400 (khung điểm danh tính theo giờ trận, không theo giờ ca)", "Chưa tới giờ check-in...")]
    public async Task CheckIn_usesMatchTime()
    {
        var (o, f, s, c, m, p1, _) = await Bracket();
        var court = await Court(f, s);
        var slotStart = DateTimeOffset.UtcNow.AddMinutes(10);
        await Block(court, c, slotStart, 1, 180);
        var start = new DateTimeOffset(slotStart.AddMinutes(90).UtcTicks / TimeSpan.TicksPerMinute * TimeSpan.TicksPerMinute, TimeSpan.Zero);
        Is(await S.ScheduleMatchTimeAsync(o.Id, m, court.Id, start, start.AddMinutes(30)), 200);
        Is(await S.CheckInParticipantAsync(o.Id, c, new() { ParticipantId = await Pid(c, p1.Id) }), 400, "Chưa tới giờ check-in");
    }

    [Fact, UT("AutoScheduleAsync", 'N', "Giải giữ 2 ca 60 phút liền nhau, 2 trận bán kết", "matchMinutes = 45", "200; 2 trận xếp nối nhau 0' và 45' trong phần sân đã giữ")]
    public async Task AutoSchedule_byMinutes()
    {
        var (o, f, s, c, semis) = await Semis();
        var court = await Court(f, s); var h = Hour(48);
        await Block(court, c, h, 2);
        Is(await S.AutoScheduleAsync(o.Id, c, false, 45), 200, "Đã xếp lịch 2 trận");
        var starts = new List<DateTimeOffset?> { (await TimeOf(semis[0])).Start, (await TimeOf(semis[1])).Start }.OrderBy(x => x).ToList();
        Assert.Equal(new DateTimeOffset?[] { h, h.AddMinutes(45) }, starts);
    }

    [Fact, UT("AutoScheduleAsync", 'N', "Giải giữ 2 ca 60 phút liền nhau, 2 trận bán kết", "matchMinutes = 30, startFrom = ca đầu + 30'", "200; trận xếp từ 30' và 60'")]
    public async Task AutoSchedule_startFrom()
    {
        var (o, f, s, c, semis) = await Semis();
        var court = await Court(f, s); var h = Hour(48);
        await Block(court, c, h, 2);
        Is(await S.AutoScheduleAsync(o.Id, c, false, 30, h.AddMinutes(30)), 200);
        var starts = new List<DateTimeOffset?> { (await TimeOf(semis[0])).Start, (await TimeOf(semis[1])).Start }.OrderBy(x => x).ToList();
        Assert.Equal(new DateTimeOffset?[] { h.AddMinutes(30), h.AddMinutes(60) }, starts);
    }

    [Fact, UT("AutoScheduleAsync", 'N', "Giải giữ 2 ca 60 phút liền nhau, 2 trận bán kết", "matchMinutes = 30, breakMinutes = 15", "200; trận xếp lúc 0' và 45' (nghỉ 15 phút giữa 2 trận)")]
    public async Task AutoSchedule_breakBetweenMatches()
    {
        var (o, f, s, c, semis) = await Semis();
        var court = await Court(f, s); var h = Hour(48);
        await Block(court, c, h, 2);
        Is(await S.AutoScheduleAsync(o.Id, c, false, 30, null, 15), 200);
        var starts = new List<DateTimeOffset?> { (await TimeOf(semis[0])).Start, (await TimeOf(semis[1])).Start }.OrderBy(x => x).ToList();
        Assert.Equal(new DateTimeOffset?[] { h, h.AddMinutes(45) }, starts);
    }

    [Fact, UT("AutoScheduleAsync", 'A', "", "breakMinutes = 10, không có matchMinutes", "400", "Giờ nghỉ giữa các trận chỉ dùng khi xếp theo số phút mỗi trận (matchMinutes).")]
    public async Task AutoSchedule_breakWithoutMinutes() { var (o, _, _, c, _) = await Semis(); Is(await S.AutoScheduleAsync(o.Id, c, false, null, null, 10), 400, "matchMinutes"); }

    [Fact, UT("RescheduleMatchAsync", 'N', "Giải giữ 1 sân 3 giờ; trận đã xếp 0' - 30'", "Chỉ gửi startTime mới = 2 giờ sau", "200; trận dời sang 120' - 150', giữ sân và thời lượng")]
    public async Task Reschedule_keepsCourtAndDuration()
    {
        var (o, f, s, c, m, _, _) = await Bracket();
        var court = await Court(f, s); var h = Hour(48);
        await Block(court, c, h, 3);
        Is(await S.ScheduleMatchTimeAsync(o.Id, m, court.Id, h, h.AddMinutes(30)), 200);
        Is(await S.RescheduleMatchAsync(o.Id, m, h.AddMinutes(120), null, null), 200, "thành công");
        var (start, end, _) = await TimeOf(m);
        Assert.Equal(h.AddMinutes(120), start); Assert.Equal(h.AddMinutes(150), end);
    }

    [Fact, UT("RescheduleMatchAsync", 'A', "Giải giữ 1 sân 2 giờ; trận đã xếp 0' - 30'", "Dời sang ngoài phần sân đã giữ", "400", "Khung ... chưa nằm trọn trong các ca giải đã giữ...")]
    public async Task Reschedule_outsideHeld_rejected()
    {
        var (o, f, s, c, m, _, _) = await Bracket();
        var court = await Court(f, s); var h = Hour(48);
        await Block(court, c, h, 2);
        Is(await S.ScheduleMatchTimeAsync(o.Id, m, court.Id, h, h.AddMinutes(30)), 200);
        Is(await S.RescheduleMatchAsync(o.Id, m, h.AddMinutes(100), null, null), 400, "chưa nằm trọn");
    }

    [Fact, UT("RescheduleMatchAsync", 'A', "Trận chưa xếp sân", "Chỉ gửi startTime", "400", "Trận chưa được xếp sân: cần gửi đủ courtId, startTime và endTime.")]
    public async Task Reschedule_unscheduled_needsCourt() { var (o, _, _, _, m, _, _) = await Bracket(); Is(await S.RescheduleMatchAsync(o.Id, m, Hour(48), null, null), 400, "chưa được xếp sân"); }

    [Fact, UT("AutoScheduleAsync", 'A', "", "matchMinutes = 3", "400", "Thời lượng mỗi trận (matchMinutes) phải từ 5 đến 720 phút.")]
    public async Task AutoSchedule_invalidMinutes() { var (o, _, _, c, _) = await Semis(); Is(await S.AutoScheduleAsync(o.Id, c, false, 3), 400, "matchMinutes"); }

    [Fact, UT("ReleaseAsync", 'N', "Trận tự đặt giờ trải qua 2 ca của khung giờ giải", "Trả toàn bộ ca giữ của giải", "200; 2 ca trận đang dùng vẫn giữ cho giải")]
    public async Task Release_keepsSlotsCoveredByTimedMatch()
    {
        var (o, f, s, c, m, _, _) = await Bracket();
        var court = await Court(f, s); var h = Hour(48);
        var slots = await Block(court, c, h, 3);
        Is(await S.ScheduleMatchTimeAsync(o.Id, m, court.Id, h.AddMinutes(30), h.AddMinutes(90)), 200);
        Is(await Svc<ITournamentCourtService>().ReleaseAsync(o.Id, c, new()), 200);
        await using var db = Db();
        var after = await db.CourtSlots.AsNoTracking().Where(x => slots.Select(y => y.Id).Contains(x.Id)).ToDictionaryAsync(x => x.Id);
        Assert.Equal(c, after[slots[0].Id].TournamentId); Assert.Equal(c, after[slots[1].Id].TournamentId);
        Assert.Equal(CourtSlotStatus.Available, after[slots[2].Id].Status);
    }

    [Fact, UT("RescheduleMatchAsync", 'A', "Giải chỉ giữ 1 sân; trận đã xếp trên sân đó; cơ sở có sân khác trống", "Đổi sang sân khác", "400", "Giải chỉ có 1 sân nên chỉ đổi được giờ thi đấu, không đổi được sân.")]
    public async Task ChangeCourt_singleCourt_onlyTime()
    {
        var (o, f, s, c, m, _, _) = await Bracket();
        var court = await Court(f, s); var other = await Court(f, s); var h = Hour(48);
        await Block(court, c, h, 2); await Slot(other, h, 120);
        Is(await S.ScheduleMatchTimeAsync(o.Id, m, court.Id, h, h.AddMinutes(30)), 200);
        Is(await S.RescheduleMatchAsync(o.Id, m, h.AddMinutes(30), null, other.Id), 400, "chỉ có 1 sân");
        Is(await S.RescheduleMatchAsync(o.Id, m, h.AddMinutes(30), null, null), 200);
    }

    [Fact, UT("RescheduleMatchAsync", 'N', "Giải giữ 2 sân A, B; trận đã xếp trên A", "Đổi sang sân B", "200; trận chuyển sang B")]
    public async Task ChangeCourt_withinTournamentCourts()
    {
        var (o, f, s, c, m, _, _) = await Bracket();
        var a = await Court(f, s); var b = await Court(f, s); var h = Hour(48);
        await Block(a, c, h, 2); var bSlots = await Block(b, c, h, 2);
        Is(await S.ScheduleMatchTimeAsync(o.Id, m, a.Id, h, h.AddMinutes(30)), 200);
        Is(await S.RescheduleMatchAsync(o.Id, m, h.AddMinutes(60), null, b.Id), 200);
        Assert.Equal(bSlots[1].Id, (await TimeOf(m)).SlotId);
    }

    [Fact, UT("AssignMatchCourtAsync / RescheduleMatchAsync", 'A', "Giải giữ 2 sân A, B; trận trên A; sân C cùng cơ sở không thuộc giải", "Đổi sang ca / giờ của sân C", "400; 400", "Sân ... không nằm trong các sân đã chọn cho giải...")]
    public async Task ChangeCourt_outsideTournamentCourts_rejected()
    {
        var (o, f, s, c, m, _, _) = await Bracket();
        var a = await Court(f, s); var b = await Court(f, s); var x = await Court(f, s); var h = Hour(48);
        await Block(a, c, h, 2); await Block(b, c, h, 2); var free = await Slot(x, h, 60);
        Is(await S.ScheduleMatchTimeAsync(o.Id, m, a.Id, h, h.AddMinutes(30)), 200);
        Is(await S.AssignMatchCourtAsync(o.Id, m, free.Id), 400, "không nằm trong các sân");
        Is(await S.RescheduleMatchAsync(o.Id, m, h, null, x.Id), 400, "không nằm trong các sân");
    }
}
