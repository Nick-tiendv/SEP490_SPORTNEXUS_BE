using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Check-out bằng QR khi khách rời sân, phụ phí chơi lố (mặc định: miễn 10 phút đầu, block 15 phút, quét được tới 120 phút sau giờ hết ca)</summary>
[Collection(RuntimeSettingsCollection.Name)]
public class OvertimeCheckOutTests(DbFixture fx) : CheckInBase(fx)
{
    ICheckInService S => Svc<ICheckInService>();

    static readonly DateTimeOffset Start = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);

    [Theory, UT("BookingOvertime.Calculate", 'N', "Ca 60 phút giá 120.000đ (2.000đ/phút)", "Rời sân trước giờ hết ca / lố 5 / 10 / 11 / 27 / 40 phút",
        "0đ / 0đ / 0đ (trong 10 phút miễn phí) / tính 15 phút = 30.000đ / tính 30 phút = 60.000đ / tính 30 phút = 60.000đ")]
    [InlineData(-5, 0, 0, 0)]
    [InlineData(5, 5, 0, 0)]
    [InlineData(10, 10, 0, 0)]
    [InlineData(11, 11, 15, 30_000)]
    [InlineData(27, 27, 30, 60_000)]
    [InlineData(40, 40, 30, 60_000)]
    public void Calculate(int leftAfterEnd, int minutes, int billable, decimal fee)
    {
        var end = Start.AddMinutes(60);
        Assert.Equal((minutes, billable, fee), BookingOvertime.Calculate(Start, end, 120_000m, end.AddMinutes(leftAfterEnd)));
    }

    [Fact, UT("BookingOvertime.Calculate", 'N', "Admin đổi miễn phí = 0, block = 30", "Lố 1 phút, ca 60 phút giá 100.000đ", "Tính 30 phút, làm tròn lên nghìn đồng = 50.000đ")]
    public void Calculate_followsAdminSettings()
    {
        try
        {
            RuntimeSettings.Apply(SettingKeys.OvertimeGraceMinutes, "0");
            RuntimeSettings.Apply(SettingKeys.OvertimeBlockMinutes, "30");
            Assert.Equal((1, 30, 50_000m), BookingOvertime.Calculate(Start, Start.AddMinutes(60), 100_000m, Start.AddMinutes(61)));
        }
        finally
        {
            RuntimeSettings.Load(null, new Dictionary<string, string>());
        }
    }

    /// <summary>Host đã check-in, sau đó dời ca thành [hết ca - 60 phút, bây giờ - endAgoMinutes]. Trả QR tĩnh của host</summary>
    async Task<(SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities.Account o, SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities.Facility f,
        Guid booking, string qr)> PlayedAndEnded(double endAgoMinutes, bool checkIn = true)
    {
        var (o, f, h, _, sl, b) = await Ready();
        if (checkIn) Is(await S.ScanQrCodeAsync(o.Id, f.Id, (await Booking.GetDynamicQrTicketAsync(h.Id, b)).Data!), 200);
        await MoveSlot(sl.Id, -(endAgoMinutes + 60) / 60, -endAgoMinutes / 60);
        await using var db = Db();
        var qr = await db.BookingParticipants.Where(p => p.BookingId == b && p.UserId == h.Id).Select(p => p.QrCode!).FirstAsync();
        return (o, f, b, qr);
    }

    async Task<SEP490_SPORTNEXUS_BE.Repositories.Entities.Bookings.Booking> BookingRow(Guid id) { await using var db = Db(); return await db.Bookings.AsNoTracking().FirstAsync(b => b.Id == id); }

    [Fact, UT("ScanCheckOutAsync", 'N', "Host đã check-in, ca 60 phút giá 100.000đ đã hết 27 phút", "Quét QR vé host; quét lại",
        "200; đơn ghi giờ ra, lố 27 phút, phụ phí 50.000đ (tính 30 phút), nguồn QR; lượt check-in thành QR; báo chủ đơn; lần 2: 400")]
    public async Task ScanCheckOut_recordsOvertime()
    {
        var (o, f, b, qr) = await PlayedAndEnded(27.5);
        Is(await S.ScanCheckOutAsync(o.Id, f.Id, qr), 200, "phụ phí 50");
        var row = await BookingRow(b);
        Assert.Equal(27, row.OvertimeMinutes); Assert.Equal(50_000m, row.OvertimeFee); Assert.Equal(BookingOvertime.SourceQr, row.OvertimeSource);
        Assert.NotNull(row.ActualEndAt); Assert.Equal(o.Id, row.OvertimeRecordedById);
        await using (var db = Db())
        {
            Assert.All(await db.CheckInLogs.Where(l => l.BookingParticipant!.BookingId == b).ToListAsync(), l => Assert.Equal(CheckOutType.QR, l.CheckOutType));
            Assert.True(await db.NotificationLogs.AnyAsync(n => n.UserId == row.HostId && n.Title == "Phụ phí chơi lố giờ"));
        }
        Is(await S.ScanCheckOutAsync(o.Id, f.Id, qr), 400, "đã quét check-out");
        Is(await S.RecordOvertimeAsync(o.Id, b, DateTimeOffset.UtcNow.AddMinutes(-1)), 400, "đã quét check-out");
    }

    [Fact, UT("AutoCheckOutAsync + ScanCheckOutAsync", 'N', "Host đã check-in, ca hết 20 phút trước, chưa quét check-out",
        "Job tự check-out; sau đó chủ sân quét QR", "Lượt check-in AUTO, chủ sân được báo; quét sau đó 200, lượt thành QR, lố 20 phút tính 15 phút = 25.000đ")]
    public async Task AutoThenScan()
    {
        var (o, f, b, qr) = await PlayedAndEnded(20.5);
        Assert.True(await S.AutoCheckOutAsync(DateTimeOffset.UtcNow) >= 1);
        await using (var db = Db())
        {
            Assert.Equal(CheckOutType.AUTO, (await db.CheckInLogs.FirstAsync(l => l.BookingParticipant!.BookingId == b)).CheckOutType);
            Assert.True(await db.NotificationLogs.AnyAsync(n => n.UserId == o.Id && n.Title == "Ca sân đã tự check-out" && n.ReferenceId == b));
        }
        Is(await S.ScanCheckOutAsync(o.Id, f.Id, qr), 200);
        Assert.Equal(25_000m, (await BookingRow(b)).OvertimeFee);
        await using var db2 = Db();
        Assert.Equal(CheckOutType.QR, (await db2.CheckInLogs.FirstAsync(l => l.BookingParticipant!.BookingId == b)).CheckOutType);
    }

    [Fact, UT("ScanCheckOutAsync", 'A', "", "Quá 120 phút sau giờ hết ca / chưa ai check-in / người quét không phải chủ cơ sở / vé giải đấu",
        "400 / 400 / 403 / 400")]
    public async Task ScanCheckOut_rejected()
    {
        var (o, f, _, qr) = await PlayedAndEnded(150);
        Is(await S.ScanCheckOutAsync(o.Id, f.Id, qr), 400, "Đã quá 120 phút");
        var (o2, f2, _, qr2) = await PlayedAndEnded(5, checkIn: false);
        Is(await S.ScanCheckOutAsync(o2.Id, f2.Id, qr2), 400, "Chưa có người chơi nào");
        Is(await S.ScanCheckOutAsync((await Owner()).Id, f2.Id, qr2), 403);
        Is(await S.ScanCheckOutAsync(o.Id, f.Id, "TN-abc"), 400);
    }

    [Fact, UT("RecordOvertimeAsync", 'N', "Host đã check-in, ca hết 60 phút trước, khách không quét check-out", "Chủ sân ghi giờ ra = hết ca + 40 phút",
        "200; lố 40 phút, tính 30 phút = 50.000đ, nguồn OWNER, ghi AuditLog; chi tiết đơn trả phụ phí")]
    public async Task RecordOvertime_ok()
    {
        var (o, _, b, _) = await PlayedAndEnded(60);
        var end = (await BookingRow(b)).ActualEndAt;
        Assert.Null(end);
        await using (var db = Db())
        {
            var slotEnd = await db.Bookings.Where(x => x.Id == b).Select(x => x.CourtSlot.EndTime).FirstAsync();
            Is(await S.RecordOvertimeAsync(o.Id, b, slotEnd.AddMinutes(40)), 200, "phụ phí 50");
        }
        var row = await BookingRow(b);
        Assert.Equal(40, row.OvertimeMinutes); Assert.Equal(50_000m, row.OvertimeFee); Assert.Equal(BookingOvertime.SourceOwner, row.OvertimeSource);
        await using (var db = Db()) Assert.True(await db.AuditLogs.AnyAsync(a => a.UserId == o.Id && a.Action == "RECORD_BOOKING_OVERTIME"));
        var detail = await Booking.GetBookingDetailAsync(o.Id, b, asOwner: true);
        Assert.Equal(50_000m, detail.Data!.OvertimeFee);
    }

    [Fact, UT("RecordOvertimeAsync", 'A', "Ca hết 60 phút trước / ca chưa hết", "Chủ sân khác / giờ ra trước giờ hết ca / giờ ra ở tương lai / ca chưa hết giờ",
        "403 / 400 / 400 / 400")]
    public async Task RecordOvertime_rejected()
    {
        var (o, _, b, _) = await PlayedAndEnded(60);
        var now = DateTimeOffset.UtcNow;
        Is(await S.RecordOvertimeAsync((await Owner()).Id, b, now.AddMinutes(-30)), 403);
        Is(await S.RecordOvertimeAsync(o.Id, b, now.AddMinutes(-90)), 400, "phải sau giờ hết ca");
        Is(await S.RecordOvertimeAsync(o.Id, b, now.AddMinutes(5)), 400, "tương lai");
        var (o2, _, _, _, _, b2) = await Ready();
        Is(await S.RecordOvertimeAsync(o2.Id, b2, now), 400, "chưa hết giờ");
    }
}

/// <summary>Thứ hạng trên bảng xếp hạng Elo của môn</summary>
public class LeaderboardPositionTests(DbFixture fx) : TestBase(fx)
{
    IRatingService R => Svc<IRatingService>();

    [Fact, UT("GetLeaderboardAsync / GetMyRatingsAsync", 'N', "Môn có A, B 1500 Elo 5 trận, C 1400 Elo 3 trận, D chưa đấu",
        "Bảng xếp hạng trang 1 (2 dòng), trang 2; Elo của C, D",
        "A, B cùng hạng 1; C hạng 3; C thấy hạng 3 / 3; D chưa có hạng")]
    public async Task Positions()
    {
        var sport = await Sport();
        var a = await User(); var b = await User(); var c = await User(); var d = await User();
        await using (var db = Db())
        {
            foreach (var (u, rating, matches) in new[] { (a, 1500, 5), (b, 1500, 5), (c, 1400, 3) })
            {
                var r = await db.SportRatings.FirstAsync(x => x.OwnerId == u.Id && x.SportCategoryId == sport.Id);
                r.Rating = rating; r.RatedMatches = matches;
            }
            await db.SaveChangesAsync();
        }
        var p1 = (await R.GetLeaderboardAsync(sport.Id, null, 1, 2)).Data!;
        Assert.Equal(3, p1.TotalItems);
        Assert.All(p1.Items, x => Assert.Equal(1, x.Position));
        var p2 = (await R.GetLeaderboardAsync(sport.Id, null, 2, 2)).Data!;
        Assert.Equal(3, Assert.Single(p2.Items).Position);

        var mine = (await R.GetMyRatingsAsync(c.Id)).Data!.Single(x => x.SportCategoryId == sport.Id);
        Assert.Equal(3, mine.Position); Assert.Equal(3, mine.TotalRanked);
        Assert.Null((await R.GetMyRatingsAsync(d.Id)).Data!.Single(x => x.SportCategoryId == sport.Id).Position);
    }

    [Fact, UT("GetUserProfileAsync", 'N', "A có Elo 2 môn: 1500 (đã đấu 5 trận, B 1600 hơn A) và 1700 (chưa đấu); C chưa có Elo", "Xem hồ sơ đa môn của A, của C, của người không tồn tại",
        "Môn 1700 trước, chưa có thứ hạng; môn 1500 hạng 2 / 2; C rỗng; 404")]
    public async Task UserProfile()
    {
        var s1 = await Sport(); var s2 = await Sport(); var a = await User(); var b = await User(); var c = await User(rated: false);
        await using (var db = Db())
        {
            foreach (var (u, sport, rating, matches) in new[] { (a, s1, 1500, 5), (b, s1, 1600, 5), (a, s2, 1700, 0) })
            {
                var r = await db.SportRatings.FirstAsync(x => x.OwnerId == u.Id && x.SportCategoryId == sport.Id);
                r.Rating = rating; r.RatedMatches = matches;
            }
            await db.SaveChangesAsync();
        }
        var profile = await R.GetUserProfileAsync(a.Id); Is(profile, 200); Assert.Equal((a.Id, a.FullName), (profile.Data!.UserId, profile.Data.FullName));
        Assert.Equal(new[] { (s2.Id, 1700, (int?)null, (int?)null), (s1.Id, 1500, 2, 2) }, profile.Data.Sports.Where(x => x.SportCategoryId == s1.Id || x.SportCategoryId == s2.Id).Select(x => (x.SportCategoryId, x.Rating, x.Position, x.TotalRanked)));
        Assert.All(profile.Data.Sports, x => Assert.Equal(("USER", "PERSONAL"), (x.OwnerType, x.RatingType)));
        var none = await R.GetUserProfileAsync(c.Id); Is(none, 200, "chưa có Elo"); Assert.Empty(none.Data!.Sports);
        Is(await R.GetUserProfileAsync(Guid.NewGuid()), 404);
    }
}
