using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using Xunit;

namespace SportNexus.ServiceTests;

public partial class BookingServiceTests(DbFixture fx) : TestBase(fx)
{
    IBookingService S => Svc<IBookingService>();

    async Task<Guid> BookingOf(Guid slotId) { await using var db = Db(); return await db.Bookings.Where(b => b.CourtSlotId == slotId).Select(b => b.Id).FirstAsync(); }
    async Task<BookingStatus> StatusOf(Guid id) { await using var db = Db(); return (await db.Bookings.FindAsync(id))!.Status; }
    async Task<CourtSlotStatus> SlotStatus(Guid id) { await using var db = Db(); return (await db.CourtSlots.FindAsync(id))!.Status; }

    /// <summary>Đơn đã thanh toán của người chơi (ca bắt đầu sau 'hours' giờ).</summary>
    async Task<(Account owner, Account player, CourtSlot slot, Guid booking)> Paid(double hours = 48, decimal balance = 500_000)
    {
        var (o, _, c, _) = await Venue(); var p = await User(balance: balance); var sl = await Slot(c, At(hours));
        Is(await S.CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id }), 201);
        return (o, p, sl, await BookingOf(sl.Id));
    }

    /// <summary>Đơn chia tiền host + 1 bạn, mỗi người 50.000đ.</summary>
    async Task<(Account host, Account friend, CourtSlot slot, Guid booking)> Split()
    {
        var (_, _, c, _) = await Venue(); var h = await User(balance: 500_000); var fr = await User(balance: 500_000); var sl = await Slot(c, Hour(48));
        Is(await S.CreateBookingAsync(h.Id, new() { CourtSlotId = sl.Id, IsSplitPayment = true, ParticipantIds = new() { fr.Id } }), 201);
        return (h, fr, sl, await BookingOf(sl.Id));
    }

    // ---------------- CreateBookingAsync
    [Fact, UT("CreateBookingAsync", 'B', "Ca trống giá 100.000đ, người tạo đơn và 1 bạn đều có ví", "participantIds = [bạn], không gửi isSplitPayment",
        "201; vẫn là đơn chia tiền PENDING; bạn có trong đơn và thấy đơn trong my-bookings")]
    public async Task CreateBookingAsync_participantsWithoutSplitFlag_isSplit()
    {
        var (_, _, c, _) = await Venue(); var h = await User(balance: 500_000); var fr = await User(balance: 500_000); var sl = await Slot(c, Hour(48));
        Is(await S.CreateBookingAsync(h.Id, new() { CourtSlotId = sl.Id, ParticipantIds = new() { fr.Id } }), 201);
        var b = await BookingOf(sl.Id);
        await using (var db = Db())
        {
            Assert.Equal(BookingStatus.PENDING, (await db.Bookings.AsNoTracking().FirstAsync(x => x.Id == b)).Status);
            Assert.True(await db.BookingParticipants.AnyAsync(p => p.BookingId == b && p.UserId == fr.Id));
        }
        var mine = await S.GetMyBookingsAsync(fr.Id, null);
        Assert.Contains(mine.Data!, x => x.BookingId == b);
    }

    [Fact, UT("CreateBookingAsync", 'N', "Ca trống tương lai giá 100.000đ, ví 500.000đ", "courtSlotId", "201; đơn PAID; ví: 400.000 khả dụng + 100.000 giữ (escrow); ca Booked", "Đặt sân thành công! Đã thanh toán 100,000 Điểm.")]
    public async Task CreateBookingAsync_01()
    {
        var (_, p, sl, b) = await Paid();
        Assert.Equal(BookingStatus.PAID, await StatusOf(b));
        Assert.Equal(new[] { 400_000m, 100_000m }, await WalletOf(p.Id));
        Assert.Equal(CourtSlotStatus.Booked, await SlotStatus(sl.Id));
    }

    [Fact, UT("CreateBookingAsync", 'N', "Người chơi đã xác thực email, ví đủ tiền", "courtSlotId", "201; email xác nhận kèm ảnh QR (cid:ticket-qr) và mã vé tĩnh BK-")]
    public async Task CreateBookingAsync_ticketEmailHasQr()
    {
        var (_, _, c, _) = await Venue(); var p = await User(balance: 500_000); var sl = await Slot(c, At(48));
        await VerifyEmail(p);
        Is(await S.CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id }), 201);
        string code; await using (var db = Db()) code = await db.BookingParticipants.Where(x => x.UserId == p.Id).Select(x => x.QrCode!).FirstAsync();
        Assert.StartsWith(QrTokens.BookingPrefix + "-", code);
        AssertTicketEmail(p, "Xác nhận đặt sân SportNexus", code);
    }

    [Fact, UT("CreateBookingAsync", 'N', "3 ca liên tiếp trống", "courtSlotId + NumberOfSlots = 3", "201; 3 ca Booked, trừ 300.000đ", "Đặt sân thành công")]
    public async Task CreateBookingAsync_02()
    {
        var (_, _, c, _) = await Venue(); var p = await User(balance: 500_000); var t = Hour(30);
        var s1 = await Slot(c, t); await Slot(c, t.AddHours(1)); await Slot(c, t.AddHours(2));
        Is(await S.CreateBookingAsync(p.Id, new() { CourtSlotId = s1.Id, NumberOfSlots = 3 }), 201);
        Assert.Equal(200_000m, (await WalletOf(p.Id))[0]);
    }

    [Fact, UT("CreateBookingAsync", 'N', "2 sân con cùng môn trong 1 cơ sở, mỗi sân 1 ca", "courtSlotIds = [ca sân 1, ca sân 2], NumberOfSlots = 1", "201; 2 đơn, trừ 200.000đ", "Đặt sân thành công")]
    public async Task CreateBookingAsync_twoCourtsSameSport()
    {
        var (o, f, c1, sport) = await Venue(); var c2 = await Court(f, sport); var p = await User(balance: 500_000); var t = Hour(30);
        var a = await Slot(c1, t); var b = await Slot(c2, t.AddHours(2));
        Is(await S.CreateBookingAsync(p.Id, new() { CourtSlotIds = new() { a.Id, b.Id }, NumberOfSlots = 1 }), 201);
        Assert.Equal(300_000m, (await WalletOf(p.Id))[0]);
    }

    [Fact, UT("CreateBookingAsync", 'A', "2 sân con khác môn trong 1 cơ sở", "courtSlotIds = [ca cầu lông, ca bóng đá]", "400; không trừ tiền", "Một lần đặt chỉ gồm các sân cùng môn. Sân môn khác vui lòng đặt riêng.")]
    public async Task CreateBookingAsync_twoSports()
    {
        var (_, f, c1, _) = await Venue(); var c2 = await Court(f, await Sport()); var p = await User(balance: 500_000); var t = Hour(30);
        var a = await Slot(c1, t); var b = await Slot(c2, t);
        Is(await S.CreateBookingAsync(p.Id, new() { CourtSlotIds = new() { a.Id, b.Id }, NumberOfSlots = 1 }), 400, "cùng môn");
        Assert.Equal(500_000m, (await WalletOf(p.Id))[0]);
    }

    [Fact, UT("CreateBookingAsync", 'N', "Ca trống, host và 1 bạn có ví", "IsSplitPayment = true, ParticipantIds = [bạn]", "201; đơn PENDING chờ góp, host trả 50.000đ; ca Locking", "Đã giữ chỗ ... đơn được xác nhận khi 1 người còn lại góp đủ")]
    public async Task CreateBookingAsync_03()
    {
        var (h, _, sl, b) = await Split();
        Assert.Equal(BookingStatus.PENDING, await StatusOf(b));
        Assert.Equal(CourtSlotStatus.Locking, await SlotStatus(sl.Id));
        Assert.Equal(new[] { 450_000m, 50_000m }, await WalletOf(h.Id));
    }

    [Fact, UT("CreateBookingAsync", 'B', "Ca 100.000đ, ví chỉ có 99.999đ", "courtSlotId", "400", "Số dư không đủ để thanh toán 1 ca sân (Cần 100,000 Điểm, số dư hiện tại 99,999 Điểm)")]
    public async Task CreateBookingAsync_04() { var (_, _, c, _) = await Venue(); var p = await User(balance: 99_999); var sl = await Slot(c, Hour(30)); Is(await S.CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id }), 400, "Số dư không đủ"); }

    [Fact, UT("CreateBookingAsync", 'B', "Ca 100.000đ, ví đúng 100.000đ", "courtSlotId", "201; ví khả dụng còn 0", "Đặt sân thành công! Đã thanh toán 100,000 Điểm.")]
    public async Task CreateBookingAsync_05() { var (_, _, c, _) = await Venue(); var p = await User(balance: 100_000); var sl = await Slot(c, Hour(30)); Is(await S.CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id }), 201); Assert.Equal(0m, (await WalletOf(p.Id))[0]); }

    [Fact, UT("CreateBookingAsync", 'A', "Ca đã có người đặt", "courtSlotId", "400", "Ca sân (...) đã có người đặt hoặc đang bảo trì")]
    public async Task CreateBookingAsync_06() { var (_, _, c, _) = await Venue(); var p = await User(balance: 500_000); var sl = await Slot(c, Hour(30), status: CourtSlotStatus.Booked); Is(await S.CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id }), 400, "đã có người đặt"); }

    [Fact, UT("CreateBookingAsync", 'A', "Ca đã qua giờ bắt đầu", "courtSlotId", "400", "Ca sân (...) đã qua giờ bắt đầu, không thể đặt")]
    public async Task CreateBookingAsync_07() { var (_, _, c, _) = await Venue(); var p = await User(balance: 500_000); var sl = await Slot(c, Hour(-1)); Is(await S.CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id }), 400, "đã qua giờ bắt đầu"); }

    [Fact, UT("CreateBookingAsync", 'A', "", "courtSlotId không tồn tại", "404", "Không tìm thấy ca sân (...)")]
    public async Task CreateBookingAsync_08() { var p = await User(balance: 500_000); Is(await S.CreateBookingAsync(p.Id, new() { CourtSlotId = Guid.NewGuid() }), 404); }

    [Fact, UT("CreateBookingAsync", 'A', "", "Không có courtSlotId và courtSlotIds", "400", "Vui lòng chọn ít nhất 1 ca sân (courtSlotId hoặc courtSlotIds)")]
    public async Task CreateBookingAsync_09() { var p = await User(balance: 500_000); Is(await S.CreateBookingAsync(p.Id, new()), 400, "ít nhất 1 ca"); }

    [Fact, UT("CreateBookingAsync", 'B', "", "NumberOfSlots = 25", "400", "Số lượng ca liên tiếp tối đa trong 1 lần đặt là 24 ca")]
    public async Task CreateBookingAsync_10() { var (_, _, c, _) = await Venue(); var p = await User(balance: 5_000_000); var sl = await Slot(c, Hour(30)); Is(await S.CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id, NumberOfSlots = 25 }), 400, "24 ca"); }

    [Fact, UT("CreateBookingAsync", 'A', "Chỉ có 1 ca trên sân", "NumberOfSlots = 3", "400", "Không đủ 3 ca liên tiếp từ khung giờ ...")]
    public async Task CreateBookingAsync_11() { var (_, _, c, _) = await Venue(); var p = await User(balance: 5_000_000); var sl = await Slot(c, Hour(30)); Is(await S.CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id, NumberOfSlots = 3 }), 400, "Không đủ 3 ca"); }

    [Fact, UT("CreateBookingAsync", 'A', "Sân con đang bảo trì (Status = MAINTENANCE)", "courtSlotId", "400", "Sân con hoặc cơ sở đang tạm ngưng nhận đặt sân")]
    public async Task CreateBookingAsync_12()
    {
        var o = await Owner(); var s = await Sport(); var f = await Facility(o); var c = await Court(f, s, status: CourtStatuses.Maintenance);
        var p = await User(balance: 500_000); var sl = await Slot(c, Hour(30));
        Is(await S.CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id }), 400);
    }

    [Fact, UT("CreateBookingAsync", 'A', "Bạn được mời đã bị khóa tài khoản", "IsSplitPayment = true, ParticipantIds = [bạn bị khóa]", "400", "Một hoặc nhiều người chơi được mời góp tiền không tồn tại hoặc tài khoản đang bị khóa")]
    public async Task CreateBookingAsync_13() { var (_, _, c, _) = await Venue(); var h = await User(balance: 500_000); var bad = await User(active: false); var sl = await Slot(c, Hour(30)); Is(await S.CreateBookingAsync(h.Id, new() { CourtSlotId = sl.Id, IsSplitPayment = true, ParticipantIds = new() { bad.Id } }), 400, "bị khóa"); }

    [Fact, UT("CreateBookingAsync", 'A', "", "request = null", "400", "Dữ liệu đặt sân không hợp lệ")]
    public async Task CreateBookingAsync_14() { var p = await User(); Is(await S.CreateBookingAsync(p.Id, null!), 400); }

    // ---------------- JoinBookingAsync
    [Fact, UT("JoinBookingAsync", 'N', "Đơn chia tiền host + 1 bạn, bạn chưa góp", "Bạn góp phần của mình", "200; đơn PAID; ca Booked", "Góp tiền thành công. Mọi người đã góp đủ, đơn đặt sân đã được xác nhận")]
    public async Task JoinBookingAsync_01()
    {
        var (_, fr, sl, b) = await Split();
        Is(await S.JoinBookingAsync(fr.Id, b), 200, "đã góp đủ");
        Assert.Equal(BookingStatus.PAID, await StatusOf(b)); Assert.Equal(CourtSlotStatus.Booked, await SlotStatus(sl.Id));
        Assert.Equal(new[] { 450_000m, 50_000m }, await WalletOf(fr.Id));
    }

    [Fact, UT("JoinBookingAsync", 'A', "Bạn đã góp rồi", "Góp lần 2", "400", "Đơn đặt sân đã được xác nhận, không cần góp thêm")]
    public async Task JoinBookingAsync_02() { var (_, fr, _, b) = await Split(); await S.JoinBookingAsync(fr.Id, b); Is(await S.JoinBookingAsync(fr.Id, b), 400, "đã được xác nhận"); }

    [Fact, UT("JoinBookingAsync", 'A', "Người không được mời", "Góp tiền", "400", "Không tìm thấy yêu cầu góp tiền hoặc bạn đã trả rồi")]
    public async Task JoinBookingAsync_03() { var (_, _, _, b) = await Split(); var x = await User(balance: 500_000); Is(await S.JoinBookingAsync(x.Id, b), 400, "Không tìm thấy yêu cầu"); }

    [Fact, UT("JoinBookingAsync", 'A', "Đơn chia tiền đã quá hạn góp", "Bạn góp tiền", "400", "Đã quá hạn góp tiền, đơn sẽ tự hủy")]
    public async Task JoinBookingAsync_04()
    {
        var (_, fr, _, b) = await Split();
        await using (var db = Db()) { var e = await db.Bookings.FindAsync(b); e!.PaymentDeadline = Now.AddMinutes(-1); await db.SaveChangesAsync(); }
        Is(await S.JoinBookingAsync(fr.Id, b), 400, "quá hạn");
    }

    [Fact, UT("JoinBookingAsync", 'A', "", "bookingId không tồn tại", "404", "Không tìm thấy đơn đặt sân")]
    public async Task JoinBookingAsync_05() { var u = await User(); Is(await S.JoinBookingAsync(u.Id, Guid.NewGuid()), 404); }

    [Fact, UT("JoinBookingAsync", 'A', "Đơn đã bị hủy", "Bạn góp tiền", "400", "Đơn đặt sân này đã bị hủy, không thể góp tiền")]
    public async Task JoinBookingAsync_06() { var (h, fr, _, b) = await Split(); Is(await S.CancelBookingAsync(b, h.Id, null), 200); Is(await S.JoinBookingAsync(fr.Id, b), 400, "đã bị hủy"); }

    [Fact, UT("JoinBookingAsync", 'B', "Bạn được mời có ví 0đ", "Góp tiền", "400", "Số dư không đủ")]
    public async Task JoinBookingAsync_07()
    {
        var (_, _, c, _) = await Venue(); var h = await User(balance: 500_000); var fr = await User(balance: 0); var sl = await Slot(c, Hour(48));
        Is(await S.CreateBookingAsync(h.Id, new() { CourtSlotId = sl.Id, IsSplitPayment = true, ParticipantIds = new() { fr.Id } }), 201);
        Is(await S.JoinBookingAsync(fr.Id, await BookingOf(sl.Id)), 400, "Số dư");
    }

    // ---------------- PayRemainingAsync
    [Fact, UT("PayRemainingAsync", 'N', "Đơn chia tiền, bạn chưa góp", "Host trả nốt phần còn lại", "200; đơn PAID", "Đã trả thêm 50,000 Điểm, đơn đặt sân đã được xác nhận")]
    public async Task PayRemainingAsync_01() { var (h, _, _, b) = await Split(); Is(await S.PayRemainingAsync(h.Id, b), 200, "đã được xác nhận"); Assert.Equal(BookingStatus.PAID, await StatusOf(b)); }

    [Fact, UT("PayRemainingAsync", 'A', "Đơn chia tiền", "Người gọi không phải host", "403", "Chỉ người tạo đơn mới được trả thay")]
    public async Task PayRemainingAsync_02() { var (_, fr, _, b) = await Split(); Is(await S.PayRemainingAsync(fr.Id, b), 403); }

    [Fact, UT("PayRemainingAsync", 'A', "Đơn đã PAID", "Host trả thêm", "400", "Đơn không ở trạng thái chờ góp tiền")]
    public async Task PayRemainingAsync_03() { var (_, p, _, b) = await Paid(); Is(await S.PayRemainingAsync(p.Id, b), 400, "chờ góp tiền"); }

    [Fact, UT("PayRemainingAsync", 'A', "", "bookingId không tồn tại", "404", "Không tìm thấy đơn đặt sân")]
    public async Task PayRemainingAsync_04() { var u = await User(); Is(await S.PayRemainingAsync(u.Id, Guid.NewGuid()), 404); }

    // ---------------- ExpireUnpaidSplitBookingsAsync
    [Fact, UT("ExpireUnpaidSplitBookingsAsync", 'N', "Đơn chia tiền quá hạn góp, host đã trả 50.000đ", "now", "Đơn CANCELLED, ca về Available, hoàn 50.000đ cho host")]
    public async Task ExpireUnpaidSplitBookingsAsync_01()
    {
        var (h, _, sl, b) = await Split();
        await using (var db = Db()) { var e = await db.Bookings.FindAsync(b); e!.PaymentDeadline = Now.AddMinutes(-1); await db.SaveChangesAsync(); }
        Assert.True(await S.ExpireUnpaidSplitBookingsAsync(Now) >= 1);
        Assert.Equal(BookingStatus.CANCELLED, await StatusOf(b)); Assert.Equal(CourtSlotStatus.Available, await SlotStatus(sl.Id));
        Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(h.Id));
    }

    [Fact, UT("ExpireUnpaidSplitBookingsAsync", 'B', "Đơn chia tiền còn hạn góp", "now", "Đơn vẫn PENDING")]
    public async Task ExpireUnpaidSplitBookingsAsync_02() { var (_, _, _, b) = await Split(); await S.ExpireUnpaidSplitBookingsAsync(Now); Assert.Equal(BookingStatus.PENDING, await StatusOf(b)); }

    [Fact, UT("ExpireUnpaidSplitBookingsAsync", 'N', "Đơn chia tiền quá hạn góp", "now", "Báo statusChanged Booking CANCELLED (SignalR)")]
    public async Task ExpireUnpaidSplitBookingsAsync_03()
    {
        var (_, _, _, b) = await Split();
        await using (var db = Db()) { var e = await db.Bookings.FindAsync(b); e!.PaymentDeadline = Now.AddMinutes(-1); await db.SaveChangesAsync(); }
        await S.ExpireUnpaidSplitBookingsAsync(Now);
        Assert.Contains(Fx.Fakes.Status.Changes, c => c.Type == "Booking" && c.Id == b && c.Status == "CANCELLED");
    }

    // ---------------- AddParticipantsAsync
    [Fact, UT("AddParticipantsAsync", 'N', "Đơn chia tiền host + 1 bạn, chưa ai góp", "Mời thêm 1 bạn", "200; chia lại tiền (mỗi người góp ít hơn), hoàn phần dư cho host", "Đã thêm 1 người bạn vào đơn và cập nhật mức chia tiền")]
    public async Task AddParticipantsAsync_01() { var (h, _, _, b) = await Split(); var x = await User(balance: 100_000); Is(await S.AddParticipantsAsync(h.Id, b, new() { ParticipantIds = new() { x.Id } }), 200, "Đã thêm 1"); }

    [Fact, UT("AddParticipantsAsync", 'A', "", "ParticipantIds rỗng", "400", "Vui lòng chọn ít nhất 1 người bạn để mời vào đơn đặt sân")]
    public async Task AddParticipantsAsync_02() { var (h, _, _, b) = await Split(); Is(await S.AddParticipantsAsync(h.Id, b, new()), 400, "ít nhất 1"); }

    [Fact, UT("AddParticipantsAsync", 'A', "Đơn chia tiền", "Người gọi không phải host", "403", "Chỉ người tạo đơn (Host) mới có quyền mời thêm bạn bè")]
    public async Task AddParticipantsAsync_03() { var (_, fr, _, b) = await Split(); var x = await User(); Is(await S.AddParticipantsAsync(fr.Id, b, new() { ParticipantIds = new() { x.Id } }), 403); }

    [Fact, UT("AddParticipantsAsync", 'A', "Bạn cũ đã góp tiền", "Mời thêm 1 người", "400", "Đơn đặt sân đã được xác nhận / Không thể chia lại tiền vì đã có thành viên góp tiền")]
    public async Task AddParticipantsAsync_04() { var (h, fr, _, b) = await Split(); await S.JoinBookingAsync(fr.Id, b); var x = await User(); Is(await S.AddParticipantsAsync(h.Id, b, new() { ParticipantIds = new() { x.Id } }), 400); }

    [Fact, UT("AddParticipantsAsync", 'A', "Đơn chia tiền", "Mời lại người đã có trong đơn", "400", "Tất cả người chơi được chọn đều đã có trong danh sách tham gia")]
    public async Task AddParticipantsAsync_05() { var (h, fr, _, b) = await Split(); Is(await S.AddParticipantsAsync(h.Id, b, new() { ParticipantIds = new() { fr.Id } }), 400, "đều đã có"); }

    [Fact, UT("AddParticipantsAsync", 'A', "Đơn thanh toán thường (PAID)", "Mời 1 người", "400", "Chỉ mời thêm người góp tiền khi đơn chia tiền đang chờ góp")]
    public async Task AddParticipantsAsync_06() { var (_, p, _, b) = await Paid(); var x = await User(); Is(await S.AddParticipantsAsync(p.Id, b, new() { ParticipantIds = new() { x.Id } }), 400, "đang chờ góp"); }

    // ---------------- GetDynamicQrTicketAsync
    [Fact, UT("GetDynamicQrTicketAsync", 'N', "Đơn PAID của người chơi", "bookingId", "200 + mã QR động có chữ ký", "Success")]
    public async Task GetDynamicQrTicketAsync_01() { var (_, p, _, b) = await Paid(); var r = await S.GetDynamicQrTicketAsync(p.Id, b); Is(r, 200); Assert.False(string.IsNullOrEmpty(r.Data)); }

    [Fact, UT("GetDynamicQrTicketAsync", 'A', "Đơn chia tiền chưa góp đủ", "bookingId", "400", "Đơn chia tiền chưa góp đủ, vé QR sẽ có khi mọi người trả đủ")]
    public async Task GetDynamicQrTicketAsync_02() { var (h, _, _, b) = await Split(); Is(await S.GetDynamicQrTicketAsync(h.Id, b), 400, "chưa góp đủ"); }

    [Fact, UT("GetDynamicQrTicketAsync", 'A', "Đơn đã hủy", "bookingId", "400", "Đơn đặt sân đã bị hủy, không thể lấy vé QR")]
    public async Task GetDynamicQrTicketAsync_03() { var (_, p, _, b) = await Paid(); await S.CancelBookingAsync(b, p.Id, null); Is(await S.GetDynamicQrTicketAsync(p.Id, b), 400, "đã bị hủy"); }

    [Fact, UT("GetDynamicQrTicketAsync", 'A', "Người không tham gia đơn", "bookingId", "403", "Bạn không có tên trong danh sách tham gia đơn đặt sân này")]
    public async Task GetDynamicQrTicketAsync_04() { var (_, _, _, b) = await Paid(); var x = await User(); Is(await S.GetDynamicQrTicketAsync(x.Id, b), 403); }

    [Fact, UT("GetDynamicQrTicketAsync", 'A', "", "bookingId không tồn tại", "404", "Không tìm thấy đơn đặt sân")]
    public async Task GetDynamicQrTicketAsync_05() { var x = await User(); Is(await S.GetDynamicQrTicketAsync(x.Id, Guid.NewGuid()), 404); }

    // ---------------- CancelBookingAsync
    [Fact, UT("CancelBookingAsync", 'N', "Đơn PAID, còn 8 ngày tới giờ chơi", "Host hủy", "200; hoàn 100% về ví; ca về Available", "Hủy đơn thành công. Hoàn tiền 100%: 100,000 Điểm.")]
    public async Task CancelBookingAsync_01()
    {
        var (_, p, sl, b) = await Paid(24 * 8);
        Is(await S.CancelBookingAsync(b, p.Id, new() { Reason = "Bận việc" }), 200, "Hoàn tiền 100%");
        Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(p.Id)); Assert.Equal(CourtSlotStatus.Available, await SlotStatus(sl.Id));
    }

    [Fact, UT("CancelBookingAsync", 'B', "Đơn PAID, còn 23 giờ tới giờ chơi", "Host hủy", "200; không hoàn tiền (phí phạt 100%)", "Hủy đơn thành công (dưới 48h trước giờ chơi nên không được hoàn tiền).")]
    public async Task CancelBookingAsync_02() { var (_, p, _, b) = await Paid(23); Is(await S.CancelBookingAsync(b, p.Id, null), 200, "không được hoàn tiền"); Assert.Equal(400_000m, (await WalletOf(p.Id))[0]); }

    [Fact, UT("CancelBookingAsync", 'A', "Đơn PAID", "Người gọi không phải host", "403", "Chỉ người tạo đơn (Host) mới có quyền hủy đặt sân")]
    public async Task CancelBookingAsync_03() { var (_, _, _, b) = await Paid(); var x = await User(); Is(await S.CancelBookingAsync(b, x.Id, null), 403); }

    [Fact, UT("CancelBookingAsync", 'A', "Đơn đã hủy", "Host hủy lần 2", "400", "Đơn đặt sân này đã được hủy trước đó")]
    public async Task CancelBookingAsync_04() { var (_, p, _, b) = await Paid(); await S.CancelBookingAsync(b, p.Id, null); Is(await S.CancelBookingAsync(b, p.Id, null), 400, "đã được hủy"); }

    [Fact, UT("CancelBookingAsync", 'A', "Đơn đã check-in", "Host hủy", "400", "Đơn đặt sân đã check-in, không thể hủy")]
    public async Task CancelBookingAsync_05()
    {
        var (_, p, _, b) = await Paid();
        await using (var db = Db()) { var e = await db.Bookings.FindAsync(b); e!.Status = BookingStatus.CHECKED_IN; await db.SaveChangesAsync(); }
        Is(await S.CancelBookingAsync(b, p.Id, null), 400, "check-in");
    }

    [Fact, UT("CancelBookingAsync", 'A', "", "bookingId không tồn tại", "404", "Không tìm thấy đơn đặt sân")]
    public async Task CancelBookingAsync_06() { var x = await User(); Is(await S.CancelBookingAsync(Guid.NewGuid(), x.Id, null), 404); }

    [Fact, UT("CancelBookingAsync", 'N', "Đơn chia tiền đang chờ góp", "Host hủy", "200; hoàn tiền phần đã góp, ca về Available", "Hủy đơn thành công")]
    public async Task CancelBookingAsync_07() { var (h, _, sl, b) = await Split(); Is(await S.CancelBookingAsync(b, h.Id, null), 200); Assert.Equal(CourtSlotStatus.Available, await SlotStatus(sl.Id)); }

    static object? P(object? data, string name) => data!.GetType().GetProperty(name)!.GetValue(data);

    /// <summary>Người chơi đặt n đơn lẻ cùng sân, mỗi đơn bắt đầu sau 'hours' giờ (cách nhau 1 giờ)</summary>
    async Task<(Account owner, Account player, Court court, List<Guid> bookings)> PaidMany(int n, double hours, decimal balance = 1_000_000)
    {
        var (o, _, c, _) = await Venue(); var p = await User(balance: balance); var ids = new List<Guid>();
        for (int i = 0; i < n; i++)
        {
            var sl = await Slot(c, At(hours + i * 2));
            Is(await S.CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id }), 201);
            ids.Add(await BookingOf(sl.Id));
        }
        return (o, p, c, ids);
    }

    [Fact, UT("CancelBookingAsync", 'N', "Đơn PAID 100.000đ, còn 5 ngày tới giờ chơi", "Host hủy", "200; hoàn 80% (80.000đ); chủ sân nhận 20.000đ trừ phí 5% giá gốc (15.000đ)", "Hủy đơn thành công. Hoàn tiền 80%: 80,000 Điểm. Phí hủy: 20,000 Điểm.")]
    public async Task CancelBookingAsync_tier80_splitRetained()
    {
        var (o, p, _, b) = await Paid(24 * 5);
        Is(await S.CancelBookingAsync(b, p.Id, null), 200, "Hoàn tiền 80%");
        Assert.Equal(new[] { 480_000m, 0m }, await WalletOf(p.Id));
        Assert.Equal(15_000m, (await WalletOf(o.Id))[0]);
        await using var db = Db(); var e = (await db.Bookings.FindAsync(b))!;
        Assert.Equal(5_000m, e.PlatformFee);
        Assert.Equal(e.PaidAmount, e.RefundedAmount + e.OwnerEarning + e.PlatformFee);
        Assert.Equal(BookingCancelPolicy.TierRefund80, (await db.BookingCancellations.FirstAsync(c => c.BookingId == b)).PolicyTier);
    }

    [Fact, UT("CancelBookingAsync", 'N', "Đơn PAID 100.000đ, còn 60 giờ tới giờ chơi", "Host hủy", "200; hoàn 50% (50.000đ)", "Hủy đơn thành công. Hoàn tiền 50%: 50,000 Điểm.")]
    public async Task CancelBookingAsync_tier50()
    {
        var (_, p, _, b) = await Paid(60);
        Is(await S.CancelBookingAsync(b, p.Id, null), 200, "Hoàn tiền 50%");
        Assert.Equal(new[] { 450_000m, 0m }, await WalletOf(p.Id));
    }

    [Fact, UT("GetCancelPreviewAsync", 'N', "Đơn PAID 100.000đ, còn 5 ngày", "Host xem trước", "200; canCancel, 80%, hoàn 80.000đ, giữ 20.000đ", "Success")]
    public async Task GetCancelPreviewAsync_01()
    {
        var (_, p, _, b) = await Paid(24 * 5);
        var r = await S.GetCancelPreviewAsync(b, p.Id); Is(r, 200);
        Assert.Equal(true, P(r.Data, "canCancel")); Assert.Equal(80m, P(r.Data, "refundPercent"));
        Assert.Equal(80_000m, P(r.Data, "refundAmount")); Assert.Equal(20_000m, P(r.Data, "retainedAmount"));
        Assert.Equal(BookingCancelPolicy.TierRefund80, P(r.Data, "policyTier")); Assert.Equal(0, P(r.Data, "cancelCount30d"));
    }

    [Fact, UT("GetCancelPreviewAsync", 'A', "Đơn PAID", "Người gọi không phải host", "403", "Chỉ người tạo đơn (Host) mới có quyền hủy đặt sân")]
    public async Task GetCancelPreviewAsync_02() { var (_, _, _, b) = await Paid(); var x = await User(); Is(await S.GetCancelPreviewAsync(b, x.Id), 403); }

    [Fact, UT("CancelBookingAsync", 'B', "3 đơn PAID còn 60 giờ", "Hủy cả 3 đơn (dưới 7 ngày)", "Lần 3: cấm đặt sân 7 ngày, trừ 15 điểm Fair Play; đặt mới trả 403", "Bạn đã hủy đơn quá nhiều lần nên bị tạm khóa quyền đặt sân")]
    public async Task CancelBookingAsync_autoBan_3late()
    {
        var (_, p, c, ids) = await PaidMany(3, 60);
        Is(await S.CancelBookingAsync(ids[0], p.Id, null), 200); Is(await S.CancelBookingAsync(ids[1], p.Id, null), 200);
        await using (var db = Db()) Assert.Null((await db.Accounts.FindAsync(p.Id))!.BookingBannedUntil);
        Is(await S.CancelBookingAsync(ids[2], p.Id, null), 200, "tạm khóa quyền đặt sân");
        await using (var db = Db())
        {
            var a = (await db.Accounts.FindAsync(p.Id))!;
            Assert.True(a.BookingBannedUntil > Now.AddDays(6)); Assert.Equal(85m, a.FairPlayScore);
            Assert.False(await db.SystemReports.AnyAsync(r => r.TargetUserId == p.Id));
        }
        var sl = await Slot(c, At(24 * 10));
        Is(await S.CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id }), 403, "tạm khóa");
    }

    [Fact, UT("CancelBookingAsync", 'B', "5 đơn PAID còn trên 7 ngày", "Hủy cả 5 đơn (hoàn 100%)", "Lần 5: cấm đặt sân 7 ngày", "Bạn đã hủy đơn quá nhiều lần nên bị tạm khóa quyền đặt sân")]
    public async Task CancelBookingAsync_autoBan_5any()
    {
        var (_, p, _, ids) = await PaidMany(5, 24 * 8);
        for (int i = 0; i < 4; i++) Is(await S.CancelBookingAsync(ids[i], p.Id, null), 200, "Hoàn tiền 100%");
        Is(await S.CancelBookingAsync(ids[4], p.Id, null), 200, "tạm khóa quyền đặt sân");
        await using var db = Db(); Assert.NotNull((await db.Accounts.FindAsync(p.Id))!.BookingBannedUntil);
    }

    [Fact, UT("CancelBookingAsync", 'B', "Đã bị cấm đặt sân lần 1 cách đây 8 ngày (đã hết hạn), 3 đơn PAID còn 60 giờ", "Hủy cả 3 đơn", "Bị cấm lần 2 trong 90 ngày: tạo ticket cho Admin xem xét khóa tài khoản", "Tái phạm hủy đặt sân liên tục")]
    public async Task CancelBookingAsync_autoBan_repeatCreatesTicket()
    {
        var (_, p, _, ids) = await PaidMany(3, 60);
        await using (var db = Db()) { var a = (await db.Accounts.FindAsync(p.Id))!; a.BookingBannedUntil = Now.AddDays(-1); await db.SaveChangesAsync(); }
        foreach (var id in ids) Is(await S.CancelBookingAsync(id, p.Id, null), 200);
        await using (var db = Db())
            Assert.True(await db.SystemReports.AnyAsync(r => r.TargetUserId == p.Id && r.Reason == "Tái phạm hủy đặt sân liên tục" && r.Status == ReportStatus.PENDING));
    }

    // ---------------- GetCancellationReasons
    [Fact, UT("GetCancellationReasons", 'N', "", "", "200 + danh sách lý do hủy (mã + nội dung)", "Success")]
    public void GetCancellationReasons_01() { var r = S.GetCancellationReasons(); Assert.Equal(200, r.StatusCode); Assert.NotNull(r.Data); }

    // ---------------- GetOwnerCancellationReasons
    [Fact, UT("GetOwnerCancellationReasons", 'N', "", "", "200 + 8 lý do: 1-4 chính đáng, 5-8 không chính đáng, chỉ 8 (Khác) là tự nhập", "Success")]
    public void GetOwnerCancellationReasons_01()
    {
        var r = S.GetOwnerCancellationReasons(); Assert.Equal(200, r.StatusCode);
        var items = ((System.Collections.IEnumerable)r.Data!).Cast<object>().Select(x => x.ToString()!).ToList();
        Assert.Equal(8, items.Count);
        Assert.All(items.Take(4), x => Assert.Contains("isJustified = True", x));
        Assert.All(items.Skip(4), x => Assert.Contains("isJustified = False", x));
        Assert.Contains("label = Đóng cửa sớm", items[5]); Assert.Contains("label = Sân có người khác đá", items[6]);
        Assert.Single(items, x => x.Contains("isCustom = True")); Assert.Contains("id = 8,", items[7]);
    }

    // ---------------- GetMyBookingsAsync / GetUpcomingBookingsAsync / GetBookingDetailAsync
    [Fact, UT("GetMyBookingsAsync", 'N', "Người chơi có 1 đơn PAID", "status = null", "200 + 1 đơn", "Success")]
    public async Task GetMyBookingsAsync_01() { var (_, p, _, _) = await Paid(); var r = await S.GetMyBookingsAsync(p.Id, null); Is(r, 200); Assert.Single(r.Data!); }

    [Fact, UT("GetMyBookingsAsync", 'N', "Người chơi có 1 đơn PAID", "status = CANCELLED", "200 + rỗng", "Bạn chưa có đơn đặt sân nào")]
    public async Task GetMyBookingsAsync_02() { var (_, p, _, _) = await Paid(); var r = await S.GetMyBookingsAsync(p.Id, "CANCELLED"); Is(r, 200); Assert.Empty(r.Data!); }

    [Fact, UT("GetMyBookingsAsync", 'A', "", "status = \"DONE\"", "400", "Trạng thái không hợp lệ. Hỗ trợ: PENDING, PAID, CHECKED_IN, CANCELLED")]
    public async Task GetMyBookingsAsync_03() { var u = await User(); Is(await S.GetMyBookingsAsync(u.Id, "DONE"), 400); }

    [Fact, UT("GetUpcomingBookingsAsync", 'N', "Người chơi có 1 đơn sắp tới", "userId", "200 + 1 đơn", "Success")]
    public async Task GetUpcomingBookingsAsync_01() { var (_, p, _, _) = await Paid(); Assert.Single((await S.GetUpcomingBookingsAsync(p.Id)).Data!); }

    [Fact, UT("GetUpcomingBookingsAsync", 'B', "Người chơi không có đơn sắp tới", "userId", "200 + rỗng", "Bạn không có lịch đặt sân nào sắp tới")]
    public async Task GetUpcomingBookingsAsync_02() { var u = await User(); Is(await S.GetUpcomingBookingsAsync(u.Id), 200, "không có lịch"); }

    [Fact, UT("GetBookingDetailAsync", 'N', "Đơn của người chơi", "bookingId", "200 + chi tiết đơn, người tham gia")]
    public async Task GetBookingDetailAsync_01() { var (_, p, _, b) = await Paid(); Is(await S.GetBookingDetailAsync(p.Id, b), 200); }

    [Fact, UT("GetBookingDetailAsync", 'N', "Đơn chia tiền", "Bạn được mời xem chi tiết", "200")]
    public async Task GetBookingDetailAsync_02() { var (_, fr, _, b) = await Split(); Is(await S.GetBookingDetailAsync(fr.Id, b), 200); }

    [Fact, UT("GetBookingDetailAsync", 'A', "Đơn của người khác", "bookingId", "403", "Bạn không có quyền xem đơn đặt sân này")]
    public async Task GetBookingDetailAsync_03() { var (_, _, _, b) = await Paid(); var x = await User(); Is(await S.GetBookingDetailAsync(x.Id, b), 403); }

    [Fact, UT("GetBookingDetailAsync", 'A', "", "bookingId không tồn tại", "404", "Không tìm thấy đơn đặt sân")]
    public async Task GetBookingDetailAsync_04() { var x = await User(); Is(await S.GetBookingDetailAsync(x.Id, Guid.NewGuid()), 404); }

    // ---------------- GetOwnerBookingsAsync
    [Fact, UT("GetOwnerBookingsAsync", 'N', "Cơ sở của chủ sân có 1 đơn", "Không lọc", "200 + 1 đơn", "Success")]
    public async Task GetOwnerBookingsAsync_01() { var (o, _, _, _) = await Paid(); var r = await S.GetOwnerBookingsAsync(o.Id, new()); Is(r, 200); Assert.Equal(1, r.Data!.TotalCount); }

    [Fact, UT("GetOwnerBookingsAsync", 'A', "", "Status = \"X\"", "400", "Trạng thái lọc không hợp lệ (PENDING, PAID, CHECKED_IN, CANCELLED)")]
    public async Task GetOwnerBookingsAsync_02() { var o = await Owner(); Is(await S.GetOwnerBookingsAsync(o.Id, new() { Status = "X" }), 400); }

    [Fact, UT("GetOwnerBookingsAsync", 'A', "Cơ sở của chủ sân khác", "FacilityId khác", "403", "Bạn không có quyền xem đơn đặt sân của cơ sở này")]
    public async Task GetOwnerBookingsAsync_03() { var (_, f, _, _) = await Venue(); var o = await Owner(); Is(await S.GetOwnerBookingsAsync(o.Id, new() { FacilityId = f.Id }), 403); }

    [Fact, UT("GetOwnerBookingsAsync", 'A', "", "FacilityId không tồn tại", "404", "Không tìm thấy cơ sở thể thao")]
    public async Task GetOwnerBookingsAsync_04() { var o = await Owner(); Is(await S.GetOwnerBookingsAsync(o.Id, new() { FacilityId = Guid.NewGuid() }), 404); }

    [Fact, UT("GetOwnerBookingsAsync", 'B', "Chủ sân chưa có đơn", "Không lọc", "200 + rỗng", "Không tìm thấy đơn đặt sân nào phù hợp")]
    public async Task GetOwnerBookingsAsync_05() { var o = await Owner(); Is(await S.GetOwnerBookingsAsync(o.Id, new()), 200, "Không tìm thấy"); }

    // ---------------- CreateWalkInBookingAsync
    [Fact, UT("CreateWalkInBookingAsync", 'N', "Ca trống của cơ sở mình", "CustomerName, CustomerPhone", "201; đơn PAID trả tại quầy, không trừ ví", "Tạo đơn đặt sân vãng lai (Walk-in) thành công cho 1 ca sân!")]
    public async Task CreateWalkInBookingAsync_01() { var (o, _, c, _) = await Venue(); var sl = await Slot(c, Hour(5)); Is(await S.CreateWalkInBookingAsync(o.Id, new() { CourtSlotId = sl.Id, CustomerName = "Khách lẻ", CustomerPhone = "0911222333" }), 201); Assert.Equal(CourtSlotStatus.Booked, await SlotStatus(sl.Id)); }

    [Fact, UT("CreateWalkInBookingAsync", 'N', "Ca trống của cơ sở mình", "AutoCheckIn = true", "201; đơn CHECKED_IN, ghi CheckInLog", "Tạo đơn đặt sân vãng lai (Walk-in) thành công")]
    public async Task CreateWalkInBookingAsync_02() { var (o, _, c, _) = await Venue(); var sl = await Slot(c, At(0.3)); Is(await S.CreateWalkInBookingAsync(o.Id, new() { CourtSlotId = sl.Id, CustomerName = "Khách", AutoCheckIn = true }), 201); Assert.Equal(BookingStatus.CHECKED_IN, await StatusOf(await BookingOf(sl.Id))); }

    [Fact, UT("CreateWalkInBookingAsync", 'A', "Ca của cơ sở khác", "courtSlotId", "403", "Bạn chỉ có quyền tạo đơn đặt sân vãng lai (Walk-in) trên các sân thuộc cơ sở của mình")]
    public async Task CreateWalkInBookingAsync_03() { var (_, _, c, _) = await Venue(); var other = await Owner(); var sl = await Slot(c, Hour(5)); Is(await S.CreateWalkInBookingAsync(other.Id, new() { CourtSlotId = sl.Id }), 403); }

    [Fact, UT("CreateWalkInBookingAsync", 'A', "Ca đã được đặt", "courtSlotId", "400", "Ca sân (...) đã có người đặt hoặc đang bảo trì")]
    public async Task CreateWalkInBookingAsync_04() { var (o, _, c, _) = await Venue(); var sl = await Slot(c, Hour(5), status: CourtSlotStatus.Booked); Is(await S.CreateWalkInBookingAsync(o.Id, new() { CourtSlotId = sl.Id }), 400); }

    [Fact, UT("CreateWalkInBookingAsync", 'A', "", "courtSlotId không tồn tại", "404", "Không tìm thấy ca sân (...)")]
    public async Task CreateWalkInBookingAsync_05() { var o = await Owner(); Is(await S.CreateWalkInBookingAsync(o.Id, new() { CourtSlotId = Guid.NewGuid() }), 404); }

    [Fact, UT("CreateWalkInBookingAsync", 'A', "Ca trống", "CustomerAccountId không tồn tại", "404", "Không tìm thấy tài khoản khách hàng được chỉ định")]
    public async Task CreateWalkInBookingAsync_06() { var (o, _, c, _) = await Venue(); var sl = await Slot(c, Hour(5)); Is(await S.CreateWalkInBookingAsync(o.Id, new() { CourtSlotId = sl.Id, CustomerAccountId = Guid.NewGuid() }), 404); }

    [Fact, UT("CreateWalkInBookingAsync", 'A', "", "request = null", "400", "Dữ liệu đặt sân vãng lai không hợp lệ")]
    public async Task CreateWalkInBookingAsync_07() { var o = await Owner(); Is(await S.CreateWalkInBookingAsync(o.Id, null!), 400); }

    // ---------------- RemindUnpaidSplitBookingsAsync
    async Task SetDeadline(Guid bookingId, DateTimeOffset deadline) { await using var db = Db(); (await db.Bookings.FindAsync(bookingId))!.PaymentDeadline = deadline; await db.SaveChangesAsync(); }
    // Các test trong lớp dùng chung DB nên job có thể nhắc cả đơn của test khác: kiểm tra theo đơn của chính test
    async Task<int> SplitReminders(Guid hostId, Guid bookingId) { await using var db = Db(); return await db.NotificationLogs.CountAsync(x => x.UserId == hostId && x.ReferenceId == bookingId && x.Title == "Đơn chia tiền sắp bị hủy"); }

    [Fact, UT("RemindUnpaidSplitBookingsAsync", 'N', "Đơn chia tiền còn 10 phút tới hạn, 1 bạn chưa góp 50.000đ", "Chạy job", "Host nhận thông báo nhắc trả bù, đơn được đánh dấu đã nhắc")]
    public async Task RemindUnpaidSplitBookingsAsync_01()
    {
        var (h, _, _, b) = await Split(); var now = DateTimeOffset.UtcNow; await SetDeadline(b, now.AddMinutes(10));
        Assert.True(await S.RemindUnpaidSplitBookingsAsync(now) >= 1);
        await using var db = Db();
        var n = await db.NotificationLogs.SingleAsync(x => x.UserId == h.Id && x.ReferenceId == b && x.Title == "Đơn chia tiền sắp bị hủy");
        Assert.StartsWith("Còn 1 người chưa góp tiền. Bạn hãy bấm vào đây để trả bù khoản thiếu (50", n.Body);
        Assert.EndsWith(" Điểm), nếu không sân sẽ bị hủy sau 10p.", n.Body);
        Assert.NotNull((await db.Bookings.FindAsync(b))!.SplitReminderSentAt);
    }

    [Fact, UT("RemindUnpaidSplitBookingsAsync", 'B', "Đơn đã được nhắc", "Chạy job lần 2", "Không nhắc trùng (host chỉ có 1 thông báo nhắc)")]
    public async Task RemindUnpaidSplitBookingsAsync_02()
    {
        var (h, _, _, b) = await Split(); var now = DateTimeOffset.UtcNow; await SetDeadline(b, now.AddMinutes(10));
        await S.RemindUnpaidSplitBookingsAsync(now);
        await S.RemindUnpaidSplitBookingsAsync(now.AddMinutes(1));
        Assert.Equal(1, await SplitReminders(h.Id, b));
    }

    [Fact, UT("RemindUnpaidSplitBookingsAsync", 'B', "Đơn chia tiền còn 25 phút tới hạn", "Chạy job", "Chưa nhắc (chưa tới mốc 15 phút)")]
    public async Task RemindUnpaidSplitBookingsAsync_03()
    {
        var (h, _, _, b) = await Split(); var now = DateTimeOffset.UtcNow; await SetDeadline(b, now.AddMinutes(25));
        await S.RemindUnpaidSplitBookingsAsync(now);
        Assert.Equal(0, await SplitReminders(h.Id, b));
    }

    [Fact, UT("RemindUnpaidSplitBookingsAsync", 'N', "Bạn đã góp đủ, đơn PAID", "Chạy job khi còn 10 phút", "Không nhắc")]
    public async Task RemindUnpaidSplitBookingsAsync_04()
    {
        var (h, fr, _, b) = await Split(); Is(await S.JoinBookingAsync(fr.Id, b), 200);
        await S.RemindUnpaidSplitBookingsAsync(DateTimeOffset.UtcNow.AddMinutes(20));
        Assert.Equal(0, await SplitReminders(h.Id, b));
    }

    // ---------------- OwnerCancelBookingAsync
    [Fact, UT("OwnerCancelBookingAsync", 'N', "Đơn PAID tại cơ sở mình", "Reason = \"Sân hỏng\"", "200; hoàn 100% cho người chơi", "Đã hủy đơn ... hoàn tiền 100%")]
    public async Task OwnerCancelBookingAsync_01() { var (o, p, _, b) = await Paid(); Is(await S.OwnerCancelBookingAsync(o.Id, b, new() { CancelReasonId = 1, Reason = "Sân hỏng" }), 200); Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(p.Id)); }

    [Fact, UT("OwnerCancelBookingAsync", 'N', "Đơn PAID tại cơ sở mình", "LockSlotAfterCancel = true", "200; ca chuyển Maintenance", "Đã hủy đơn")]
    public async Task OwnerCancelBookingAsync_02() { var (o, _, sl, b) = await Paid(); Is(await S.OwnerCancelBookingAsync(o.Id, b, new() { CancelReasonId = 3, Reason = "Bảo trì", LockSlotAfterCancel = true }), 200); Assert.Equal(CourtSlotStatus.Maintenance, await SlotStatus(sl.Id)); }

    [Fact, UT("OwnerCancelBookingAsync", 'A', "Đơn của cơ sở khác", "bookingId", "403", "Bạn không có quyền hủy đơn đặt sân của cơ sở khác")]
    public async Task OwnerCancelBookingAsync_03() { var (_, _, _, b) = await Paid(); var other = await Owner(); Is(await S.OwnerCancelBookingAsync(other.Id, b, null), 403); }

    [Fact, UT("OwnerCancelBookingAsync", 'A', "Đơn đã hủy", "bookingId", "400", "Đơn đặt sân này đã được hủy trước đó")]
    public async Task OwnerCancelBookingAsync_04() { var (o, _, _, b) = await Paid(); await S.OwnerCancelBookingAsync(o.Id, b, new() { CancelReasonId = 1 }); Is(await S.OwnerCancelBookingAsync(o.Id, b, null), 400, "đã được hủy"); }

    [Fact, UT("OwnerCancelBookingAsync", 'A', "", "bookingId không tồn tại", "404", "Không tìm thấy đơn đặt sân")]
    public async Task OwnerCancelBookingAsync_05() { var o = await Owner(); Is(await S.OwnerCancelBookingAsync(o.Id, Guid.NewGuid(), null), 404); }

    [Fact, UT("OwnerCancelBookingAsync", 'N', "Đơn PAID tại cơ sở mình", "Chủ sân hủy", "200; chủ sân +1 lần hủy; khách nhận 1 mã giảm 10% ACTIVE hạn 30 ngày và thông báo đền bù", "Hệ thống đã cấp mã giảm 10% cho 1 khách để đền bù.")]
    public async Task OwnerCancelBookingAsync_voucher()
    {
        var (o, p, _, b) = await Paid();
        Is(await S.OwnerCancelBookingAsync(o.Id, b, new() { CancelReasonId = 1, Reason = "Sân hỏng" }), 200, "mã giảm 10%");
        await using var db = Db();
        Assert.Equal(1, (await db.Accounts.FindAsync(o.Id))!.OwnerCancelCount);
        var v = await db.Vouchers.SingleAsync(x => x.UserId == p.Id);
        Assert.Equal(10, v.DiscountPercent); Assert.Equal(VoucherStatuses.Active, v.Status); Assert.Equal(b, v.SourceBookingId);
        Assert.InRange(v.ExpiredDate, DateTimeOffset.UtcNow.AddDays(29), DateTimeOffset.UtcNow.AddDays(31));
        Assert.True(await db.NotificationLogs.AnyAsync(n => n.UserId == p.Id && n.Body == "Chủ sân đã hủy ca. Hệ thống đền bù cho bạn mã giảm 10% trong ví"));
    }

    [Fact, UT("OwnerCancelBookingAsync", 'N', "Đơn chia tiền: host và 1 bạn đã góp đủ", "Chủ sân hủy", "200; mỗi người đã trả tiền nhận 1 mã giảm 10%")]
    public async Task OwnerCancelBookingAsync_splitVouchers()
    {
        var (h, fr, sl, b) = await Split();
        Is(await S.JoinBookingAsync(fr.Id, b), 200);
        Guid ownerId; await using (var db0 = Db()) ownerId = await db0.CourtSlots.Where(s => s.Id == sl.Id).Select(s => s.Court.Facility.OwnerId).FirstAsync();
        Is(await S.OwnerCancelBookingAsync(ownerId, b, new() { CancelReasonId = 2, Reason = "Mưa bão" }), 200);
        await using var db = Db();
        Assert.Equal(1, await db.Vouchers.CountAsync(x => x.UserId == h.Id && x.SourceBookingId == b));
        Assert.Equal(1, await db.Vouchers.CountAsync(x => x.UserId == fr.Id && x.SourceBookingId == b));
    }

    [Fact, UT("OwnerCancelBookingAsync", 'B', "Đơn khách vãng lai (trả tại quầy)", "Chủ sân hủy", "200; không cấp mã giảm giá, không tính lần hủy cho chủ sân")]
    public async Task OwnerCancelBookingAsync_walkInNoVoucher()
    {
        var (o, _, c, _) = await Venue(); var sl = await Slot(c, Hour(5));
        Is(await S.CreateWalkInBookingAsync(o.Id, new() { CourtSlotId = sl.Id, CustomerName = "Khách lẻ", CustomerPhone = "0911222333" }), 201);
        var b = await BookingOf(sl.Id);
        Is(await S.OwnerCancelBookingAsync(o.Id, b, new() { CancelReasonId = 1, Reason = "Sân hỏng" }), 200);
        await using var db = Db();
        Assert.Equal(0, (await db.Accounts.FindAsync(o.Id))!.OwnerCancelCount);
        Assert.False(await db.Vouchers.AnyAsync(x => x.SourceBookingId == b));
        Assert.Equal(0m, (await WalletOf(o.Id))[0]);
    }

    [Fact, UT("OwnerCancelBookingAsync", 'N', "Đơn PAID 100.000đ, còn 30 giờ trước giờ chơi; ví chủ sân 0đ", "Chủ sân hủy", "200; khách hoàn 100% + mã 10%; chủ sân bị trừ 20.000đ (20%) vào doanh thu hệ thống (ví âm), -10 Fair Play", "Bạn bị phạt 20.000đ (20% giá trị đơn, hủy dưới 48 giờ trước giờ chơi)")]
    public async Task OwnerCancelBookingAsync_lateFine()
    {
        var (o, p, _, b) = await Paid(30);
        Is(await S.OwnerCancelBookingAsync(o.Id, b, new() { CancelReasonId = 1, Reason = "Sân hỏng" }), 200, "20% giá trị đơn, hủy dưới 48 giờ");
        Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(p.Id));
        Assert.Equal(-20_000m, (await WalletOf(o.Id))[0]);
        await using var db = Db();
        Assert.Equal(90m, (await db.Accounts.FindAsync(o.Id))!.FairPlayScore);
        Assert.Equal(10, (await db.Vouchers.SingleAsync(x => x.UserId == p.Id)).DiscountPercent);
        Assert.True(await db.Transactions.AnyAsync(t => t.ReferenceId == b && t.Type == TransactionType.PAYOUT && t.Status == "OWNER_CANCEL_PENALTY" && t.Amount == 20_000));
    }

    [Fact, UT("OwnerCancelBookingAsync", 'B', "Đơn PAID 100.000đ, còn 72 giờ trước giờ chơi", "Chủ sân hủy", "200; chủ sân bị trừ 10.000đ (10%), không trừ Fair Play; khách vẫn nhận mã 10%", "Bạn bị phạt 10.000đ (10% giá trị đơn)")]
    public async Task OwnerCancelBookingAsync_earlyFine()
    {
        var (o, p, _, b) = await Paid(72);
        Is(await S.OwnerCancelBookingAsync(o.Id, b, new() { CancelReasonId = 3, Reason = "Bảo trì" }), 200, "(10% giá trị đơn)");
        Assert.Equal(-10_000m, (await WalletOf(o.Id))[0]);
        await using var db = Db();
        Assert.Equal(100m, (await db.Accounts.FindAsync(o.Id))!.FairPlayScore);
        Assert.True(await db.Vouchers.AnyAsync(x => x.UserId == p.Id && x.DiscountPercent == 10));
    }

    [Fact, UT("OwnerCancelBookingAsync", 'A', "Đơn PAID tại cơ sở mình", "Không truyền CancelReasonId / CancelReasonId = 99", "400; đơn vẫn PAID, khách chưa được hoàn", "Vui lòng chọn lý do hủy hợp lệ (CancelReasonId từ 1 đến 8).")]
    public async Task OwnerCancelBookingAsync_reasonRequired()
    {
        var (o, p, _, b) = await Paid();
        Is(await S.OwnerCancelBookingAsync(o.Id, b, new() { Reason = "Sân hỏng" }), 400, "CancelReasonId");
        Is(await S.OwnerCancelBookingAsync(o.Id, b, new() { CancelReasonId = 99 }), 400, "CancelReasonId");
        Assert.Equal(BookingStatus.PAID, await StatusOf(b));
        Assert.Equal(new[] { 400_000m, 100_000m }, await WalletOf(p.Id));
    }

    [Fact, UT("OwnerCancelBookingAsync", 'A', "Đơn PAID tại cơ sở mình", "CancelReasonId = 8 (Khác), Reason rỗng", "400", "Vui lòng nhập lý do hủy (Reason) khi chọn lý do Khác.")]
    public async Task OwnerCancelBookingAsync_customReasonNeedsText()
    {
        var (o, _, _, b) = await Paid();
        Is(await S.OwnerCancelBookingAsync(o.Id, b, new() { CancelReasonId = 8, Reason = "  " }), 400, "Reason");
        Assert.Equal(BookingStatus.PAID, await StatusOf(b));
    }

    [Fact, UT("OwnerCancelBookingAsync", 'N', "Đơn PAID 100.000đ, còn 30 giờ trước giờ chơi; ví chủ sân 0đ", "CancelReasonId = 6 (Đóng cửa sớm, không chính đáng)", "200; khách hoàn 100% + mã 10%; chủ sân bị trừ 20.000đ vào doanh thu hệ thống (ví âm -20.000), -20 Fair Play", "Bạn bị trừ 20 điểm uy tín (Fair Play) do lý do hủy không chính đáng.")]
    public async Task OwnerCancelBookingAsync_unjustifiedLate()
    {
        var (o, p, _, b) = await Paid(30);
        var r = await S.OwnerCancelBookingAsync(o.Id, b, new() { CancelReasonId = 6 });
        Is(r, 200, "Bạn bị trừ 20 điểm uy tín (Fair Play) do lý do hủy không chính đáng");
        Assert.Contains("isJustifiedReason = False", r.Data!.ToString());
        Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(p.Id));
        Assert.Equal(-20_000m, (await WalletOf(o.Id))[0]);
        await using var db = Db();
        Assert.Equal(80m, (await db.Accounts.FindAsync(o.Id))!.FairPlayScore);
        Assert.True(await db.Transactions.AnyAsync(t => t.ReferenceId == b && t.Type == TransactionType.PAYOUT && t.Status == "OWNER_CANCEL_PENALTY" && t.Amount == 20_000));
        var v = await db.Vouchers.SingleAsync(x => x.UserId == p.Id);
        Assert.Equal(10, v.DiscountPercent); Assert.Equal(VoucherStatuses.Active, v.Status); Assert.Equal(b, v.SourceBookingId);
        Assert.Equal("[Chủ sân hủy] Đóng cửa sớm", await db.BookingCancellations.Where(c => c.BookingId == b).Select(c => c.Reason).SingleAsync());
    }

    [Fact, UT("OwnerCancelBookingAsync", 'N', "Đơn PAID 100.000đ, còn 72 giờ trước giờ chơi", "CancelReasonId = 7 (Sân có người khác đá, không chính đáng)", "200; chủ sân bị trừ 10.000đ (10%), -10 Fair Play; khách nhận mã 10%", "Bạn bị trừ 10 điểm uy tín (Fair Play) do lý do hủy không chính đáng.")]
    public async Task OwnerCancelBookingAsync_unjustifiedEarly()
    {
        var (o, p, _, b) = await Paid(72);
        Is(await S.OwnerCancelBookingAsync(o.Id, b, new() { CancelReasonId = 7 }), 200, "Bạn bị trừ 10 điểm uy tín");
        Assert.Equal(-10_000m, (await WalletOf(o.Id))[0]);
        await using var db = Db();
        Assert.Equal(90m, (await db.Accounts.FindAsync(o.Id))!.FairPlayScore);
        Assert.True(await db.Vouchers.AnyAsync(x => x.UserId == p.Id && x.DiscountPercent == 10 && x.SourceBookingId == b));
    }

    [Fact, UT("OwnerCancelBookingAsync", 'N', "Đơn PAID 100.000đ, còn 30 giờ trước giờ chơi", "CancelReasonId = 8 (Khác), Reason = \"Chủ sân bận việc\"", "200; tính là không chính đáng: phạt 20.000đ, -20 Fair Play; lý do lưu là nội dung tự nhập")]
    public async Task OwnerCancelBookingAsync_customReasonUnjustified()
    {
        var (o, _, _, b) = await Paid(30);
        Is(await S.OwnerCancelBookingAsync(o.Id, b, new() { CancelReasonId = 8, Reason = "Chủ sân bận việc" }), 200, "không chính đáng");
        Assert.Equal(-20_000m, (await WalletOf(o.Id))[0]);
        await using var db = Db();
        Assert.Equal(80m, (await db.Accounts.FindAsync(o.Id))!.FairPlayScore);
        Assert.Equal("[Chủ sân hủy] Chủ sân bận việc", await db.BookingCancellations.Where(c => c.BookingId == b).Select(c => c.Reason).SingleAsync());
    }

    // ---------------- OwnerManualCheckInAsync
    [Fact, UT("OwnerManualCheckInAsync", 'N', "Đơn PAID, ca bắt đầu sau 30 phút (trong khung 1 giờ trước)", "CheckInAllParticipants = true", "200; đơn CHECKED_IN", "Đã điểm danh")]
    public async Task OwnerManualCheckInAsync_01() { var (o, _, _, b) = await Paid(0.5); Is(await S.OwnerManualCheckInAsync(o.Id, b, new()), 200); Assert.Equal(BookingStatus.CHECKED_IN, await StatusOf(b)); }

    [Fact, UT("OwnerManualCheckInAsync", 'A', "Đơn PAID, ca bắt đầu sau 5 giờ", "Điểm danh", "400", "Chưa đến giờ check-in (mở trước giờ chơi 1 tiếng)")]
    public async Task OwnerManualCheckInAsync_02() { var (o, _, _, b) = await Paid(5); Is(await S.OwnerManualCheckInAsync(o.Id, b, new()), 400); }

    [Fact, UT("OwnerManualCheckInAsync", 'A', "Đơn chia tiền chưa góp đủ", "Điểm danh", "400", "Đơn chia tiền chưa góp đủ, chưa thể check-in")]
    public async Task OwnerManualCheckInAsync_03()
    {
        var (o, _, c, _) = await Venue(); var h = await User(balance: 500_000); var fr = await User(balance: 500_000); var sl = await Slot(c, At(0.5));
        Is(await S.CreateBookingAsync(h.Id, new() { CourtSlotId = sl.Id, IsSplitPayment = true, ParticipantIds = new() { fr.Id } }), 201);
        Is(await S.OwnerManualCheckInAsync(o.Id, await BookingOf(sl.Id), new()), 400, "chưa góp đủ");
    }

    [Fact, UT("OwnerManualCheckInAsync", 'A', "Đơn của cơ sở khác", "Điểm danh", "403", "Bạn không có quyền điểm danh đơn đặt sân của cơ sở khác")]
    public async Task OwnerManualCheckInAsync_04() { var (_, _, _, b) = await Paid(0.5); var other = await Owner(); Is(await S.OwnerManualCheckInAsync(other.Id, b, new()), 403); }

    [Fact, UT("OwnerManualCheckInAsync", 'A', "Đơn PAID", "ParticipantUserId không thuộc đơn, CheckInAll = false", "404", "Người chơi này không nằm trong danh sách tham gia đơn đặt sân")]
    public async Task OwnerManualCheckInAsync_05() { var (o, _, _, b) = await Paid(0.5); Is(await S.OwnerManualCheckInAsync(o.Id, b, new() { ParticipantUserId = Guid.NewGuid(), CheckInAllParticipants = false }), 404); }

    [Fact, UT("OwnerManualCheckInAsync", 'A', "Đơn đã hủy", "Điểm danh", "400", "Đơn đặt sân đã bị hủy, không thể điểm danh")]
    public async Task OwnerManualCheckInAsync_06() { var (o, p, _, b) = await Paid(0.5); await S.OwnerCancelBookingAsync(o.Id, b, new() { CancelReasonId = 1 }); Is(await S.OwnerManualCheckInAsync(o.Id, b, new()), 400, "đã bị hủy"); }

    [Fact, UT("OwnerManualCheckInAsync", 'A', "", "bookingId không tồn tại", "404", "Không tìm thấy đơn đặt sân")]
    public async Task OwnerManualCheckInAsync_07() { var o = await Owner(); Is(await S.OwnerManualCheckInAsync(o.Id, Guid.NewGuid(), new()), 404); }

    // ---------------- GetAdminBookingsAsync / GetAdminBookingDetailAsync / GetAdminBookingStatisticsAsync / AdminCancelBookingAsync
    [Fact, UT("GetAdminBookingsAsync", 'N', "Hệ thống có đơn của người chơi X", "HostId = X", "200 + đơn của X", "Success")]
    public async Task GetAdminBookingsAsync_01() { var (_, p, _, _) = await Paid(); var r = await S.GetAdminBookingsAsync(new() { HostId = p.Id }); Is(r, 200); Assert.Equal(1, r.Data!.TotalCount); }

    [Fact, UT("GetAdminBookingsAsync", 'A', "", "Status = \"X\"", "400", "Trạng thái lọc không hợp lệ (PENDING, PAID, CHECKED_IN, CANCELLED)")]
    public async Task GetAdminBookingsAsync_02() => Is(await S.GetAdminBookingsAsync(new() { Status = "X" }), 400);

    [Fact, UT("GetAdminBookingsAsync", 'B', "Người chơi chưa có đơn", "HostId = người đó", "200 + rỗng", "Không tìm thấy đơn đặt sân nào trên hệ thống")]
    public async Task GetAdminBookingsAsync_03() { var u = await User(); Is(await S.GetAdminBookingsAsync(new() { HostId = u.Id }), 200, "Không tìm thấy"); }

    [Fact, UT("GetAdminBookingDetailAsync", 'N', "Đơn tồn tại", "bookingId", "200 + chi tiết đơn")]
    public async Task GetAdminBookingDetailAsync_01() { var (_, _, _, b) = await Paid(); Is(await S.GetAdminBookingDetailAsync(b), 200); }

    [Fact, UT("GetAdminBookingDetailAsync", 'A', "", "bookingId không tồn tại", "404", "Không tìm thấy đơn đặt sân")]
    public async Task GetAdminBookingDetailAsync_02() => Is(await S.GetAdminBookingDetailAsync(Guid.NewGuid()), 404);

    [Fact, UT("GetAdminBookingStatisticsAsync", 'N', "Cơ sở có 1 đơn PAID", "FacilityId", "200 + số đơn, doanh thu theo trạng thái", "Success")]
    public async Task GetAdminBookingStatisticsAsync_01() { var (o, _, _, _) = await Paid(); Is(await S.GetAdminBookingStatisticsAsync(new() { OwnerId = o.Id }), 200); }

    [Fact, UT("AdminCancelBookingAsync", 'N', "Đơn PAID", "RefundPercentage = 50", "200; hoàn 50% (50.000đ) cho người chơi", "Đã hủy đơn")]
    public async Task AdminCancelBookingAsync_01() { var a = await User("Admin"); var (_, p, _, b) = await Paid(); Is(await S.AdminCancelBookingAsync(a.Id, b, new() { Reason = "Tranh chấp", RefundPercentage = 50 }), 200); Assert.Equal(450_000m, (await WalletOf(p.Id))[0]); }

    [Fact, UT("AdminCancelBookingAsync", 'B', "Đơn PAID", "RefundPercentage = 101", "400", "Tỷ lệ hoàn tiền (RefundPercentage) phải nằm trong khoảng từ 0 đến 100")]
    public async Task AdminCancelBookingAsync_02() { var a = await User("Admin"); var (_, _, _, b) = await Paid(); Is(await S.AdminCancelBookingAsync(a.Id, b, new() { RefundPercentage = 101 }), 400); }

    [Fact, UT("AdminCancelBookingAsync", 'A', "Đơn đã hủy", "RefundPercentage = 100", "400", "Đơn đặt sân này đã được hủy trước đó")]
    public async Task AdminCancelBookingAsync_03() { var a = await User("Admin"); var (_, p, _, b) = await Paid(); await S.CancelBookingAsync(b, p.Id, null); Is(await S.AdminCancelBookingAsync(a.Id, b, new()), 400, "đã được hủy"); }

    [Fact, UT("AdminCancelBookingAsync", 'A', "", "bookingId không tồn tại", "404", "Không tìm thấy đơn đặt sân")]
    public async Task AdminCancelBookingAsync_04() { var a = await User("Admin"); Is(await S.AdminCancelBookingAsync(a.Id, Guid.NewGuid(), new()), 404); }

    [Fact, UT("AdminCancelBookingAsync", 'B', "Đơn PAID", "RefundPercentage = 0", "200; không hoàn tiền", "Đã hủy đơn")]
    public async Task AdminCancelBookingAsync_05() { var a = await User("Admin"); var (_, p, _, b) = await Paid(); Is(await S.AdminCancelBookingAsync(a.Id, b, new() { RefundPercentage = 0 }), 200); Assert.Equal(400_000m, (await WalletOf(p.Id))[0]); }
}
