using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>
/// Tạm ngưng cơ sở (Facility.IsSuspended): khiếu nại BOOKING / FACILITY mở quá 48 giờ mà chủ sân chưa phản hồi thì job hằng giờ tạm ngưng cơ sở;
/// đang tạm ngưng thì chặn đặt sân mới, chặn chủ sân rút tiền, chặn đóng đơn bằng cách khác ngoài Admin; Admin phân xử xong thì nhả
/// </summary>
public class FacilitySuspensionTests(DbFixture fx) : TestBase(fx)
{
    IReportService S => Svc<IReportService>();

    /// <summary>Người chơi đặt ca sau 48h rồi khiếu nại đơn đó; đơn khiếu nại được lùi CreatedAt về 'ageHours' giờ trước</summary>
    async Task<(Account owner, Facility fac, Court court, Account player, Guid report)> BookingReport(int ageHours = 49)
    {
        var (o, f, c, _) = await Venue(); var p = await User(balance: 500_000); var sl = await Slot(c, Hour(48));
        Is(await Svc<IBookingService>().CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id }), 201);
        Guid b; await using (var db = Db()) b = await db.Bookings.Where(x => x.CourtSlotId == sl.Id).Select(x => x.Id).FirstAsync();
        var r = await S.CreateReportAsync(p.Id, new() { TargetType = "BOOKING", BookingId = b, Reason = "Sân hỏng", Description = "Đèn không sáng", RequestedRefundPercentage = 50 });
        Is(r, 201);
        await Age(r.Data!.Id, ageHours);
        return (o, f, c, p, r.Data.Id);
    }

    async Task Age(Guid reportId, int hours)
    {
        await using var db = Db();
        var r = await db.SystemReports.FindAsync(reportId);
        r!.CreatedAt = DateTimeOffset.UtcNow.AddHours(-hours);
        await db.SaveChangesAsync();
    }

    async Task<bool> Suspended(Guid facilityId) { await using var db = Db(); return (await db.Facilities.FindAsync(facilityId))!.IsSuspended; }

    async Task<Guid> Suspend((Account owner, Facility fac, Court court, Account player, Guid report) x)
    {
        Assert.True(await S.SuspendOverdueFacilitiesAsync(DateTimeOffset.UtcNow) >= 1);
        Assert.True(await Suspended(x.fac.Id));
        return x.report;
    }

    // ---------------- SuspendOverdueFacilitiesAsync
    [Fact, UT("SuspendOverdueFacilitiesAsync", 'N', "Khiếu nại đơn đặt sân mở 49 giờ, chủ sân chưa phản hồi (PENDING)", "now", "Cơ sở IsSuspended = true, chủ sân nhận thông báo \"Cơ sở bị tạm ngưng\"")]
    public async Task Suspend_01()
    {
        var x = await BookingReport(); await Suspend(x);
        await using var db = Db();
        Assert.True(await db.NotificationLogs.AnyAsync(n => n.UserId == x.owner.Id && n.ReferenceId == x.fac.Id && n.Title == "Cơ sở bị tạm ngưng"));
    }

    [Fact, UT("SuspendOverdueFacilitiesAsync", 'B', "Khiếu nại đơn đặt sân mới mở 47 giờ", "now", "Cơ sở không bị tạm ngưng")]
    public async Task Suspend_02() { var x = await BookingReport(47); await S.SuspendOverdueFacilitiesAsync(DateTimeOffset.UtcNow); Assert.False(await Suspended(x.fac.Id)); }

    [Fact, UT("SuspendOverdueFacilitiesAsync", 'N', "Khiếu nại mở 49 giờ nhưng chủ sân đã phản hồi (OWNER_RESPONDED)", "now", "Cơ sở không bị tạm ngưng")]
    public async Task Suspend_03()
    {
        var x = await BookingReport(0);
        Is(await S.RespondToReportAsync(x.owner.Id, x.report, new() { OwnerResponse = "Đã sửa đèn" }), 200);
        await Age(x.report, 49);
        await S.SuspendOverdueFacilitiesAsync(DateTimeOffset.UtcNow);
        Assert.False(await Suspended(x.fac.Id));
    }

    [Fact, UT("SuspendOverdueFacilitiesAsync", 'N', "Báo cáo cơ sở (TargetType = FACILITY) mở 49 giờ, chưa phản hồi", "now", "Cơ sở IsSuspended = true")]
    public async Task Suspend_04()
    {
        var (_, f, _, _) = await Venue();
        var r = await S.CreateReportAsync((await User()).Id, new() { TargetType = "FACILITY", FacilityId = f.Id, Reason = "Lừa đảo", Description = "Thu thêm tiền" }); Is(r, 201);
        await Age(r.Data!.Id, 49);
        Assert.True(await S.SuspendOverdueFacilitiesAsync(DateTimeOffset.UtcNow) >= 1);
        Assert.True(await Suspended(f.Id));
    }

    [Fact, UT("SuspendOverdueFacilitiesAsync", 'B', "Cơ sở đã bị tạm ngưng", "Chạy job lần 2", "Không tạm ngưng / báo lại lần nữa")]
    public async Task Suspend_05()
    {
        var x = await BookingReport(); await Suspend(x);
        await S.SuspendOverdueFacilitiesAsync(DateTimeOffset.UtcNow);
        await using var db = Db();
        Assert.Equal(1, await db.NotificationLogs.CountAsync(n => n.UserId == x.owner.Id && n.ReferenceId == x.fac.Id && n.Title == "Cơ sở bị tạm ngưng"));
    }

    // ---------------- Chặn khi đang tạm ngưng
    [Fact, UT("CreateBookingAsync", 'A', "Cơ sở đang bị tạm ngưng do khiếu nại quá 48 giờ", "Người chơi đặt ca mới của cơ sở", "400; không tạo đơn", "Cơ sở này đang tạm ngưng nhận đặt sân do có khiếu nại chưa được chủ sân phản hồi quá 48 giờ...")]
    public async Task Booking_blocked()
    {
        var x = await BookingReport(); await Suspend(x);
        var sl = await Slot(x.court, Hour(72));
        Is(await Svc<IBookingService>().CreateBookingAsync((await User(balance: 500_000)).Id, new() { CourtSlotId = sl.Id }), 400, "tạm ngưng nhận đặt sân");
    }

    [Fact, UT("CreateAsync (rút tiền)", 'A', "Chủ sân có cơ sở đang bị tạm ngưng, đã lưu tài khoản ngân hàng", "Amount = 100.000", "400; không tạo yêu cầu rút", "Bạn có cơ sở đang bị tạm ngưng do khiếu nại quá 48 giờ chưa phản hồi nên chưa thể rút tiền...")]
    public async Task Withdrawal_blocked()
    {
        var x = await BookingReport(); await Suspend(x);
        var w = Svc<IWithdrawalService>();
        Is(await w.UpdateBankAccountAsync(x.owner.Id, new() { BankName = "Vietcombank", BankAccountNumber = "0123456789", BankAccountHolder = "NGUYEN VAN A" }), 200);
        Is(await w.CreateAsync(x.owner.Id, new() { Amount = 100_000 }), 400, "tạm ngưng");
    }

    [Fact, UT("OwnerAcceptRefundAsync", 'A', "Cơ sở bị tạm ngưng vì chính khiếu nại này quá hạn", "Chủ sân tự đồng ý hoàn 50%", "400; đơn vẫn mở, chỉ Admin được phân xử", "Cơ sở đang bị tạm ngưng vì khiếu nại này quá 48 giờ chưa được chủ sân phản hồi...")]
    public async Task OwnerAcceptRefund_blocked()
    {
        var x = await BookingReport(); var r = await Suspend(x);
        Is(await S.OwnerAcceptRefundAsync(x.owner.Id, r, new() { RefundPercentage = 50 }), 400, "chỉ Admin");
    }

    [Fact, UT("WithdrawReportAsync", 'A', "Cơ sở bị tạm ngưng vì chính khiếu nại này quá hạn", "Người chơi rút đơn", "400; đơn vẫn mở", "Cơ sở đang bị tạm ngưng vì khiếu nại này quá 48 giờ chưa được chủ sân phản hồi...")]
    public async Task WithdrawReport_blocked()
    {
        var x = await BookingReport(); var r = await Suspend(x);
        Is(await S.WithdrawReportAsync(x.player.Id, r, null), 400, "chỉ Admin");
    }

    // ---------------- Admin phân xử thì nhả
    [Fact, UT("AdminResolveReportAsync", 'N', "Cơ sở bị tạm ngưng vì 1 khiếu nại quá hạn", "Admin RESOLVE_NO_REFUND", "200; IsSuspended = false, chủ sân nhận thông báo, người chơi đặt sân lại được")]
    public async Task AdminResolve_unsuspends()
    {
        var x = await BookingReport(); var r = await Suspend(x);
        Is(await S.AdminResolveReportAsync((await User("Admin")).Id, r, new() { Decision = "RESOLVE_NO_REFUND", AdminNote = "Đã xác minh" }), 200);
        Assert.False(await Suspended(x.fac.Id));
        var sl = await Slot(x.court, Hour(72));
        Is(await Svc<IBookingService>().CreateBookingAsync((await User(balance: 500_000)).Id, new() { CourtSlotId = sl.Id }), 201);
        await using var db = Db();
        Assert.True(await db.NotificationLogs.AnyAsync(n => n.UserId == x.owner.Id && n.ReferenceId == x.fac.Id && n.Title == "Cơ sở đã hoạt động lại"));
    }

    [Fact, UT("AdminResolveReportAsync", 'N', "Cơ sở bị tạm ngưng vì 1 khiếu nại đơn đặt sân quá hạn", "Admin FORCE_MAJEURE", "200; IsSuspended = false, chủ sân nhận thông báo hoạt động lại")]
    public async Task AdminResolve_forceMajeureUnsuspends()
    {
        var x = await BookingReport(); var r = await Suspend(x);
        Is(await S.AdminResolveReportAsync((await User("Admin")).Id, r, new() { Decision = "FORCE_MAJEURE", AdminNote = "Mưa bão" }), 200);
        Assert.False(await Suspended(x.fac.Id));
        await using var db = Db();
        Assert.True(await db.NotificationLogs.AnyAsync(n => n.UserId == x.owner.Id && n.ReferenceId == x.fac.Id && n.Title == "Cơ sở đã hoạt động lại"));
    }

    [Fact, UT("AdminResolveReportAsync", 'N', "Chủ sân phản hồi trễ sau khi cơ sở đã bị tạm ngưng", "Admin REJECT", "200; phản hồi trễ không tự nhả, Admin phân xử xong thì IsSuspended = false")]
    public async Task AdminResolve_afterLateResponse()
    {
        var x = await BookingReport(); var r = await Suspend(x);
        Is(await S.RespondToReportAsync(x.owner.Id, r, new() { OwnerResponse = "Xin lỗi, trả lời muộn" }), 200);
        Assert.True(await Suspended(x.fac.Id));
        Is(await S.OwnerAcceptRefundAsync(x.owner.Id, r, new() { RefundPercentage = 50 }), 400, "chỉ Admin");
        Is(await S.AdminResolveReportAsync((await User("Admin")).Id, r, new() { Decision = "REJECT", AdminNote = "Không đủ bằng chứng" }), 200);
        Assert.False(await Suspended(x.fac.Id));
    }

    [Fact, UT("AdminResolveReportAsync", 'B', "Cơ sở có 2 khiếu nại cùng quá hạn", "Admin phân xử 1 đơn", "200; vẫn tạm ngưng tới khi đơn còn lại được phân xử")]
    public async Task AdminResolve_otherOverdueRemains()
    {
        var x = await BookingReport();
        var r2 = await S.CreateReportAsync((await User()).Id, new() { TargetType = "FACILITY", FacilityId = x.fac.Id, Reason = "Lừa đảo", Description = "Thu thêm tiền" }); Is(r2, 201);
        await Age(r2.Data!.Id, 50);
        await Suspend(x);
        var admin = (await User("Admin")).Id;
        Is(await S.AdminResolveReportAsync(admin, x.report, new() { Decision = "RESOLVE_NO_REFUND", AdminNote = "Xong đơn 1" }), 200);
        Assert.True(await Suspended(x.fac.Id));
        Is(await S.AdminResolveReportAsync(admin, r2.Data.Id, new() { Decision = "REJECT", AdminNote = "Xong đơn 2" }), 200);
        Assert.False(await Suspended(x.fac.Id));
    }
}
