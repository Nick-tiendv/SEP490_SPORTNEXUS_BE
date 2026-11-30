using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Repositories.Repository;
using SEP490_SPORTNEXUS_BE.Services.Implementations;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Áp voucher khi đặt sân, hệ thống bù tiền cho chủ sân khi quyết toán, trả voucher khi hủy đơn</summary>
public class VoucherBookingTests(DbFixture fx) : TestBase(fx)
{
    IBookingService S => Svc<IBookingService>();

    Task<Voucher> NewVoucher(Guid userId, int percent = 20, double expiresInDays = 30, string status = VoucherStatuses.Active) => Add(new Voucher
    {
        Id = Guid.NewGuid(), UserId = userId, DiscountPercent = percent, Status = status, ExpiredDate = DateTimeOffset.UtcNow.AddDays(expiresInDays)
    });

    /// <summary>Đơn 100.000đ áp voucher 20% (khách trả 80.000đ), ca bắt đầu sau 'hours' giờ</summary>
    async Task<(Account owner, Account player, Guid slot, Guid booking, Guid voucher)> PaidWithVoucher(double hours = 48, int percent = 20)
    {
        var (o, _, c, _) = await Venue(); var p = await User(balance: 500_000); var sl = await Slot(c, At(hours));
        var v = await NewVoucher(p.Id, percent);
        Is(await S.CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id, VoucherId = v.Id }), 201);
        await using var db = Db();
        return (o, p, sl.Id, await db.Bookings.Where(b => b.CourtSlotId == sl.Id).Select(b => b.Id).FirstAsync(), v.Id);
    }

    [Fact, UT("CreateBookingAsync", 'A', "Voucher 20% còn hạn, 2 ca liền nhau cùng sân", "courtSlotId + NumberOfSlots = 2 + voucherId", "400; voucher vẫn ACTIVE", "Voucher chỉ áp dụng khi đặt 1 ca lẻ")]
    public async Task CreateBookingAsync_voucherMultiSlot_rejected()
    {
        var (_, _, c, _) = await Venue(); var p = await User(balance: 500_000); var t = Hour(30);
        var s1 = await Slot(c, t); await Slot(c, t.AddHours(1));
        var v = await NewVoucher(p.Id);
        Is(await S.CreateBookingAsync(p.Id, new() { CourtSlotId = s1.Id, NumberOfSlots = 2, VoucherId = v.Id }), 400, "1 ca lẻ");
        Assert.Equal(VoucherStatuses.Active, await VoucherStatus(v.Id));
    }

    [Fact, UT("CreateBookingAsync", 'A', "Voucher đền bù chủ sân hủy gắn với cơ sở A", "Đặt ca lẻ ở cơ sở B với voucher đó", "400; voucher vẫn ACTIVE", "Voucher chỉ áp dụng khi đặt sân tại cơ sở đã hủy đơn của bạn")]
    public async Task CreateBookingAsync_ownerCancelVoucherOtherFacility_rejected()
    {
        var (_, fA, _, _) = await Venue(); var (_, _, cB, _) = await Venue(); var p = await User(balance: 500_000); var sl = await Slot(cB, Hour(30));
        var v = await Add(new Voucher { Id = Guid.NewGuid(), UserId = p.Id, DiscountPercent = 10, Status = VoucherStatuses.Active, ExpiredDate = DateTimeOffset.UtcNow.AddDays(30), Source = VoucherSources.OwnerCancel, FacilityId = fA.Id });
        Is(await S.CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id, VoucherId = v.Id }), 400, "cơ sở đã hủy");
        Assert.Equal(VoucherStatuses.Active, await VoucherStatus(v.Id));
    }

    [Fact, UT("CreateBookingAsync", 'N', "Voucher đền bù chủ sân hủy gắn với cơ sở A", "Đặt ca lẻ ở cơ sở A", "201; giảm 10%")]
    public async Task CreateBookingAsync_ownerCancelVoucherSameFacility_ok()
    {
        var (_, f, c, _) = await Venue(); var p = await User(balance: 500_000); var sl = await Slot(c, Hour(30));
        var v = await Add(new Voucher { Id = Guid.NewGuid(), UserId = p.Id, DiscountPercent = 10, Status = VoucherStatuses.Active, ExpiredDate = DateTimeOffset.UtcNow.AddDays(30), Source = VoucherSources.OwnerCancel, FacilityId = f.Id });
        Is(await S.CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id, VoucherId = v.Id }), 201);
        Assert.Equal(410_000m, (await WalletOf(p.Id))[0]);
    }

    [Fact, UT("OwnerCancelBookingAsync", 'N', "Đơn PAID của khách", "Chủ sân hủy", "Khách nhận mã 10% OWNER_CANCEL gắn với cơ sở của đơn")]
    public async Task OwnerCancel_voucherBoundToFacility()
    {
        var (o, f, c, _) = await Venue(); var p = await User(balance: 500_000); var sl = await Slot(c, Hour(30));
        Is(await S.CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id }), 201);
        Guid b; await using (var db = Db()) b = await db.Bookings.Where(x => x.CourtSlotId == sl.Id).Select(x => x.Id).FirstAsync();
        Is(await S.OwnerCancelBookingAsync(o.Id, b, new() { CancelReasonId = 1, Reason = "Sân hỏng" }), 200);
        await using var db2 = Db();
        var v = await db2.Vouchers.SingleAsync(x => x.UserId == p.Id);
        Assert.Equal((10, VoucherSources.OwnerCancel, (Guid?)f.Id), (v.DiscountPercent, v.Source, v.FacilityId));
    }

    async Task<string> VoucherStatus(Guid id) { await using var db = Db(); return (await db.Vouchers.AsNoTracking().FirstAsync(v => v.Id == id)).Status; }

    async Task<decimal> OwnerSubsidy(Guid bookingId, Guid ownerId)
    {
        await using var db = Db();
        return await db.Transactions.Where(t => t.ReferenceId == bookingId && t.Type == TransactionType.SYSTEM_SUBSIDY && t.Wallet.UserId == ownerId)
            .SumAsync(t => t.Status == BookingPayoutHelper.SubsidyInStatus ? t.Amount : -t.Amount);
    }

    async Task<decimal> PlatformSubsidy(Guid bookingId)
    {
        await using var db = Db();
        return await db.Transactions.Where(t => t.ReferenceId == bookingId && t.Type == TransactionType.SYSTEM_SUBSIDY && t.Wallet.UserId == SystemAccount.Id)
            .SumAsync(t => t.Status == BookingPayoutHelper.SubsidyReturnStatus ? t.Amount : -t.Amount);
    }

    /// <summary>Cho ca đã kết thúc quá hạn khiếu nại rồi chạy job quyết toán</summary>
    async Task Settle(Guid slotId)
    {
        await using (var db = Db())
        {
            var s = await db.CourtSlots.FindAsync(slotId);
            s!.StartTime = Now.AddHours(-26); s.EndTime = Now.AddHours(-25);
            await db.SaveChangesAsync();
        }
        await Svc<IBookingSettlementService>().SettleDueAsync(Now);
    }

    /// <summary>Hoàn tiền trực tiếp qua BookingPayoutHelper (như luồng khiếu nại) trong transaction riêng</summary>
    async Task<decimal> Refund(Guid bookingId, decimal amount, bool releaseVoucher)
    {
        using var scope = Fx.Provider.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<ApplicationDbContext>();
        await using var tx = await db.Database.BeginTransactionAsync();
        var booking = await db.Bookings.FirstAsync(b => b.Id == bookingId);
        var refunded = await BookingPayoutHelper.RefundAsync(db, sp.GetRequiredService<IWalletRepository>(), sp.GetRequiredService<IConfiguration>(), booking, amount, "UT_REFUND", releaseVoucher);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return refunded;
    }

    // ---------------- CreateBookingAsync + voucher
    [Fact, UT("CreateBookingAsync", 'N', "Ca 100.000đ, ví 500.000đ, voucher 20% ACTIVE còn hạn của chính user", "courtSlotId + voucherId", "201; chỉ giữ 80.000đ; đơn TotalAmount 80.000, DiscountAmount 20.000, VoucherId; voucher USED", "Đã áp dụng voucher, tiết kiệm 20,000 Điểm.")]
    public async Task CreateBookingAsync_voucher_01()
    {
        var (_, p, _, b, v) = await PaidWithVoucher();
        Assert.Equal(new[] { 420_000m, 80_000m }, await WalletOf(p.Id));
        Assert.Equal(VoucherStatuses.Used, await VoucherStatus(v));
        await using var db = Db(); var bk = await db.Bookings.FindAsync(b);
        Assert.Equal(80_000m, bk!.TotalAmount); Assert.Equal(20_000m, bk.DiscountAmount); Assert.Equal(v, bk.VoucherId);
    }

    [Fact, UT("CreateBookingAsync", 'A', "Voucher thuộc user khác", "voucherId", "400; không trừ ví, voucher vẫn ACTIVE", "Voucher không thuộc quyền sở hữu của bạn")]
    public async Task CreateBookingAsync_voucher_02()
    {
        var (_, _, c, _) = await Venue(); var p = await User(balance: 500_000); var other = await User(); var sl = await Slot(c, Hour(48));
        var v = await NewVoucher(other.Id);
        Is(await S.CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id, VoucherId = v.Id }), 400, "không thuộc quyền sở hữu");
        Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(p.Id));
        Assert.Equal(VoucherStatuses.Active, await VoucherStatus(v.Id));
    }

    [Fact, UT("CreateBookingAsync", 'A', "Voucher đã hết hạn", "voucherId", "400", "Voucher đã hết hạn")]
    public async Task CreateBookingAsync_voucher_03()
    {
        var (_, _, c, _) = await Venue(); var p = await User(balance: 500_000); var sl = await Slot(c, Hour(48));
        var v = await NewVoucher(p.Id, expiresInDays: -1);
        Is(await S.CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id, VoucherId = v.Id }), 400, "hết hạn");
    }

    [Fact, UT("CreateBookingAsync", 'A', "Voucher đã USED", "voucherId", "400", "Voucher không còn khả dụng")]
    public async Task CreateBookingAsync_voucher_04()
    {
        var (_, _, c, _) = await Venue(); var p = await User(balance: 500_000); var sl = await Slot(c, Hour(48));
        var v = await NewVoucher(p.Id, status: VoucherStatuses.Used);
        Is(await S.CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id, VoucherId = v.Id }), 400, "không còn khả dụng");
    }

    [Fact, UT("CreateBookingAsync", 'A', "Đơn chia tiền", "voucherId + IsSplitPayment", "400; voucher vẫn ACTIVE", "Hiện tại voucher không hỗ trợ đơn đặt sân chia tiền.")]
    public async Task CreateBookingAsync_voucher_05()
    {
        var (_, _, c, _) = await Venue(); var p = await User(balance: 500_000); var fr = await User(balance: 500_000); var sl = await Slot(c, Hour(48));
        var v = await NewVoucher(p.Id);
        Is(await S.CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id, VoucherId = v.Id, IsSplitPayment = true, ParticipantIds = new() { fr.Id } }), 400, "chia tiền");
        Assert.Equal(VoucherStatuses.Active, await VoucherStatus(v.Id));
    }

    // ---------------- SettleDueAsync + SYSTEM_SUBSIDY
    [Fact, UT("SettleDueAsync", 'N', "Đơn 100.000đ áp voucher 20% (khách trả 80.000đ), hết ca quá hạn khiếu nại, hoa hồng 5%", "now", "Chủ sân nhận đủ 95.000đ: 76.000đ từ tiền khách + 19.000đ SYSTEM_SUBSIDY từ Ví Nền Tảng; voucher vẫn USED")]
    public async Task SettleDueAsync_voucherSubsidy()
    {
        var (o, p, sl, b, v) = await PaidWithVoucher();
        await Settle(sl);
        Assert.Equal(95_000m, (await WalletOf(o.Id))[0]);
        Assert.Equal(0m, (await WalletOf(p.Id))[1]);
        Assert.Equal(19_000m, await OwnerSubsidy(b, o.Id));
        Assert.Equal(-19_000m, await PlatformSubsidy(b));
        Assert.Equal(VoucherStatuses.Used, await VoucherStatus(v));
        await using var db = Db(); var bk = await db.Bookings.FindAsync(b);
        Assert.Equal(95_000m, bk!.OwnerEarning); Assert.Equal(5_000m, bk.PlatformFee);
    }

    [Fact, UT("RefundAsync", 'N', "Đơn có voucher đã quyết toán (chủ sân nhận 95.000đ)", "Khiếu nại hoàn 40.000đ, không trả voucher", "Khách +40.000đ; chủ sân còn 55.000đ ((100.000 - 40.000) - 5% giá gốc 100.000), vẫn giữ 19.000đ tiền bù; voucher USED")]
    public async Task RefundAfterSettlement_partialKeepsSubsidy()
    {
        var (o, p, sl, b, v) = await PaidWithVoucher();
        await Settle(sl);
        Assert.Equal(40_000m, await Refund(b, 40_000m, releaseVoucher: false));
        Assert.Equal(460_000m, (await WalletOf(p.Id))[0]);
        Assert.Equal(55_000m, (await WalletOf(o.Id))[0]);
        Assert.Equal(19_000m, await OwnerSubsidy(b, o.Id));
        Assert.Equal(VoucherStatuses.Used, await VoucherStatus(v));
    }

    [Fact, UT("RefundAsync", 'N', "Đơn có voucher đã quyết toán", "Khiếu nại hoàn hết 80.000đ", "Khách nhận lại 80.000đ + voucher ACTIVE; chủ sân về 0đ, tiền bù 19.000đ trả lại Ví Nền Tảng")]
    public async Task RefundAfterSettlement_fullReturnsVoucher()
    {
        var (o, p, sl, b, v) = await PaidWithVoucher();
        await Settle(sl);
        Assert.Equal(80_000m, await Refund(b, 80_000m, releaseVoucher: false));
        Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(p.Id));
        Assert.Equal(0m, (await WalletOf(o.Id))[0]);
        Assert.Equal(0m, await OwnerSubsidy(b, o.Id));
        Assert.Equal(0m, await PlatformSubsidy(b));
        Assert.Equal(VoucherStatuses.Active, await VoucherStatus(v));
    }

    // ---------------- Hủy đơn: trả voucher
    [Fact, UT("CancelBookingAsync", 'N', "Đơn có voucher, còn 8 ngày tới giờ chơi", "Host hủy", "200; hoàn 80.000đ; voucher về ACTIVE; đơn bỏ liên kết voucher")]
    public async Task CancelBookingAsync_voucherReleased()
    {
        var (o, p, _, b, v) = await PaidWithVoucher(24 * 8);
        Is(await S.CancelBookingAsync(b, p.Id, new() { Reason = "Bận" }), 200);
        Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(p.Id));
        Assert.Equal(VoucherStatuses.Active, await VoucherStatus(v));
        Assert.Equal(0m, await OwnerSubsidy(b, o.Id));
        await using var db = Db(); Assert.Null((await db.Bookings.FindAsync(b))!.VoucherId);
    }

    [Fact, UT("CancelBookingAsync", 'B', "Đơn có voucher, voucher đã quá hạn trước khi hủy", "Host hủy (còn 8 ngày)", "200; voucher chuyển EXPIRED (không về ACTIVE)")]
    public async Task CancelBookingAsync_voucherExpired()
    {
        var (_, p, _, b, v) = await PaidWithVoucher(24 * 8);
        await using (var db = Db()) { var e = await db.Vouchers.FindAsync(v); e!.ExpiredDate = Now.AddMinutes(-1); await db.SaveChangesAsync(); }
        Is(await S.CancelBookingAsync(b, p.Id, null), 200);
        Assert.Equal(VoucherStatuses.Expired, await VoucherStatus(v));
    }

    [Fact, UT("CancelBookingAsync", 'B', "Đơn có voucher, còn 23 giờ tới giờ chơi", "Host hủy", "200; không hoàn tiền nên voucher vẫn USED; chủ sân nhận phí hủy gồm cả tiền bù voucher (95.000đ)")]
    public async Task CancelBookingAsync_lateKeepsVoucherUsed()
    {
        var (o, p, _, b, v) = await PaidWithVoucher(23);
        Is(await S.CancelBookingAsync(b, p.Id, null), 200);
        Assert.Equal(420_000m, (await WalletOf(p.Id))[0]);
        Assert.Equal(VoucherStatuses.Used, await VoucherStatus(v));
        Assert.Equal(95_000m, (await WalletOf(o.Id))[0]);
        Assert.Equal(19_000m, await OwnerSubsidy(b, o.Id));
    }

    [Fact, UT("OwnerCancelBookingAsync", 'N', "Đơn có voucher", "Chủ sân hủy", "200; khách hoàn 80.000đ; voucher cũ về ACTIVE + nhận thêm mã đền bù 10%")]
    public async Task OwnerCancelBookingAsync_voucherReleased()
    {
        var (o, p, _, b, v) = await PaidWithVoucher(72);
        Is(await S.OwnerCancelBookingAsync(o.Id, b, new() { CancelReasonId = 1, Reason = "Sân hỏng" }), 200);
        Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(p.Id));
        Assert.Equal(VoucherStatuses.Active, await VoucherStatus(v));
        await using var db = Db();
        Assert.Equal(2, await db.Vouchers.CountAsync(x => x.UserId == p.Id && x.Status == VoucherStatuses.Active));
    }

    [Fact, UT("AdminCancelBookingAsync", 'N', "Đơn có voucher (khách trả 80.000đ)", "RefundPercentage = 50", "200; khách hoàn 40.000đ; voucher về ACTIVE; chủ sân chỉ nhận phần khách trả: 35.000đ (40.000 - 5% giá gốc 100.000), không có tiền bù")]
    public async Task AdminCancelBookingAsync_voucherReleased()
    {
        var a = await User("Admin");
        var (o, p, _, b, v) = await PaidWithVoucher();
        Is(await S.AdminCancelBookingAsync(a.Id, b, new() { Reason = "Tranh chấp", RefundPercentage = 50 }), 200);
        Assert.Equal(460_000m, (await WalletOf(p.Id))[0]);
        Assert.Equal(VoucherStatuses.Active, await VoucherStatus(v));
        Assert.Equal(35_000m, (await WalletOf(o.Id))[0]);
        Assert.Equal(0m, await OwnerSubsidy(b, o.Id));
    }

    // ---------------- V6: voucher 100% (đơn 0đ)
    [Fact, UT("CancelBookingAsync", 'B', "Đơn 100.000đ áp voucher 100% (khách trả 0đ), còn 23 giờ", "Host hủy", "200; không hoàn nên voucher vẫn USED; chủ sân nhận phí hủy từ tiền bù (95.000đ)")]
    public async Task CancelBookingAsync_freeVoucherLateKeepsVoucher()
    {
        var (o, p, _, b, v) = await PaidWithVoucher(23, percent: 100);
        Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(p.Id));
        var r = await S.CancelBookingAsync(b, p.Id, null);
        Is(r, 200);
        Assert.Equal(VoucherStatuses.Used, await VoucherStatus(v));
        Assert.Equal(95_000m, (await WalletOf(o.Id))[0]);
        Assert.Equal(95_000m, await OwnerSubsidy(b, o.Id));
    }

    [Fact, UT("CancelBookingAsync", 'B', "Đơn áp voucher 100% (khách trả 0đ), còn 8 ngày", "Host hủy", "200; voucher về ACTIVE; chủ sân không nhận gì")]
    public async Task CancelBookingAsync_freeVoucherEarlyReturnsVoucher()
    {
        var (o, p, _, b, v) = await PaidWithVoucher(24 * 8, percent: 100);
        var preview = await S.GetCancelPreviewAsync(b, p.Id);
        Assert.True((bool)preview.Data!.GetType().GetProperty("voucherWillBeReturned")!.GetValue(preview.Data)!);
        Is(await S.CancelBookingAsync(b, p.Id, null), 200);
        Assert.Equal(VoucherStatuses.Active, await VoucherStatus(v));
        Assert.Equal(0m, (await WalletOf(o.Id))[0]);
        Assert.Equal(0m, await OwnerSubsidy(b, o.Id));
    }

    // ---------------- V5: chi tiết đơn có thông tin voucher
    [Fact, UT("GetBookingDetailAsync", 'N', "Đơn áp voucher 20% rồi khách hủy sớm", "bookingId", "Trước hủy: voucherId, voucherDiscountAmount 20.000, voucherReturned false; sau hủy: voucherId null, voucherReturned true")]
    public async Task GetBookingDetailAsync_voucherInfo()
    {
        var (_, p, _, b, v) = await PaidWithVoucher(24 * 8);
        var d = (await S.GetBookingDetailAsync(p.Id, b)).Data!;
        Assert.Equal(v, d.VoucherId); Assert.Equal(20_000m, d.VoucherDiscountAmount); Assert.False(d.VoucherReturned);
        Is(await S.CancelBookingAsync(b, p.Id, null), 200);
        d = (await S.GetBookingDetailAsync(p.Id, b)).Data!;
        Assert.Null(d.VoucherId); Assert.Equal(20_000m, d.VoucherDiscountAmount); Assert.True(d.VoucherReturned);
    }

    // ---------------- V7: thông báo chủ sân hủy nói rõ voucher được trả lại
    [Fact, UT("OwnerCancelBookingAsync", 'N', "Đơn có voucher", "Chủ sân hủy", "200; voucherReturned = true; thông báo cho khách nói voucher được trả lại")]
    public async Task OwnerCancelBookingAsync_notifiesVoucherReturned()
    {
        var (o, p, _, b, _) = await PaidWithVoucher(72);
        var r = await S.OwnerCancelBookingAsync(o.Id, b, new() { CancelReasonId = 1, Reason = "Sân hỏng" });
        Is(r, 200);
        Assert.True((bool)r.Data!.GetType().GetProperty("voucherReturned")!.GetValue(r.Data)!);
        await using var db = Db();
        Assert.True(await db.NotificationLogs.AnyAsync(n => n.UserId == p.Id && n.ReferenceId == b && n.Body.Contains("Voucher đã dùng cho đơn được trả lại")));
        Assert.True(await db.Vouchers.AnyAsync(x => x.UserId == p.Id && x.Source == VoucherSources.OwnerCancel && x.SourceBookingId == b));
    }
}

/// <summary>Admin quản lý voucher và ví voucher của người chơi</summary>
public class VoucherAdminTests(DbFixture fx) : TestBase(fx)
{
    IVoucherService V => Svc<IVoucherService>();
    IBookingService B => Svc<IBookingService>();

    Task<Voucher> NewVoucher(Guid userId, int percent = 20, double expiresInDays = 30, string status = VoucherStatuses.Active) => Add(new Voucher
    {
        Id = Guid.NewGuid(), UserId = userId, DiscountPercent = percent, Status = status, ExpiredDate = DateTimeOffset.UtcNow.AddDays(expiresInDays)
    });

    /// <summary>Voucher đã dùng cho 1 đơn đặt sân</summary>
    async Task<Voucher> UsedVoucher()
    {
        var (_, _, c, _) = await Venue(); var p = await User(balance: 500_000); var sl = await Slot(c, Hour(48));
        var v = await NewVoucher(p.Id);
        Is(await B.CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id, VoucherId = v.Id }), 201);
        return v;
    }

    // ---------------- V1
    [Fact, UT("UpdateAsync", 'A', "Voucher đã dùng cho đơn đặt sân", "status = ACTIVE", "400; voucher vẫn USED", "Voucher đang gắn với đơn đặt sân, không thể sửa hoặc xóa")]
    public async Task UpdateAsync_attachedToBooking()
    {
        var v = await UsedVoucher();
        Is(await V.UpdateAsync(v.Id, new() { DiscountPercent = 20, Status = "ACTIVE", ExpiredDate = Now.AddDays(10) }), 400, "đang gắn với đơn");
        await using var db = Db();
        Assert.Equal(VoucherStatuses.Used, (await db.Vouchers.FindAsync(v.Id))!.Status);
    }

    [Fact, UT("DeleteAsync", 'A', "Voucher đã dùng cho đơn đặt sân", "id", "400; voucher không bị xóa", "Voucher đang gắn với đơn đặt sân, không thể sửa hoặc xóa")]
    public async Task DeleteAsync_attachedToBooking()
    {
        var v = await UsedVoucher();
        Is(await V.DeleteAsync(v.Id), 400, "đang gắn với đơn");
        await using var db = Db();
        Assert.False((await db.Vouchers.FindAsync(v.Id))!.IsDeleted);
    }

    [Fact, UT("CreateAsync", 'A', "Admin chọn status USED", "status = USED", "400", "status chỉ nhận: ACTIVE, EXPIRED")]
    public async Task CreateAsync_usedRejected()
    {
        var u = await User();
        Is(await V.CreateAsync(new() { UserId = u.Id, DiscountPercent = 10, Status = "USED", ExpiredDate = Now.AddDays(10) }), 400, "ACTIVE, EXPIRED");
    }

    [Fact, UT("CreateAsync", 'N', "User tồn tại", "10%, ACTIVE, hạn 10 ngày", "201; source ADMIN; có tên + email chủ voucher")]
    public async Task CreateAsync_ok()
    {
        var u = await User();
        var r = await V.CreateAsync(new() { UserId = u.Id, DiscountPercent = 10, Status = "active", ExpiredDate = Now.AddDays(10) });
        Is(r, 201);
        Assert.Equal(VoucherSources.Admin, r.Data!.Source); Assert.Equal(u.Email, r.Data.UserEmail); Assert.Equal(u.FullName, r.Data.UserName);
        Assert.Equal(VoucherStatuses.Active, r.Data.Status); Assert.Null(r.Data.UsedBookingId);
    }

    // ---------------- V2
    [Fact, UT("UpdateAsync", 'N', "Voucher ACTIVE chưa dùng", "status = EXPIRED, expiredDate ở quá khứ", "200; voucher EXPIRED, không dùng đặt sân được nữa")]
    public async Task UpdateAsync_expireNow()
    {
        var u = await User(); var v = await NewVoucher(u.Id);
        var r = await V.UpdateAsync(v.Id, new() { DiscountPercent = 20, Status = "EXPIRED", ExpiredDate = Now.AddDays(-1) });
        Is(r, 200);
        Assert.Equal(VoucherStatuses.Expired, r.Data!.Status);
    }

    [Fact, UT("UpdateAsync", 'A', "Voucher ACTIVE chưa dùng", "status = ACTIVE, expiredDate ở quá khứ", "400", "ExpiredDate phải nằm trong tương lai")]
    public async Task UpdateAsync_activePastDate()
    {
        var u = await User(); var v = await NewVoucher(u.Id);
        Is(await V.UpdateAsync(v.Id, new() { DiscountPercent = 20, Status = "ACTIVE", ExpiredDate = Now.AddDays(-1) }), 400, "tương lai");
    }

    // ---------------- V3
    [Fact, UT("GetAllAsync", 'N', "1 voucher ACTIVE còn hạn, 1 ACTIVE quá hạn, 1 đã dùng cho đơn", "status = ACTIVE / EXPIRED, phân trang", "Mã quá hạn tính là EXPIRED; mã đã dùng có usedBookingId; phân trang đúng")]
    public async Task GetAllAsync_statusAndPaging()
    {
        var u = await User();
        var active = await NewVoucher(u.Id); var expired = await NewVoucher(u.Id, expiresInDays: -1);
        var used = await UsedVoucher();

        var act = (await V.GetAllAsync("ACTIVE", 1, 100)).Data!;
        Assert.Contains(act.Items, x => x.Id == active.Id);
        Assert.DoesNotContain(act.Items, x => x.Id == expired.Id);

        var exp = (await V.GetAllAsync("EXPIRED", 1, 100)).Data!;
        var e = Assert.Single(exp.Items, x => x.Id == expired.Id);
        Assert.Equal(VoucherStatuses.Expired, e.Status);

        var all = (await V.GetAllAsync(null, 1, 100)).Data!;
        Assert.NotNull(Assert.Single(all.Items, x => x.Id == used.Id).UsedBookingId);

        var page = (await V.GetAllAsync(null, 1, 2)).Data!;
        Assert.Equal(2, page.Items.Count); Assert.Equal(2, page.PageSize); Assert.Equal(all.TotalItems, page.TotalItems);
        Assert.True(page.TotalItems >= 3);
    }

    [Fact, UT("GetAllAsync", 'A', "", "status = abc", "400", "status chỉ nhận: ACTIVE, USED, EXPIRED")]
    public async Task GetAllAsync_badStatus() => Is(await V.GetAllAsync("abc", 1, 20), 400, "status chỉ nhận");

    // ---------------- V4
    [Fact, UT("GetMyVouchersAsync", 'N', "User có mã Admin tặng và mã ACTIVE quá hạn", "status = (trống)", "Trả source; mã quá hạn có status EXPIRED")]
    public async Task GetMyVouchersAsync_sourceAndStatus()
    {
        var u = await User();
        var r1 = await V.CreateAsync(new() { UserId = u.Id, DiscountPercent = 10, Status = "ACTIVE", ExpiredDate = Now.AddDays(10) });
        var old = await NewVoucher(u.Id, expiresInDays: -1);
        var list = (await V.GetMyVouchersAsync(u.Id, null)).Data!;
        Assert.Equal(VoucherSources.Admin, Assert.Single(list, x => x.Id == r1.Data!.Id).Source);
        Assert.Equal(VoucherStatuses.Expired, Assert.Single(list, x => x.Id == old.Id).Status);
        Assert.Single((await V.GetMyVouchersAsync(u.Id, "ACTIVE")).Data!);
    }
}
