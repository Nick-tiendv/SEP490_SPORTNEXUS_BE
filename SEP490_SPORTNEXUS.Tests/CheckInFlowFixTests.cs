using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Các case của đợt sửa luồng check-in / check-out (docs/checkin-fe-handoff.md)</summary>
public class CheckInFlowFixTests(DbFixture fx) : LfgBase(fx)
{
    ICheckInService S => Svc<ICheckInService>();
    IBookingService Booking => Svc<IBookingService>();

    /// <summary>Kèo có 1 người chơi đã vào, ca bắt đầu sau 15 phút (trong khung check-in)</summary>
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

    // ---------------- QR động cho vé kèo LFG, bỏ mã tĩnh
    [Fact, UT("ScanQrCodeAsync", 'N', "Người chơi đã vào kèo, ca bắt đầu sau 15 phút", "QR động TICKETL_ lấy từ vé kèo", "200; check-in LFG, log ghi người quét", "Check-in LFG thành công!")]
    public async Task Scan_lfgDynamic_ok()
    {
        var (o, f, _, card, _, p, _) = await LfgReady();
        var qr = await LfgQr(p, card);
        Assert.StartsWith(QrTokens.DynamicLfgPrefix, qr);
        Is(await S.ScanQrCodeAsync(o, f, qr), 200, "Check-in LFG thành công");
        await using var db = Db();
        Assert.True(await db.CheckInLogs.AnyAsync(l => l.LfgParticipant!.UserId == p && l.ScannedById == o));
    }

    [Fact, UT("ScanQrCodeAsync", 'A', "Người chơi đã vào kèo", "Mã tĩnh LFG-... lưu trong DB", "400", "Mã QR không hợp lệ. Vui lòng mở vé trên ứng dụng SportNexus")]
    public async Task Scan_lfgStatic_rejected()
    {
        var (o, f, _, card, _, p, _) = await LfgReady();
        string staticQr; await using (var db = Db()) staticQr = (await db.LfgParticipants.FirstAsync(x => x.LfgCardId == card && x.UserId == p)).QrCode!;
        Is(await S.ScanQrCodeAsync(o, f, staticQr), 400, "mở vé trên ứng dụng");
    }

    [Fact, UT("ScanQrCodeAsync", 'A', "Đơn PAID trong khung check-in", "Mã tĩnh BK-... (từng gửi qua email)", "400", "Mã QR không hợp lệ. Vui lòng mở vé trên ứng dụng SportNexus")]
    public async Task Scan_bookingStatic_rejected()
    {
        var r = await LfgReady();
        string staticQr; await using (var db = Db()) staticQr = (await db.BookingParticipants.FirstAsync(x => x.BookingId == r.booking && x.UserId == r.host)).QrCode!;
        Assert.StartsWith(QrTokens.BookingPrefix + "-", staticQr);
        Is(await S.ScanQrCodeAsync(r.owner, r.facility, staticQr), 400, "mở vé trên ứng dụng");
    }

    // ---------------- P2-2: khóa dòng khi quét cùng lúc
    [Fact, UT("ScanQrCodeAsync", 'B', "Đơn PAID trong khung check-in", "2 thiết bị quét cùng 1 vé cùng lúc", "1 lần 200, 1 lần 400; chỉ 1 CheckInLog", "Vé cá nhân này đã được điểm danh!")]
    public async Task Scan_concurrent_oneLog()
    {
        var r = await LfgReady();
        var qr = (await Booking.GetDynamicQrTicketAsync(r.host, r.booking)).Data!;
        var results = await Task.WhenAll(Svc<ICheckInService>().ScanQrCodeAsync(r.owner, r.facility, qr), Svc<ICheckInService>().ScanQrCodeAsync(r.owner, r.facility, qr));
        Assert.Equal(new[] { 200, 400 }, results.Select(x => x.StatusCode).OrderBy(x => x).ToArray());
        await using var db = Db();
        Assert.Equal(1, await db.CheckInLogs.CountAsync(l => l.BookingParticipant!.BookingId == r.booking));
    }

    // ---------------- P1-2: người chơi kèo không lấy được vé đơn
    [Fact, UT("GetDynamicQrTicketAsync", 'A', "Người chơi kèo đã check-in (có dòng góp tiền không vé trong đơn)", "Lấy vé đơn đặt sân", "400", "Bạn tham gia kèo LFG của đơn này, hãy dùng vé kèo")]
    public async Task BookingTicket_lfgPlayer_rejected()
    {
        var r = await LfgReady();
        Is(await S.ScanQrCodeAsync(r.owner, r.facility, await LfgQr(r.player, r.card)), 200);
        Is(await Booking.GetDynamicQrTicketAsync(r.player, r.booking), 400, "dùng vé kèo");
    }

    // ---------------- P1-1 / P1-3: điểm danh thủ công
    [Fact, UT("OwnerManualCheckInAsync", 'N', "Người chơi kèo đã check-in bằng vé kèo", "Chủ sân điểm danh cả đơn", "200; chỉ chủ đơn được điểm danh, người chơi kèo không có thêm lượt BOOKING; log ghi người điểm danh", "Điểm danh thủ công thành công cho 1 người chơi!")]
    public async Task ManualCheckIn_skipsLfgShareRows()
    {
        var r = await LfgReady();
        Is(await S.ScanQrCodeAsync(r.owner, r.facility, await LfgQr(r.player, r.card)), 200);
        Is(await Booking.OwnerManualCheckInAsync(r.owner, r.booking, new()), 200, "cho 1 người chơi");
        await using var db = Db();
        Assert.Equal(0, await db.CheckInLogs.CountAsync(l => l.BookingParticipant!.UserId == r.player));
        Assert.True(await db.CheckInLogs.AnyAsync(l => l.BookingParticipant!.UserId == r.host && l.ScannedById == r.owner));
    }

    [Fact, UT("OwnerManualCheckInAsync", 'N', "Chủ kèo LFG tới trễ 30 phút", "Chủ sân điểm danh thủ công chủ đơn", "200; chủ kèo bị trừ Fair Play như khi quét QR", "... bị trừ ... điểm Fair Play.")]
    public async Task ManualCheckIn_lateHost_penalized()
    {
        var r = await LfgReady(-0.5);
        decimal before; await using (var db = Db()) before = (await db.Accounts.FindAsync(r.host))!.FairPlayScore;
        Is(await Booking.OwnerManualCheckInAsync(r.owner, r.booking, new() { ParticipantUserId = r.host }), 200, "Fair Play");
        await using var db2 = Db();
        Assert.True((await db2.Accounts.FindAsync(r.host))!.FairPlayScore < before);
    }
}

/// <summary>Check-in giải đấu: mã động và điều kiện dùng chung cho 2 đường điểm danh</summary>
public class TournamentCheckInFixTests(DbFixture fx) : TeamBase(fx)
{
    async Task<string> TicketQr(Guid userId, Guid tour) => ((TournamentQrTicketResponse)(await Tours.GetQrTicketAsync(userId, tour)).Data!).QrCode!;

    [Fact, UT("CheckInParticipantAsync", 'N', "U đã đăng ký giải", "BTC quét QR động TICKETT_ của U", "200; log ghi người điểm danh", "Điểm danh thành công cho '...'.")]
    public async Task Organizer_dynamicQr_ok()
    {
        var (o, _, _, c) = await Tour(); var u = await User(); await Tours.RegisterTournamentAsync(u.Id, c, null);
        var qr = await TicketQr(u.Id, c);
        Assert.StartsWith(QrTokens.DynamicTournamentPrefix, qr);
        Is(await Tours.CheckInParticipantAsync(o.Id, c, new() { QrCode = qr }), 200, "Điểm danh thành công");
        await using var db = Db();
        Assert.True(await db.CheckInLogs.AnyAsync(l => l.TournamentParticipant!.UserId == u.Id && l.ScannedById == o.Id));
    }

    [Fact, UT("CheckInParticipantAsync", 'A', "U đã đăng ký giải", "BTC nhập mã tĩnh TN-... của U", "400", "Mã QR không hợp lệ. Vui lòng mở vé trên ứng dụng SportNexus")]
    public async Task Organizer_staticQr_rejected()
    {
        var (o, _, _, c) = await Tour(); var u = await User(); await Tours.RegisterTournamentAsync(u.Id, c, null);
        string staticQr; await using (var db = Db()) staticQr = (await db.TournamentParticipants.FirstAsync(p => p.TournamentId == c && p.UserId == u.Id)).QrCode!;
        Is(await Tours.CheckInParticipantAsync(o.Id, c, new() { QrCode = staticQr }), 400, "mở vé trên ứng dụng");
    }

    [Fact, UT("CheckInParticipantAsync", 'A', "Trận của người này xếp ca sau 3 giờ", "BTC điểm danh bằng participantId", "400 (cùng khung 45 phút với chủ sân quét)", "Chưa tới giờ check-in: mở từ 45 phút trước trận (...).")]
    public async Task Organizer_tooEarly_rejected()
    {
        var (o, f, s, c, m, p1, _) = await Bracket();
        var sl = await Slot(await Court(f, s), Hour(3), status: CourtSlotStatus.Reserved);
        await using (var db = Db()) { (await db.BracketMatches.FindAsync(m))!.CourtSlotId = sl.Id; await db.SaveChangesAsync(); }
        Is(await Tours.CheckInParticipantAsync(o.Id, c, new() { ParticipantId = await Pid(c, p1.Id) }), 400, "Chưa tới giờ check-in");
    }

    [Fact, UT("ScanQrCodeAsync", 'A', "Giải đã bị hủy", "Chủ sân quét QR động của VĐV", "400", "Giải đấu đã kết thúc hoặc đã bị hủy, không thể điểm danh.")]
    public async Task Scan_cancelledTournament_rejected()
    {
        var (o, f, _, c) = await Tour(); var u = await User(); await Tours.RegisterTournamentAsync(u.Id, c, null);
        var qr = await TicketQr(u.Id, c);
        await SetStatus(c, TournamentStatus.CANCELLED);
        Is(await Svc<ICheckInService>().ScanQrCodeAsync(o.Id, f.Id, qr), 400, "đã bị hủy");
    }
}
