using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Các case của đợt sửa luồng đặt sân (docs/booking-flow-review.md, B1 - B8)</summary>
public partial class BookingServiceTests
{
    async Task SetSlotTime(Guid slotId, DateTimeOffset start, int minutes = 60)
    {
        await using var db = Db(); var s = (await db.CourtSlots.FindAsync(slotId))!;
        s.StartTime = start.ToUniversalTime(); s.EndTime = s.StartTime.AddMinutes(minutes); await db.SaveChangesAsync();
    }

    // ---------------- B1: khóa đơn khi hủy
    [Fact, UT("CancelBookingAsync", 'B', "Đơn PAID 100.000đ, còn 8 ngày tới giờ chơi", "Host gửi 2 yêu cầu hủy cùng lúc",
        "1 yêu cầu 200, 1 yêu cầu 400; chỉ hoàn tiền 1 lần (ví 500.000đ)", "Đơn đặt sân này đã được hủy trước đó")]
    public async Task CancelBookingAsync_concurrent_refundOnce()
    {
        var (_, p, _, b) = await Paid(24 * 8);
        var results = await Task.WhenAll(S.CancelBookingAsync(b, p.Id, null), S.CancelBookingAsync(b, p.Id, null));
        Assert.Equal(new[] { 200, 400 }, results.Select(r => r.StatusCode).OrderBy(x => x).ToArray());
        Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(p.Id));
        await using var db = Db();
        Assert.Equal(1, await db.BookingCancellations.CountAsync(c => c.BookingId == b));
    }

    [Fact, UT("OwnerCancelBookingAsync", 'B', "Đơn PAID", "Chủ sân và Admin hủy cùng lúc", "Chỉ 1 lần hủy thành công; khách được hoàn đúng 100.000đ", "")]
    public async Task OwnerCancelBookingAsync_concurrentWithAdmin_refundOnce()
    {
        var (o, p, _, b) = await Paid(24 * 8); var a = await User("Admin");
        var results = await Task.WhenAll(
            S.OwnerCancelBookingAsync(o.Id, b, new() { CancelReasonId = 1 }),
            S.AdminCancelBookingAsync(a.Id, b, new() { RefundPercentage = 100 }));
        Assert.Single(results, r => r.StatusCode == 200);
        Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(p.Id));
    }

    // ---------------- B2: chủ sân không hủy đơn đã tới giờ chơi
    [Fact, UT("OwnerCancelBookingAsync", 'A', "Đơn PAID, ca đã bắt đầu 30 phút", "Chủ sân hủy", "400; không hoàn tiền, không phạt", "Ca sân đã bắt đầu, đã check-in hoặc đã kết thúc nên không thể hủy đơn.")]
    public async Task OwnerCancelBookingAsync_started_blocked()
    {
        var (o, p, sl, b) = await Paid(24 * 8);
        await SetSlotTime(sl.Id, Min(-30), 120);
        Is(await S.OwnerCancelBookingAsync(o.Id, b, new() { CancelReasonId = 1 }), 400, "đã bắt đầu");
        Assert.Equal(BookingStatus.PAID, await StatusOf(b));
        Assert.Equal(new[] { 400_000m, 100_000m }, await WalletOf(p.Id));
    }

    [Fact, UT("OwnerCancelBookingAsync", 'N', "Đơn walk-in, ca đang diễn ra", "Chủ sân hủy", "200; ca về Available", "Đã hủy đơn khách vãng lai tại quầy.")]
    public async Task OwnerCancelBookingAsync_walkInRunning_allowed()
    {
        var (o, _, c, _) = await Venue(); var sl = await Slot(c, Min(-10), 120);
        Is(await S.CreateWalkInBookingAsync(o.Id, new() { CourtSlotId = sl.Id, CustomerName = "Khách" }), 201);
        Is(await S.OwnerCancelBookingAsync(o.Id, await BookingOf(sl.Id), new() { CancelReasonId = 4 }), 200);
        Assert.Equal(CourtSlotStatus.Available, await SlotStatus(sl.Id));
    }

    // ---------------- B3: chia tiền chỉ cho 1 đơn
    [Fact, UT("CreateBookingAsync", 'A', "2 ca rời nhau cùng sân, có 1 bạn góp", "courtSlotIds = [ca1, ca2], participantIds = [bạn]", "400; không trừ tiền", "Chia tiền chỉ áp dụng cho 1 khung giờ liền nhau trên 1 sân con.")]
    public async Task CreateBookingAsync_splitMultipleBookings_rejected()
    {
        var (_, _, c, _) = await Venue(); var h = await User(balance: 500_000); var fr = await User(balance: 500_000);
        var s1 = await Slot(c, Hour(48)); var s2 = await Slot(c, Hour(51));
        Is(await S.CreateBookingAsync(h.Id, new() { CourtSlotIds = new() { s1.Id, s2.Id }, ParticipantIds = new() { fr.Id } }), 400, "Chia tiền chỉ áp dụng");
        Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(h.Id));
        Assert.Equal(CourtSlotStatus.Available, await SlotStatus(s1.Id));
    }

    [Fact, UT("CreateBookingAsync", 'N', "2 ca liền nhau cùng sân, có 1 bạn góp", "courtSlotIds = [ca1, ca2 liền sau], participantIds = [bạn]", "201; gộp thành 1 đơn chia tiền", "Đã giữ chỗ")]
    public async Task CreateBookingAsync_splitConsecutiveSlots_ok()
    {
        var (_, _, c, _) = await Venue(); var h = await User(balance: 500_000); var fr = await User(balance: 500_000);
        var s1 = await Slot(c, Hour(48)); var s2 = await Slot(c, Hour(49));
        var r = await S.CreateBookingAsync(h.Id, new() { CourtSlotIds = new() { s1.Id, s2.Id }, ParticipantIds = new() { fr.Id } });
        Is(r, 201, "Đã giữ chỗ");
        Assert.Equal(1, P(r.Data, "totalSlots"));
    }

    // ---------------- B4: người bị bỏ khỏi đơn
    [Fact, UT("GetMyBookingsAsync", 'B', "Đơn chia tiền, host đã trả thay phần của bạn (bạn bị bỏ khỏi đơn)", "Bạn xem my-bookings / chi tiết đơn",
        "my-bookings rỗng; chi tiết 403; host thấy 1 người tham gia", "Bạn không có quyền xem đơn đặt sân này")]
    public async Task GetMyBookingsAsync_removedParticipant_hidden()
    {
        var (h, fr, _, b) = await Split();
        Is(await S.PayRemainingAsync(h.Id, b), 200);
        Assert.Empty((await S.GetMyBookingsAsync(fr.Id, null)).Data!);
        Assert.Empty((await S.GetUpcomingBookingsAsync(fr.Id)).Data!);
        Is(await S.GetBookingDetailAsync(fr.Id, b), 403);
        var detail = (await S.GetBookingDetailAsync(h.Id, b)).Data!;
        Assert.Single(detail.Participants);
        Assert.Equal(1, (await S.GetMyBookingsAsync(h.Id, null)).Data!.Single().ParticipantCount);
    }

    [Fact, UT("OwnerManualCheckInAsync", 'B', "Đơn chia tiền đã được host trả thay, ca sắp bắt đầu", "Chủ sân điểm danh tất cả", "200; chỉ điểm danh host (1 người)", "Điểm danh thủ công thành công cho 1 người chơi!")]
    public async Task OwnerManualCheckInAsync_skipsRemovedParticipant()
    {
        var (o, _, c, _) = await Venue(); var h = await User(balance: 500_000); var fr = await User(balance: 500_000); var sl = await Slot(c, At(0.5));
        Is(await S.CreateBookingAsync(h.Id, new() { CourtSlotId = sl.Id, ParticipantIds = new() { fr.Id } }), 201);
        var b = await BookingOf(sl.Id);
        Is(await S.PayRemainingAsync(h.Id, b), 200);
        var r = await S.OwnerManualCheckInAsync(o.Id, b, new());
        Is(r, 200);
        Assert.Equal(1, P(r.Data, "totalParticipants"));
    }

    // ---------------- B5: khách không tự hủy đơn walk-in
    [Fact, UT("CancelBookingAsync", 'A', "Đơn walk-in chủ sân gắn vào tài khoản khách", "Khách hủy trên app", "400; ca vẫn Booked", "Đơn này được đặt trực tiếp tại quầy. Vui lòng liên hệ chủ sân để hủy đơn.")]
    public async Task CancelBookingAsync_walkInLinkedCustomer_blocked()
    {
        var (o, _, c, _) = await Venue(); var p = await User(); var sl = await Slot(c, Hour(48));
        Is(await S.CreateWalkInBookingAsync(o.Id, new() { CourtSlotId = sl.Id, CustomerAccountId = p.Id }), 201);
        var b = await BookingOf(sl.Id);
        var mine = (await S.GetMyBookingsAsync(p.Id, null)).Data!.Single();
        Assert.True(mine.IsWalkIn);
        Is(await S.CancelBookingAsync(b, p.Id, null), 400, "tại quầy");
        var preview = await S.GetCancelPreviewAsync(b, p.Id);
        Assert.Equal(false, P(preview.Data, "canCancel"));
        Assert.Equal(CourtSlotStatus.Booked, await SlotStatus(sl.Id));
    }

    // ---------------- B6: hạn góp tiền trong response
    [Fact, UT("GetMyBookingsAsync", 'N', "Đơn chia tiền đang chờ góp", "Bạn được mời xem my-bookings / chi tiết", "PaymentDeadline có giá trị (giờ VN, khoảng 30 phút sau)", "")]
    public async Task GetMyBookingsAsync_pendingSplit_hasPaymentDeadline()
    {
        var (_, fr, _, b) = await Split();
        var item = (await S.GetMyBookingsAsync(fr.Id, null)).Data!.Single();
        Assert.NotNull(item.PaymentDeadline);
        Assert.Equal(TimeSpan.FromHours(7), item.PaymentDeadline!.Value.Offset);
        Assert.InRange(item.PaymentDeadline.Value - DateTimeOffset.UtcNow, TimeSpan.FromMinutes(25), TimeSpan.FromMinutes(31));
        Assert.NotNull((await S.GetBookingDetailAsync(fr.Id, b)).Data!.PaymentDeadline);
        Assert.False(item.IsWalkIn);
    }

    // ---------------- B8.1: trả thay sau hạn
    [Fact, UT("PayRemainingAsync", 'A', "Đơn chia tiền đã quá hạn góp (worker chưa chạy)", "Host trả thay", "400", "Đã quá hạn góp tiền, đơn sẽ tự hủy")]
    public async Task PayRemainingAsync_afterDeadline_rejected()
    {
        var (h, _, _, b) = await Split();
        await using (var db = Db()) { (await db.Bookings.FindAsync(b))!.PaymentDeadline = Now.AddMinutes(-1); await db.SaveChangesAsync(); }
        Is(await S.PayRemainingAsync(h.Id, b), 400, "quá hạn");
    }

    // ---------------- B8.3: walk-in
    [Fact, UT("CreateWalkInBookingAsync", 'A', "Ca đã kết thúc", "Chủ sân tạo walk-in", "400", "Ca sân (...) đã kết thúc, không thể tạo đơn")]
    public async Task CreateWalkInBookingAsync_endedSlot_rejected()
    {
        var (o, _, c, _) = await Venue(); var sl = await Slot(c, Hour(-3));
        Is(await S.CreateWalkInBookingAsync(o.Id, new() { CourtSlotId = sl.Id, CustomerName = "Khách" }), 400, "đã kết thúc");
    }

    [Fact, UT("CreateWalkInBookingAsync", 'A', "Cơ sở đang bị tạm ngưng do khiếu nại", "Chủ sân tạo walk-in", "400", "Cơ sở đang bị tạm ngưng do có khiếu nại quá 48 giờ chưa phản hồi nên chưa thể tạo đơn mới.")]
    public async Task CreateWalkInBookingAsync_suspendedFacility_rejected()
    {
        var (o, f, c, _) = await Venue(); var sl = await Slot(c, Hour(5));
        await using (var db = Db()) { (await db.Facilities.FindAsync(f.Id))!.IsSuspended = true; await db.SaveChangesAsync(); }
        Is(await S.CreateWalkInBookingAsync(o.Id, new() { CourtSlotId = sl.Id, CustomerName = "Khách" }), 400, "tạm ngưng");
    }

    // ---------------- B8.6: phân trang trên DB
    [Fact, UT("GetOwnerBookingsAsync", 'N', "Chủ sân có 3 đơn PAID", "PageSize = 2", "TotalCount 3, PaidCount 3, trang 1 có 2 đơn, trang 2 có 1 đơn", "Success")]
    public async Task GetOwnerBookingsAsync_paging()
    {
        var (o, p, _, ids) = await PaidMany(3, 48);
        var r1 = (await S.GetOwnerBookingsAsync(o.Id, new() { PageSize = 2 })).Data!;
        var r2 = (await S.GetOwnerBookingsAsync(o.Id, new() { PageSize = 2, Page = 2 })).Data!;
        Assert.Equal(3, r1.TotalCount); Assert.Equal(3, r1.PaidCount); Assert.Equal(2, r1.TotalPages);
        Assert.Equal(300_000m, r1.TotalActiveRevenue);
        Assert.Equal(2, r1.Items.Count); Assert.Single(r2.Items);
        Assert.Equal(ids.OrderBy(x => x), r1.Items.Concat(r2.Items).Select(i => i.BookingId).OrderBy(x => x));
    }
}
