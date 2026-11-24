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
    async Task<(Account owner, Account player, Guid slot, Guid booking, Guid voucher)> PaidWithVoucher(double hours = 48)
    {
        var (o, _, c, _) = await Venue(); var p = await User(balance: 500_000); var sl = await Slot(c, At(hours));
        var v = await NewVoucher(p.Id);
        Is(await S.CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id, VoucherId = v.Id }), 201);
        await using var db = Db();
        return (o, p, sl.Id, await db.Bookings.Where(b => b.CourtSlotId == sl.Id).Select(b => b.Id).FirstAsync(), v.Id);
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

    [Fact, UT("RefundAsync", 'N', "Đơn có voucher đã quyết toán (chủ sân nhận 95.000đ)", "Khiếu nại hoàn 40.000đ, không trả voucher", "Khách +40.000đ; chủ sân còn 57.000đ ((100.000 - 40.000) - 5%), vẫn giữ 19.000đ tiền bù; voucher USED")]
    public async Task RefundAfterSettlement_partialKeepsSubsidy()
    {
        var (o, p, sl, b, v) = await PaidWithVoucher();
        await Settle(sl);
        Assert.Equal(40_000m, await Refund(b, 40_000m, releaseVoucher: false));
        Assert.Equal(460_000m, (await WalletOf(p.Id))[0]);
        Assert.Equal(57_000m, (await WalletOf(o.Id))[0]);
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

    [Fact, UT("AdminCancelBookingAsync", 'N', "Đơn có voucher (khách trả 80.000đ)", "RefundPercentage = 50", "200; khách hoàn 40.000đ; voucher về ACTIVE; chủ sân chỉ nhận phần khách trả: 38.000đ (40.000 - 5%), không có tiền bù")]
    public async Task AdminCancelBookingAsync_voucherReleased()
    {
        var a = await User("Admin");
        var (o, p, _, b, v) = await PaidWithVoucher();
        Is(await S.AdminCancelBookingAsync(a.Id, b, new() { Reason = "Tranh chấp", RefundPercentage = 50 }), 200);
        Assert.Equal(460_000m, (await WalletOf(p.Id))[0]);
        Assert.Equal(VoucherStatuses.Active, await VoucherStatus(v));
        Assert.Equal(38_000m, (await WalletOf(o.Id))[0]);
        Assert.Equal(0m, await OwnerSubsidy(b, o.Id));
    }
}
