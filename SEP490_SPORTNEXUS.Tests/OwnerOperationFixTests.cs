using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Các case của đợt sửa luồng vận hành chủ sân: lịch, đơn đặt sân, check-in (docs/VAN_HANH_CHU_SAN.md)</summary>
public class OwnerOperationFixTests(DbFixture fx) : LfgBase(fx)
{
    IBookingService B => Svc<IBookingService>();
    ICheckInService C => Svc<ICheckInService>();

    /// <summary>Kèo có 1 người chơi đã vào, ca bắt đầu sau 'startHours' giờ (mặc định 15 phút: trong khung check-in)</summary>
    async Task<(Guid owner, Guid facility, Guid booking, Guid card, Guid host, Guid player, Guid slot)> LfgReady(double startHours = 0.25)
    {
        var (h, card, sl) = await Card();
        var p = await Joined(card);
        await Move(sl.Id, startHours, startHours + 1);
        await using var db = Db();
        var info = await db.LfgCards.Where(c => c.Id == card)
            .Select(c => new { c.BookingId, c.Booking.CourtSlot.Court.FacilityId, c.Booking.CourtSlot.Court.Facility.OwnerId }).FirstAsync();
        return (info.OwnerId, info.FacilityId, info.BookingId, card, h.Id, p.Id, sl.Id);
    }

    async Task<string> LfgQr(Guid userId, Guid card) => (await Lfg.GetQrTicketAsync(userId, card)).Data!.QrCode!;

    async Task<bool> Notified(Guid userId, Guid referenceId)
    {
        await using var db = Db();
        return await db.NotificationLogs.AnyAsync(n => n.UserId == userId && n.ReferenceId == referenceId && n.Title == "Đã check-in");
    }

    // ---------------- CI-1: điểm danh tay người chơi kèo LFG
    [Fact, UT("OwnerManualCheckInAsync", 'N', "Người chơi kèo chưa check-in, ca bắt đầu sau 15 phút", "Chủ sân điểm danh tay participantUserId = người chơi kèo",
        "200; vé kèo check-in, log ghi người điểm danh, tiền tạm giữ chuyển vào tiền sân, người chơi nhận thông báo", "Điểm danh thủ công thành công cho 1 người chơi kèo LFG!")]
    public async Task ManualCheckIn_lfgPlayer_ok()
    {
        var r = await LfgReady();
        Is(await B.OwnerManualCheckInAsync(r.owner, r.booking, new() { ParticipantUserId = r.player }), 200, "người chơi kèo LFG");
        await using var db = Db();
        var lp = await db.LfgParticipants.FirstAsync(x => x.LfgCardId == r.card && x.UserId == r.player);
        Assert.True(lp.IsCheckedIn);
        Assert.True(await db.CheckInLogs.AnyAsync(l => l.LfgParticipantId == lp.Id && l.ScannedById == r.owner));
        Assert.True(await BookingShare(r.card, r.player) > 0);
        Assert.True(await Notified(r.player, r.card));
    }

    [Fact, UT("OwnerManualCheckInAsync", 'B', "Người chơi kèo đã được điểm danh", "Chủ sân điểm danh tay người đó lần 2", "200; không tạo thêm lượt", "Người chơi kèo này đã được điểm danh trước đó.")]
    public async Task ManualCheckIn_lfgPlayer_twice_noDuplicate()
    {
        var r = await LfgReady();
        Is(await B.OwnerManualCheckInAsync(r.owner, r.booking, new() { ParticipantUserId = r.player }), 200);
        Is(await B.OwnerManualCheckInAsync(r.owner, r.booking, new() { ParticipantUserId = r.player }), 200, "đã được điểm danh trước đó");
        await using var db = Db();
        Assert.Equal(1, await db.CheckInLogs.CountAsync(l => l.LfgParticipant!.UserId == r.player));
    }

    [Fact, UT("OwnerManualCheckInAsync", 'A', "Ca kèo bắt đầu sau 3 giờ", "Chủ sân điểm danh tay người chơi kèo", "400", "Chưa tới giờ check-in.")]
    public async Task ManualCheckIn_lfgPlayer_tooEarly()
    {
        var r = await LfgReady(3);
        Is(await B.OwnerManualCheckInAsync(r.owner, r.booking, new() { ParticipantUserId = r.player }), 400, "Chưa tới giờ check-in");
    }

    [Fact, UT("OwnerManualCheckInAsync", 'A', "Đơn kèo thuộc cơ sở khác", "Chủ sân khác điểm danh tay người chơi kèo", "403", "Bạn không có quyền điểm danh đơn đặt sân của cơ sở khác")]
    public async Task ManualCheckIn_lfgPlayer_otherOwner_forbidden()
    {
        var r = await LfgReady(); var other = await User("Owner");
        Is(await B.OwnerManualCheckInAsync(other.Id, r.booking, new() { ParticipantUserId = r.player }), 403);
    }

    [Fact, UT("OwnerManualCheckInAsync", 'N', "Kèo có 1 người chơi chưa check-in", "Chủ sân bấm điểm danh tất cả", "200; chỉ chủ kèo được điểm danh, người chơi kèo không bị điểm danh tự động", "Điểm danh thủ công thành công cho 1 người chơi!")]
    public async Task ManualCheckIn_all_skipsLfgPlayer()
    {
        var r = await LfgReady();
        Is(await B.OwnerManualCheckInAsync(r.owner, r.booking, new()), 200, "cho 1 người chơi");
        await using var db = Db();
        Assert.False((await db.LfgParticipants.FirstAsync(x => x.LfgCardId == r.card && x.UserId == r.player)).IsCheckedIn);
        Assert.True(await Notified(r.host, r.booking));
    }

    // ---------------- CI-2: thông báo check-in vé đơn / vé kèo
    [Fact, UT("ScanQrCodeAsync", 'N', "Đơn PAID trong khung check-in", "Chủ sân quét vé đơn của người đặt", "200; người đặt nhận thông báo Đã check-in (BOOKING, bookingId)", "Check-in Booking thành công!")]
    public async Task Scan_booking_notifiesPlayer()
    {
        var r = await LfgReady();
        var qr = (await B.GetDynamicQrTicketAsync(r.host, r.booking)).Data!;
        Is(await C.ScanQrCodeAsync(r.owner, r.facility, qr), 200);
        Assert.True(await Notified(r.host, r.booking));
    }

    [Fact, UT("ScanQrCodeAsync", 'N', "Người chơi kèo, ca trong khung check-in", "Chủ sân quét vé kèo", "200; người chơi nhận thông báo Đã check-in (LFG, cardId)", "Check-in LFG thành công!")]
    public async Task Scan_lfg_notifiesPlayer()
    {
        var r = await LfgReady();
        Is(await C.ScanQrCodeAsync(r.owner, r.facility, await LfgQr(r.player, r.card)), 200, "Check-in LFG thành công");
        Assert.True(await Notified(r.player, r.card));
    }

    // ---------------- BK-4: walk-in check-in ngay chỉ với ca trong khung giờ
    [Fact, UT("CreateWalkInBookingAsync", 'A', "Ca sau 2 ngày", "Chủ sân tạo walk-in, autoCheckIn = true", "201; đơn PAID, không có lượt check-in", "Đã check-in 0/1 ca; các ca chưa tới giờ check-in khi khách tới")]
    public async Task WalkIn_autoCheckIn_futureSlot_staysPaid()
    {
        var (o, _, c, _) = await Venue(); var sl = await Slot(c, Hour(48));
        Is(await B.CreateWalkInBookingAsync(o.Id, new() { CourtSlotId = sl.Id, CustomerName = "Khách", AutoCheckIn = true }), 201, "0/1 ca");
        await using var db = Db();
        var b = await db.Bookings.Include(x => x.Participants).FirstAsync(x => x.CourtSlotId == sl.Id);
        Assert.Equal(BookingStatus.PAID, b.Status);
        Assert.False(b.Participants.Single().IsCheckedIn);
        Assert.False(await db.CheckInLogs.AnyAsync(l => l.BookingParticipant!.BookingId == b.Id));
    }

    [Fact, UT("CreateWalkInBookingAsync", 'N', "Ca đang diễn ra", "Chủ sân tạo walk-in, autoCheckIn = true", "201; đơn CHECKED_IN, log ghi chủ sân", "Đã check-in khách.")]
    public async Task WalkIn_autoCheckIn_runningSlot_checkedIn()
    {
        var (o, _, c, _) = await Venue(); var sl = await Slot(c, Min(-10), 120);
        Is(await B.CreateWalkInBookingAsync(o.Id, new() { CourtSlotId = sl.Id, CustomerName = "Khách", AutoCheckIn = true }), 201, "Đã check-in khách");
        await using var db = Db();
        var b = await db.Bookings.FirstAsync(x => x.CourtSlotId == sl.Id);
        Assert.Equal(BookingStatus.CHECKED_IN, b.Status);
        Assert.True(await db.CheckInLogs.AnyAsync(l => l.BookingParticipant!.BookingId == b.Id && l.ScannedById == o.Id));
    }

    // ---------------- BK-1 / BK-3: chi tiết đơn của chủ sân
    [Fact, UT("GetBookingDetailAsync", 'N', "Người chơi kèo đã check-in bằng vé kèo", "Chủ sân xem chi tiết đơn",
        "200; participants không có người chơi kèo; lfg.participants có giờ check-in; canCheckIn = true (chủ kèo chưa check-in)")]
    public async Task OwnerDetail_lfgPlayer_notInParticipants()
    {
        var r = await LfgReady();
        Is(await C.ScanQrCodeAsync(r.owner, r.facility, await LfgQr(r.player, r.card)), 200);
        var d = (await B.GetBookingDetailAsync(r.owner, r.booking, asOwner: true)).Data!;
        Assert.DoesNotContain(d.Participants, p => p.UserId == r.player);
        var lp = d.Lfg!.Participants.Single(p => p.UserId == r.player);
        Assert.True(lp.IsCheckedIn);
        Assert.NotNull(lp.CheckedInAt);
        Assert.False(lp.IsLate);
        Assert.Equal("CourtOwner", d.MyRole);
        Assert.True(d.CanCheckIn);
        Assert.False(d.CanEndSession);
        Assert.True(d.CheckInOpensAt < d.StartTime);
    }

    [Fact, UT("GetBookingDetailAsync", 'N', "Ca đã bắt đầu 15 phút, chủ kèo đã check-in, chủ sân đã kết thúc ca", "Chủ sân xem chi tiết đơn",
        "200; sessionEndedAt có giá trị; canCheckIn = false; canEndSession = false; canCancel = false; giờ check-in / check-out OWNER của chủ kèo")]
    public async Task OwnerDetail_sessionEnded_flags()
    {
        var r = await LfgReady(-0.25);
        Is(await B.OwnerManualCheckInAsync(r.owner, r.booking, new() { ParticipantUserId = r.host }), 200);
        Is(await B.OwnerEndSessionAsync(r.owner, r.booking), 200);
        var d = (await B.GetBookingDetailAsync(r.owner, r.booking, asOwner: true)).Data!;
        Assert.NotNull(d.SessionEndedAt);
        Assert.False(d.CanCheckIn);
        Assert.False(d.CanEndSession);
        Assert.False(d.CanCancel);
        var host = d.Participants.Single(p => p.UserId == r.host);
        Assert.NotNull(host.CheckedInAt);
        Assert.NotNull(host.CheckedOutAt);
        Assert.Equal("OWNER", host.CheckOutType);
    }

    [Fact, UT("GetBookingDetailAsync", 'N', "Đơn PAID, ca sau 15 phút, chưa ai check-in", "Người đặt xem chi tiết đơn", "200; các cờ nút của chủ sân đều false")]
    public async Task PlayerDetail_ownerFlagsOff()
    {
        var r = await LfgReady();
        var d = (await B.GetBookingDetailAsync(r.host, r.booking)).Data!;
        Assert.Equal("Host", d.MyRole);
        Assert.False(d.CanCheckIn || d.CanEndSession || d.CanCancel);
    }

    // ---------------- BK-2: vai trò trên màn chủ sân
    [Fact, UT("GetBookingDetailAsync", 'N', "Đơn walk-in của khách không có tài khoản (hostId = chủ sân)", "Chủ sân xem qua API chủ sân",
        "200; myRole = CourtOwner, canCancel = true")]
    public async Task OwnerDetail_walkInNoAccount_roleCourtOwner()
    {
        var (o, _, c, _) = await Venue(); var sl = await Slot(c, Hour(48));
        Is(await B.CreateWalkInBookingAsync(o.Id, new() { CourtSlotId = sl.Id, CustomerName = "Khách" }), 201);
        Guid bookingId; await using (var db = Db()) bookingId = (await db.Bookings.FirstAsync(x => x.CourtSlotId == sl.Id)).Id;
        var d = (await B.GetBookingDetailAsync(o.Id, bookingId, asOwner: true)).Data!;
        Assert.Equal("CourtOwner", d.MyRole);
        Assert.True(d.CanCancel);
    }

    // ---------------- BK-1 / BK-5: danh sách đơn
    [Fact, UT("GetOwnerBookingsAsync", 'N', "Đơn kèo LFG, người chơi kèo đã check-in", "Chủ sân xem danh sách đơn",
        "200; participantCount không tính người chơi kèo; lfgAcceptedCount = 1, lfgCheckedInCount = 1")]
    public async Task OwnerList_lfgCountsSeparate()
    {
        var r = await LfgReady();
        Is(await C.ScanQrCodeAsync(r.owner, r.facility, await LfgQr(r.player, r.card)), 200);
        var item = (await B.GetOwnerBookingsAsync(r.owner, new() { FacilityId = r.facility })).Data!.Items.Single(i => i.BookingId == r.booking);
        Assert.Equal(1, item.ParticipantCount);
        Assert.Equal(0, item.CheckedInCount);
        Assert.Equal(r.card, item.LfgCardId);
        Assert.Equal(1, item.LfgAcceptedCount);
        Assert.Equal(1, item.LfgCheckedInCount);
    }

    [Fact, UT("GetOwnerBookingsAsync", 'N', "Cơ sở có 1 đơn PAID và 1 đơn PENDING", "Chủ sân lọc status = CANCELLED",
        "200; totalCount = 0 nhưng các ô đếm không bị lọc theo status: pendingCount = 1, paidCount = 1")]
    public async Task OwnerList_tabCountsIgnoreStatusFilter()
    {
        var (o, f, c, _) = await Venue(); var s1 = await Slot(c, Hour(48)); var s2 = await Slot(c, Hour(52));
        Is(await B.CreateWalkInBookingAsync(o.Id, new() { CourtSlotIds = new() { s1.Id, s2.Id }, CustomerName = "Khách" }), 201);
        await using (var db = Db())
        {
            var b2 = await db.Bookings.FirstAsync(x => x.CourtSlotId == s2.Id); b2.Status = BookingStatus.PENDING; await db.SaveChangesAsync();
        }
        var res = (await B.GetOwnerBookingsAsync(o.Id, new() { FacilityId = f.Id, Status = "CANCELLED" })).Data!;
        Assert.Equal(0, res.TotalCount);
        Assert.Empty(res.Items);
        Assert.Equal(1, res.PendingCount);
        Assert.Equal(1, res.PaidCount);
        Assert.Equal(0, res.CancelledCount);
        var paid = (await B.GetOwnerBookingsAsync(o.Id, new() { FacilityId = f.Id, Status = "PAID" })).Data!;
        Assert.Equal(1, paid.TotalCount);
        Assert.Equal(1, paid.TotalPages);
    }

    // ---------------- CAL-1 / CAL-2: lịch
    [Fact, UT("GetFacilityCalendarRangeAsync", 'N', "Ca có kèo LFG và 1 ca Locking trong cùng ngày", "Chủ sân xem lịch ngày đó",
        "200; ca kèo có lfgCardId; pendingSlots = 1")]
    public async Task Calendar_lfgAndPending()
    {
        var r = await LfgReady(26);
        DateTime day; Guid courtId;
        await using (var db = Db())
        {
            var sl = await db.CourtSlots.FindAsync(r.slot);
            day = VietnamTime.ToVietnam(sl!.StartTime).Date; courtId = sl.CourtId;
            db.CourtSlots.Add(new() { Id = Guid.NewGuid(), CourtId = courtId, StartTime = sl.StartTime.AddHours(2), EndTime = sl.StartTime.AddHours(3), Price = 100_000m, Status = CourtSlotStatus.Locking });
            await db.SaveChangesAsync();
        }
        // Ca Locking cách 2 giờ có thể sang ngày hôm sau (giờ VN): xem 2 ngày
        var cal = (await Svc<ICourtSlotService>().GetFacilityCalendarRangeAsync(r.facility, r.owner, day, day.AddDays(1))).Data!;
        var slot = cal.Days.SelectMany(d => d.Courts).SelectMany(c => c.Slots).Single(s => s.Id == r.slot);
        Assert.Equal(r.card, slot.LfgCardId);
        Assert.Equal(1, cal.PendingSlots);
        Assert.Equal(1, cal.Days.Sum(d => d.PendingSlots));
    }
}
