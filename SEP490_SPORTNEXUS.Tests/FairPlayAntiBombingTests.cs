using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Bookings;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Socials;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.System;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Chống review bombing: điểm từng phiếu (1★ -3), phiếu tài khoản mới (dưới 5 trận) tính 1/3, rớt quá 10 điểm / trận thì treo + ticket</summary>
public class FairPlayAntiBombingTests(DbFixture fx) : LfgBase(fx)
{
    IFairPlayService S => Svc<IFairPlayService>();

    /// <summary>Trận đặt sân của host đã check-in, kết thúc 26 giờ trước (đã qua hạn đánh giá 24 giờ)</summary>
    async Task<(Account host, Guid booking, Guid facility)> Match()
    {
        var (o, f, c, _) = await Venue(); var h = await User(balance: 500_000); var sl = await Slot(c, Min(20));
        var bs = Svc<IBookingService>();
        Is(await bs.CreateBookingAsync(h.Id, new() { CourtSlotId = sl.Id }), 201);
        Guid b; await using (var db = Db()) b = await db.Bookings.Where(x => x.CourtSlotId == sl.Id).Select(x => x.Id).FirstAsync();
        Is(await bs.OwnerManualCheckInAsync(o.Id, b, new()), 200);
        await Move(sl.Id, -27, -26);
        return (h, b, f.Id);
    }

    /// <summary>Người đánh giá chấm 1★ cho reviewee; veteran = đã có 5 lượt check-in (tài khoản lâu năm)</summary>
    async Task Rate1Star(Guid revieweeId, Guid booking, Guid facility, bool veteran)
    {
        var u = await User();
        await using var db = Db();
        if (veteran)
        {
            var bp = new BookingParticipant { Id = Guid.NewGuid(), BookingId = booking, UserId = u.Id, AmountContributed = 0, PaymentStatus = PaymentStatus.PAID };
            db.BookingParticipants.Add(bp);
            for (int i = 0; i < 5; i++) db.CheckInLogs.Add(new CheckInLog { Id = Guid.NewGuid(), FacilityId = facility, BookingParticipantId = bp.Id });
        }
        db.FairPlayRatings.Add(new FairPlayRating { Id = Guid.NewGuid(), ReviewerId = u.Id, RevieweeId = revieweeId, ContextId = booking, Score = 1, ReasonId = 2 });
        await db.SaveChangesAsync();
    }

    async Task<decimal> Score(Guid id) { await using var db = Db(); return (await db.Accounts.FindAsync(id))!.FairPlayScore; }
    async Task<SystemReport?> Ticket(Guid userId, Guid booking) { await using var db = Db(); return await db.SystemReports.FirstOrDefaultAsync(r => r.TargetUserId == userId && r.TargetObjectId == booking); }

    [Fact, UT("ProcessDueAsync", 'N', "4 tài khoản lâu năm cùng chấm 1★ (tổng -12)", "Hết hạn đánh giá", "Chưa trừ điểm (vẫn 100); tạo ticket PENDING, PendingFairPlayDelta = -12; thông báo người bị đánh giá")]
    public async Task Settle_heldOverThreshold()
    {
        var (h, b, f) = await Match();
        for (int i = 0; i < 4; i++) await Rate1Star(h.Id, b, f, veteran: true);
        await S.ProcessDueAsync(Now);
        Assert.Equal(100m, await Score(h.Id));
        var t = await Ticket(h.Id, b); Assert.NotNull(t);
        Assert.Equal(ReportStatus.PENDING, t!.Status); Assert.Equal(-12m, t.PendingFairPlayDelta); Assert.Equal(ReportTargetType.USER, t.TargetType);
        Assert.Equal(SystemAccount.Id, t.ReporterId);
        await using var db = Db(); Assert.True(await db.NotificationLogs.AnyAsync(n => n.UserId == h.Id && n.Title == "Điểm Fair Play đang được xem xét"));
    }

    [Fact, UT("ProcessDueAsync", 'N', "4 tài khoản mới (chưa chơi trận nào) cùng chấm 1★", "Hết hạn đánh giá", "Mỗi phiếu chỉ -1 (1/3 của -3): trừ 4 điểm, không tạo ticket")]
    public async Task Settle_newAccountsWeighted()
    {
        var (h, b, f) = await Match();
        for (int i = 0; i < 4; i++) await Rate1Star(h.Id, b, f, veteran: false);
        await S.ProcessDueAsync(Now);
        Assert.Equal(96m, await Score(h.Id));
        Assert.Null(await Ticket(h.Id, b));
    }

    [Fact, UT("ProcessDueAsync", 'B', "3 tài khoản lâu năm + 1 tài khoản mới chấm 1★ (tổng đúng -10)", "Hết hạn đánh giá", "Không vượt ngưỡng: trừ thẳng 10 điểm, không tạo ticket")]
    public async Task Settle_exactlyThreshold()
    {
        var (h, b, f) = await Match();
        for (int i = 0; i < 3; i++) await Rate1Star(h.Id, b, f, veteran: true);
        await Rate1Star(h.Id, b, f, veteran: false);
        await S.ProcessDueAsync(Now);
        Assert.Equal(90m, await Score(h.Id));
        Assert.Null(await Ticket(h.Id, b));
    }

    async Task<(Account host, SystemReport ticket)> Held()
    {
        var (h, b, f) = await Match();
        for (int i = 0; i < 4; i++) await Rate1Star(h.Id, b, f, veteran: true);
        await S.ProcessDueAsync(Now);
        return (h, (await Ticket(h.Id, b))!);
    }

    [Fact, UT("AdminResolveReportAsync", 'N', "Ticket nghi review bombing đang treo -12 điểm", "Decision = RESOLVE_NO_REFUND", "200; trừ 12 điểm (100 → 88), ticket RESOLVED_NO_REFUND")]
    public async Task Resolve_confirmApplies()
    {
        var (h, t) = await Held(); var a = await User("Admin");
        Is(await Svc<IReportService>().AdminResolveReportAsync(a.Id, t.Id, new() { Decision = "RESOLVE_NO_REFUND", AdminNote = "Đánh giá hợp lệ" }), 200);
        Assert.Equal(88m, await Score(h.Id));
        await using var db = Db(); Assert.Equal(ReportStatus.RESOLVED_NO_REFUND, (await db.SystemReports.FindAsync(t.Id))!.Status);
    }

    [Fact, UT("AdminResolveReportAsync", 'N', "Ticket nghi review bombing đang treo -12 điểm", "Decision = REJECT", "200; không trừ điểm (vẫn 100), báo người chơi đánh giá đã được gỡ")]
    public async Task Resolve_rejectDiscards()
    {
        var (h, t) = await Held(); var a = await User("Admin");
        Is(await Svc<IReportService>().AdminResolveReportAsync(a.Id, t.Id, new() { Decision = "REJECT", AdminNote = "Bị đánh hội đồng" }), 200);
        Assert.Equal(100m, await Score(h.Id));
        await using var db = Db(); Assert.True(await db.NotificationLogs.AnyAsync(n => n.UserId == h.Id && n.Title == "Đánh giá Fair Play bất thường đã được gỡ bỏ"));
    }

    [Fact, UT("WithdrawReportAsync", 'A', "Ticket do tài khoản Hệ thống đứng tên", "Người bị xem xét điểm rút ticket", "403", "Bạn chỉ có thể rút đơn báo cáo do chính mình tạo.")]
    public async Task Withdraw_blocked()
    {
        var (h, t) = await Held();
        Is(await Svc<IReportService>().WithdrawReportAsync(h.Id, t.Id, null), 403);
    }

    [Fact, UT("SeedSystemAccount", 'N', "Migration đã chạy", "", "Có tài khoản Hệ thống SportNexus: IsActive = false, IsDeleted = true (ẩn khỏi danh sách)")]
    public async Task SystemAccount_seeded()
    {
        await using var db = Db(); var a = await db.Accounts.FindAsync(SystemAccount.Id);
        Assert.NotNull(a); Assert.Equal(SystemAccount.FullName, a!.FullName); Assert.False(a.IsActive); Assert.True(a.IsDeleted);
    }

    [Fact, UT("LoginAsync", 'A', "Tài khoản Hệ thống", "Username = sportnexus_system, mật khẩu bất kỳ", "Không đăng nhập được (không phải 200)")]
    public async Task SystemAccount_cannotLogin()
    {
        var r = await Svc<IAuthService>().LoginAsync(new() { Username = "sportnexus_system", Password = "!" });
        Assert.NotEqual(200, r.StatusCode);
    }
}
