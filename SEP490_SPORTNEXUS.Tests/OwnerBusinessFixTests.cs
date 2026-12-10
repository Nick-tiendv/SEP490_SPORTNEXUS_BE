using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Repositories.Repository;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.Implementations;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>
/// Sửa luồng kinh doanh chủ sân (docs/PHAN_TICH_KINH_DOANH_CHU_SAN.md): tiền thuê sân giải (T1, T2, T3, T8), doanh thu (D1, D2),
/// gói đẩy tin (P1, P2), khiếu nại (K2, K3, K4, K6), đánh giá (R1, R4), rút tiền (W4)
/// </summary>
public class OwnerBusinessFixTests(DbFixture fx) : TeamBase(fx)
{
    static DateTime DayAt(int offset) => VietnamTime.Today.AddDays(offset);
    static DateTimeOffset At(DateTime day, int hour) => new(day.AddHours(hour), VietnamTime.Offset);
    IReportService Reports => Svc<IReportService>();

    async Task<(Account owner, Facility fac, Court court, CourtSlot s1, CourtSlot s2)> RentSetup(int dayOffset = 7)
    {
        var o = await Owner(); var f = await Facility(o); var s = await TeamSport(); var c = await Court(f, s);
        var day = DayAt(dayOffset);
        return (o, f, c, await Slot(c, At(day, 8)), await Slot(c, At(day, 9)));
    }

    async Task<Account> Organizer(decimal balance = 500_000) { var u = await User(balance: balance); await Verify(u, "APPROVED"); return u; }

    async Task<Guid> SubmitApproved(Account organizer, Court court, CourtSlot s1, CourtSlot s2)
    {
        var created = await Tours.CreateTournamentAsync(organizer.Id, new()
        {
            FacilityId = court.FacilityId, CategoryId = court.CategoryId, Name = Uniq("Giải "), StartDate = s1.StartTime.AddHours(-2),
            CategoryType = TournamentCategoryType.SINGLES, MaxParticipants = 4, ContractFileUrl = ContractUrl,
            RequestedSchedule = new() { new() { Date = VietnamTime.ToVietnam(s1.StartTime).Date, Session = "MORNING", CourtSlotIds = new() { s1.Id, s2.Id } } }
        });
        Is(created, 201);
        var id = TournamentIdOf(created);
        await ApproveTournament(id);
        return id;
    }

    async Task MoveSlotsToPast(params Guid[] ids)
    {
        await using var db = Db();
        int h = 4;
        foreach (var id in ids)
        {
            await db.CourtSlots.Where(s => s.Id == id)
                .ExecuteUpdateAsync(x => x.SetProperty(s => s.StartTime, DateTimeOffset.UtcNow.AddHours(-h)).SetProperty(s => s.EndTime, DateTimeOffset.UtcNow.AddHours(-h + 1)));
            h--;
        }
    }

    async Task<CourtSlot> SlotOf(Guid id) { await using var db = Db(); return await db.CourtSlots.AsNoTracking().FirstAsync(s => s.Id == id); }

    // ---------------- Tiền thuê sân giải

    [Fact, UT("ReleaseAsync (court-blocks/release)", 'A', "Giải người ngoài đã duyệt, 2 ca BTC đã thuê", "Chủ sân tự trả ca", "400; ca vẫn giữ, tiền thuê vẫn tạm giữ",
        "chủ sân không tự trả được")]
    public async Task T2_ownerCannotReleaseRentedSlots()
    {
        var (owner, _, court, s1, s2) = await RentSetup(); var u = await Organizer();
        var id = await SubmitApproved(u, court, s1, s2);
        Is(await Svc<ITournamentCourtService>().ReleaseAsync(owner.Id, id, new() { CourtIds = new() { court.Id } }), 400, "chủ sân không tự trả được");
        Assert.Equal(CourtSlotStatus.Reserved, (await SlotOf(s1.Id)).Status);
        Assert.Equal(new[] { 300_000m, 200_000m }, await WalletOf(u.Id));
    }

    [Fact, UT("ReleaseAsync (court-blocks/release)", 'N', "Giải người ngoài đã duyệt, 2 ca BTC đã thuê", "Admin trả ca", "200; hoàn 100% tiền thuê, BTC được báo")]
    public async Task T2_adminReleases_refundsAndNotifies()
    {
        var (_, _, court, s1, s2) = await RentSetup(); var u = await Organizer();
        var id = await SubmitApproved(u, court, s1, s2);
        var admin = await User("Admin");
        Is(await Svc<ITournamentCourtService>().ReleaseAsync(admin.Id, id, new() { CourtIds = new() { court.Id } }, isAdmin: true), 200);
        Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(u.Id));
        await using var db = Db();
        Assert.True(await db.NotificationLogs.AnyAsync(n => n.UserId == u.Id && n.Title == "Ca sân của giải đã bị trả"));
    }

    [Fact, UT("ProcessDueAsync", 'N', "Giải người ngoài đã duyệt; cơ sở bị Admin khóa; 2 ca đã qua giờ", "Job chạy",
        "Ca qua giờ hoàn 100% cho BTC, chủ sân không nhận; BTC được báo")]
    public async Task T1_facilityLocked_playedSlotsRefunded()
    {
        var (owner, f, court, s1, s2) = await RentSetup(); var u = await Organizer();
        await SubmitApproved(u, court, s1, s2);
        await using (var db = Db()) await db.Facilities.Where(x => x.Id == f.Id).ExecuteUpdateAsync(x => x.SetProperty(y => y.IsLocked, true));
        await MoveSlotsToPast(s1.Id, s2.Id);
        await Tours.ProcessDueAsync(DateTimeOffset.UtcNow);
        Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(u.Id));
        Assert.Equal(new[] { 0m, 0m }, await WalletOf(owner.Id));
        await using var db2 = Db();
        Assert.True(await db2.NotificationLogs.AnyAsync(n => n.UserId == u.Id && n.Title == "Hoàn tiền thuê sân do cơ sở bị khóa"));
    }

    [Fact, UT("CancelTournamentAsync", 'N', "Giải người ngoài đã duyệt, 2 ca còn 5 ngày (mốc hủy 80%)", "Admin hủy, không truyền rentRefundPercent",
        "Hoàn 100% tiền thuê cho BTC, chủ sân không nhận")]
    public async Task T3_adminCancel_defaultFullRentRefund()
    {
        var (owner, _, court, s1, s2) = await RentSetup(dayOffset: 5); var u = await Organizer();
        var id = await SubmitApproved(u, court, s1, s2);
        Is(await Tours.CancelTournamentAsync((await User("Admin")).Id, id, "Cơ sở vi phạm", true), 200);
        Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(u.Id));
        Assert.Equal(new[] { 0m, 0m }, await WalletOf(owner.Id));
    }

    [Fact, UT("CancelTournamentAsync", 'N', "Giải người ngoài đã duyệt, 2 ca 200.000", "Admin hủy, rentRefundPercent = 50",
        "BTC hoàn 100.000; chủ sân nhận 100.000 - 5% = 95.000")]
    public async Task T3_adminCancel_customPercent()
    {
        var (owner, _, court, s1, s2) = await RentSetup(dayOffset: 10); var u = await Organizer();
        var id = await SubmitApproved(u, court, s1, s2);
        Is(await Tours.CancelTournamentAsync((await User("Admin")).Id, id, "Hai bên thỏa thuận", true, 50m), 200);
        Assert.Equal(new[] { 400_000m, 0m }, await WalletOf(u.Id));
        Assert.Equal(new[] { 95_000m, 0m }, await WalletOf(owner.Id));
    }

    [Fact, UT("CancelTournamentAsync", 'B', "Giải đã duyệt", "Admin hủy, rentRefundPercent = 150", "400", "Phần trăm hoàn tiền thuê sân phải từ 0 đến 100")]
    public async Task T3_adminCancel_badPercent()
    {
        var (_, _, court, s1, s2) = await RentSetup(); var u = await Organizer();
        var id = await SubmitApproved(u, court, s1, s2);
        Is(await Tours.CancelTournamentAsync((await User("Admin")).Id, id, "x", true, 150m), 400, "từ 0 đến 100");
    }

    [Fact, UT("TournamentRentalHelper.SettleAsync", 'N', "Ca thuê 100.000 còn 10 giờ nữa (mốc hủy 0%)", "Chốt với minRefundPercent = 50",
        "Hoàn BTC 50.000, chủ sân nhận 50.000 - 5%")]
    public async Task T8_minRefundFloor()
    {
        var (owner, _, court, s1, s2) = await RentSetup(); var u = await Organizer();
        var id = await SubmitApproved(u, court, s1, s2);
        await using (var db0 = Db())
            await db0.CourtSlots.Where(s => s.Id == s1.Id)
                .ExecuteUpdateAsync(x => x.SetProperty(s => s.StartTime, DateTimeOffset.UtcNow.AddHours(10)).SetProperty(s => s.EndTime, DateTimeOffset.UtcNow.AddHours(11)));
        var scope = Fx.Provider.CreateScope().ServiceProvider;
        var db = scope.GetRequiredService<SEP490_SPORTNEXUS_BE.Repositories.ApplicationDbContext>();
        await using var tx = await db.Database.BeginTransactionAsync();
        var rentals = await TournamentRentalHelper.HeldAsync(db, id, new List<Guid> { s1.Id });
        var (refunded, earning) = await TournamentRentalHelper.SettleAsync(db, scope.GetRequiredService<IWalletRepository>(),
            scope.GetRequiredService<IConfiguration>(), rentals, DateTimeOffset.UtcNow, null, 50m);
        await db.SaveChangesAsync(); await tx.CommitAsync();
        Assert.Equal(50_000m, refunded);
        Assert.Equal(47_500m, earning);
        Assert.Equal(new[] { 47_500m, 0m }, await WalletOf(owner.Id));
    }

    async Task FinishFinal(Guid tour, Account organizer)
    {
        Is(await Tours.RegisterTournamentAsync((await User(balance: 500_000)).Id, tour, null), 200);
        Is(await Tours.RegisterTournamentAsync((await User(balance: 500_000)).Id, tour, null), 200);
        Is(await Tours.GenerateBracketAsync(tour, organizer.Id), 200);
        Guid m; await using (var db = Db()) m = await db.BracketMatches.Where(x => x.TournamentId == tour).Select(x => x.Id).FirstAsync();
        Is(await Tours.UpdateScoreAndAdvanceAsync(organizer.Id, m, new() { ScoreP1 = 3, ScoreP2 = 1 }), 200);
    }

    [Fact, UT("UpdateScoreAndAdvanceAsync", 'N', "Giải người ngoài đã duyệt, BTC thuê 2 ca 200.000 chưa tới giờ", "Nhập chung kết sớm",
        "200; 2 ca vẫn giữ cho giải, không hoàn tiền thuê (tiền về chủ sân khi ca qua giờ)")]
    public async Task FinishedEarly_externalOrganizer_keepsRentedSlots()
    {
        var (owner, _, court, s1, s2) = await RentSetup(); var u = await Organizer();
        var id = await SubmitApproved(u, court, s1, s2);
        await FinishFinal(id, u);
        foreach (var sl in new[] { s1, s2 })
        {
            var after = await SlotOf(sl.Id);
            Assert.Equal(CourtSlotStatus.Reserved, after.Status); Assert.Equal(id, after.TournamentId);
        }
        Assert.Equal(200_000m, (await WalletOf(u.Id))[1]);
        Is(await Svc<ITournamentCourtService>().ReleaseAsync(owner.Id, id, new() { CourtIds = new() { court.Id } }), 400, "chủ sân không tự trả được");
    }

    [Fact, UT("UpdateScoreAndAdvanceAsync", 'N', "Giải chủ sân tự tổ chức, ca giữ cho giải chưa tới giờ", "Nhập chung kết sớm", "200; ca mở lại cho khách đặt")]
    public async Task FinishedEarly_ownerTournament_releasesSlots()
    {
        var (o, f, s, c, m, _, _) = await Bracket();
        var sl = await Slot(await Court(f, s), Hour(72), status: CourtSlotStatus.Reserved);
        await using (var db = Db()) { (await db.CourtSlots.FindAsync(sl.Id))!.TournamentId = c; await db.SaveChangesAsync(); }
        Is(await Tours.UpdateScoreAndAdvanceAsync(o.Id, m, new() { ScoreP1 = 3, ScoreP2 = 1 }), 200);
        var after = await SlotOf(sl.Id);
        Assert.Equal(CourtSlotStatus.Available, after.Status); Assert.Null(after.TournamentId);
    }

    // ---------------- Doanh thu

    [Fact, UT("GetRevenueStatsAsync / GetDashboardAsync", 'N', "2 ca thuê giải 100.000 đã đá xong, chủ sân nhận 190.000", "Chủ sân xem thống kê",
        "revenue-stats có nguồn TOURNAMENT_RENT = 190.000; dashboard tournamentRentRevenue = walletRevenue = 190.000")]
    public async Task D1_rentIncludedInRevenue()
    {
        var (owner, _, court, s1, s2) = await RentSetup(); var u = await Organizer();
        await SubmitApproved(u, court, s1, s2);
        await MoveSlotsToPast(s1.Id, s2.Id);
        await Tours.ProcessDueAsync(DateTimeOffset.UtcNow);
        var dash = Svc<IOwnerDashboardService>();
        var stats = await dash.GetRevenueStatsAsync(owner.Id, new());
        Is(stats, 200);
        Assert.Equal(190_000m, stats.Data!.RevenueBySource.Single(x => x.Source == RevenueStats.SourceTournamentRent).Revenue);
        Assert.Equal(190_000m, stats.Data.TotalRevenue);
        Assert.Equal(0m, stats.Data.Expenses!.Total);
        var d = await dash.GetDashboardAsync(owner.Id, new());
        Is(d, 200);
        Assert.Equal(190_000m, d.Data!.TournamentRentRevenue);
        Assert.Equal(190_000m, d.Data.WalletRevenue);
    }

    // ---------------- Gói đẩy tin

    async Task<Guid> Package(string type, decimal price = 70_000, int days = 7) =>
        (await Svc<IPromotionService>().CreatePackageAsync(new() { Name = Uniq("Gói "), TargetType = type, DurationDays = days, Price = price })).Data!.Id;

    [Fact, UT("PurchaseAsync + CancelTournamentAsync", 'N', "Chủ sân mua gói 7 ngày 70.000 đẩy giải của mình", "Hủy giải ngay sau đó",
        "Hoàn gần đủ 70.000 về ví chủ sân; lượt đẩy tin CANCELLED, giải không còn được đẩy")]
    public async Task P1_cancelTournament_refundsPromotion()
    {
        var (o, _, _, tour) = await Tour();
        Is(await Svc<IPromotionService>().PurchaseAsync(o.Id, new() { PackageId = await Package("TOURNAMENT"), TargetId = tour }), 201);
        Assert.Equal(930_000m, (await WalletOf(o.Id))[0]);
        Is(await Tours.CancelTournamentAsync(o.Id, tour, "Đổi kế hoạch"), 200);
        Assert.True((await WalletOf(o.Id))[0] >= 999_999m);
        var mine = await Svc<IPromotionService>().GetPromotionsAsync(o.Id, null, false, 1, 20);
        var p = Assert.Single(mine.Data!.Items);
        Assert.Equal("CANCELLED", p.Status);
        Assert.Equal("CANCELLED", p.TargetStatus);
        Assert.True(p.RefundedAmount >= 69_999m);
    }

    [Fact, UT("PurchaseAsync", 'A', "Giải của chủ sân đang chờ Admin duyệt", "Mua gói đẩy giải", "400; không trừ ví", "chưa được Quản trị viên duyệt")]
    public async Task P2_pendingTournament_rejected()
    {
        var o = await Owner(balance: 1_000_000); var f = await Facility(o);
        var r = await Tours.CreateTournamentAsync(o.Id, new()
        {
            FacilityId = f.Id, CategoryId = (await TeamSport()).Id, Name = Uniq("Giải "), StartDate = Now.AddDays(7),
            CategoryType = TournamentCategoryType.SINGLES, MaxParticipants = 4
        });
        Is(r, 201);
        Is(await Svc<IPromotionService>().PurchaseAsync(o.Id, new() { PackageId = await Package("TOURNAMENT"), TargetId = TournamentIdOf(r) }), 400, "chưa được Quản trị viên duyệt");
        Assert.Equal(1_000_000m, (await WalletOf(o.Id))[0]);
    }

    [Fact, UT("GetPromotionsAsync", 'B', "", "targetType = \"USER\"", "400", "targetType chỉ nhận")]
    public async Task P4_badTargetType() =>
        Is(await Svc<IPromotionService>().GetPromotionsAsync(null, "USER", false, 1, 20), 400, "targetType chỉ nhận");

    // ---------------- Khiếu nại

    async Task<(Account owner, Account player, Guid booking)> PlayedBooking()
    {
        var (o, _, c, _) = await Venue(); var p = await User(balance: 500_000); var sl = await Slot(c, Min(20));
        var bs = Svc<IBookingService>();
        Is(await bs.CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id }), 201);
        Guid b; await using (var db = Db()) b = await db.Bookings.Where(x => x.CourtSlotId == sl.Id).Select(x => x.Id).FirstAsync();
        Is(await bs.OwnerManualCheckInAsync(o.Id, b, new()), 200);
        return (o, p, b);
    }

    [Fact, UT("AdminResolveReportAsync", 'N', "Đơn đã check-in (đã chơi) bị khiếu nại", "Admin REFUND 50%",
        "Khách được hoàn 50.000; đơn giữ trạng thái CHECKED_IN, không tạo bản ghi hủy")]
    public async Task K3_playedBooking_keepsStatus()
    {
        var (_, p, b) = await PlayedBooking();
        var r = await Reports.CreateReportAsync(p.Id, new() { TargetType = "BOOKING", BookingId = b, Reason = "Sân hỏng", Description = "Đèn hỏng giữa giờ" });
        Is(r, 201);
        Is(await Reports.AdminResolveReportAsync((await User("Admin")).Id, r.Data!.Id, new() { Decision = "REFUND", RefundPercentage = 50, AdminNote = "Hoàn một nửa" }), 200);
        await using var db = Db();
        var bk = await db.Bookings.AsNoTracking().FirstAsync(x => x.Id == b);
        Assert.Equal(BookingStatus.CHECKED_IN, bk.Status);
        Assert.Equal(50_000m, bk.RefundedAmount);
        Assert.False(await db.BookingCancellations.AnyAsync(c => c.BookingId == b));
        Assert.Equal(450_000m, (await WalletOf(p.Id))[0]);
    }

    [Fact, UT("AdminResolveReportAsync", 'A', "Đơn đã giải quyết", "Admin phân xử lần 2", "409", "đã được giải quyết")]
    public async Task K1_resolveTwice_conflict()
    {
        var (_, p, b) = await PlayedBooking();
        var r = await Reports.CreateReportAsync(p.Id, new() { TargetType = "BOOKING", BookingId = b, Reason = "Sân hỏng", Description = "x" });
        var admin = (await User("Admin")).Id;
        Is(await Reports.AdminResolveReportAsync(admin, r.Data!.Id, new() { Decision = "REJECT", AdminNote = "Không có cơ sở" }), 200);
        Is(await Reports.AdminResolveReportAsync(admin, r.Data!.Id, new() { Decision = "REFUND", AdminNote = "x" }), 409, "đã được giải quyết");
    }

    [Fact, UT("OwnerAcceptRefundAsync", 'A', "Đơn vãng lai (WALKIN|) bị khiếu nại", "Chủ sân đồng ý hoàn", "400; detail có isWalkInBooking = true", "vãng lai")]
    public async Task K4_walkIn_refundBlocked()
    {
        var (o, p, b) = await PlayedBooking();
        var r = await Reports.CreateReportAsync(p.Id, new() { TargetType = "BOOKING", BookingId = b, Reason = "Sân hỏng", Description = "x" });
        await using (var db = Db()) await db.Bookings.Where(x => x.Id == b).ExecuteUpdateAsync(x => x.SetProperty(y => y.DynamicQRCode, "WALKIN|test"));
        Is(await Reports.OwnerAcceptRefundAsync(o.Id, r.Data!.Id, null), 400, "vãng lai");
        var detail = await Reports.GetOwnerReportDetailAsync(o.Id, r.Data!.Id);
        Assert.True(detail.Data!.IsWalkInBooking);
        Assert.NotNull(detail.Data.OwnerResponseDeadline);
        Assert.False(detail.Data.IsOwnerResponseOverdue);
    }

    [Fact, UT("CreateReportAsync", 'A', "Đơn đã hủy 2 ngày trước, ca đã qua", "Khách khiếu nại", "400", "Đã quá hạn khiếu nại đơn đặt sân đã hủy")]
    public async Task K2_cancelledBooking_windowApplies()
    {
        var (_, _, c, _) = await Venue(); var p = await User(balance: 500_000); var sl = await Slot(c, Hour(240));
        var bs = Svc<IBookingService>();
        Is(await bs.CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id }), 201);
        Guid b; await using (var db = Db()) b = await db.Bookings.Where(x => x.CourtSlotId == sl.Id).Select(x => x.Id).FirstAsync();
        Is(await bs.CancelBookingAsync(b, p.Id, null), 200);
        await using (var db = Db())
        {
            await db.BookingCancellations.Where(x => x.BookingId == b).ExecuteUpdateAsync(x => x.SetProperty(y => y.CreatedAt, DateTimeOffset.UtcNow.AddDays(-2)));
            await db.CourtSlots.Where(x => x.Id == sl.Id).ExecuteUpdateAsync(x => x.SetProperty(y => y.StartTime, DateTimeOffset.UtcNow.AddDays(-3)).SetProperty(y => y.EndTime, DateTimeOffset.UtcNow.AddDays(-3).AddHours(1)));
        }
        Is(await Reports.CreateReportAsync(p.Id, new() { TargetType = "BOOKING", BookingId = b, Reason = "Hủy sai", Description = "x" }), 400, "đã hủy");
    }

    // ---------------- Đánh giá

    async Task<(Account owner, Account player, Guid review)> ReviewOf()
    {
        var (o, f, _, _) = await Venue(); var p = await User();
        var r = await Add(new FacilityReview { Id = Guid.NewGuid(), FacilityId = f.Id, UserId = p.Id, Rating = 1, Comment = "Sân tệ" });
        return (o, p, r.Id);
    }

    [Fact, UT("CreateReportAsync + AdminResolveReportAsync", 'N', "Đánh giá 1 sao tại cơ sở của chủ sân", "Chủ sân báo cáo FACILITY_REVIEW; Admin RESOLVE_NO_REFUND",
        "201; đánh giá bị ẩn, người viết được báo")]
    public async Task R1_ownerReportsReview_hiddenByAdmin()
    {
        var (o, p, review) = await ReviewOf();
        var r = await Reports.CreateReportAsync(o.Id, new() { TargetType = "FACILITY_REVIEW", TargetObjectId = review, Reason = "FAKE_OR_ABUSIVE_REVIEW", Description = "Chưa từng đến sân" });
        Is(r, 201);
        Is(await Reports.CreateReportAsync(o.Id, new() { TargetType = "FACILITY_REVIEW", TargetObjectId = review, Reason = "x", Description = "x" }), 400, "đang chờ xử lý");
        Is(await Reports.AdminResolveReportAsync((await User("Admin")).Id, r.Data!.Id, new() { Decision = "RESOLVE_NO_REFUND", AdminNote = "Đánh giá sai sự thật" }), 200);
        await using var db = Db();
        Assert.True((await db.FacilityReviews.AsNoTracking().FirstAsync(x => x.Id == review)).IsHidden);
        Assert.True(await db.NotificationLogs.AnyAsync(n => n.UserId == p.Id && n.Title == "Đánh giá của bạn đã bị ẩn"));
    }

    [Fact, UT("CreateReportAsync", 'A', "Đánh giá thuộc cơ sở khác", "Chủ sân khác báo cáo", "403", "Chỉ chủ cơ sở")]
    public async Task R1_otherOwner_forbidden()
    {
        var (_, _, review) = await ReviewOf(); var other = await Owner();
        Is(await Reports.CreateReportAsync(other.Id, new() { TargetType = "FACILITY_REVIEW", TargetObjectId = review, Reason = "x", Description = "x" }), 403, "Chỉ chủ cơ sở");
    }

    [Fact, UT("ReplyAsync", 'N', "Đánh giá chưa phản hồi", "Chủ sân phản hồi", "201; người viết nhận thông báo")]
    public async Task R2_reply_notifiesReviewer()
    {
        var (o, p, review) = await ReviewOf();
        Is(await Svc<IOwnerFacilityReviewService>().ReplyAsync(o.Id, review, new() { Reply = "Cảm ơn góp ý" }), 201);
        await using var db = Db();
        Assert.True(await db.NotificationLogs.AnyAsync(n => n.UserId == p.Id && n.Title == "Chủ sân đã phản hồi đánh giá của bạn"));
    }

    [Fact, UT("CreateAsync (FacilityReview)", 'A', "Người chơi đã check-in, check-out và đã xóa đánh giá của đơn này", "Đánh giá lại cùng đơn", "400", "Bạn đã xóa đánh giá của lượt chơi này nên không thể đánh giá lại.")]
    public async Task R4_deleted_cannotReviewSameBookingAgain()
    {
        var (o, f, c, _) = await Venue(); var p = await User(balance: 500_000); var sl = await Slot(c, Min(20));
        var bs = Svc<IBookingService>();
        Is(await bs.CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id }), 201);
        Guid b; await using (var db = Db()) b = await db.Bookings.Where(x => x.CourtSlotId == sl.Id).Select(x => x.Id).FirstAsync();
        Is(await bs.OwnerManualCheckInAsync(o.Id, b, new()), 200);
        await using (var db = Db())
        {
            foreach (var l in await db.CheckInLogs.Where(l => l.BookingParticipant!.BookingId == b).ToListAsync()) l.CheckedOutAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
        }
        var rs = Svc<IFacilityReviewService>();
        var created = await rs.CreateAsync(p.Id, new() { BookingId = b, Rating = 5 });
        Is(created, 201);
        Is(await rs.DeleteAsync(p.Id, created.Data!.Id), 200);
        Is(await rs.CreateAsync(p.Id, new() { BookingId = b, Rating = 1 }), 400, "không thể đánh giá lại");
    }

    // ---------------- Rút tiền

    [Fact, UT("GetConfigAsync (withdrawals/config)", 'N', "Chủ sân ví 100.000 chưa lưu tài khoản ngân hàng", "", "200; minAmount 50.000, fee 0, canWithdraw = false, NO_BANK_ACCOUNT")]
    public async Task W4_config_noBankAccount()
    {
        var o = await Owner(balance: 100_000);
        var r = await Svc<IWithdrawalService>().GetConfigAsync(o.Id);
        Is(r, 200);
        Assert.Equal(50_000m, r.Data!.MinAmount);
        Assert.Equal(0m, r.Data.Fee);
        Assert.False(r.Data.CanWithdraw);
        Assert.Equal("NO_BANK_ACCOUNT", r.Data.BlockedCode);
    }

    [Fact, UT("GetConfigAsync (withdrawals/config)", 'N', "Chủ sân ví 100.000 đã lưu tài khoản ngân hàng", "", "200; canWithdraw = true")]
    public async Task W4_config_ok()
    {
        var o = await Owner(balance: 100_000);
        Is(await Svc<IWithdrawalService>().UpdateBankAccountAsync(o.Id, new() { BankName = "VCB", BankAccountNumber = "0123456789", BankAccountHolder = "Nguyen Van A" }), 200);
        var r = await Svc<IWithdrawalService>().GetConfigAsync(o.Id);
        Assert.True(r.Data!.CanWithdraw);
        Assert.Null(r.Data.BlockedCode);
    }
}
