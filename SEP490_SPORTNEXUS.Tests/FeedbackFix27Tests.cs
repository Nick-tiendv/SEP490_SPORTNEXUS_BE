using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.Implementations;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Góp ý 26-27/11: trùng giờ, thiếu Điểm, kiểm tra QR, thống kê lý do hủy, giới hạn điểm, hồ sơ giải theo ô</summary>
public class FeedbackFix27Tests(DbFixture fx) : CheckInBase(fx)
{
    ICheckInService C => Svc<ICheckInService>();
    static object? P(object? o, string name) => o?.GetType().GetProperty(name)?.GetValue(o);

    [Fact, UT("CheckScheduleConflictsAsync", 'N', "Người chơi đã có đơn 1 ca", "Kiểm tra ca khác sân, trùng giờ", "200; hasConflict = true, có câu hỏi tiếp tục", "Bạn đã có suất đặt khung giờ này")]
    public async Task CheckScheduleConflictsAsync_01()
    {
        var (_, _, c1, _) = await Venue(); var (_, _, c2, _) = await Venue();
        var u = await User(balance: 500_000);
        var start = Hour(30);
        var s1 = await Slot(c1, start); var s2 = await Slot(c2, start);
        Is(await Booking.CreateBookingAsync(u.Id, new() { CourtSlotId = s1.Id }), 201);
        var r = await Booking.CheckScheduleConflictsAsync(u.Id, new() { CourtSlotId = s2.Id });
        Is(r, 200);
        Assert.True(r.Data!.HasConflict);
        Assert.Contains("Bạn đã có suất đặt khung giờ này", r.Data.Message);
        Assert.Single(r.Data.Conflicts);
    }

    [Fact, UT("CheckScheduleConflictsAsync", 'N', "Người chơi chưa có lịch", "Kiểm tra 1 ca", "200; hasConflict = false")]
    public async Task CheckScheduleConflictsAsync_02()
    {
        var (_, _, c, _) = await Venue(); var u = await User();
        var r = await Booking.CheckScheduleConflictsAsync(u.Id, new() { CourtSlotId = (await Slot(c, Hour(30))).Id });
        Is(r, 200); Assert.False(r.Data!.HasConflict); Assert.Null(r.Data.Message);
    }

    [Fact, UT("CreateBookingAsync", 'A', "Ví có 30.000, ca giá 100.000", "Đặt sân", "400; errorCode INSUFFICIENT_BALANCE, shortfall 70.000", "Số dư không đủ")]
    public async Task CreateBookingAsync_InsufficientBalance()
    {
        var (_, _, c, _) = await Venue(); var u = await User(balance: 30_000);
        var r = await Booking.CreateBookingAsync(u.Id, new() { CourtSlotId = (await Slot(c, Hour(30))).Id });
        Is(r, 400, "Số dư không đủ");
        Assert.Equal(ErrorCodes.InsufficientBalance, r.ErrorCode);
        Assert.Equal(70_000m, P(r.ErrorDetail, "shortfall"));
        Assert.Equal(70_000m, P(r.ErrorDetail, "topUpShortfall"));
        Assert.Equal(100_000m, P(r.ErrorDetail, "topUpFull"));
    }

    [Fact, UT("InsufficientBalance", 'B', "Thiếu 5.000 (dưới mức nạp tối thiểu)", "Detail", "topUpShortfall = 10.000 (mức nạp tối thiểu)")]
    public void InsufficientBalance_MinDeposit()
    {
        var d = new InsufficientBalance(105_000, 100_000).Detail;
        Assert.Equal(5_000m, P(d, "shortfall"));
        Assert.Equal(10_000m, P(d, "topUpShortfall"));
    }

    [Fact, UT("PreviewQrCodeAsync", 'N', "Đơn PAID trong khung check-in", "Kiểm tra QR của host", "200; canCheckIn = true, trả họ tên; KHÔNG check-in")]
    public async Task PreviewQrCodeAsync_01()
    {
        var (o, f, h, _, _, b) = await Ready();
        var qr = (await Booking.GetDynamicQrTicketAsync(h.Id, b)).Data!;
        var r = await C.PreviewQrCodeAsync(o.Id, f.Id, qr);
        Is(r, 200);
        Assert.Equal(true, P(r.Data, "canCheckIn"));
        Assert.Equal(h.FullName, P(r.Data, "fullName"));
        await using (var db = Db()) Assert.False(await db.CheckInLogs.AnyAsync(l => l.ScannedById == o.Id));
        // Sau khi đối chiếu, check-in thật bằng cùng mã
        Is(await C.ScanQrCodeAsync(o.Id, f.Id, qr), 200, "Check-in Booking thành công");
    }

    [Fact, UT("PreviewQrCodeAsync", 'A', "Ca bắt đầu sau 5 giờ (chưa tới khung check-in)", "Kiểm tra QR", "200; canCheckIn = false, reason = chưa tới giờ, vẫn có họ tên")]
    public async Task PreviewQrCodeAsync_02()
    {
        var (o, f, h, _, sl, b) = await Ready();
        var qr = (await Booking.GetDynamicQrTicketAsync(h.Id, b)).Data!;
        await MoveSlot(sl.Id, 5, 6);
        var r = await C.PreviewQrCodeAsync(o.Id, f.Id, qr);
        Is(r, 200, "Chưa tới giờ check-in");
        Assert.Equal(false, P(r.Data, "canCheckIn"));
        Assert.Equal(h.FullName, P(r.Data, "fullName"));
    }

    [Fact, UT("PreviewQrCodeAsync", 'A', "", "Chuỗi QR giả", "400", "Mã QR không hợp lệ")]
    public async Task PreviewQrCodeAsync_03()
    {
        var (o, f, _, _) = await Venue();
        Is(await C.PreviewQrCodeAsync(o.Id, f.Id, "abc"), 400, "Mã QR không hợp lệ");
    }

    [Fact, UT("GetDashboardAsync", 'N', "Chủ sân hủy 1 đơn lý do 1, khách hủy 1 đơn lý do 2", "Xem dashboard", "cancellationReasons có 2 nhóm, mỗi nhóm 50%")]
    public async Task GetDashboardAsync_CancellationReasons()
    {
        var (o, f, c, _) = await Venue();
        var u1 = await User(balance: 500_000); var u2 = await User(balance: 500_000);
        var s1 = await Slot(c, Hour(72)); var s2 = await Slot(c, Hour(74));
        Is(await Booking.CreateBookingAsync(u1.Id, new() { CourtSlotId = s1.Id }), 201);
        Is(await Booking.CreateBookingAsync(u2.Id, new() { CourtSlotId = s2.Id }), 201);
        Is(await Booking.OwnerCancelBookingAsync(o.Id, await BookingOf(s1.Id), new() { CancelReasonId = 1, Reason = "đèn hỏng" }), 200);
        Is(await Booking.CancelBookingAsync(await BookingOf(s2.Id), u2.Id, new() { ReasonCode = 2 }), 200);

        var r = await Svc<IOwnerDashboardService>().GetDashboardAsync(o.Id, new() { FacilityId = f.Id, From = VietnamTime.Today, To = VietnamTime.Today.AddDays(5) });
        Is(r, 200);
        var reasons = r.Data!.CancellationReasons;
        Assert.Equal(2, reasons.Count);
        Assert.Contains(reasons, x => x.CancelledBy == "OWNER" && x.Reason.StartsWith("Sự cố kỹ thuật") && x.IsPreset && x.Percent == 50);
        Assert.Contains(reasons, x => x.CancelledBy == "CUSTOMER" && x.Reason.StartsWith("Không đủ người chơi") && x.IsPreset);
    }

    [Fact, UT("ClassifyCancelReason", 'N', "", "Lý do tự nhập / hệ thống", "Gom vào Khác / nhãn hệ thống")]
    public void ClassifyCancelReason_Groups()
    {
        Assert.Equal(OwnerDashboardService.OtherCancelReason, OwnerDashboardService.ClassifyCancelReason("tôi bận", "CUSTOMER").Reason);
        Assert.Equal(OwnerDashboardService.OtherCancelReason, OwnerDashboardService.ClassifyCancelReason("[Chủ sân hủy] lý do riêng", "OWNER").Reason);
        Assert.Equal("Chủ kèo hủy kèo LFG", OwnerDashboardService.ClassifyCancelReason("Hủy kèo LFG: bận", "CUSTOMER").Reason);
        Assert.Equal("Admin hủy khi xử lý khiếu nại", OwnerDashboardService.ClassifyCancelReason("[Admin xử lý khiếu nại] x", "ADMIN").Reason);
    }

    [Fact, UT("SportScoringRules.Limits", 'N', "Môn cầu lông / bóng chuyền", "Limits", "Cầu lông tối đa 30 điểm, mốc 21; bóng chuyền set quyết định 15")]
    public void ScoringLimits()
    {
        var b = SportScoringRules.Limits(SportScoringRules.Resolve(null, "Cầu lông"));
        Assert.Equal(30, b.MaxPointsPerPeriod); Assert.Equal(21, b.TargetPoints); Assert.Equal(3, b.MaxPeriods); Assert.True(b.WinByTwo);
        var v = SportScoringRules.Limits(SportScoringRules.Resolve(null, "Bóng chuyền"));
        Assert.Equal(15, v.DecidingPeriodTargetPoints);
        var t = SportScoringRules.Limits(SportScoringRules.Resolve(null, "Tennis"));
        Assert.Equal(7, t.MaxPointsPerPeriod); Assert.False(t.WinByTwo);
    }

    [Fact, UT("TournamentDocuments.Validate", 'A', "", "Thiếu điều lệ / file không phải PDF / 2 file cùng ô", "Báo lỗi tương ứng")]
    public void TournamentDocuments_Validate()
    {
        static TournamentDocumentRequest D(string t, string name = "a.pdf") => new() { Type = t, Url = "https://res.cloudinary.com/x/raw/upload/" + name, FileName = name };
        Assert.Contains("Điều lệ", TournamentDocuments.Validate(new() { D("PLAN") }).Error);
        Assert.Contains("PDF", TournamentDocuments.Validate(new() { D("RULES", "a.docx") }).Error);
        Assert.Contains("chỉ nộp 1 file", TournamentDocuments.Validate(new() { D("RULES"), D("RULES", "b.pdf") }).Error);
        Assert.Contains("không hợp lệ", TournamentDocuments.Validate(new() { D("OTHER") }).Error);
        var ok = TournamentDocuments.Validate(new() { D("RULES", "Dieu le.pdf"), D("STAFF_LIST", "bt.pdf") });
        Assert.Null(ok.Error); Assert.Equal("Dieu le.pdf", ok.Items![0].FileName);
    }

    [Fact, UT("TournamentDocuments.Read", 'N', "Giải cũ chỉ có RulesFileUrls + ContractFileUrl", "Read", "Dựng RULES + CONTRACT, tên file lấy từ link")]
    public void TournamentDocuments_ReadLegacy()
    {
        var items = TournamentDocuments.Read(null, new[] { "https://x.com/f/dieu_le.pdf" }, "https://x.com/f/hop%20dong.pdf");
        Assert.Equal(2, items.Count);
        Assert.Equal("dieu_le.pdf", items[0].FileName);
        Assert.Equal("hop dong.pdf", items[1].FileName);
        Assert.Single(TournamentDocuments.ToResponse(items, canSeeRestricted: false));
    }
}
