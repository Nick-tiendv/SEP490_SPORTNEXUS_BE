using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>
/// Ban tổ chức chọn ca cụ thể khi gửi form: ca được giữ ngay, tiền thuê sân tạm giữ trong ví Ban tổ chức (người ngoài tổ chức).
/// Admin duyệt trong 24h; từ chối / quá hạn / rút form thì trả ca và hoàn 100%; hủy sau duyệt hoàn theo mốc đặt sân;
/// đá xong ca thì tiền thuê về chủ sân. Giải quá ngày kết thúc chưa xong thì nhắc rồi chuyển Admin chốt
/// </summary>
public class TournamentRequestedSlotTests(DbFixture fx) : TeamBase(fx)
{
    static DateTime DayAt(int offset) => VietnamTime.Today.AddDays(offset);
    static DateTimeOffset At(DateTime day, int hour) => new(day.AddHours(hour), VietnamTime.Offset);

    async Task<(Account owner, Court court, CourtSlot s1, CourtSlot s2)> Setup(int dayOffset = 7)
    {
        var o = await Owner(); var f = await Facility(o); var s = await TeamSport(); var c = await Court(f, s);
        var day = DayAt(dayOffset);
        return (o, c, await Slot(c, At(day, 8)), await Slot(c, At(day, 9)));
    }

    /// <summary>Người chơi đã eKYC (Ban tổ chức không phải chủ sân), ví 500.000</summary>
    async Task<Account> Organizer(decimal balance = 500_000) { var u = await User(balance: balance); await Verify(u, "APPROVED"); return u; }

    CreateTournamentRequest Req(Court court, CourtSlot first, string session, params Guid[] slotIds) => new()
    {
        FacilityId = court.FacilityId, CategoryId = court.CategoryId, Name = Uniq("Giải "), StartDate = first.StartTime.AddHours(-2),
        CategoryType = TournamentCategoryType.SINGLES, MaxParticipants = 4, ContractFileUrl = ContractUrl,
        RequestedSchedule = new() { new() { Date = VietnamTime.ToVietnam(first.StartTime).Date, Session = session, CourtSlotIds = slotIds.ToList() } }
    };

    async Task<CourtSlot> SlotOf(Guid id) { await using var db = Db(); return await db.CourtSlots.AsNoTracking().FirstAsync(s => s.Id == id); }
    async Task<Tournament> TourOf(Guid id) { await using var db = Db(); return await db.Tournaments.AsNoTracking().FirstAsync(t => t.Id == id); }
    async Task<List<TournamentCourtRental>> RentalsOf(Guid id) { await using var db = Db(); return await db.TournamentCourtRentals.AsNoTracking().Where(r => r.TournamentId == id).ToListAsync(); }
    async Task<Guid> Admin() => (await User("Admin")).Id;

    async Task<Guid> Submit(Account organizer, Court court, CourtSlot s1, CourtSlot s2)
    {
        var created = await Tours.CreateTournamentAsync(organizer.Id, Req(court, s1, "MORNING", s1.Id, s2.Id));
        Is(created, 201);
        return TournamentIdOf(created);
    }

    // ---------------- Gửi form

    [Fact, UT("CreateTournamentAsync", 'N', "Người chơi đã eKYC, ví 500.000; 2 ca trống giá 100.000 tại cơ sở người khác", "Gửi form chọn 2 ca",
        "201; 2 ca Reserved gắn với giải ngay; ví BTC 300.000 khả dụng + 200.000 tạm giữ; 2 dòng tiền thuê HELD; khách khác không đặt được ca", "Đã giữ 2 ca sân")]
    public async Task Create_holdsSlotsAndRent()
    {
        var (_, court, s1, s2) = await Setup(); var u = await Organizer();
        var created = await Tours.CreateTournamentAsync(u.Id, Req(court, s1, "MORNING", s1.Id, s2.Id));
        Is(created, 201, "Đã giữ 2 ca sân");
        var id = TournamentIdOf(created);

        foreach (var sl in new[] { s1, s2 })
        {
            var slot = await SlotOf(sl.Id);
            Assert.Equal(CourtSlotStatus.Reserved, slot.Status); Assert.Equal(id, slot.TournamentId);
        }
        Assert.Equal(new[] { 300_000m, 200_000m }, await WalletOf(u.Id));
        var rentals = await RentalsOf(id);
        Assert.Equal(2, rentals.Count); Assert.All(rentals, r => Assert.Equal(TournamentRentalStatuses.Held, r.Status));
        Assert.NotNull((await TourOf(id)).ApprovalDeadline);

        var other = await User(balance: 500_000);
        Assert.NotEqual(201, (await Svc<IBookingService>().CreateBookingAsync(other.Id, new() { CourtSlotId = s1.Id })).StatusCode);
    }

    [Fact, UT("CreateTournamentAsync", 'N', "Chủ sân tự tổ chức tại cơ sở của mình", "Gửi form chọn 2 ca", "201; ca được giữ, không giữ tiền thuê")]
    public async Task Create_ownerOrganizer_noRent()
    {
        var (o, court, s1, s2) = await Setup();
        var id = await Submit(o, court, s1, s2);
        Assert.Equal(CourtSlotStatus.Reserved, (await SlotOf(s1.Id)).Status);
        Assert.Empty(await RentalsOf(id));
        Assert.Equal(new[] { 0m, 0m }, await WalletOf(o.Id));
    }

    [Fact, UT("CreateTournamentAsync", 'A', "Người chơi đã eKYC, ví 150.000; 2 ca giá 100.000", "Gửi form chọn 2 ca", "400; không tạo giải, ca vẫn trống", "Số dư không đủ để giữ tiền thuê")]
    public async Task Create_insufficientBalance_rejected()
    {
        var (_, court, s1, s2) = await Setup(); var u = await Organizer(150_000);
        var req = Req(court, s1, "MORNING", s1.Id, s2.Id);
        Is(await Tours.CreateTournamentAsync(u.Id, req), 400, "Số dư không đủ");
        Assert.Equal(CourtSlotStatus.Available, (await SlotOf(s1.Id)).Status);
        await using var db = Db();
        Assert.False(await db.Tournaments.AnyAsync(t => t.Name == req.Name));
        Assert.Equal(new[] { 150_000m, 0m }, await WalletOf(u.Id));
    }

    [Fact, UT("CreateTournamentAsync", 'A', "Ca trống 10:00 sau 3 ngày (58–82 giờ nữa, chưa tới 96 giờ)", "Gửi form chọn ca đó", "400", "ca thi đấu phải cách lúc gửi ít nhất 96 giờ")]
    public async Task Create_slotTooSoon_rejected()
    {
        var (o, court, _, _) = await Setup();
        var soon = await Slot(court, At(DayAt(3), 10));
        Is(await Tours.CreateTournamentAsync(o.Id, Req(court, soon, "MORNING", soon.Id)), 400, "ít nhất 96 giờ");
    }

    [Fact, UT("CreateTournamentAsync", 'A', "Ban tổ chức đang có 2 giải chờ duyệt", "Gửi giải thứ 3", "400", "tối đa 2")]
    public async Task Create_pendingLimit()
    {
        var o = await Owner(); var f = await Facility(o); var s = await TeamSport();
        CreateTournamentRequest Plain() => new() { FacilityId = f.Id, CategoryId = s.Id, Name = Uniq("Giải "), StartDate = Now.AddDays(7), CategoryType = TournamentCategoryType.SINGLES, MaxParticipants = 4 };
        Is(await Tours.CreateTournamentAsync(o.Id, Plain()), 201);
        Is(await Tours.CreateTournamentAsync(o.Id, Plain()), 201);
        Is(await Tours.CreateTournamentAsync(o.Id, Plain()), 400, "tối đa 2");
    }

    [Fact, UT("CreateTournamentAsync", 'A', "Ca 08:00 buổi sáng", "requestedSchedule buổi EVENING chọn ca đó", "400", "không nằm trong buổi")]
    public async Task Create_slotOutsideSession_rejected()
    {
        var (o, court, s1, _) = await Setup();
        Is(await Tours.CreateTournamentAsync(o.Id, Req(court, s1, "EVENING", s1.Id)), 400, "không nằm trong buổi");
    }

    [Fact, UT("CreateTournamentAsync", 'A', "Ca đã có khách đặt", "requestedSchedule chọn ca đó", "400", "không còn trống")]
    public async Task Create_bookedSlot_rejected()
    {
        var (o, court, s1, _) = await Setup();
        await using (var db = Db()) await db.CourtSlots.Where(s => s.Id == s1.Id).ExecuteUpdateAsync(x => x.SetProperty(s => s.Status, CourtSlotStatus.Booked));
        Is(await Tours.CreateTournamentAsync(o.Id, Req(court, s1, "MORNING", s1.Id)), 400, "không còn trống");
    }

    [Fact, UT("CreateTournamentAsync", 'N', "2 ca trống cùng 1 sân con", "requestedSchedule chọn 2 ca, courtCount = 0", "201; courtCount tự tính = 1, lưu courtSlotIds")]
    public async Task Create_savesSlots_derivesCourtCount()
    {
        var (o, court, s1, s2) = await Setup();
        var id = await Submit(o, court, s1, s2);
        var json = (await TourOf(id)).RequestedScheduleJson;
        Assert.Contains("\"courtCount\":1", json!.Replace(" ", ""));
        Assert.Contains(s1.Id.ToString(), json); Assert.Contains(s2.Id.ToString(), json);
    }

    // ---------------- Chọn sân con theo buổi (courtIds)

    CreateTournamentRequest ReqCourts(Court court, CourtSlot first, string session) => new()
    {
        FacilityId = court.FacilityId, CategoryId = court.CategoryId, Name = Uniq("Giải "), StartDate = first.StartTime.AddHours(-2),
        CategoryType = TournamentCategoryType.SINGLES, MaxParticipants = 4, ContractFileUrl = ContractUrl,
        RequestedSchedule = new() { new() { Date = VietnamTime.ToVietnam(first.StartTime).Date, Session = session, CourtIds = new() { court.Id } } }
    };

    [Fact, UT("CreateTournamentAsync", 'N', "Sân con có 2 ca buổi sáng và 1 ca buổi tối", "requestedSchedule chọn sân con, buổi MORNING",
        "201; 2 ca buổi sáng Reserved gắn với giải, ca buổi tối vẫn trống", "Đã giữ 2 ca sân")]
    public async Task Create_byCourt_holdsAllSlotsInSession()
    {
        var (_, court, s1, s2) = await Setup(); var u = await Organizer();
        var evening = await Slot(court, At(VietnamTime.ToVietnam(s1.StartTime).Date, 19));
        var created = await Tours.CreateTournamentAsync(u.Id, ReqCourts(court, s1, "MORNING"));
        Is(created, 201, "Đã giữ 2 ca sân");
        var id = TournamentIdOf(created);
        foreach (var s in new[] { s1, s2 }) { var x = await SlotOf(s.Id); Assert.Equal(CourtSlotStatus.Reserved, x.Status); Assert.Equal(id, x.TournamentId); }
        Assert.Equal(CourtSlotStatus.Available, (await SlotOf(evening.Id)).Status);
    }

    [Fact, UT("CreateTournamentAsync", 'A', "Sân con có 1 ca buổi sáng đã có khách đặt", "requestedSchedule chọn sân con, buổi MORNING", "400; ca vẫn như cũ", "không còn trống")]
    public async Task Create_byCourt_bookedSlot_rejected()
    {
        var (o, court, s1, s2) = await Setup();
        await using (var db = Db()) await db.CourtSlots.Where(s => s.Id == s1.Id).ExecuteUpdateAsync(x => x.SetProperty(s => s.Status, CourtSlotStatus.Booked));
        Is(await Tours.CreateTournamentAsync(o.Id, ReqCourts(court, s1, "MORNING")), 400, "không còn trống");
        Assert.Equal(CourtSlotStatus.Available, (await SlotOf(s2.Id)).Status);
    }

    [Fact, UT("CreateTournamentAsync", 'A', "Sân con chỉ có ca buổi sáng", "requestedSchedule chọn sân con, buổi EVENING", "400", "chưa có ca nào trong buổi")]
    public async Task Create_byCourt_noSlotsInSession_rejected()
    {
        var (o, court, s1, _) = await Setup();
        Is(await Tours.CreateTournamentAsync(o.Id, ReqCourts(court, s1, "EVENING")), 400, "chưa có ca nào trong buổi");
    }

    [Fact, UT("GetCourtAvailabilityAsync", 'N', "Cơ sở có 2 sân con cùng môn: sân A 2 ca trống, sân B 1 ca đã có khách đặt", "Xem buổi MORNING",
        "200; sân A available, sân B không available với lý do đã có khách đặt")]
    public async Task Availability_marksBookedCourt()
    {
        var (_, courtA, s1, _) = await Setup();
        var facility = new Facility { Id = courtA.FacilityId }; var sport = new SEP490_SPORTNEXUS_BE.Repositories.Entities.MasterData.SportCategory { Id = courtA.CategoryId };
        var courtB = await Court(facility, sport);
        var day = VietnamTime.ToVietnam(s1.StartTime).Date;
        await Slot(courtB, At(day, 8), status: CourtSlotStatus.Booked);
        var res = await Tours.GetCourtAvailabilityAsync(courtA.FacilityId, courtA.CategoryId, day, "morning");
        Is(res, 200);
        var list = Assert.IsType<List<SEP490_SPORTNEXUS_BE.Services.ResponseModel.CourtAvailabilityResponse>>(res.Data);
        var a = list.Single(c => c.CourtId == courtA.Id); var b = list.Single(c => c.CourtId == courtB.Id);
        Assert.True(a.Available); Assert.Equal(2, a.FreeSlots);
        Assert.False(b.Available); Assert.Equal("Đã có khách đặt", b.Reason);
    }

    [Fact, UT("GetCourtAvailabilityAsync", 'A', "", "session = NIGHT", "400", "Buổi thi đấu chỉ nhận")]
    public async Task Availability_badSession_rejected()
    {
        var (_, court, s1, _) = await Setup();
        Is(await Tours.GetCourtAvailabilityAsync(court.FacilityId, court.CategoryId, s1.StartTime.Date, "NIGHT"), 400, "Buổi thi đấu chỉ nhận");
    }

    // ---------------- Duyệt / từ chối / quá hạn / rút form

    [Fact, UT("ReviewRequestAsync", 'N', "Giải chờ duyệt, 2 ca đã giữ từ lúc gửi", "Admin duyệt", "200; ca vẫn giữ cho giải, tiền thuê vẫn tạm giữ", "Đã khóa 2 ca")]
    public async Task Approve_keepsHold()
    {
        var (_, court, s1, s2) = await Setup(); var u = await Organizer();
        var id = await Submit(u, court, s1, s2);
        var r = await Svc<IAdminTournamentService>().ReviewRequestAsync(await Admin(), id, true, null);
        Is(r, 200, "Đã khóa 2 ca");
        Assert.Empty(r.Data!.CourtReservation!.Conflicts);
        Assert.Equal(id, (await SlotOf(s2.Id)).TournamentId);
        Assert.Equal(new[] { 300_000m, 200_000m }, await WalletOf(u.Id));
    }

    [Fact, UT("ReviewRequestAsync", 'N', "Giải chờ duyệt của người chơi, 2 ca đã giữ, 200.000 tiền thuê tạm giữ", "Admin từ chối",
        "200; 2 ca trống lại; hoàn 100% tiền thuê (ví 500.000, giữ 0)")]
    public async Task Reject_releasesSlotsAndRefunds()
    {
        var (_, court, s1, s2) = await Setup(); var u = await Organizer();
        var id = await Submit(u, court, s1, s2);
        Is(await Svc<IAdminTournamentService>().ReviewRequestAsync(await Admin(), id, false, "Không phù hợp"), 200);
        Assert.Equal(CourtSlotStatus.Available, (await SlotOf(s1.Id)).Status);
        Assert.Null((await SlotOf(s2.Id)).TournamentId);
        Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(u.Id));
        Assert.All(await RentalsOf(id), r => Assert.Equal(200_000m / 2, r.RefundedAmount));
    }

    [Fact, UT("ReviewRequestAsync", 'A', "Giải chờ duyệt đã quá hạn duyệt 24h", "Admin duyệt", "400", "Đã quá hạn duyệt 24 giờ")]
    public async Task Approve_afterDeadline_rejected()
    {
        var (o, court, s1, s2) = await Setup();
        var id = await Submit(o, court, s1, s2);
        await using (var db = Db()) await db.Tournaments.Where(t => t.Id == id).ExecuteUpdateAsync(x => x.SetProperty(t => t.ApprovalDeadline, DateTimeOffset.UtcNow.AddMinutes(-1)));
        Is(await Svc<IAdminTournamentService>().ReviewRequestAsync(await Admin(), id, true, null), 400, "quá hạn duyệt");
    }

    [Fact, UT("ProcessDueAsync", 'N', "Giải chờ duyệt của người chơi, 2 ca đã giữ", "Job chạy sau 25 giờ (Admin chưa duyệt)",
        "Giải REJECTED; 2 ca trống lại; hoàn 100% tiền thuê; Ban tổ chức nhận thông báo")]
    public async Task Expired_after24h_autoRejectsAndRefunds()
    {
        var (_, court, s1, s2) = await Setup(); var u = await Organizer();
        var id = await Submit(u, court, s1, s2);
        await Tours.ProcessDueAsync(DateTimeOffset.UtcNow.AddHours(25));
        Assert.Equal(TournamentApprovalStatuses.Rejected, (await TourOf(id)).ApprovalStatus);
        Assert.Equal(CourtSlotStatus.Available, (await SlotOf(s1.Id)).Status);
        Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(u.Id));
        await using var db = Db();
        Assert.True(await db.NotificationLogs.AnyAsync(n => n.UserId == u.Id && n.Title == "Yêu cầu tổ chức giải đã hết hạn"));
    }

    [Fact, UT("WithdrawRequestAsync", 'N', "Giải chờ duyệt của người chơi, 2 ca đã giữ", "Ban tổ chức rút yêu cầu; người khác rút",
        "200 với Ban tổ chức: ca trống lại, hoàn 100%; người khác 403", "Đã rút yêu cầu tổ chức giải.")]
    public async Task Withdraw_refunds()
    {
        var (_, court, s1, s2) = await Setup(); var u = await Organizer();
        var id = await Submit(u, court, s1, s2);
        Is(await Tours.WithdrawRequestAsync((await User()).Id, id), 403);
        Is(await Tours.WithdrawRequestAsync(u.Id, id), 200, "Đã rút yêu cầu");
        Assert.Equal(CourtSlotStatus.Available, (await SlotOf(s2.Id)).Status);
        Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(u.Id));
        Is(await Tours.WithdrawRequestAsync(u.Id, id), 400);
    }

    // ---------------- Sau khi duyệt

    [Fact, UT("ProcessDueAsync", 'N', "Giải đã duyệt, 2 ca giá 100.000 đã đá xong", "Job chạy",
        "Tiền thuê về chủ sân trừ 5% (190.000); tiền tạm giữ của Ban tổ chức về 0")]
    public async Task PlayedSlots_paidToOwner()
    {
        var (owner, court, s1, s2) = await Setup(); var u = await Organizer();
        var id = await Submit(u, court, s1, s2);
        Is(await Svc<IAdminTournamentService>().ReviewRequestAsync(await Admin(), id, true, null), 200);
        await using (var db = Db())
            foreach (var (id2, h) in new[] { (s1.Id, 4), (s2.Id, 3) })
                await db.CourtSlots.Where(s => s.Id == id2)
                    .ExecuteUpdateAsync(x => x.SetProperty(s => s.StartTime, DateTimeOffset.UtcNow.AddHours(-h)).SetProperty(s => s.EndTime, DateTimeOffset.UtcNow.AddHours(-h + 1)));
        await Tours.ProcessDueAsync(DateTimeOffset.UtcNow);
        Assert.Equal(new[] { 190_000m, 0m }, await WalletOf(owner.Id));
        Assert.Equal(new[] { 300_000m, 0m }, await WalletOf(u.Id));
        Assert.All(await RentalsOf(id), r => { Assert.Equal(TournamentRentalStatuses.Settled, r.Status); Assert.Equal(95_000m, r.OwnerEarning); });
    }

    [Fact, UT("CancelTournamentAsync", 'N', "Giải đã duyệt, 2 ca giá 100.000 còn 4-5 ngày nữa mới đá", "Ban tổ chức hủy giải",
        "Hoàn Ban tổ chức 80% tiền thuê (160.000); 20% về chủ sân trừ 5% (38.000); ca trống lại; người chơi hoàn 100% lệ phí")]
    public async Task CancelAfterApproval_refundByBookingTier()
    {
        var (owner, court, s1, s2) = await Setup(dayOffset: 5); var u = await Organizer();
        var id = await Submit(u, court, s1, s2);
        Is(await Svc<IAdminTournamentService>().ReviewRequestAsync(await Admin(), id, true, null), 200);
        Is(await Tours.CancelTournamentAsync(u.Id, id, "Thiếu người"), 200);
        Assert.Equal(new[] { 460_000m, 0m }, await WalletOf(u.Id));
        Assert.Equal(new[] { 38_000m, 0m }, await WalletOf(owner.Id));
        Assert.Equal(CourtSlotStatus.Available, (await SlotOf(s1.Id)).Status);
    }

    [Fact, UT("CancelTournamentAsync", 'N', "Giải đã duyệt, ca còn hơn 7 ngày nữa mới đá", "Ban tổ chức hủy giải", "Hoàn 100% tiền thuê, chủ sân không nhận gì")]
    public async Task CancelAfterApproval_over7Days_fullRefund()
    {
        var (owner, court, s1, s2) = await Setup(dayOffset: 10); var u = await Organizer();
        var id = await Submit(u, court, s1, s2);
        Is(await Svc<IAdminTournamentService>().ReviewRequestAsync(await Admin(), id, true, null), 200);
        Is(await Tours.CancelTournamentAsync(u.Id, id, "Đổi kế hoạch"), 200);
        Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(u.Id));
        Assert.Equal(new[] { 0m, 0m }, await WalletOf(owner.Id));
    }

    // ---------------- Hủy vì thiếu người

    /// <summary>
    /// Giải người ngoài đã duyệt, 2 ca giá 100.000 dời về còn 30-31 giờ nữa (dưới 48h: mốc hủy đặt sân hoàn 0%), 1/2 người đăng ký,
    /// hết hạn đăng ký và job đã báo Ban tổ chức chọn trong 24 giờ
    /// </summary>
    async Task<(Account owner, Account organizer, Account player, Guid tour, CourtSlot s1)> ShortOfPlayers()
    {
        var (owner, court, s1, s2) = await Setup(); var u = await Organizer();
        var id = await Submit(u, court, s1, s2);
        Is(await Svc<IAdminTournamentService>().ReviewRequestAsync(await Admin(), id, true, null), 200);
        var p = await User();
        Is(await Tours.RegisterTournamentAsync(p.Id, id, null), 200);
        await using (var db = Db())
        {
            foreach (var (slotId, h) in new[] { (s1.Id, 30), (s2.Id, 31) })
                await db.CourtSlots.Where(s => s.Id == slotId)
                    .ExecuteUpdateAsync(x => x.SetProperty(s => s.StartTime, DateTimeOffset.UtcNow.AddHours(h)).SetProperty(s => s.EndTime, DateTimeOffset.UtcNow.AddHours(h + 1)));
            await db.Tournaments.Where(t => t.Id == id).ExecuteUpdateAsync(x => x.SetProperty(t => t.RegistrationDeadline, DateTimeOffset.UtcNow.AddMinutes(-1)));
        }
        await Tours.ProcessDueAsync(DateTimeOffset.UtcNow);
        Assert.NotNull((await TourOf(id)).CloseDecisionDueAt);
        await using var db2 = Db();
        Assert.True(await db2.NotificationLogs.AnyAsync(n => n.UserId == u.Id && n.Title == "Bảng đấu chưa đủ người" && n.Body.Contains("tối thiểu 50%")));
        return (owner, u, p, id, s1);
    }

    [Fact, UT("DecideRegistrationAsync", 'N', "Giải người ngoài đã duyệt, 2 ca giá 100.000 còn 30 giờ nữa, hết hạn đăng ký mà thiếu người", "Ban tổ chức chọn CANCEL",
        "200; tiền thuê hoàn 50% (100.000) thay vì 0% theo mốc dưới 48h; chủ sân nhận 50% trừ 5% (95.000); ca trống lại; chủ sân nhận thông báo")]
    public async Task ShortOfPlayers_organizerCancels_refundsHalfRent()
    {
        var (owner, u, _, id, s1) = await ShortOfPlayers();
        Is(await Tours.DecideRegistrationAsync(u.Id, id, new() { Decision = "CANCEL" }), 200);
        Assert.Equal(new[] { 400_000m, 0m }, await WalletOf(u.Id));
        Assert.Equal(new[] { 95_000m, 0m }, await WalletOf(owner.Id));
        Assert.Equal(CourtSlotStatus.Available, (await SlotOf(s1.Id)).Status);
        await using var db = Db();
        Assert.True(await db.NotificationLogs.AnyAsync(n => n.UserId == owner.Id && n.Title == "Giải đấu tại cơ sở của bạn đã hủy do thiếu người"
            && n.Body.Contains("2 ca sân") && n.Body.Contains("95,000")));
    }

    [Fact, UT("ProcessDueAsync", 'N', "Như trên, Ban tổ chức không quyết định trong 24 giờ", "Job chạy sau hạn quyết định",
        "Giải CANCELLED; tiền thuê hoàn 50%; Ban tổ chức và chủ sân nhận thông báo; người chơi được báo hệ thống hủy")]
    public async Task ShortOfPlayers_autoCancel_notifiesOrganizerAndOwner()
    {
        var (owner, u, p, id, _) = await ShortOfPlayers();
        await using (var db = Db()) await db.Tournaments.Where(t => t.Id == id).ExecuteUpdateAsync(x => x.SetProperty(t => t.CloseDecisionDueAt, DateTimeOffset.UtcNow.AddMinutes(-1)));
        await Tours.ProcessDueAsync(DateTimeOffset.UtcNow);
        Assert.Equal(TournamentStatus.CANCELLED, (await TourOf(id)).Status);
        Assert.Equal(new[] { 400_000m, 0m }, await WalletOf(u.Id));
        await using var db2 = Db();
        Assert.True(await db2.NotificationLogs.AnyAsync(n => n.UserId == u.Id && n.Title == "Giải đấu đã tự hủy do thiếu người" && n.Body.Contains("100,000")));
        Assert.True(await db2.NotificationLogs.AnyAsync(n => n.UserId == owner.Id && n.Title == "Giải đấu tại cơ sở của bạn đã hủy do thiếu người"));
        Assert.True(await db2.NotificationLogs.AnyAsync(n => n.UserId == p.Id && n.Title == "Giải đấu đã bị hủy" && n.Body.StartsWith("Hệ thống đã hủy")));
    }

    [Fact, UT("ReleaseAsync (court-blocks/release)", 'N', "Giải đã duyệt của người chơi, 2 ca đã giữ", "Chủ sân tự trả 1 ca (bị chặn); Admin trả 1 ca", "Chủ sân 400; Admin trả được, hoàn 100% tiền thuê ca đó cho Ban tổ chức")]
    public async Task OwnerReleasesSlot_fullRefund()
    {
        var (owner, court, s1, s2) = await Setup(); var u = await Organizer();
        var id = await Submit(u, court, s1, s2);
        var admin = await Admin();
        Is(await Svc<IAdminTournamentService>().ReviewRequestAsync(admin, id, true, null), 200);
        var day = VietnamTime.ToVietnam(s1.StartTime).Date;
        var range = new TournamentCourtReleaseRequest { CourtIds = new() { court.Id }, DateFrom = day, StartTime = TimeSpan.FromHours(8), EndTime = TimeSpan.FromHours(9) };
        Is(await Svc<ITournamentCourtService>().ReleaseAsync(owner.Id, id, range), 400, "chủ sân không tự trả được");
        Is(await Svc<ITournamentCourtService>().ReleaseAsync(admin, id, range, isAdmin: true), 200);
        Assert.Equal(CourtSlotStatus.Available, (await SlotOf(s1.Id)).Status);
        Assert.Equal(new[] { 400_000m, 100_000m }, await WalletOf(u.Id));
    }

    // ---------------- Giải quá ngày kết thúc

    async Task<(Account owner, Guid tour, Account player)> OverdueTour(int hoursAgo)
    {
        var (o, _, _, tour) = await Tour(fee: 50_000);
        var p = await User(balance: 100_000);
        Is(await Tours.RegisterTournamentAsync(p.Id, tour, null), 200);
        await using var db = Db();
        await db.Tournaments.Where(t => t.Id == tour).ExecuteUpdateAsync(x => x
            .SetProperty(t => t.Status, TournamentStatus.IN_PROGRESS)
            .SetProperty(t => t.StartDate, DateTimeOffset.UtcNow.AddHours(-hoursAgo - 5))
            .SetProperty(t => t.EndDate, DateTimeOffset.UtcNow.AddHours(-hoursAgo)));
        return (o, tour, p);
    }

    [Fact, UT("ProcessDueAsync", 'N', "Giải đang diễn ra, quá ngày kết thúc 25 giờ, chưa nhập chung kết", "Job chạy", "Nhắc Ban tổ chức 1 lần; chưa chuyển Admin")]
    public async Task Overdue24h_remindsOrganizer()
    {
        var (o, tour, _) = await OverdueTour(25);
        await Tours.ProcessDueAsync(DateTimeOffset.UtcNow);
        var t = await TourOf(tour);
        Assert.NotNull(t.OverdueRemindedAt); Assert.Null(t.AwaitingAdminSettlementAt);
        await using var db = Db();
        Assert.True(await db.NotificationLogs.AnyAsync(n => n.UserId == o.Id && n.Title == "Giải đã quá ngày kết thúc"));
    }

    [Fact, UT("ProcessDueAsync + SettleOverdueAsync", 'N', "Giải quá ngày kết thúc 49 giờ, 1 người đã đóng 50.000 lệ phí", "Job chạy; Admin chọn REFUND_PLAYERS",
        "Giải chờ Admin chốt; sau khi chốt: giải CANCELLED, người chơi được hoàn 50.000", "Đã hủy giải, hoàn")]
    public async Task Overdue48h_adminRefundsPlayers()
    {
        var (_, tour, p) = await OverdueTour(49);
        await Tours.ProcessDueAsync(DateTimeOffset.UtcNow);
        Assert.NotNull((await TourOf(tour)).AwaitingAdminSettlementAt);
        Assert.Equal(new[] { 50_000m, 50_000m }, await WalletOf(p.Id));

        Is(await Tours.SettleOverdueAsync(await Admin(), tour, "REFUND_PLAYERS", null), 200, "Đã hủy giải, hoàn 50,000");
        Assert.Equal(TournamentStatus.CANCELLED, (await TourOf(tour)).Status);
        Assert.Equal(new[] { 100_000m, 0m }, await WalletOf(p.Id));
        Is(await Tours.SettleOverdueAsync(await Admin(), tour, "PAY_ORGANIZER", null), 400);
    }

    [Fact, UT("SettleOverdueAsync", 'N', "Giải chờ Admin chốt, 1 người đã đóng 50.000 lệ phí", "Admin chọn PAY_ORGANIZER",
        "Giải FINISHED; Ban tổ chức nhận 47.500 (trừ 5%)", "Đã chốt giải")]
    public async Task Overdue48h_adminPaysOrganizer()
    {
        var (o, tour, p) = await OverdueTour(49);
        await Tours.ProcessDueAsync(DateTimeOffset.UtcNow);
        var before = (await WalletOf(o.Id))[0];
        Is(await Tours.SettleOverdueAsync(await Admin(), tour, "PAY_ORGANIZER", null), 200, "Đã chốt giải");
        Assert.Equal(TournamentStatus.FINISHED, (await TourOf(tour)).Status);
        Assert.Equal(before + 47_500m, (await WalletOf(o.Id))[0]);
        Assert.Equal(new[] { 50_000m, 0m }, await WalletOf(p.Id));
    }

    [Fact, UT("SettleOverdueAsync", 'A', "Giải chưa quá hạn", "Admin chốt", "400", "Giải không ở trạng thái chờ Quản trị viên chốt.")]
    public async Task SettleOverdue_notOverdue_rejected()
    {
        var (_, _, _, tour) = await Tour();
        Is(await Tours.SettleOverdueAsync(await Admin(), tour, "PAY_ORGANIZER", null), 400, "chờ Quản trị viên chốt");
        Is(await Tours.SettleOverdueAsync(await Admin(), tour, "ABC", null), 400, "action chỉ nhận");
    }

    [Fact, UT("ReviewRequestAsync", 'B', "Hệ thống có hơn 100 giải (100 giải bị khóa xếp trước trong danh sách Admin)", "Admin duyệt 1 giải", "200; Data là đúng giải vừa duyệt (không null)")]
    public async Task Approve_moreThan100Tournaments_returnsItem()
    {
        var (o, court, s1, _) = await Setup();
        var created = await Tours.CreateTournamentAsync(o.Id, Req(court, s1, "MORNING", s1.Id));
        Is(created, 201);
        var id = TournamentIdOf(created);
        await using (var db = Db())
        {
            var src = await db.Tournaments.AsNoTracking().FirstAsync(t => t.Id == id);
            for (int i = 0; i < 100; i++)
            {
                src.Id = Guid.NewGuid(); src.Name = Uniq("Giải khóa "); src.IsLocked = true; src.RequestedScheduleJson = null; src.ApprovalStatus = TournamentApprovalStatuses.Approved;
                db.Tournaments.Add(src); await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            }
        }
        var r = await Svc<IAdminTournamentService>().ReviewRequestAsync(await Admin(), id, true, null);
        Is(r, 200);
        Assert.NotNull(r.Data); Assert.Equal(id, r.Data!.Id);
    }
}
