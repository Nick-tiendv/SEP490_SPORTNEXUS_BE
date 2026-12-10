using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Socials;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.System;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Implementations;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Các case của đợt sửa luồng Tài chính & Kiểm duyệt của Admin (docs/TAI_CHINH_KIEM_DUYET_ADMIN.md)</summary>
public class AdminFinanceFixTests(DbFixture fx) : ReviewBase(fx)
{
    IAdminWalletService Wallet => Svc<IAdminWalletService>();
    IWithdrawalService Wd => Svc<IWithdrawalService>();
    IPromotionService Promo => Svc<IPromotionService>();
    IVoucherService Vc => Svc<IVoucherService>();
    IReportService Rp => Svc<IReportService>();

    /// <summary>Người chơi đặt ca sau 48h (100.000đ), khiếu nại đơn đó</summary>
    /// <summary>settled = true: ca đã chơi xong và tiền đã chuyển cho chủ sân trước khi khiếu nại</summary>
    async Task<(Account owner, Account player, Guid booking, Guid slot, Guid report)> BookingReport(bool settled = false)
    {
        var (o, _, c, _) = await Venue(); var p = await User(balance: 500_000); var sl = await Slot(c, Hour(48));
        Is(await Svc<IBookingService>().CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id }), 201);
        Guid b; await using (var db = Db()) b = await db.Bookings.Where(x => x.CourtSlotId == sl.Id).Select(x => x.Id).FirstAsync();
        if (settled)
        {
            await using (var db = Db()) { var s = await db.CourtSlots.FindAsync(sl.Id); s!.StartTime = Now.AddHours(-30); s.EndTime = Now.AddHours(-29); await db.SaveChangesAsync(); }
            Assert.True(await Svc<IBookingSettlementService>().SettleDueAsync(Now) >= 1);
            // Đã quá hạn khiếu nại qua API: ghi thẳng khiếu nại (vd khách khiếu nại muộn qua hotline, Admin tạo hộ)
            var late = await Add(new SystemReport { Id = Guid.NewGuid(), ReporterId = p.Id, TargetType = ReportTargetType.BOOKING, BookingId = b, Reason = "Sân hỏng", Description = "Đèn không sáng" });
            return (o, p, b, sl.Id, late.Id);
        }
        var r = await Rp.CreateReportAsync(p.Id, new() { TargetType = "BOOKING", BookingId = b, Reason = "Sân hỏng", Description = "Đèn không sáng" });
        Is(r, 201);
        return (o, p, b, sl.Id, r.Data!.Id);
    }

    /// <summary>Chủ sân có tài khoản ngân hàng và yêu cầu rút 100.000 đang chờ</summary>
    async Task<(Account owner, Guid withdrawal)> PendingWithdrawal()
    {
        var o = await Owner(balance: 300_000);
        await using (var db = Db())
        {
            var a = await db.Accounts.FindAsync(o.Id);
            a!.BankName = "VCB"; a.BankAccountNumber = "0123456789"; a.BankAccountHolder = "NGUYEN VAN A";
            await db.SaveChangesAsync();
        }
        var r = await Wd.CreateAsync(o.Id, new() { Amount = 100_000 });
        Is(r, 201);
        return (o, r.Data!.Id);
    }

    // ---------------- TT-1: chốt % hoa hồng theo đơn
    [Fact, UT("AdminResolveReportAsync", 'N', "Đơn 100.000đ đã chuyển tiền cho chủ sân lúc hoa hồng 5% (chủ sân nhận 95.000đ); sau đó Admin đổi hoa hồng 10%",
        "Admin REFUND 50%", "Chủ sân còn 45.000đ (phí 5% đã chốt trên giá gốc 100.000đ), PlatformFeePercent = 5")]
    public async Task Refund_afterCommissionChange_keepsLockedPercent()
    {
        var admin = await User("Admin");
        var (_, _, b, _, report) = await BookingReport(settled: true);
        await using (var db = Db()) { var bk = await db.Bookings.FindAsync(b); Assert.Equal(5m, bk!.PlatformFeePercent); Assert.Equal(95_000m, bk.OwnerEarning); }

        Is(await Wallet.UpdateCommissionAsync(admin.Id, new() { BookingFeePercent = 10 }), 200);
        try
        {
            Is(await Rp.AdminResolveReportAsync(admin.Id, report, new() { Decision = "REFUND", AdminNote = "Đèn hỏng", RefundPercentage = 50 }), 200);
            await using var db = Db();
            var bk = await db.Bookings.FindAsync(b);
            Assert.Equal(45_000m, bk!.OwnerEarning);
            Assert.Equal(5_000m, bk.PlatformFee);
            Assert.Equal(5m, bk.PlatformFeePercent);
        }
        finally { await Wallet.UpdateCommissionAsync(admin.Id, new() { BookingFeePercent = 5 }); }
    }

    [Fact, UT("UpdateCommissionAsync", 'N', "Hoa hồng đang 5%", "BookingFeePercent = 7", "200; ghi AuditLog UPDATE_BOOKING_FEE_PERCENT")]
    public async Task UpdateCommission_writesAudit()
    {
        var admin = await User("Admin");
        Is(await Wallet.UpdateCommissionAsync(admin.Id, new() { BookingFeePercent = 7 }), 200, "giữ % cũ");
        await Wallet.UpdateCommissionAsync(admin.Id, new() { BookingFeePercent = 5 });
        await using var db = Db();
        Assert.True(await db.AuditLogs.AnyAsync(a => a.UserId == admin.Id && a.Action == "UPDATE_BOOKING_FEE_PERCENT"));
    }

    // ---------------- TT-2: Ví Nền Tảng
    [Fact, UT("GetWalletsAsync / ReconcileAsync", 'N', "Ví Nền Tảng âm 50.000 do trả tiền bù voucher", "negative = true; đối soát ví hệ thống",
        "Danh sách ví âm không có ví hệ thống; đối soát chỉ cảnh báo SYSTEM_WALLET_SUBSIDY, không lỗi NEGATIVE_BALANCE")]
    public async Task SystemWallet_notReportedAsNegative()
    {
        await using (var db = Db())
        {
            var w = await db.Wallets.FirstOrDefaultAsync(x => x.UserId == SystemAccount.Id);
            if (w == null) { w = new Wallet { Id = Guid.NewGuid(), UserId = SystemAccount.Id }; db.Wallets.Add(w); }
            w.Balance = -50_000;
            await db.SaveChangesAsync();
        }
        var list = await Wallet.GetWalletsAsync(new() { Negative = true, PageSize = 100 });
        Assert.DoesNotContain(list.Data!.Items, i => i.UserId == SystemAccount.Id);
        var detail = await Wallet.GetWalletDetailAsync(SystemAccount.Id);
        Assert.True(detail.Data!.IsSystem);

        var rec = await Svc<IWalletReconciliationService>().ReconcileAsync(SystemAccount.Id, true);
        var item = Assert.Single(rec.Data!.Wallets);
        Assert.True(item.IsSystem);
        Assert.Contains(item.Issues, i => i.Code == "SYSTEM_WALLET_SUBSIDY" && i.Severity == "WARNING");
        Assert.DoesNotContain(item.Issues, i => i.Code == "NEGATIVE_BALANCE");
    }

    // ---------------- TT-3: hoàn tiền đặt sân không gồm trả lại rút tiền
    [Fact, UT("GetStatisticsAsync", 'N', "Yêu cầu rút 100.000 bị Admin từ chối hôm nay", "Thống kê hôm nay",
        "BookingRefunds không đổi; WithdrawalReturns tăng 100.000")]
    public async Task Statistics_withdrawalReturn_notBookingRefund()
    {
        var before = (await Wallet.GetStatisticsAsync(null, null)).Data!;
        var (_, id) = await PendingWithdrawal();
        Is(await Wd.RejectAsync((await User("Admin")).Id, id, new() { Reason = "Sai tên" }), 200);
        var after = (await Wallet.GetStatisticsAsync(null, null)).Data!;
        Assert.Equal(before.BookingRefunds, after.BookingRefunds);
        Assert.Equal(before.WithdrawalReturns + 100_000m, after.WithdrawalReturns);
        Assert.Equal(before.ByDay.Sum(d => d.Refunds), after.ByDay.Sum(d => d.Refunds));
    }

    // ---------------- TT-5, TT-7, TT-8: rút tiền
    [Fact, UT("CompleteAsync", 'A', "Yêu cầu rút chờ xử lý, tài khoản người rút bị khóa", "Admin xác nhận đã chuyển", "400; tiền vẫn bị giữ", "Tài khoản người rút đang bị khóa")]
    public async Task CompleteWithdrawal_lockedUser_400()
    {
        var (o, id) = await PendingWithdrawal();
        await using (var db = Db()) { var a = await db.Accounts.FindAsync(o.Id); a!.IsActive = false; await db.SaveChangesAsync(); }
        Is(await Wd.CompleteAsync((await User("Admin")).Id, id, new() { BankTransactionRef = Uniq("FT") }), 400, "đang bị khóa");
        var list = (await Wd.GetAllAsync(new() { UserId = o.Id })).Data!.Items;
        Assert.False(Assert.Single(list).UserIsActive);
    }

    [Fact, UT("CompleteAsync", 'A', "Yêu cầu rút chờ xử lý, chủ sân có cơ sở đang tạm ngưng", "Admin xác nhận đã chuyển", "400", "cơ sở đang tạm ngưng")]
    public async Task CompleteWithdrawal_suspendedFacility_400()
    {
        var (o, id) = await PendingWithdrawal();
        var f = await Facility(o);
        await using (var db = Db()) { var x = await db.Facilities.FindAsync(f.Id); x!.IsSuspended = true; await db.SaveChangesAsync(); }
        Assert.True(Assert.Single((await Wd.GetAllAsync(new() { UserId = o.Id })).Data!.Items).FacilitySuspended);
        Is(await Wd.CompleteAsync((await User("Admin")).Id, id, new() { BankTransactionRef = Uniq("FT") }), 400, "tạm ngưng");
    }

    [Fact, UT("CompleteAsync", 'A', "Mã CK FT123 đã dùng cho 1 yêu cầu đã chuyển", "Xác nhận yêu cầu khác với mã FT123", "400", "đã được dùng")]
    public async Task CompleteWithdrawal_duplicateRef_400()
    {
        var admin = await User("Admin"); var reference = Uniq("FT");
        var (_, a) = await PendingWithdrawal(); var (_, b) = await PendingWithdrawal();
        Is(await Wd.CompleteAsync(admin.Id, a, new() { BankTransactionRef = reference }), 200);
        Is(await Wd.CompleteAsync(admin.Id, b, new() { BankTransactionRef = reference }), 400, "đã được dùng");
        var done = Assert.Single((await Wd.GetAllAsync(new() { Status = "COMPLETED", Keyword = null, UserId = null, PageSize = 100 })).Data!.Items, w => w.Id == a);
        Assert.Equal(admin.FullName, done.ProcessedByName);
    }

    [Fact, UT("GetAllAsync", 'A', "", "FromDate > ToDate", "400", "Ngày bắt đầu không được sau ngày kết thúc")]
    public async Task Withdrawals_badDateRange_400() =>
        Is(await Wd.GetAllAsync(new() { FromDate = DateTime.Today, ToDate = DateTime.Today.AddDays(-1) }), 400, "Ngày bắt đầu");

    // ---------------- PR-1, PR-2, PR-5, PR-6: gói quảng bá
    async Task<Guid> Package(string type = "FACILITY") =>
        (await Promo.CreatePackageAsync(new() { Name = Uniq("Gói "), TargetType = type, DurationDays = 7, Price = 70_000 })).Data!.Id;

    async Task<(Account owner, Guid facility, Guid promotion)> Promoted()
    {
        var o = await Owner(balance: 500_000); var f = await Facility(o);
        var r = await Promo.PurchaseAsync(o.Id, new() { PackageId = await Package(), TargetId = f.Id });
        Is(r, 201);
        return (o, f.Id, r.Data!.Id);
    }

    [Fact, UT("EndPromotionAsync", 'N', "Lượt đẩy tin 7 ngày 70.000 vừa mua", "Admin gỡ kèm lý do", "200; hoàn ~70.000 về ví chủ sân, trạng thái CANCELLED, chủ sân nhận thông báo; gỡ lần 2 → 400")]
    public async Task EndPromotion_refundsAndNotifies()
    {
        var (o, _, id) = await Promoted();
        var admin = await User("Admin");
        Is(await Promo.EndPromotionAsync(admin.Id, id, new() { Reason = "" }), 400, "lý do");
        var r = await Promo.EndPromotionAsync(admin.Id, id, new() { Reason = "Ảnh quảng cáo sai sự thật" });
        Is(r, 200, "hoàn");
        Assert.Equal("CANCELLED", r.Data!.Status);
        Assert.True(r.Data.RefundedAmount >= 69_000);
        Assert.Equal(500_000m - 70_000m + r.Data.RefundedAmount, (await WalletOf(o.Id))[0]);
        await using (var db = Db()) Assert.True(await db.NotificationLogs.AnyAsync(n => n.UserId == o.Id && n.ReferenceId == id && n.ReferenceType == NotificationReferenceTypes.Promotion));
        Is(await Promo.EndPromotionAsync(admin.Id, id, new() { Reason = "Lần 2" }), 400, "đã hết hạn");
        var page = (await Promo.GetPromotionsAsync(o.Id, null, false, 1, 20, "CANCELLED")).Data!;
        Assert.Single(page.Items);
        Assert.Equal(1, page.Summary.Cancelled);
    }

    [Fact, UT("ActiveTargetIds", 'N', "Cơ sở đang được đẩy tin bị tạm ngưng do khiếu nại", "", "Cơ sở không còn trong danh sách đang đẩy tin")]
    public async Task SuspendedFacility_notPromoted()
    {
        var (_, f, _) = await Promoted();
        await using (var db = Db()) Assert.True(await PromotionService.ActiveTargetIds(db, PromotionService.Facility).ContainsAsync(f));
        await using (var db = Db()) { var x = await db.Facilities.FindAsync(f); x!.IsSuspended = true; await db.SaveChangesAsync(); }
        await using (var db = Db()) Assert.False(await PromotionService.ActiveTargetIds(db, PromotionService.Facility).ContainsAsync(f));
    }

    [Fact, UT("UpdatePackageAsync", 'A', "Gói FACILITY đã có lượt bán", "Đổi TargetType = TOURNAMENT", "400", "không thể đổi loại áp dụng")]
    public async Task UpdatePackage_changeTypeAfterSale_400()
    {
        var o = await Owner(balance: 500_000); var f = await Facility(o); var pkg = await Package();
        Is(await Promo.PurchaseAsync(o.Id, new() { PackageId = pkg, TargetId = f.Id }), 201);
        Is(await Promo.UpdatePackageAsync(pkg, new() { Name = "Gói giải", TargetType = "TOURNAMENT", DurationDays = 7, Price = 70_000 }), 400, "không thể đổi loại");
        Is(await Promo.UpdatePackageAsync(pkg, new() { Name = "Gói cơ sở mới", TargetType = "FACILITY", DurationDays = 7, Price = 80_000 }), 200);
    }

    [Fact, UT("GetPromotionsAsync", 'N', "Chủ sân có 1 lượt đang chạy", "status = ACTIVE; status = abc", "200 + summary.Active = 1, NetRevenue = 70.000; status sai → 400")]
    public async Task Promotions_statusFilterAndSummary()
    {
        var (o, _, _) = await Promoted();
        var page = (await Promo.GetPromotionsAsync(o.Id, null, false, 1, 20, "ACTIVE")).Data!;
        Assert.Single(page.Items);
        Assert.Equal(1, page.Summary.Active);
        Assert.Equal(70_000m, page.Summary.NetRevenue);
        Is(await Promo.GetPromotionsAsync(o.Id, null, false, 1, 20, "abc"), 400, "status chỉ nhận");
    }

    // ---------------- VC-1, VC-2, VC-4: mã giảm giá
    [Fact, UT("CreateAsync (voucher)", 'N', "Người chơi đang hoạt động", "Admin tặng mã 10%", "201; lưu CreatedById, người chơi nhận thông báo VOUCHER")]
    public async Task CreateVoucher_notifiesAndRecordsAdmin()
    {
        var admin = await User("Admin"); var p = await User();
        var r = await Vc.CreateAsync(new() { UserId = p.Id, DiscountPercent = 10, ExpiredDate = Now.AddDays(10) }, admin.Id);
        Is(r, 201);
        Assert.Equal(admin.Id, r.Data!.CreatedById);
        Assert.Equal(admin.FullName, r.Data.CreatedByName);
        await using var db = Db();
        Assert.True(await db.NotificationLogs.AnyAsync(n => n.UserId == p.Id && n.ReferenceId == r.Data.Id && n.ReferenceType == NotificationReferenceTypes.Voucher));
    }

    [Fact, UT("CreateAsync (voucher)", 'A', "Tài khoản chủ sân; tài khoản người chơi bị khóa", "Admin tặng mã", "400", "Chỉ tặng voucher cho tài khoản người chơi / đang bị khóa")]
    public async Task CreateVoucher_wrongRecipient_400()
    {
        Is(await Vc.CreateAsync(new() { UserId = (await Owner()).Id, DiscountPercent = 10, ExpiredDate = Now.AddDays(10) }), 400, "người chơi");
        Is(await Vc.CreateAsync(new() { UserId = (await User(active: false)).Id, DiscountPercent = 10, ExpiredDate = Now.AddDays(10) }), 400, "bị khóa");
    }

    [Fact, UT("GetAllAsync (voucher)", 'N', "Người chơi có 2 mã ACTIVE + 1 mã EXPIRED", "userId; keyword = SĐT; source = abc",
        "summary.Active = 2, Expired = 1 dù lọc status = ACTIVE; source sai → 400")]
    public async Task Vouchers_summaryAndFilters()
    {
        var p = await User();
        for (int i = 0; i < 2; i++) Is(await Vc.CreateAsync(new() { UserId = p.Id, DiscountPercent = 10, ExpiredDate = Now.AddDays(10) }), 201);
        Is(await Vc.CreateAsync(new() { UserId = p.Id, DiscountPercent = 10, Status = "EXPIRED", ExpiredDate = Now.AddDays(-1) }), 201);
        var page = (await Vc.GetAllAsync("ACTIVE", 1, 20, userId: p.Id)).Data!;
        Assert.Equal(2, page.TotalItems);
        Assert.Equal(2, page.Summary.Active); Assert.Equal(1, page.Summary.Expired);
        Assert.Equal(3, (await Vc.GetAllAsync(null, 1, 20, keyword: p.Phone)).Data!.TotalItems);
        Is(await Vc.GetAllAsync(null, 1, 20, source: "abc"), 400, "source chỉ nhận");
    }

    // Ghi đúng giá trị mặc định để không làm lệch các test chạy song song đang kiểm tra mã 10% / 5%
    [Fact, UT("UpdateSettingsAsync (voucher)", 'N', "% voucher tự động đang mặc định", "OwnerCancelPercent = 10, ForceMajeurePercent = 5, LfgHostCancelPercent = 5",
        "200; GetSettingsAsync trả 10 / 5 / 5, hạn 30 ngày, có UpdatedAt; ghi AuditLog UPDATE_VOUCHER_SETTINGS")]
    public async Task UpdateVoucherSettings_writesAudit()
    {
        var admin = await User("Admin");
        Is(await Vc.UpdateSettingsAsync(admin.Id, new() { OwnerCancelPercent = 10, ForceMajeurePercent = 5, LfgHostCancelPercent = 5 }), 200, "mã đã cấp giữ % cũ");
        var s = (await Vc.GetSettingsAsync()).Data!;
        Assert.Equal(10, s.OwnerCancelPercent); Assert.Equal(5, s.ForceMajeurePercent); Assert.Equal(5, s.LfgHostCancelPercent);
        Assert.Equal(30, s.ValidityDays);
        Assert.NotNull(s.UpdatedAt);
        await using var db = Db();
        Assert.True(await db.AuditLogs.AnyAsync(a => a.UserId == admin.Id && a.Action == "UPDATE_VOUCHER_SETTINGS"));
    }

    [Fact, UT("GetSettingsAsync (voucher)", 'N', "", "(không có tham số)", "200; trả % voucher hủy sân / bất khả kháng / chủ kèo hủy (1 - 100), hạn 30 ngày", "Success")]
    public async Task GetVoucherSettings_200()
    {
        var r = await Vc.GetSettingsAsync();
        Is(r, 200);
        Assert.InRange(r.Data!.OwnerCancelPercent, 1, 100); Assert.InRange(r.Data.ForceMajeurePercent, 1, 100);
        Assert.InRange(r.Data.LfgHostCancelPercent, 1, 100); Assert.Equal(30, r.Data.ValidityDays);
    }

    [Fact, UT("UpdateSettingsAsync (voucher)", 'A', "", "Không truyền mức nào; OwnerCancelPercent = 0; LfgHostCancelPercent = 101", "400", "ít nhất một mức / phải từ 1 đến 100")]
    public async Task UpdateVoucherSettings_invalid_400()
    {
        var admin = await User("Admin");
        Is(await Vc.UpdateSettingsAsync(admin.Id, new()), 400, "ít nhất một mức");
        Is(await Vc.UpdateSettingsAsync(admin.Id, new() { OwnerCancelPercent = 0 }), 400, "từ 1 đến 100");
        Is(await Vc.UpdateSettingsAsync(admin.Id, new() { LfgHostCancelPercent = 101 }), 400, "từ 1 đến 100");
    }

    // ---------------- RP: phân xử báo cáo
    [Fact, UT("AdminResolveReportAsync", 'A', "Khiếu nại trận vừa tạo, Ban tổ chức chưa xử lý, chưa chuyển Admin", "Admin REJECT", "400", "đang chờ Ban tổ chức xử lý")]
    public async Task ResolveMatch_notEscalated_400()
    {
        var p = await User();
        var r = await Add(new SystemReport { Id = Guid.NewGuid(), ReporterId = p.Id, TargetType = ReportTargetType.MATCH, TargetObjectId = Guid.NewGuid(), Reason = "WRONG_MATCH_RESULT", Description = "Sai tỉ số" });
        Is(await Rp.AdminResolveReportAsync((await User("Admin")).Id, r.Id, new() { Decision = "REJECT", AdminNote = "Giữ kết quả" }), 400, "Ban tổ chức");
    }

    [Fact, UT("AdminResolveReportAsync", 'A', "Khiếu nại đơn sắp diễn ra (còn hiệu lực)", "RESOLVE_NO_REFUND + LockSlotForMaintenance", "400; ca không bị khóa", "Đơn đặt sân vẫn còn hiệu lực")]
    public async Task ResolveNoRefund_lockSlotActiveBooking_400()
    {
        var (_, _, _, slot, report) = await BookingReport();
        Is(await Rp.AdminResolveReportAsync((await User("Admin")).Id, report, new() { Decision = "RESOLVE_NO_REFUND", AdminNote = "Khóa sửa đèn", LockSlotForMaintenance = true }), 400, "còn hiệu lực");
        await using var db = Db();
        Assert.NotEqual(CourtSlotStatus.Maintenance, (await db.CourtSlots.FindAsync(slot))!.Status);
    }

    [Fact, UT("AdminResolveReportAsync", 'A', "Đơn 100.000đ đã được hoàn 100.000đ trước đó", "REFUND 50%", "400", "không hoàn thêm được")]
    public async Task Refund_nothingMore_400()
    {
        var (_, _, b, _, report) = await BookingReport();
        await using (var db = Db()) { var bk = await db.Bookings.FindAsync(b); bk!.RefundedAmount = 100_000; await db.SaveChangesAsync(); }
        Is(await Rp.AdminResolveReportAsync((await User("Admin")).Id, report, new() { Decision = "REFUND", AdminNote = "Hoàn", RefundPercentage = 50 }), 400, "không hoàn thêm");
    }

    [Fact, UT("AdminResolveReportAsync", 'N', "Khiếu nại đơn đặt sân", "Admin REFUND 50%", "Thông báo chủ sân dùng nhãn tiếng Việt, không chứa enum RESOLVED_REFUNDED")]
    public async Task Resolve_ownerNotification_vietnameseLabel()
    {
        var (o, _, _, _, report) = await BookingReport();
        Is(await Rp.AdminResolveReportAsync((await User("Admin")).Id, report, new() { Decision = "REFUND", AdminNote = "Đèn hỏng", RefundPercentage = 50 }), 200);
        await using var db = Db();
        var n = await db.NotificationLogs.Where(x => x.UserId == o.Id && x.ReferenceId == report && x.Title.StartsWith("Kết quả phân xử")).FirstAsync();
        Assert.Contains("hoàn tiền", n.Title);
        Assert.DoesNotContain("RESOLVED_REFUNDED", n.Title + n.Body);
    }

    [Fact, UT("GetAdminReportsAsync / GetAdminReportStatisticsAsync", 'N', "1 khiếu nại PENDING + 1 ticket Fair Play đang treo điểm", "FairPlayHold = true; thống kê",
        "Lọc ra đúng ticket Fair Play; OpenCount = OpenReports = số PENDING + OWNER_RESPONDED")]
    public async Task Reports_fairPlayFilterAndOpenCounts()
    {
        await BookingReport();
        var target = await User();
        var ticket = await Add(new SystemReport { Id = Guid.NewGuid(), ReporterId = SystemAccount.Id, TargetType = ReportTargetType.USER, TargetUserId = target.Id, Reason = "Nghi dìm điểm", Description = "x", PendingFairPlayDelta = -5 });
        var hold = (await Rp.GetAdminReportsAsync(new() { FairPlayHold = true, PageSize = 100 })).Data!;
        Assert.Contains(hold.Items, i => i.Id == ticket.Id);
        Assert.All(hold.Items, i => Assert.NotNull(i.PendingFairPlayDelta));

        var all = (await Rp.GetAdminReportsAsync(new() { PageSize = 1 })).Data!;
        Assert.Single(all.Items);
        Assert.Equal(all.PendingCount + all.OwnerRespondedCount, all.OpenCount);
        var stats = (await Rp.GetAdminReportStatisticsAsync(new())).Data!;
        Assert.Equal(all.OpenCount, stats.OpenReports);
        Assert.Equal(all.TotalCount, stats.TotalReports);
    }

    // ---------------- RV-1, RV-2, RV-3: đánh giá
    [Fact, UT("HideAsync (đánh giá cơ sở)", 'N', "Chủ sân đã báo cáo đánh giá (FACILITY_REVIEW đang PENDING)", "Admin ẩn đánh giá ở tab Đánh giá",
        "Báo cáo chuyển RESOLVED_NO_REFUND, chủ sân nhận thông báo")]
    public async Task HideReview_closesOwnerReport()
    {
        var (o, _, _, review) = await Review(1);
        var rep = await Rp.CreateReportAsync(o.Id, new() { TargetType = "FACILITY_REVIEW", TargetObjectId = review, Reason = "Sai sự thật", Description = "Chưa từng chơi" });
        Is(rep, 201);
        Is(await Svc<IAdminFacilityReviewService>().HideAsync((await User("Admin")).Id, review, new() { Reason = "Ngôn từ xúc phạm" }), 200);
        await using var db = Db();
        var r = await db.SystemReports.FindAsync(rep.Data!.Id);
        Assert.Equal(ReportStatus.RESOLVED_NO_REFUND, r!.Status);
        Assert.True(await db.NotificationLogs.AnyAsync(n => n.UserId == o.Id && n.ReferenceId == r.Id && n.Title == "Báo cáo đánh giá của bạn đã được xử lý"));
    }

    [Fact, UT("SetRatingHiddenAsync", 'N', "Đánh giá Fair Play 1 sao, trận chưa chốt điểm", "Admin ẩn kèm lý do",
        "200; lưu HiddenAt / người ẩn, ContextSettled = false, người viết nhận thông báo")]
    public async Task HideFairPlayRating_recordsAndNotifies()
    {
        var reviewer = await User(); var reviewee = await User(); var admin = await User("Admin");
        var rating = await Add(new FairPlayRating { Id = Guid.NewGuid(), ReviewerId = reviewer.Id, RevieweeId = reviewee.Id, ContextId = Guid.NewGuid(), Score = 1, Comment = "Chửi bậy" });
        var r = await Svc<IAdminFairPlayService>().SetRatingHiddenAsync(admin.Id, rating.Id, true, "Đánh giá ác ý");
        Is(r, 200);
        Assert.False(r.Data!.ContextSettled);
        Assert.Equal(admin.FullName, r.Data.HiddenByName);
        Assert.NotNull(r.Data.HiddenAt);
        await using var db = Db();
        Assert.True(await db.NotificationLogs.AnyAsync(n => n.UserId == reviewer.Id && n.Title == "Đánh giá Fair Play của bạn đã bị ẩn"));
    }
}
