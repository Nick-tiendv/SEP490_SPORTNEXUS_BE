using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Ban tổ chức chọn ca cụ thể khi tạo giải; Admin duyệt thì ca còn trống tự khóa cho giải</summary>
public class TournamentRequestedSlotTests(DbFixture fx) : TeamBase(fx)
{
    static readonly DateTime Day = VietnamTime.Today.AddDays(7);
    static DateTimeOffset At(int hour) => new(Day.AddHours(hour), VietnamTime.Offset);

    async Task<(Guid ownerId, Court court, CourtSlot s1, CourtSlot s2)> Setup()
    {
        var o = await Owner(); var f = await Facility(o); var s = await TeamSport(); var c = await Court(f, s);
        return (o.Id, c, await Slot(c, At(8)), await Slot(c, At(9)));
    }

    CreateTournamentRequest Req(Guid facilityId, Guid sportId, string session, params Guid[] slotIds) => new()
    {
        FacilityId = facilityId, CategoryId = sportId, Name = Uniq("Giải "), StartDate = At(6).ToUniversalTime(),
        CategoryType = TournamentCategoryType.SINGLES, MaxParticipants = 4,
        RequestedSchedule = new() { new() { Date = Day, Session = session, CourtSlotIds = slotIds.ToList() } }
    };

    async Task<CourtSlot> SlotOf(Guid id) { await using var db = Db(); return await db.CourtSlots.AsNoTracking().FirstAsync(s => s.Id == id); }

    [Fact, UT("ReviewRequestAsync", 'N', "Giải chờ duyệt, BTC chọn 2 ca buổi sáng; sau khi gửi, 1 ca bị khách đặt", "Admin duyệt",
        "200; ca còn trống chuyển Reserved gắn với giải, ca đã có khách giữ nguyên và nằm trong courtReservation.conflicts", "Đã khóa 1 ca")]
    public async Task Approve_locksFreeSlots_skipsBooked()
    {
        var (ownerId, court, s1, s2) = await Setup();
        var created = await Tours.CreateTournamentAsync(ownerId, Req(court.FacilityId, court.CategoryId, "MORNING", s1.Id, s2.Id));
        Is(created, 201);
        var id = TournamentIdOf(created);
        await using (var db = Db()) await db.CourtSlots.Where(s => s.Id == s2.Id).ExecuteUpdateAsync(x => x.SetProperty(s => s.Status, CourtSlotStatus.Booked));

        var r = await Svc<IAdminTournamentService>().ReviewRequestAsync((await User("Admin")).Id, id, true, null);
        Is(r, 200, "Đã khóa 1 ca");
        Assert.Single(r.Data!.CourtReservation!.Conflicts);
        Assert.Equal(s2.Id, r.Data.CourtReservation.Conflicts[0].SlotId);

        var locked = await SlotOf(s1.Id);
        Assert.Equal(CourtSlotStatus.Reserved, locked.Status); Assert.Equal(id, locked.TournamentId);
        var booked = await SlotOf(s2.Id);
        Assert.Equal(CourtSlotStatus.Booked, booked.Status); Assert.Null(booked.TournamentId);
    }

    [Fact, UT("ReviewRequestAsync", 'B', "Giải chờ duyệt, BTC chọn 2 ca", "Admin từ chối", "200; không khóa ca nào")]
    public async Task Reject_doesNotLock()
    {
        var (ownerId, court, s1, s2) = await Setup();
        var created = await Tours.CreateTournamentAsync(ownerId, Req(court.FacilityId, court.CategoryId, "MORNING", s1.Id, s2.Id));
        Is(created, 201);
        Is(await Svc<IAdminTournamentService>().ReviewRequestAsync((await User("Admin")).Id, TournamentIdOf(created), false, "Không phù hợp"), 200);
        Assert.Equal(CourtSlotStatus.Available, (await SlotOf(s1.Id)).Status);
        Assert.Equal(CourtSlotStatus.Available, (await SlotOf(s2.Id)).Status);
    }

    [Fact, UT("CreateTournamentAsync", 'A', "Ca đã có khách đặt", "requestedSchedule chọn ca đó", "400", "không còn trống")]
    public async Task Create_bookedSlot_rejected()
    {
        var (ownerId, court, s1, _) = await Setup();
        await using (var db = Db()) await db.CourtSlots.Where(s => s.Id == s1.Id).ExecuteUpdateAsync(x => x.SetProperty(s => s.Status, CourtSlotStatus.Booked));
        Is(await Tours.CreateTournamentAsync(ownerId, Req(court.FacilityId, court.CategoryId, "MORNING", s1.Id)), 400, "không còn trống");
    }

    [Fact, UT("CreateTournamentAsync", 'A', "Ca 08:00 buổi sáng", "requestedSchedule buổi EVENING chọn ca đó", "400", "không nằm trong buổi")]
    public async Task Create_slotOutsideSession_rejected()
    {
        var (ownerId, court, s1, _) = await Setup();
        Is(await Tours.CreateTournamentAsync(ownerId, Req(court.FacilityId, court.CategoryId, "EVENING", s1.Id)), 400, "không nằm trong buổi");
    }

    [Fact, UT("CreateTournamentAsync", 'N', "2 ca trống cùng 1 sân con", "requestedSchedule chọn 2 ca, courtCount = 0",
        "201; courtCount tự tính = 1, chi tiết giải trả courtSlotIds")]
    public async Task Create_savesSlots_derivesCourtCount()
    {
        var (ownerId, court, s1, s2) = await Setup();
        var created = await Tours.CreateTournamentAsync(ownerId, Req(court.FacilityId, court.CategoryId, "MORNING", s1.Id, s2.Id));
        Is(created, 201);
        var id = TournamentIdOf(created);
        await using var db = Db();
        var json = (await db.Tournaments.AsNoTracking().FirstAsync(t => t.Id == id)).RequestedScheduleJson;
        Assert.Contains("\"courtCount\":1", json!.Replace(" ", ""));
        Assert.Contains(s1.Id.ToString(), json); Assert.Contains(s2.Id.ToString(), json);
    }

    [Fact, UT("ReviewRequestAsync", 'B', "Hệ thống có hơn 100 giải (100 giải bị khóa xếp trước trong danh sách Admin)", "Admin duyệt 1 giải",
        "200; Data là đúng giải vừa duyệt (không null)")]
    public async Task Approve_moreThan100Tournaments_returnsItem()
    {
        var (ownerId, court, s1, _) = await Setup();
        var created = await Tours.CreateTournamentAsync(ownerId, Req(court.FacilityId, court.CategoryId, "MORNING", s1.Id));
        Is(created, 201);
        var id = TournamentIdOf(created);
        await using (var db = Db())
        {
            var src = await db.Tournaments.AsNoTracking().FirstAsync(t => t.Id == id);
            for (int i = 0; i < 100; i++)
            {
                src.Id = Guid.NewGuid(); src.Name = Uniq("Giải khóa "); src.IsLocked = true; src.RequestedScheduleJson = null;
                db.Tournaments.Add(src); await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            }
        }
        var r = await Svc<IAdminTournamentService>().ReviewRequestAsync((await User("Admin")).Id, id, true, null);
        Is(r, 200);
        Assert.NotNull(r.Data); Assert.Equal(id, r.Data!.Id);
    }
}
