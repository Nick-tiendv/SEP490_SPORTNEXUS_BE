using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.Implementations;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Đợt sửa luồng Vận hành của Admin: cơ sở, đặt sân, kèo LFG (docs/VAN_HANH_ADMIN.md)</summary>
public class AdminOperationFixTests(DbFixture fx) : LfgBase(fx)
{
    IBookingService B => Svc<IBookingService>();
    IAdminFacilityService F => Svc<IAdminFacilityService>();
    IAdminLfgService AL => Svc<IAdminLfgService>();

    async Task<(Guid facility, Guid owner, Guid category, Guid booking)> CardInfo(Guid card)
    {
        await using var db = Db();
        var x = await db.LfgCards.Where(c => c.Id == card).Select(c => new
        {
            c.Booking.CourtSlot.Court.FacilityId, c.Booking.CourtSlot.Court.Facility.OwnerId, c.Booking.CourtSlot.Court.CategoryId, c.BookingId
        }).FirstAsync();
        return (x.FacilityId, x.OwnerId, x.CategoryId, x.BookingId);
    }

    async Task SetFacility(Guid facility, bool? locked = null, bool? suspended = null)
    {
        await using var db = Db(); var f = await db.Facilities.FindAsync(facility);
        if (locked.HasValue) f!.IsLocked = locked.Value;
        if (suspended.HasValue) f!.IsSuspended = suspended.Value;
        await db.SaveChangesAsync();
    }

    async Task<bool> Notified(Guid userId, string title)
    {
        await using var db = Db();
        return await db.NotificationLogs.AnyAsync(n => n.UserId == userId && n.Title == title);
    }

    // ---------------- FA-1: kèo ở cơ sở bị khóa / tạm ngưng
    [Fact, UT("SearchAsync / ClaimSlotAsync", 'A', "Kèo đang mở, cơ sở bị Admin khóa", "Người chơi tìm kèo theo môn, rồi nhận suất", "Tìm không thấy kèo; nhận suất 400", "Cơ sở của kèo đang tạm ngưng hoặc bị khóa")]
    public async Task Lfg_lockedFacility_hiddenAndBlocked()
    {
        var (_, card, _) = await Card(); var info = await CardInfo(card);
        Assert.Contains((await Lfg.SearchAsync(new() { CategoryId = info.category, PageSize = 50 })).Data!.Items, x => x.Id == card);
        await SetFacility(info.facility, locked: true);
        Assert.DoesNotContain((await Lfg.SearchAsync(new() { CategoryId = info.category, PageSize = 50 })).Data!.Items, x => x.Id == card);
        var p = await User(balance: 500_000);
        Is(await Lfg.ClaimSlotAsync(p.Id, card), 400, "tạm ngưng hoặc bị khóa");
    }

    [Fact, UT("ClaimSlotAsync", 'A', "Cơ sở đang tạm ngưng do khiếu nại quá hạn", "Người chơi nhận suất", "400", "Cơ sở của kèo đang tạm ngưng hoặc bị khóa")]
    public async Task Lfg_suspendedFacility_claimBlocked()
    {
        var (_, card, _) = await Card(); var info = await CardInfo(card);
        await SetFacility(info.facility, suspended: true);
        Is(await Lfg.ClaimSlotAsync((await User(balance: 500_000)).Id, card), 400, "tạm ngưng");
    }

    // ---------------- AL-1: Admin chỉ hủy kèo sau giờ chơi
    [Fact, UT("CancelCardAsync (Admin)", 'A', "Kèo có 1 người, đã qua giờ chơi", "Admin chỉ hủy kèo, không force", "400; kèo giữ nguyên", "Kèo đã tới giờ chơi")]
    public async Task AdminCancelCard_afterStart_needsForce()
    {
        var (_, card, sl) = await Card(); await Joined(card); await Move(sl.Id, -2, -1);
        var admin = await User("Admin");
        Is(await AL.CancelCardAsync(admin.Id, card, new() { Reason = "Vi phạm" }), 400, "đã tới giờ chơi");
        Assert.NotEqual(LfgCardStatus.CANCELLED, await CardStatus(card));
        Is(await AL.CancelCardAsync(admin.Id, card, new() { Reason = "Vi phạm", Force = true }), 200, "Đã hủy kèo");
        Assert.Equal(LfgCardStatus.CANCELLED, await CardStatus(card));
    }

    [Fact, UT("CancelCardAsync (Admin)", 'N', "Kèo chưa tới giờ chơi", "Admin chỉ hủy kèo", "200; không cần force")]
    public async Task AdminCancelCard_beforeStart_ok()
    {
        var (_, card, _) = await Card(); await Joined(card);
        Is(await AL.CancelCardAsync((await User("Admin")).Id, card, new() { Reason = "Vi phạm" }), 200);
    }

    // ---------------- AB-1, AB-2: danh sách / chi tiết đơn của Admin
    [Fact, UT("GetAdminBookingsAsync / GetAdminBookingDetailAsync", 'N', "Đơn kèo LFG, người chơi kèo đã được điểm danh tay",
        "Admin xem danh sách (lọc cơ sở) và chi tiết đơn", "participantCount = 1 (chủ kèo), lfgAcceptedCount = 1, lfgCheckedInCount = 1; chi tiết myRole = Admin, participants chỉ có chủ kèo")]
    public async Task AdminBookings_excludeLfgShareRows()
    {
        var (h, card, sl) = await Card(slots: 1); var p = await Joined(card); await Move(sl.Id, 0.25, 1.25);
        var info = await CardInfo(card);
        Is(await B.OwnerManualCheckInAsync(info.owner, info.booking, new() { ParticipantUserId = p.Id }), 200);

        var list = await B.GetAdminBookingsAsync(new() { FacilityId = info.facility }); Is(list, 200);
        var item = list.Data!.Items.Single(x => x.BookingId == info.booking);
        Assert.Equal(1, item.ParticipantCount); Assert.Equal(card, item.LfgCardId);
        Assert.Equal(1, item.LfgAcceptedCount); Assert.Equal(1, item.LfgCheckedInCount);

        var detail = await B.GetAdminBookingDetailAsync(info.booking); Is(detail, 200);
        Assert.Equal("Admin", detail.Data!.MyRole);
        Assert.Single(detail.Data.Participants); Assert.Equal(h.Id, detail.Data.Participants[0].UserId);
        Assert.NotNull(detail.Data.Lfg!.Participants.Single(x => x.UserId == p.Id).Phone);
    }

    [Fact, UT("GetAdminBookingsAsync", 'N', "Cơ sở có 1 đơn PAID", "Lọc status = CANCELLED", "totalCount = 0 nhưng paidCount = 1 (ô đếm không theo status), có pendingCount")]
    public async Task AdminBookings_countsIgnoreStatusFilter()
    {
        var (_, card, _) = await Card(); var info = await CardInfo(card);
        var r = await B.GetAdminBookingsAsync(new() { FacilityId = info.facility, Status = "CANCELLED" }); Is(r, 200);
        Assert.Equal(0, r.Data!.TotalCount); Assert.Equal(1, r.Data.PaidCount + r.Data.PendingCount);
    }

    [Fact, UT("GetAdminBookingsAsync / GetAdminBookingStatisticsAsync", 'A', "", "dateFrom > dateTo", "400", "Ngày bắt đầu không được lớn hơn ngày kết thúc")]
    public async Task AdminBookings_dateRangeInvalid()
    {
        Is(await B.GetAdminBookingsAsync(new() { DateFrom = DateTime.Today, DateTo = DateTime.Today.AddDays(-1) }), 400, "Ngày bắt đầu");
        Is(await B.GetAdminBookingStatisticsAsync(new() { DateFrom = DateTime.Today, DateTo = DateTime.Today.AddDays(-1) }), 400, "Ngày bắt đầu");
    }

    // ---------------- AB-3: thống kê đếm trên DB, mặc định 30 ngày
    [Fact, UT("GetAdminBookingStatisticsAsync", 'N', "Cơ sở có 1 đơn ca sau 3 ngày", "Không truyền ngày / truyền khoảng gồm ngày chơi", "Mặc định 30 ngày gần nhất (không gồm đơn tương lai); truyền khoảng thì đếm được 1 đơn")]
    public async Task AdminBookingStats_defaultRange_andDbCounts()
    {
        var (_, card, _) = await Card(hours: 72); var info = await CardInfo(card);
        var def = await B.GetAdminBookingStatisticsAsync(new() { FacilityId = info.facility }); Is(def, 200);
        var today = VietnamTime.ToVietnam(DateTimeOffset.UtcNow).Date;
        Assert.Equal(today, def.Data!.DateTo); Assert.Equal(today.AddDays(-29), def.Data.DateFrom); Assert.Equal(0, def.Data.TotalBookings);

        var r = await B.GetAdminBookingStatisticsAsync(new() { FacilityId = info.facility, DateFrom = today, DateTo = today.AddDays(5) }); Is(r, 200);
        Assert.Equal(1, r.Data!.TotalBookings); Assert.Equal(1, r.Data.OnlineBookingsCount);
        Assert.Single(r.Data.TopFacilities);
    }

    // ---------------- F20, F21: duyệt cơ sở
    [Fact, UT("ApproveAsync (cơ sở)", 'A', "Cơ sở đã bị từ chối, chủ sân chưa sửa", "Admin duyệt", "400", "Cơ sở đã bị từ chối, chờ chủ sân chỉnh sửa và gửi duyệt lại")]
    public async Task ApproveFacility_rejected_blocked()
    {
        var o = await Owner(); var f = await Facility(o, approved: false); var admin = await User("Admin");
        Is(await F.RejectAsync(admin.Id, f.Id, new() { Reason = "Thiếu ảnh" }), 200);
        Is(await F.ApproveAsync(admin.Id, f.Id), 400, "đã bị từ chối");
    }

    [Fact, UT("ApproveAsync / UnlockAsync (cơ sở)", 'A', "Tài khoản chủ sân bị khóa", "Admin duyệt cơ sở chờ duyệt / mở khóa cơ sở", "400", "Tài khoản chủ sân đang bị khóa")]
    public async Task Facility_ownerLocked_blocked()
    {
        var o = await Owner(); var pending = await Facility(o, approved: false); var locked = await Facility(o, locked: true);
        await using (var db = Db()) { (await db.Accounts.FindAsync(o.Id))!.IsActive = false; await db.SaveChangesAsync(); }
        var admin = await User("Admin");
        Is(await F.ApproveAsync(admin.Id, pending.Id), 400, "chủ sân đang bị khóa");
        Is(await F.UnlockAsync(admin.Id, locked.Id), 400, "chủ sân đang bị khóa");
    }

    // ---------------- FA-2, AB-5: khóa cơ sở
    [Fact, UT("LockAsync (cơ sở)", 'N', "Cơ sở có đơn sắp tới của người chơi", "Admin khóa, không hủy đơn", "200; người đặt nhận thông báo cơ sở tạm khóa")]
    public async Task LockFacility_keepBookings_notifiesHosts()
    {
        var (h, card, _) = await Card(); var info = await CardInfo(card);
        Is(await F.LockAsync((await User("Admin")).Id, info.facility, new() { Reason = "Vi phạm" }), 200, "vẫn giữ nguyên");
        Assert.True(await Notified(h.Id, "Cơ sở bạn đặt đang tạm khóa"));
    }

    [Fact, UT("LockAsync (cơ sở)", 'N', "Cơ sở có đơn sắp tới", "Admin khóa, cancelUpcomingBookings = true", "200; lý do hủy bắt đầu bằng [Cơ sở bị khóa]")]
    public async Task LockFacility_cancelBookings_reasonTag()
    {
        var (_, card, _) = await Card(); var info = await CardInfo(card);
        Is(await F.LockAsync((await User("Admin")).Id, info.facility, new() { Reason = "Vi phạm", CancelUpcomingBookings = true }), 200);
        await using var db = Db();
        var reason = await db.BookingCancellations.Where(c => c.BookingId == info.booking).OrderByDescending(c => c.CreatedAt).Select(c => c.Reason).FirstAsync();
        Assert.StartsWith("[Cơ sở bị khóa] Vi phạm", reason);
    }

    // ---------------- FA-3: lọc / đếm cơ sở tạm ngưng
    [Fact, UT("GetFacilitiesAsync / GetStatisticsAsync", 'N', "1 cơ sở đang tạm ngưng", "Lọc isSuspended = true", "Có cơ sở đó; thống kê suspended >= 1")]
    public async Task Facilities_suspendedFilter()
    {
        var (_, f, _, _) = await Venue(); await SetFacility(f.Id, suspended: true);
        var r = await F.GetFacilitiesAsync(new() { IsSuspended = true, Keyword = f.Name }); Is(r, 200);
        Assert.Contains(r.Data!.Items, x => x.Id == f.Id);
        Assert.Empty((await F.GetFacilitiesAsync(new() { IsSuspended = false, Keyword = f.Name })).Data!.Items);
        Assert.True((await F.GetStatisticsAsync()).Data!.Suspended >= 1);
    }
}

/// <summary>Đợt sửa luồng Vận hành của Admin: giải đấu, đội, Elo, badge dashboard (docs/VAN_HANH_ADMIN.md)</summary>
public class AdminOperationTeamFixTests(DbFixture fx) : TeamBase(fx)
{
    IAdminTournamentService AT => Svc<IAdminTournamentService>();
    IAdminTeamService ATeam => Svc<IAdminTeamService>();
    ISkillRatingService SR => Svc<ISkillRatingService>();

    async Task<bool> Notified(Guid userId, string title, Guid? referenceId = null)
    {
        await using var db = Db();
        return await db.NotificationLogs.AnyAsync(n => n.UserId == userId && n.Title == title && (referenceId == null || n.ReferenceId == referenceId));
    }

    async Task<Tournament> TourOf(Guid id) { await using var db = Db(); return await db.Tournaments.AsNoTracking().FirstAsync(t => t.Id == id); }

    // ---------------- AT-1: mở khóa giải tạm hoãn theo cơ sở
    [Fact, UT("SetLockAsync (mở khóa giải)", 'A', "Giải bị tạm hoãn vì cơ sở bị khóa", "Admin mở khóa giải khi cơ sở còn khóa; rồi mở khóa cơ sở",
        "400; mở khóa cơ sở thì giải tự mở lại", "Giải đang tạm hoãn vì cơ sở bị khóa")]
    public async Task UnlockTournament_facilityLocked_blocked()
    {
        var (_, f, _, tour) = await Tour(); var admin = await User("Admin");
        Is(await Svc<IAdminFacilityService>().LockAsync(admin.Id, f.Id, new() { Reason = "Vi phạm" }), 200);
        Assert.True((await TourOf(tour)).IsLocked);
        Is(await AT.SetLockAsync(admin.Id, tour, false, null), 400, "tạm hoãn vì cơ sở bị khóa");
        Is(await Svc<IAdminFacilityService>().UnlockAsync(admin.Id, f.Id), 200);
        Assert.False((await TourOf(tour)).IsLocked);
    }

    // ---------------- AT-3: khóa giải đã kết thúc / hủy
    [Fact, UT("SetLockAsync (khóa giải)", 'A', "Giải đã hủy", "Admin khóa giải", "400", "Chỉ khóa được giải đang mở đăng ký hoặc đang diễn ra")]
    public async Task LockTournament_cancelled_blocked()
    {
        var (_, _, _, tour) = await Tour();
        await using (var db = Db()) { (await db.Tournaments.FindAsync(tour))!.Status = TournamentStatus.CANCELLED; await db.SaveChangesAsync(); }
        Is(await AT.SetLockAsync((await User("Admin")).Id, tour, true, "Vi phạm"), 400, "Chỉ khóa được giải");
    }

    // ---------------- AT-2: báo người đăng ký khi khóa giải
    [Fact, UT("SetLockAsync (khóa giải)", 'N', "Giải có 1 người đã đăng ký", "Admin khóa giải", "200; người đăng ký nhận thông báo Giải đấu tạm khóa")]
    public async Task LockTournament_notifiesParticipants()
    {
        var (_, _, _, tour) = await Tour(); var p = await User(balance: 100_000);
        Is(await Tours.RegisterTournamentAsync(p.Id, tour, null), 200);
        Is(await AT.SetLockAsync((await User("Admin")).Id, tour, true, "Vi phạm"), 200);
        Assert.True(await Notified(p.Id, "Giải đấu tạm khóa", tour));
    }

    // ---------------- AT-5, CM-1: giải chờ chốt
    [Fact, UT("GetTournamentsAsync / GetStatisticsAsync / Dashboard", 'N', "1 giải quá hạn chờ Admin chốt", "Lọc awaitingSettlement = true; xem thống kê và badge",
        "Có giải đó; awaitingSettlement >= 1; pending.tournamentSettlements >= 1")]
    public async Task AwaitingSettlement_filterAndCounts()
    {
        var (_, _, _, tour) = await Tour();
        await using (var db = Db()) { (await db.Tournaments.FindAsync(tour))!.AwaitingAdminSettlementAt = DateTimeOffset.UtcNow; await db.SaveChangesAsync(); }
        var name = (await TourOf(tour)).Name;
        var list = await AT.GetTournamentsAsync(name, null, null, null, null, 1, 20, null, awaitingSettlement: true); Is(list, 200);
        Assert.Contains(list.Data!.Items, x => x.Id == tour);
        Assert.Empty((await AT.GetTournamentsAsync(name, null, null, null, null, 1, 20, null, awaitingSettlement: false)).Data!.Items);
        Assert.True((await AT.GetStatisticsAsync()).Data!.AwaitingSettlement >= 1);
        Assert.True((await Svc<IAdminDashboardService>().GetOverviewAsync(null, null)).Data!.Pending.TournamentSettlements >= 1);
    }

    // ---------------- TM-1, TM-2: khóa / mở khóa đội
    [Fact, UT("LockTeamAsync / UnlockTeamAsync", 'N', "Đội có 1 thành viên ngoài đội trưởng", "Admin khóa rồi mở khóa", "200; thành viên nhận thông báo; AuditLog ghi Admin thực hiện")]
    public async Task LockUnlockTeam_notifiesMembers_andAudits()
    {
        var m = await User(); var (_, team) = await Team(m); var admin = await User("Admin");
        Is(await ATeam.LockTeamAsync(admin.Id, team, new() { Reason = "Tên phản cảm" }), 200);
        Assert.True(await Notified(m.Id, "Đội của bạn đã bị khóa", team));
        Is(await ATeam.UnlockTeamAsync(team, admin.Id), 200);
        await using var db = Db();
        Assert.True(await db.AuditLogs.AnyAsync(l => l.Action == AdminTeamService.LockTeamAction && l.UserId == admin.Id));
        Assert.True(await db.AuditLogs.AnyAsync(l => l.Action == AdminTeamService.UnlockTeamAction && l.UserId == admin.Id));
    }

    // ---------------- TM-3: giải tán đội có kèo đội sắp đá
    [Fact, UT("DisbandTeamAsync (Admin)", 'A', "Đội là đội nhận của kèo đội đã đủ, chưa tới giờ", "Admin giải tán", "400", "Đội đang có kèo đội sắp đá")]
    public async Task DisbandTeam_filledTeamCard_blocked()
    {
        var (_, team) = await Team(await User());
        var (_, _, c, _) = await Venue(); var h = await User(balance: 1_000_000); var sl = await Slot(c, Hour(72), price: 150_000);
        var created = await Svc<ILfgService>().CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SlotsNeeded = 2, Description = "Kèo" }); Is(created, 201);
        await using (var db = Db())
        {
            var card = await db.LfgCards.FindAsync(created.Data!.Id);
            card!.ChallengerTeamId = team; card.Status = LfgCardStatus.FILLED; await db.SaveChangesAsync();
        }
        Is(await ATeam.DisbandTeamAsync(team, null, (await User("Admin")).Id), 400, "kèo đội sắp đá");
    }

    // ---------------- EL-1, EL-3, CM-1: duyệt bằng chứng
    [Fact, UT("ReviewAssessmentAsync", 'N', "Khảo sát có bằng chứng chờ duyệt", "Admin duyệt",
        "200; badge skillEvidence đếm trước khi duyệt; người chơi nhận thông báo (SPORT_RATING); AuditLog REVIEW_SKILL_EVIDENCE")]
    public async Task ReviewEvidence_notifiesAndAudits()
    {
        var s = await Sport(); var u = await User(rated: false);
        var r = await SR.SubmitAsync(u.Id, s.Id, new() { Answers = Answers.Max(), Techniques = Answers.Tech(5, 5, 5, 5, 5), EvidenceUrls = new() { "https://img.ut.vn/cup.jpg" } });
        Is(r, 201);
        Assert.True((await Svc<IAdminDashboardService>().GetOverviewAsync(null, null)).Data!.Pending.SkillEvidence >= 1);
        var admin = await User("Admin");
        Is(await SR.ReviewAssessmentAsync(admin.Id, r.Data!.Id, new() { Approve = true }), 200, "Elo khởi đầu được cập nhật");
        await using var db = Db();
        Assert.True(await db.NotificationLogs.AnyAsync(n => n.UserId == u.Id && n.ReferenceType == NotificationReferenceTypes.SportRating && n.ReferenceId == s.Id));
        Assert.True(await db.AuditLogs.AnyAsync(l => l.Action == SkillRatingService.ReviewEvidenceAction && l.UserId == admin.Id));
    }

    // ---------------- EL-2: duyệt bằng chứng khi đã bị phạt
    [Fact, UT("ReviewAssessmentAsync", 'A', "Khảo sát có bằng chứng chờ duyệt, môn đã bị phạt khai gian", "Admin duyệt", "400", "Người chơi đã bị phạt khai gian ở môn này")]
    public async Task ReviewEvidence_penalized_blocked()
    {
        var s = await Sport(); var u = await User(rated: false); var admin = await User("Admin");
        var r = await SR.SubmitAsync(u.Id, s.Id, new() { Answers = Answers.Max(), Techniques = Answers.Tech(5, 5, 5, 5, 5), EvidenceUrls = new() { "https://img.ut.vn/cup.jpg" } });
        Guid ratingId; await using (var db = Db()) ratingId = await db.SportRatings.Where(x => x.OwnerId == u.Id && x.SportCategoryId == s.Id && x.OwnerType == EloRules.OwnerUser).Select(x => x.Id).FirstAsync();
        Is(await SR.PenalizeAsync(admin.Id, ratingId, new() { Reason = "Khai gian" }), 200);
        Is(await SR.ReviewAssessmentAsync(admin.Id, r.Data!.Id, new() { Approve = true }), 400, "đã bị phạt khai gian");
    }

    // ---------------- EL-4
    [Fact, UT("GetAssessmentsAsync", 'A', "", "evidenceStatus = XYZ", "400", "evidenceStatus chỉ nhận")]
    public async Task Assessments_invalidStatus() => Is(await SR.GetAssessmentsAsync("XYZ"), 400, "evidenceStatus chỉ nhận");

    // ---------------- E18: gỡ phạt khai gian
    [Fact, UT("RevokePenaltyAsync", 'N', "Người chơi Elo 1000, Fair Play 100, bị phạt (Elo 1500, Fair Play 80)", "Admin gỡ phạt, restoreRating = true; gỡ lần 2",
        "200; Elo 1000, Fair Play 100, mở lại khảo sát, người chơi nhận thông báo; lần 2: 400", "Đã gỡ phạt")]
    public async Task RevokePenalty_restores()
    {
        var u = await User(); var s = await Sport(); var admin = await User("Admin");
        Guid ratingId; await using (var db = Db()) ratingId = await db.SportRatings.Where(x => x.OwnerId == u.Id && x.SportCategoryId == s.Id && x.OwnerType == EloRules.OwnerUser).Select(x => x.Id).FirstAsync();
        Is(await SR.PenalizeAsync(admin.Id, ratingId, new() { NewRating = 1500, Reason = "Khai thấp" }), 200);
        Is(await SR.RevokePenaltyAsync(admin.Id, ratingId, new() { Reason = "Phạt nhầm" }), 200, "Đã gỡ phạt");
        await using (var db = Db())
        {
            var r = await db.SportRatings.AsNoTracking().FirstAsync(x => x.Id == ratingId);
            Assert.Equal(1000, r.Rating); Assert.False(r.IsAssessmentLocked);
            Assert.Equal(100m, (await db.Accounts.AsNoTracking().FirstAsync(a => a.Id == u.Id)).FairPlayScore);
        }
        Assert.True(await Notified(u.Id, "Đã gỡ phạt khai sai trình độ", s.Id));
        Is(await SR.RevokePenaltyAsync(admin.Id, ratingId, new() { Reason = "Lần 2" }), 400, "không bị phạt");
    }
}
