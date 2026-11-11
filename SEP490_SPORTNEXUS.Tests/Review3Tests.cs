using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Socials;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.System;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Giờ mở check-in theo cài đặt (mặc định 30 phút trước giờ chơi)</summary>
public class CheckInWindowTests(DbFixture fx) : CheckInBase(fx)
{
    ICheckInService S => Svc<ICheckInService>();
    async Task<string> HostQr(Guid booking, Guid hostId) { await using var db = Db(); return (await db.BookingParticipants.FirstAsync(p => p.BookingId == booking && p.UserId == hostId)).QrCode!; }

    [Fact, UT("CheckTimeWindowAsync", 'A', "Chưa cài đặt (mặc định 30 phút), ca bắt đầu sau 45 phút", "Chủ sân quét vé", "400", "Chưa tới giờ check-in ... (trước giờ chơi 30 phút)")]
    public async Task CheckInWindow_default30()
    {
        var (o, f, h, _, _, b) = await Ready(45);
        Is(await S.ScanQrCodeAsync(o.Id, f.Id, await HostQr(b, h.Id)), 400, "30 phút");
    }

    [Fact, UT("CheckTimeWindowAsync", 'N', "Admin đặt mở check-in trước 60 phút, ca bắt đầu sau 45 phút", "Chủ sân quét vé", "200")]
    public async Task CheckInWindow_setting60()
    {
        var admin = await User("Admin");
        Is(await Svc<IAdminFairPlayService>().UpdateSettingsAsync(admin.Id, new FairPlaySettingsRequest { MinClaimScore = 30, CheckInOpenBeforeMinutes = 60 }), 200);
        var (o, f, h, _, _, b) = await Ready(45);
        Is(await S.ScanQrCodeAsync(o.Id, f.Id, await HostQr(b, h.Id)), 200);
        Assert.Equal(60, (await Svc<IAdminFairPlayService>().GetSettingsAsync()).Data!.CheckInOpenBeforeMinutes);
        Is(await Svc<IAdminFairPlayService>().UpdateSettingsAsync(admin.Id, new FairPlaySettingsRequest { MinClaimScore = 30, CheckInOpenBeforeMinutes = 30 }), 200);
    }

    [Fact, UT("UpdateSettingsAsync", 'A', "", "CheckInOpenBeforeMinutes = 200", "400", "Thời gian mở check-in trước giờ chơi phải từ 0 đến 180 phút")]
    public async Task CheckInWindow_invalid()
    {
        var admin = await User("Admin");
        Is(await Svc<IAdminFairPlayService>().UpdateSettingsAsync(admin.Id, new FairPlaySettingsRequest { MinClaimScore = 30, CheckInOpenBeforeMinutes = 200 }), 400, "180");
    }
}

/// <summary>Đánh giá Fair Play tôi đã viết</summary>
public class MyGivenRatingsTests(DbFixture fx) : CheckInBase(fx)
{
    IFairPlayService S => Svc<IFairPlayService>();

    [Fact, UT("GetMyGivenRatingsAsync", 'N', "Đã chấm 1 người trong đơn đặt sân", "userId", "200 + 1 đánh giá kèm tên sân, giờ chơi")]
    public async Task GetMyGivenRatingsAsync_01()
    {
        var (_, _, h, fr, slot, b) = await Ready();
        await Add(new FairPlayRating { Id = Guid.NewGuid(), ReviewerId = h.Id, RevieweeId = fr.Id, ContextId = b, Score = 4, Comment = "Chơi đẹp" });
        var r = await S.GetMyGivenRatingsAsync(h.Id, 1, 20); Is(r, 200);
        var item = Assert.Single(r.Data!.Items);
        Assert.Equal(fr.Id, item.RevieweeId); Assert.Equal(4, item.Score); Assert.Equal("BOOKING", item.ContextType);
        Assert.Equal(slot.StartTime, item.StartTime); Assert.NotNull(item.FacilityName);
    }

    [Fact, UT("GetMyGivenRatingsAsync", 'B', "Chưa chấm ai", "userId", "200 + rỗng", "Bạn chưa đánh giá người chơi nào")]
    public async Task GetMyGivenRatingsAsync_02() { var u = await User(); var r = await S.GetMyGivenRatingsAsync(u.Id, 1, 20); Is(r, 200, "chưa đánh giá"); Assert.Empty(r.Data!.Items); }
}

/// <summary>Chi tiết câu trả lời khảo sát toàn diện</summary>
public class AssessmentDetailTests(DbFixture fx) : TeamBase(fx)
{
    ISkillRatingService S => Svc<ISkillRatingService>();

    [Fact, UT("SubmitAsync", 'N', "Chưa làm khảo sát", "Câu trả lời trung bình", "201; trả 14 câu kèm đáp án, điểm từng câu (bản chụp)")]
    public async Task Submit_returnsDetails()
    {
        var s = await Sport(); var u = await User(rated: false);
        var r = await S.SubmitAsync(u.Id, s.Id, new() { Answers = Answers.Mid(), Techniques = Answers.Tech(1, 2, 3, 4, 5) }); Is(r, 201);
        Assert.Equal(14, r.Data!.Answers.Count);
        Assert.All(r.Data.Answers, a => Assert.True(a.IsSnapshot));
        var years = r.Data.Answers.First(a => a.Code == "YEARS");
        Assert.Equal("1 - 3 năm", years.Answer); Assert.Equal(7, years.Points);
        var tech = r.Data.Answers.First(a => a.Code == "TECH_5");
        Assert.Equal("5/5", tech.Answer); Assert.Equal(tech.MaxPoints, tech.Points);
        var history = await S.GetMyAssessmentsAsync(u.Id, true); Assert.Equal(14, Assert.Single(history.Data!).Answers.Count);
    }

    [Fact, UT("GetMyAssessmentsAsync", 'B', "Bài làm cũ chỉ lưu mã đáp án (chưa có chi tiết)", "history = true", "200; chi tiết suy ra từ bộ câu hỏi hiện tại (IsSnapshot = false)")]
    public async Task OldAssessment_fallback()
    {
        var s = await Sport(); var u = await User(rated: false);
        Is(await S.SubmitAsync(u.Id, s.Id, new() { Answers = Answers.Mid(), Techniques = Answers.Tech(1, 1, 1, 1, 1) }), 201);
        await using (var db = Db())
        {
            var a = await db.SkillAssessments.FirstAsync(x => x.UserId == u.Id);
            a.AnswersJson = System.Text.Json.JsonSerializer.Serialize(new { Answers = Answers.Mid(), Techniques = Answers.Tech(1, 1, 1, 1, 1) });
            await db.SaveChangesAsync();
        }
        var item = Assert.Single((await S.GetMyAssessmentsAsync(u.Id, true)).Data!);
        Assert.Equal(14, item.Answers.Count); Assert.All(item.Answers, a => Assert.False(a.IsSnapshot));
        Assert.Equal("Câu lạc bộ / nhóm chơi thường xuyên", item.Answers.First(a => a.Code == "CONTEXT").Answer);
    }
}

/// <summary>Thống kê thắng / đúng giờ trong GET /api/auth/me</summary>
public class ProfileStatsTests(DbFixture fx) : TeamBase(fx)
{
    IAuthService S => Svc<IAuthService>();

    [Fact, UT("GetProfileAsync", 'N', "Thắng 1 trận giải, có 1 lần đến muộn và 1 lần vắng", "userId", "200; winRate 100, onTimeRate theo số lần check-in")]
    public async Task Profile_stats()
    {
        var (_, _, _, _, match, p1, p2) = await Bracket();
        await using (var db = Db())
        {
            var m = await db.BracketMatches.FindAsync(match);
            var p1Id = await db.TournamentParticipants.Where(p => p.UserId == p1.Id).Select(p => p.Id).FirstAsync();
            m!.FinishedAt = DateTimeOffset.UtcNow; m.Status = "FINISHED"; m.WinnerId = p1Id;
            db.FairPlayAdjustments.Add(new FairPlayAdjustment { Id = Guid.NewGuid(), UserId = p1.Id, Delta = -10, Source = FairPlayRules.SourceLate, Reason = "Muộn" });
            db.FairPlayAdjustments.Add(new FairPlayAdjustment { Id = Guid.NewGuid(), UserId = p1.Id, Delta = -10, Source = FairPlayRules.SourceNoShow, Reason = "Vắng" });
            await db.SaveChangesAsync();
        }
        var me = (await S.GetProfileAsync(p1.Id)).Data!;
        Assert.Equal(1, me.TournamentMatches); Assert.Equal(1, me.TournamentWins); Assert.Equal(100, me.WinRate);
        Assert.Equal(1, me.LateCount); Assert.Equal(1, me.NoShowCount);
        Assert.Equal(0, me.OnTimeRate); // 0 lần check-in, 1 lần vắng
        var other = (await S.GetProfileAsync(p2.Id)).Data!;
        Assert.Equal(0, other.WinRate); Assert.Null(other.OnTimeRate);
    }
}

/// <summary>Thời lượng ca do chủ sân chọn; đặt nhiều ca liền nhau gộp thành 1 đơn</summary>
public class CourtSlotLengthTests(DbFixture fx) : TestBase(fx)
{
    ICourtService Courts => Svc<ICourtService>();
    ICourtSlotService Slots => Svc<ICourtSlotService>();
    IBookingService Bookings => Svc<IBookingService>();
    static DateTime VnDay(int addDays) => DateTime.SpecifyKind(DateTime.UtcNow.AddHours(7).Date.AddDays(addDays), DateTimeKind.Unspecified);

    [Fact, UT("UpdateCourtAsync", 'N', "Sân theo môn ca 60 phút", "SlotMinutes = 90", "200; sinh ca không truyền thời lượng ra ca 90 phút")]
    public async Task SlotMinutes_usedForGeneration()
    {
        var (o, f, c, _) = await Venue();
        var r = await Courts.UpdateCourtAsync(f.Id, c.Id, o.Id, new UpdateCourtRequest { SlotMinutes = 90 }); Is(r, 200, "Thời lượng ca mới");
        Assert.Equal(90, r.Data!.SlotMinutes); Assert.Equal(90, r.Data.EffectiveSlotMinutes);
        Is(await Slots.GenerateCourtSlotsAsync(c.Id, o.Id, new() { DateFrom = VnDay(1), DateTo = VnDay(1), OpenTime = TimeSpan.FromHours(6), CloseTime = TimeSpan.FromHours(9), Price = 100_000 }), 201, "tạo mới 2");
        await using var db = Db();
        Assert.All(await db.CourtSlots.Where(s => s.CourtId == c.Id && !s.IsDeleted).ToListAsync(), s => Assert.Equal(90, (s.EndTime - s.StartTime).TotalMinutes));
    }

    [Fact, UT("UpdateCourtAsync", 'A', "", "SlotMinutes = 50 (không phải bội số 15)", "400", "Thời lượng mỗi ca phải là bội số 15 phút, từ 15 đến 480 phút")]
    public async Task SlotMinutes_invalid() { var (o, f, c, _) = await Venue(); Is(await Courts.UpdateCourtAsync(f.Id, c.Id, o.Id, new UpdateCourtRequest { SlotMinutes = 50 }), 400, "bội số 15"); }

    [Fact, UT("UpdateCourtAsync", 'B', "Sân đang chọn ca 90 phút", "SlotMinutes = 0", "200; về thời lượng của môn")]
    public async Task SlotMinutes_reset()
    {
        var (o, f, c, s) = await Venue();
        await Courts.UpdateCourtAsync(f.Id, c.Id, o.Id, new UpdateCourtRequest { SlotMinutes = 90 });
        var r = await Courts.UpdateCourtAsync(f.Id, c.Id, o.Id, new UpdateCourtRequest { SlotMinutes = 0 }); Is(r, 200);
        Assert.Null(r.Data!.SlotMinutes); Assert.Equal(s.DefaultSlotMinutes, r.Data.EffectiveSlotMinutes);
    }

    [Fact, UT("CreateBookingAsync", 'N', "4 ca 15 phút liền nhau cùng sân", "CourtSlotIds = 4 ca", "201; gộp thành 1 đơn 60 phút, giá = tổng 4 ca")]
    public async Task Booking_mergesConsecutive()
    {
        var (_, _, c, _) = await Venue(); var p = await User(balance: 1_000_000);
        var start = Hour(30);
        var ids = new List<Guid>();
        for (int i = 0; i < 4; i++) ids.Add((await Slot(c, start.AddMinutes(15 * i), 15, 25_000)).Id);
        Is(await Bookings.CreateBookingAsync(p.Id, new() { CourtSlotIds = ids }), 201, "Đặt sân thành công");
        await using var db = Db();
        var booking = await db.Bookings.Include(b => b.CourtSlot).SingleAsync(b => b.HostId == p.Id);
        Assert.Equal(start, booking.CourtSlot.StartTime); Assert.Equal(start.AddMinutes(60), booking.CourtSlot.EndTime);
        Assert.Equal(100_000, booking.TotalAmount);
        Assert.Equal(3, await db.CourtSlots.CountAsync(s => ids.Contains(s.Id) && s.IsDeleted));
    }

    [Fact, UT("CreateBookingAsync", 'B', "2 ca liền nhau ở 2 sân khác nhau + 1 ca cách quãng", "CourtSlotIds = 3 ca", "201; 3 đơn riêng (không gộp)")]
    public async Task Booking_doesNotMergeOtherCourtOrGap()
    {
        var (_, f, c, s) = await Venue(); var c2 = await Court(f, s); var p = await User(balance: 1_000_000);
        var start = Hour(30);
        var a = await Slot(c, start, 60); var b = await Slot(c2, start.AddMinutes(60), 60); var gap = await Slot(c, start.AddMinutes(120), 60);
        Is(await Bookings.CreateBookingAsync(p.Id, new() { CourtSlotIds = new() { a.Id, b.Id, gap.Id } }), 201);
        await using var db = Db();
        Assert.Equal(3, await db.Bookings.CountAsync(x => x.HostId == p.Id));
    }
}
