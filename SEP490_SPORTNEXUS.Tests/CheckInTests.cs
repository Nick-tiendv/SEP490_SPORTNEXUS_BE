using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Dùng chung: đơn đã thanh toán ở ca sắp bắt đầu, có thể check-in ngay.</summary>
public abstract class CheckInBase(DbFixture fx) : TestBase(fx)
{
    protected IBookingService Booking => Svc<IBookingService>();

    protected async Task<Guid> BookingOf(Guid slotId) { await using var db = Db(); return await db.Bookings.Where(b => b.CourtSlotId == slotId).Select(b => b.Id).FirstAsync(); }

    /// <summary>Đơn chia tiền host + bạn đã góp đủ, ca bắt đầu sau 'minutes' phút.</summary>
    protected async Task<(Account owner, Facility fac, Account host, Account friend, CourtSlot slot, Guid booking)> Ready(double minutes = 20)
    {
        var (o, f, c, _) = await Venue(); var h = await User(balance: 500_000); var fr = await User(balance: 500_000);
        var sl = await Slot(c, Min(minutes));
        Is(await Booking.CreateBookingAsync(h.Id, new() { CourtSlotId = sl.Id, IsSplitPayment = true, ParticipantIds = new() { fr.Id } }), 201);
        var b = await BookingOf(sl.Id);
        Is(await Booking.JoinBookingAsync(fr.Id, b), 200);
        return (o, f, h, fr, sl, b);
    }

    /// <summary>Dời ca sân sang khoảng [start, end] (giờ so với hiện tại).</summary>
    protected async Task MoveSlot(Guid slotId, double startHours, double endHours)
    {
        await using var db = Db();
        var s = await db.CourtSlots.FindAsync(slotId);
        s!.StartTime = DateTimeOffset.UtcNow.AddHours(startHours); s.EndTime = DateTimeOffset.UtcNow.AddHours(endHours);
        await db.SaveChangesAsync();
    }
}

public class CheckInServiceTests(DbFixture fx) : CheckInBase(fx)
{
    ICheckInService S => Svc<ICheckInService>();

    [Fact, UT("ScanQrCodeAsync", 'N', "Đơn PAID, ca bắt đầu sau 20 phút (trong khung check-in)", "QR động hợp lệ của host", "200; người chơi được check-in, ghi CheckInLog kèm người quét; trả họ tên người chơi để đối chiếu", "Check-in Booking thành công!")]
    public async Task ScanQrCodeAsync_01()
    {
        var (o, f, h, _, _, b) = await Ready();
        var qr = (await Booking.GetDynamicQrTicketAsync(h.Id, b)).Data!;
        var r = await S.ScanQrCodeAsync(o.Id, f.Id, qr);
        Is(r, 200, "Check-in Booking thành công");
        Assert.Equal(h.FullName, r.Data!.GetType().GetProperty("fullName")!.GetValue(r.Data));
        await using var db = Db(); Assert.True(await db.CheckInLogs.AnyAsync(l => l.ScannedById == o.Id));
    }

    [Fact, UT("ScanQrCodeAsync", 'A', "Host đã được check-in", "Quét lại cùng QR", "400", "Vé cá nhân này đã được điểm danh!")]
    public async Task ScanQrCodeAsync_02()
    {
        var (o, f, h, _, _, b) = await Ready();
        var qr = (await Booking.GetDynamicQrTicketAsync(h.Id, b)).Data!;
        await S.ScanQrCodeAsync(o.Id, f.Id, qr);
        Is(await S.ScanQrCodeAsync(o.Id, f.Id, (await Booking.GetDynamicQrTicketAsync(h.Id, b)).Data!), 400, "đã được điểm danh");
    }

    [Fact, UT("ScanQrCodeAsync", 'A', "", "qrCode rỗng", "400", "Mã QR không được để trống.")]
    public async Task ScanQrCodeAsync_03() { var (o, f, _, _) = await Venue(); Is(await S.ScanQrCodeAsync(o.Id, f.Id, " "), 400, "để trống"); }

    [Fact, UT("ScanQrCodeAsync", 'A', "Người quét không phải chủ cơ sở", "QR hợp lệ", "403", "Bạn không phải chủ của cơ sở này nên không thể check-in tại đây.")]
    public async Task ScanQrCodeAsync_04() { var (_, f, h, _, _, b) = await Ready(); var other = await Owner(); Is(await S.ScanQrCodeAsync(other.Id, f.Id, (await Booking.GetDynamicQrTicketAsync(h.Id, b)).Data!), 403); }

    [Fact, UT("ScanQrCodeAsync", 'A', "", "Chuỗi QR bị sửa / giả", "400 hoặc 404", "Mã QR không hợp lệ hoặc đã hết hạn / Không tìm thấy mã QR hợp lệ.")]
    public async Task ScanQrCodeAsync_05() { var (o, f, h, _, _, b) = await Ready(); var qr = (await Booking.GetDynamicQrTicketAsync(h.Id, b)).Data!; var r = await S.ScanQrCodeAsync(o.Id, f.Id, qr[..^3] + "abc"); Assert.True(r.StatusCode is 400 or 404, r.Message); }

    [Fact, UT("ScanQrCodeAsync", 'A', "Đơn PAID nhưng ca bắt đầu sau 5 giờ", "QR hợp lệ", "400", "Chưa đến giờ check-in")]
    public async Task ScanQrCodeAsync_06() { var (o, f, h, _, sl, b) = await Ready(); var qr = (await Booking.GetDynamicQrTicketAsync(h.Id, b)).Data!; await MoveSlot(sl.Id, 5, 6); Is(await S.ScanQrCodeAsync(o.Id, f.Id, qr), 400); }

    [Fact, UT("ScanQrCodeAsync", 'A', "Vé thuộc cơ sở khác của cùng chủ sân", "facilityId = cơ sở khác", "400", "Vé đặt sân này không thuộc cụm sân hiện tại!")]
    public async Task ScanQrCodeAsync_07() { var (o, _, h, _, _, b) = await Ready(); var f2 = await Facility(o); Is(await S.ScanQrCodeAsync(o.Id, f2.Id, (await Booking.GetDynamicQrTicketAsync(h.Id, b)).Data!), 400, "không thuộc cụm sân"); }

    [Fact, UT("ScanQrCodeAsync", 'A', "Đơn đã bị chủ sân hủy sau khi lấy QR", "QR cũ", "400", "Đơn đặt sân này đã bị hủy, không thể check-in!")]
    public async Task ScanQrCodeAsync_08() { var (o, f, h, _, _, b) = await Ready(); var qr = (await Booking.GetDynamicQrTicketAsync(h.Id, b)).Data!; await Booking.OwnerCancelBookingAsync(o.Id, b, new() { CancelReasonId = 1 }); Is(await S.ScanQrCodeAsync(o.Id, f.Id, qr), 400, "đã bị hủy"); }

    // ---------------- GetMyHistoryAsync
    [Fact, UT("GetMyHistoryAsync", 'N', "Người chơi đã check-in 1 lần (đặt sân)", "type = null, page 1", "200 + 1 lượt check-in kèm cơ sở, sân, giờ", "Success")]
    public async Task GetMyHistoryAsync_01() { var (o, _, h, _, _, b) = await Ready(); Is(await Booking.OwnerManualCheckInAsync(o.Id, b, new()), 200); var r = await S.GetMyHistoryAsync(h.Id, null, 1, 20); Is(r, 200); Assert.Equal(1, r.Data!.TotalItems); }

    [Fact, UT("GetMyHistoryAsync", 'N', "Người chơi chỉ có check-in đặt sân", "type = LFG", "200 + rỗng", "Bạn chưa có lượt check-in nào")]
    public async Task GetMyHistoryAsync_02() { var (o, _, h, _, _, b) = await Ready(); await Booking.OwnerManualCheckInAsync(o.Id, b, new()); Is(await S.GetMyHistoryAsync(h.Id, "LFG", 1, 20), 200, "chưa có lượt"); }

    [Fact, UT("GetMyHistoryAsync", 'A', "", "type = \"MATCH\"", "400", "type chỉ nhận: BOOKING, LFG, TOURNAMENT.")]
    public async Task GetMyHistoryAsync_03() { var u = await User(); Is(await S.GetMyHistoryAsync(u.Id, "MATCH", 1, 20), 400); }

    [Fact, UT("GetMyHistoryAsync", 'B', "Người chơi có 1 lượt check-in", "page = 0, pageSize = 500", "200 (page về 1, pageSize tối đa 100)", "Success")]
    public async Task GetMyHistoryAsync_04() { var (o, _, h, _, _, b) = await Ready(); await Booking.OwnerManualCheckInAsync(o.Id, b, new()); var r = await S.GetMyHistoryAsync(h.Id, "BOOKING", 0, 500); Is(r, 200); Assert.Equal(1, r.Data!.Page); Assert.Equal(100, r.Data.PageSize); }

    // ---------------- RateFairPlayAsync
    async Task<(Account host, Account friend, Guid booking)> Played()
    {
        var (o, _, h, fr, sl, b) = await Ready();
        Is(await Booking.OwnerManualCheckInAsync(o.Id, b, new()), 200);
        await MoveSlot(sl.Id, -2, -1);
        return (h, fr, b);
    }

    [Fact, UT("RateFairPlayAsync", 'N', "Hai người cùng check-in, trận đã kết thúc trong hạn đánh giá", "score = 5, comment", "201", "Đánh giá thành công! Điểm Fair Play của người chơi sẽ được cập nhật khi hết hạn đánh giá của trận.")]
    public async Task RateFairPlayAsync_01() { var (h, fr, b) = await Played(); Is(await S.RateFairPlayAsync(h.Id, fr.Id, b, 5, "Chơi đẹp"), 201); }

    [Fact, UT("RateFairPlayAsync", 'B', "Trận đã kết thúc", "score = 0", "400", "Điểm đánh giá phải từ 1 đến 5.")]
    public async Task RateFairPlayAsync_02() { var (h, fr, b) = await Played(); Is(await S.RateFairPlayAsync(h.Id, fr.Id, b, 0, ""), 400, "1 đến 5"); }

    [Fact, UT("RateFairPlayAsync", 'B', "Trận đã kết thúc", "score = 6", "400", "Điểm đánh giá phải từ 1 đến 5.")]
    public async Task RateFairPlayAsync_03() { var (h, fr, b) = await Played(); Is(await S.RateFairPlayAsync(h.Id, fr.Id, b, 6, ""), 400); }

    [Fact, UT("RateFairPlayAsync", 'A', "Trận đã kết thúc", "Tự đánh giá bản thân", "400", "Không thể tự đánh giá bản thân.")]
    public async Task RateFairPlayAsync_04() { var (h, _, b) = await Played(); Is(await S.RateFairPlayAsync(h.Id, h.Id, b, 5, ""), 400, "tự đánh giá"); }

    [Fact, UT("RateFairPlayAsync", 'A', "Đã đánh giá người này trong trận", "Đánh giá lần 2", "409", "Bạn đã đánh giá người chơi này trong trận này rồi.")]
    public async Task RateFairPlayAsync_05() { var (h, fr, b) = await Played(); await S.RateFairPlayAsync(h.Id, fr.Id, b, 5, ""); Is(await S.RateFairPlayAsync(h.Id, fr.Id, b, 4, ""), 409); }

    [Fact, UT("RateFairPlayAsync", 'A', "Người được đánh giá không check-in trận này", "revieweeId = người ngoài", "403", "Chỉ những người cùng Check-in tại sân mới được đánh giá thái độ nhau!")]
    public async Task RateFairPlayAsync_06() { var (h, _, b) = await Played(); var x = await User(); Is(await S.RateFairPlayAsync(h.Id, x.Id, b, 5, ""), 403); }

    [Fact, UT("RateFairPlayAsync", 'A', "", "contextId không tồn tại", "404", "Không tìm thấy trận đấu.")]
    public async Task RateFairPlayAsync_07() { var a = await User(); var b = await User(); Is(await S.RateFairPlayAsync(a.Id, b.Id, Guid.NewGuid(), 5, ""), 404); }

    [Fact, UT("RateFairPlayAsync", 'B', "Trận đã kết thúc", "comment 501 ký tự", "400", "Nhận xét tối đa 500 ký tự.")]
    public async Task RateFairPlayAsync_08() { var (h, fr, b) = await Played(); Is(await S.RateFairPlayAsync(h.Id, fr.Id, b, 5, new string('c', 501)), 400, "500"); }

    [Fact, UT("RateFairPlayAsync", 'A', "Trận đã kết thúc", "score = 1, không có reasonId", "400", "Đánh giá 1-2 sao bắt buộc chọn lý do (reasonId): ...")]
    public async Task RateFairPlayAsync_lowNoReason() { var (h, fr, b) = await Played(); Is(await S.RateFairPlayAsync(h.Id, fr.Id, b, 1, "Tệ"), 400, "reasonId"); }

    [Fact, UT("RateFairPlayAsync", 'A', "Trận đã kết thúc", "score = 2, reasonId = 9 (không có trong danh sách)", "400", "Đánh giá 1-2 sao bắt buộc chọn lý do (reasonId): ...")]
    public async Task RateFairPlayAsync_badReason() { var (h, fr, b) = await Played(); Is(await S.RateFairPlayAsync(h.Id, fr.Id, b, 2, "", 9), 400, "reasonId"); }

    [Fact, UT("RateFairPlayAsync", 'A', "Trận đã kết thúc", "score = 1, reasonId = 4 (Khác), comment rỗng", "400", "Chọn lý do \"Khác\" thì cần ghi rõ nhận xét.")]
    public async Task RateFairPlayAsync_otherNoComment() { var (h, fr, b) = await Played(); Is(await S.RateFairPlayAsync(h.Id, fr.Id, b, 1, " ", 4), 400, "Khác"); }

    [Fact, UT("RateFairPlayAsync", 'N', "Trận đã kết thúc", "score = 1, reasonId = 2 (Chửi thề)", "201; đánh giá lưu ReasonId = 2")]
    public async Task RateFairPlayAsync_lowWithReason()
    {
        var (h, fr, b) = await Played(); Is(await S.RateFairPlayAsync(h.Id, fr.Id, b, 1, "", 2), 201);
        await using var db = Db(); Assert.Equal(2, (await db.FairPlayRatings.SingleAsync(r => r.ReviewerId == h.Id && r.ContextId == b)).ReasonId);
    }

    [Fact, UT("RateFairPlayAsync", 'B', "Trận đã kết thúc", "score = 5, reasonId = 1", "201; reasonId bị bỏ qua (chỉ lưu cho đánh giá 1-2 sao)")]
    public async Task RateFairPlayAsync_highIgnoresReason()
    {
        var (h, fr, b) = await Played(); Is(await S.RateFairPlayAsync(h.Id, fr.Id, b, 5, "", 1), 201);
        await using var db = Db(); Assert.Null((await db.FairPlayRatings.SingleAsync(r => r.ReviewerId == h.Id && r.ContextId == b)).ReasonId);
    }

    [Fact, UT("RateFairPlayAsync", 'A', "Trận đã kết thúc quá hạn đánh giá (10 ngày trước)", "score = 5", "400", "Đã hết hạn đánh giá cho trận này.")]
    public async Task RateFairPlayAsync_09()
    {
        var (o, _, h, fr, sl, b) = await Ready();
        await Booking.OwnerManualCheckInAsync(o.Id, b, new());
        await MoveSlot(sl.Id, -241, -240);
        Is(await S.RateFairPlayAsync(h.Id, fr.Id, b, 5, ""), 400, "hết hạn");
    }

    // ---------------- AutoCheckOutAsync
    [Fact, UT("AutoCheckOutAsync", 'N', "Có người chơi đang check-in, ca đã hết giờ", "now", "Số lượt được check-out tự động >= 1 (CheckOutType = AUTO)")]
    public async Task AutoCheckOutAsync_01()
    {
        var (o, _, h, _, sl, b) = await Ready();
        await Booking.OwnerManualCheckInAsync(o.Id, b, new());
        await MoveSlot(sl.Id, -2, -1);
        Assert.True(await S.AutoCheckOutAsync(DateTimeOffset.UtcNow) >= 1);
        await using var db = Db();
        Assert.True(await db.CheckInLogs.AnyAsync(c => c.BookingParticipant!.BookingId == b && c.CheckOutType == CheckOutType.AUTO));
    }

    [Fact, UT("AutoCheckOutAsync", 'B', "Người chơi đang check-in, ca chưa hết giờ", "now", "Không check-out lượt đó")]
    public async Task AutoCheckOutAsync_02()
    {
        var (o, _, _, _, _, b) = await Ready();
        await Booking.OwnerManualCheckInAsync(o.Id, b, new());
        await S.AutoCheckOutAsync(DateTimeOffset.UtcNow);
        await using var db = Db();
        Assert.False(await db.CheckInLogs.AnyAsync(c => c.BookingParticipant!.BookingId == b && c.CheckedOutAt != null));
    }
}

public partial class BookingServiceTests
{
    async Task<(Account owner, Guid booking, CourtSlot slot)> Playing()
    {
        var (o, _, c, _) = await Venue(); var p = await User(balance: 500_000);
        var sl = await Slot(c, Min(20));
        Is(await S.CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id }), 201);
        var b = await BookingOf(sl.Id);
        return (o, b, sl);
    }

    async Task Shift(Guid slotId, double startH, double endH)
    {
        await using var db = Db(); var s = await db.CourtSlots.FindAsync(slotId);
        s!.StartTime = DateTimeOffset.UtcNow.AddHours(startH); s.EndTime = DateTimeOffset.UtcNow.AddHours(endH); await db.SaveChangesAsync();
    }

    [Fact, UT("OwnerEndSessionAsync", 'N', "Ca đang diễn ra, người chơi đã check-in", "bookingId", "200; check-out mọi người chơi (CheckOutType = OWNER)", "Đã kết thúc ca chơi, check-out 1 người chơi.")]
    public async Task OwnerEndSessionAsync_01() { var (o, b, sl) = await Playing(); Is(await S.OwnerManualCheckInAsync(o.Id, b, new()), 200); await Shift(sl.Id, -0.5, 0.5); Is(await S.OwnerEndSessionAsync(o.Id, b), 200, "check-out 1"); }

    [Fact, UT("OwnerEndSessionAsync", 'A', "Ca chưa bắt đầu", "bookingId", "400", "Ca chơi chưa bắt đầu, chưa thể kết thúc")]
    public async Task OwnerEndSessionAsync_02() { var (o, b, _) = await Playing(); Is(await S.OwnerEndSessionAsync(o.Id, b), 400, "chưa bắt đầu"); }

    [Fact, UT("OwnerEndSessionAsync", 'A', "Ca đã hết giờ", "bookingId", "400", "Ca chơi đã hết giờ, hệ thống sẽ tự check-out")]
    public async Task OwnerEndSessionAsync_03() { var (o, b, sl) = await Playing(); await Shift(sl.Id, -2, -1); Is(await S.OwnerEndSessionAsync(o.Id, b), 400, "hết giờ"); }

    [Fact, UT("OwnerEndSessionAsync", 'A', "Ca đang diễn ra, chưa ai check-in", "bookingId", "400", "Chưa có người chơi nào đang check-in trong ca này")]
    public async Task OwnerEndSessionAsync_04() { var (o, b, sl) = await Playing(); await Shift(sl.Id, -0.5, 0.5); Is(await S.OwnerEndSessionAsync(o.Id, b), 400, "Chưa có người chơi"); }

    [Fact, UT("OwnerEndSessionAsync", 'A', "Đơn của cơ sở khác", "bookingId", "403", "Bạn không có quyền kết thúc ca của cơ sở khác")]
    public async Task OwnerEndSessionAsync_05() { var (_, b, _) = await Playing(); var other = await Owner(); Is(await S.OwnerEndSessionAsync(other.Id, b), 403); }

    [Fact, UT("OwnerEndSessionAsync", 'A', "Đơn đã hủy", "bookingId", "400", "Đơn đặt sân đã bị hủy")]
    public async Task OwnerEndSessionAsync_06() { var (o, b, _) = await Playing(); await S.OwnerCancelBookingAsync(o.Id, b, new() { CancelReasonId = 1 }); Is(await S.OwnerEndSessionAsync(o.Id, b), 400, "đã bị hủy"); }

    [Fact, UT("OwnerEndSessionAsync", 'A', "", "bookingId không tồn tại", "404", "Không tìm thấy đơn đặt sân")]
    public async Task OwnerEndSessionAsync_07() { var o = await Owner(); Is(await S.OwnerEndSessionAsync(o.Id, Guid.NewGuid()), 404); }
}
