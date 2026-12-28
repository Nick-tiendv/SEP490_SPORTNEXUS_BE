using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.MasterData;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Các case của đợt sửa nhóm Hệ thống của Admin: danh mục, thông báo, cài đặt (docs/HE_THONG_ADMIN.md)</summary>
public class AdminSystemFixTests(DbFixture fx) : TeamBase(fx)
{
    IAdminMasterDataService Md => Svc<IAdminMasterDataService>();
    IAdminNotificationService Nt => Svc<IAdminNotificationService>();
    INotificationService UserNt => Svc<INotificationService>();
    IAdminFairPlayService Fp => Svc<IAdminFairPlayService>();
    IAdminWalletService Wallet => Svc<IAdminWalletService>();
    IUserProfileService Profile => Svc<IUserProfileService>();

    async Task<SportCategory> SportOf(Guid id) { await using var db = Db(); return await db.SportCategories.AsNoTracking().FirstAsync(s => s.Id == id); }

    async Task<bool> Audited(Guid adminId, string action) { await using var db = Db(); return await db.AuditLogs.AnyAsync(a => a.UserId == adminId && a.Action == action); }

    // ---------------- DM-1: sửa môn không làm mất cấu hình
    [Fact, UT("UpdateSportAsync", 'N', "Môn luật VOLLEYBALL, ca 90 phút, đội 6-12 người", "Sửa chỉ gửi name + rulesDescription (như FE)",
        "200; luật, thời lượng ca, số người mỗi đội giữ nguyên", "Đã cập nhật môn thể thao")]
    public async Task UpdateSport_onlyNameAndRules_keepsConfig()
    {
        var s = await Sport(slotMinutes: 90, scoring: "VOLLEYBALL");
        Is(await Md.UpdateSportAsync(s.Id, new() { Name = s.Name + " mới", RulesDescription = "Luật mới" }), 200, "Đã cập nhật môn thể thao");
        var after = await SportOf(s.Id);
        Assert.Equal("VOLLEYBALL", after.ScoringRule);
        Assert.Equal(90, after.DefaultSlotMinutes);
        Assert.Equal(1, after.MinTeamSize); Assert.Equal(11, after.MaxTeamSize);
        Assert.Equal("Luật mới", after.RulesDescription);
    }

    [Fact, UT("UpdateSportAsync", 'N', "Môn tên Tennis đang chọn luật GENERIC_SETS", "scoringRule = \"AUTO\"", "200; luật lưu null (tự nhận theo tên: TENNIS)")]
    public async Task UpdateSport_autoRule_clears()
    {
        var s = await Sport(Uniq("Tennis "), scoring: "GENERIC_SETS");
        var r = await Md.UpdateSportAsync(s.Id, new() { Name = s.Name, ScoringRule = "AUTO" }); Is(r, 200);
        Assert.Null((await SportOf(s.Id)).ScoringRule);
        Assert.True(r.Data!.ScoringRuleAuto); Assert.Equal("TENNIS", r.Data.ScoringRule);
    }

    [Fact, UT("UpdateSportAsync", 'A', "Môn tồn tại", "scoringRule = \"CHESS\"", "400", "Luật tính điểm chỉ nhận: AUTO, ...")]
    public async Task UpdateSport_invalidRule_400()
    {
        var s = await Sport();
        Is(await Md.UpdateSportAsync(s.Id, new() { Name = s.Name, ScoringRule = "CHESS" }), 400, "AUTO");
    }

    [Fact, UT("UpdateSportAsync", 'N', "Môn ca 60 phút", "defaultSlotMinutes = 120",
        "200; message nhắc ca đã sinh giữ nguyên, bấm Gộp ca", "Đã cập nhật môn thể thao. Thời lượng ca 120 phút áp dụng cho các ca sinh từ bây giờ; ca đã sinh giữ nguyên...")]
    public async Task UpdateSport_slotChanged_messageHint()
    {
        var s = await Sport(slotMinutes: 60);
        Is(await Md.UpdateSportAsync(s.Id, new() { Name = s.Name, DefaultSlotMinutes = 120 }), 200, "ca đã sinh giữ nguyên");
        Assert.Equal(120, (await SportOf(s.Id)).DefaultSlotMinutes);
    }

    [Fact, UT("UpdateSportAsync", 'N', "Môn có maxTeamSize = 11", "minTeamSize = 12 (không gửi max)", "400 (kiểm tra trên giá trị sau khi ghép với giá trị cũ)", "Số người tối thiểu không được lớn hơn số người tối đa mỗi đội")]
    public async Task UpdateSport_teamSizeMergedValidation()
    {
        var s = await Sport();
        Is(await Md.UpdateSportAsync(s.Id, new() { Name = s.Name, MinTeamSize = 12 }), 400, "không được lớn hơn");
    }

    // ---------------- DM-2: không đổi luật khi giải đang diễn ra
    [Fact, UT("UpdateSportAsync", 'A', "Môn có 1 giải IN_PROGRESS", "Đổi scoringRule sang GENERIC_TOTAL", "400", "Môn đang có 1 giải đấu đang diễn ra, không thể đổi luật tính điểm")]
    public async Task UpdateSport_changeRule_inProgressTournament_400()
    {
        var (_, _, sport, tour) = await Tour();
        await using (var db = Db()) { var t = (await db.Tournaments.FindAsync(tour))!; t.Status = TournamentStatus.IN_PROGRESS; await db.SaveChangesAsync(); }
        var before = SportScoringRules.EffectiveRule(sport.ScoringRule, sport.Name);
        var other = before == "GENERIC_TOTAL" ? "GENERIC_SETS" : "GENERIC_TOTAL";
        Is(await Md.UpdateSportAsync(sport.Id, new() { Name = sport.Name, ScoringRule = other }), 400, "đang diễn ra");
        // Chỉ sửa mô tả (luật giữ nguyên) vẫn được
        Is(await Md.UpdateSportAsync(sport.Id, new() { Name = sport.Name, RulesDescription = "Cập nhật mô tả" }), 200);
    }

    // ---------------- DM-4, DM-5: xóa tiện ích trong transaction + AuditLog
    [Fact, UT("DeleteAmenityAsync", 'N', "Tiện ích gắn 1 cơ sở", "Admin xóa tiện ích",
        "200; gỡ khỏi cơ sở, IsDeleted = true, AuditLog DELETE_AMENITY lưu danh sách cơ sở", "Đã xóa tiện ích và gỡ khỏi 1 cơ sở")]
    public async Task DeleteAmenity_removesAndAudits()
    {
        var admin = await User("Admin"); var o = await Owner(); var f = await Facility(o);
        var a = await Add(new Amenity { Id = Guid.NewGuid(), Name = Uniq("Wifi ") });
        await Add(new FacilityAmenity { FacilityId = f.Id, AmenityId = a.Id });
        Is(await Md.DeleteAmenityAsync(a.Id, admin.Id), 200, "gỡ khỏi 1 cơ sở");
        await using var db = Db();
        Assert.False(await db.FacilityAmenities.AnyAsync(x => x.AmenityId == a.Id));
        Assert.True((await db.Amenities.FindAsync(a.Id))!.IsDeleted);
        var log = await db.AuditLogs.SingleAsync(x => x.UserId == admin.Id && x.Action == AuditTrail.DeleteAmenity);
        Assert.Contains(f.Id.ToString(), log.OldValues);
    }

    [Fact, UT("CreateSportAsync / UpdateSportAsync / DeleteSportAsync / RestoreSportAsync", 'N', "", "Admin thêm, sửa, xóa, khôi phục môn",
        "AuditLog CREATE_SPORT, UPDATE_SPORT, DELETE_SPORT, RESTORE_SPORT gắn Admin")]
    public async Task SportCrud_writesAudit()
    {
        var admin = await User("Admin");
        var r = await Md.CreateSportAsync(new() { Name = Uniq("Môn "), ScoringRule = "GENERIC_SETS" }, admin.Id); Is(r, 201);
        var id = r.Data!.Id;
        Is(await Md.UpdateSportAsync(id, new() { Name = r.Data.Name + "x" }, admin.Id), 200);
        Is(await Md.DeleteSportAsync(id, admin.Id), 200);
        Is(await Md.RestoreSportAsync(id, admin.Id), 200);
        foreach (var action in new[] { AuditTrail.CreateSport, AuditTrail.UpdateSport, AuditTrail.DeleteSport, AuditTrail.RestoreSport })
            Assert.True(await Audited(admin.Id, action), action);
    }

    // ---------------- M20: môn bị xóa ẩn khỏi môn yêu thích, khôi phục là hiện lại
    [Fact, UT("GetSportsListAsync / UpdateSportsAsync", 'B', "Người chơi chọn 2 môn A, B; Admin xóa môn A",
        "Xem danh sách; cập nhật danh sách chỉ còn B; Admin khôi phục A", "Lúc A bị xóa chỉ thấy B; cập nhật không xóa A; khôi phục A thì thấy lại A")]
    public async Task UserSports_hideDeletedSport_restoreBack()
    {
        var u = await User(); var a = await Sport(); var b = await Sport();
        Is(await Profile.UpdateSportsAsync(u.Id, new() { Sports = new() { new() { SportCategoryId = a.Id, SkillLevel = "BEGINNER" }, new() { SportCategoryId = b.Id, SkillLevel = "BEGINNER" } } }), 200);
        Is(await Md.DeleteSportAsync(a.Id), 200);
        Assert.Equal(new[] { b.Id }, (await Profile.GetSportsListAsync(u.Id)).Select(x => x.SportCategoryId).ToArray());
        Is(await Profile.UpdateSportsAsync(u.Id, new() { Sports = new() { new() { SportCategoryId = b.Id, SkillLevel = "INTERMEDIATE" } } }), 200);
        Is(await Md.RestoreSportAsync(a.Id), 200);
        Assert.Contains(await Profile.GetSportsListAsync(u.Id), x => x.SportCategoryId == a.Id);
    }

    // ---------------- CD-2, CD-3, CD-4: cài đặt Fair Play / check-in
    [Fact, UT("UpdateSettingsAsync", 'N', "Ngưỡng Fair Play 30", "Chỉ gửi checkInOpenBeforeMinutes = 45",
        "200; ngưỡng vẫn 30, check-in 45; AuditLog UPDATE_FAIR_PLAY_SETTINGS", "Đã cập nhật cài đặt Fair Play / check-in")]
    public async Task FairPlaySettings_onlyCheckIn_keepsMinScore()
    {
        var admin = await User("Admin");
        Is(await Fp.UpdateSettingsAsync(admin.Id, new() { MinClaimScore = 30 }), 200);
        var r = await Fp.UpdateSettingsAsync(admin.Id, new() { CheckInOpenBeforeMinutes = 45 }); Is(r, 200);
        Assert.Equal(30m, r.Data!.MinClaimScore); Assert.Equal(45, r.Data.CheckInOpenBeforeMinutes);
        Assert.Equal(30m, (await Fp.GetSettingsAsync()).Data!.MinClaimScore);
        Assert.True(await Audited(admin.Id, AuditTrail.UpdateFairPlaySettings));
        await Fp.UpdateSettingsAsync(admin.Id, new() { CheckInOpenBeforeMinutes = 30 });
    }

    [Fact, UT("UpdateSettingsAsync", 'A', "", "Body rỗng {}", "400", "Vui lòng nhập minClaimScore hoặc checkInOpenBeforeMinutes")]
    public async Task FairPlaySettings_emptyBody_400() { var admin = await User("Admin"); Is(await Fp.UpdateSettingsAsync(admin.Id, new()), 400, "Vui lòng nhập"); }

    [Fact, UT("UpdateSettingsAsync", 'B', "", "minClaimScore = 50 (> mức tự hồi 40)", "200 kèm cảnh báo", "...Lưu ý: ngưỡng 50 cao hơn mức điểm tự hồi tối đa (40)...")]
    public async Task FairPlaySettings_aboveRecoveryCap_warns()
    {
        var admin = await User("Admin");
        Is(await Fp.UpdateSettingsAsync(admin.Id, new() { MinClaimScore = 50 }), 200, "Lưu ý");
        var r = await Fp.UpdateSettingsAsync(admin.Id, new() { MinClaimScore = 30 }); Is(r, 200);
        Assert.DoesNotContain("Lưu ý", r.Message);
    }

    [Fact, UT("RunSettlementAsync", 'N', "", "Admin bấm chạy đối soát", "200; AuditLog RUN_SETTLEMENT gắn Admin")]
    public async Task RunSettlement_writesAudit()
    {
        var admin = await User("Admin");
        Is(await Wallet.RunSettlementAsync(admin.Id), 200);
        Assert.True(await Audited(admin.Id, AuditTrail.RunSettlement));
    }

    // ---------------- TB-1: liên kết phải tồn tại
    [Fact, UT("CreateBroadcastAsync", 'A', "", "referenceType = TOURNAMENT, referenceId ngẫu nhiên", "400", "Không tìm thấy giải đấu có id ... để liên kết")]
    public async Task Broadcast_referenceMissing_400()
    {
        var admin = await User("Admin"); var u = await User();
        Is(await Nt.CreateBroadcastAsync(admin.Id, new() { Title = "T", Body = "B", Target = "USERS", UserIds = new() { u.Id }, ReferenceType = "TOURNAMENT", ReferenceId = Guid.NewGuid() }), 400, "Không tìm thấy giải đấu");
    }

    [Fact, UT("CreateBroadcastAsync", 'N', "Cơ sở tồn tại", "referenceType = FACILITY, referenceId = id cơ sở", "201")]
    public async Task Broadcast_referenceExists_201()
    {
        var admin = await User("Admin"); var u = await User(); var f = await Facility(await Owner());
        Is(await Nt.CreateBroadcastAsync(admin.Id, new() { Title = "T", Body = "B", Target = "USERS", UserIds = new() { u.Id }, ReferenceType = "FACILITY", ReferenceId = f.Id }), 201);
    }

    // ---------------- TB-2: realtime mang id thông báo của từng người
    [Fact, UT("CreateBroadcastAsync", 'N', "2 người nhận", "Gửi ngay target = USERS",
        "Mỗi người nhận realtime có Id = id thông báo của mình, BroadcastId = id đợt; đánh dấu đã đọc bằng Id đó → 200; danh sách có broadcastId")]
    public async Task Broadcast_pushesOwnNotificationId()
    {
        var admin = await User("Admin"); var a = await User(); var b = await User();
        var r = await Nt.CreateBroadcastAsync(admin.Id, new() { Title = "Bảo trì", Body = "Tối nay", Target = "USERS", UserIds = new() { a.Id, b.Id } }); Is(r, 201);
        var broadcastId = r.Data!.Id;
        await using var db = Db();
        foreach (var u in new[] { a, b })
        {
            var logId = await db.NotificationLogs.Where(n => n.UserId == u.Id && n.BroadcastId == broadcastId).Select(n => n.Id).SingleAsync();
            var pushed = Fakes.Pusher.BroadcastReceived[u.Id];
            Assert.Equal(logId, pushed.Id); Assert.Equal(broadcastId, pushed.BroadcastId);
        }
        Is(await UserNt.MarkAsReadAsync(a.Id, Fakes.Pusher.BroadcastReceived[a.Id].Id), 200);
        var list = await UserNt.GetMyNotificationsAsync(b.Id, new());
        Assert.Contains(list.Data!.Items, n => n.BroadcastId == broadcastId);
        Assert.True(await Audited(admin.Id, AuditTrail.SendBroadcast));
    }

    // ---------------- TB-3: thu hồi báo realtime
    [Fact, UT("CancelOrRecallAsync", 'N', "Đợt đã gửi tới 1 người (chưa đọc)", "Admin thu hồi",
        "200; app người nhận nhận notificationRemoved đúng id, unreadCount giảm; AuditLog RECALL_BROADCAST", "Đã thu hồi thông báo khỏi hộp thư của 1 người.")]
    public async Task Recall_pushesRemoved()
    {
        var admin = await User("Admin"); var u = await User();
        var r = await Nt.CreateBroadcastAsync(admin.Id, new() { Title = "T", Body = "B", Target = "USERS", UserIds = new() { u.Id } }); Is(r, 201);
        var logId = Fakes.Pusher.BroadcastReceived[u.Id].Id;
        Is(await Nt.CancelOrRecallAsync(r.Data!.Id, admin.Id), 200, "1 người");
        var removed = Fakes.Pusher.Removed[u.Id];
        Assert.Equal(logId, removed.Id); Assert.Equal(r.Data.Id, removed.BroadcastId);
        Assert.Equal((await UserNt.GetUnreadCountAsync(u.Id)).Data!.Total, removed.UnreadCount);
        Assert.True(await Audited(admin.Id, AuditTrail.RecallBroadcast));
    }

    // ---------------- TB-4: nói rõ người nhận nào lỗi
    [Fact, UT("CreateBroadcastAsync", 'A', "1 người nhận đã bị khóa", "target = USERS gồm 1 người hợp lệ + 1 người bị khóa",
        "400; ErrorCode BROADCAST_INVALID_USERS, ErrorDetail.invalidUserIds = [người bị khóa]", "1 người nhận không tồn tại hoặc đã bị khóa, hãy bỏ chọn rồi gửi lại.")]
    public async Task Broadcast_invalidUsers_listed()
    {
        var admin = await User("Admin"); var ok = await User(); var locked = await User(active: false);
        var r = await Nt.CreateBroadcastAsync(admin.Id, new() { Title = "T", Body = "B", Target = "USERS", UserIds = new() { ok.Id, locked.Id } });
        Is(r, 400, "bỏ chọn");
        Assert.Equal(ErrorCodes.BroadcastInvalidUsers, r.ErrorCode);
        var ids = (IEnumerable<Guid>)r.ErrorDetail!.GetType().GetProperty("invalidUserIds")!.GetValue(r.ErrorDetail)!;
        Assert.Equal(new[] { locked.Id }, ids.ToArray());
    }

    // ---------------- TB-6: sửa đợt hẹn giờ + bộ lọc
    [Fact, UT("UpdateBroadcastAsync", 'N', "Đợt hẹn giờ sau 2 giờ", "Sửa tiêu đề, hẹn sau 3 giờ", "200; tiêu đề mới, vẫn SCHEDULED; AuditLog UPDATE_BROADCAST", "Đã cập nhật, hẹn gửi thông báo lúc ...")]
    public async Task UpdateBroadcast_scheduled_ok()
    {
        var admin = await User("Admin"); var u = await User();
        var r = await Nt.CreateBroadcastAsync(admin.Id, new() { Title = "Cũ", Body = "B", Target = "USERS", UserIds = new() { u.Id }, ScheduledAt = Now.AddHours(2) }); Is(r, 201);
        var up = await Nt.UpdateBroadcastAsync(admin.Id, r.Data!.Id, new() { Title = "Mới", Body = "B", Target = "USERS", UserIds = new() { u.Id }, ScheduledAt = Now.AddHours(3) });
        Is(up, 200, "Đã cập nhật");
        Assert.Equal("Mới", up.Data!.Title); Assert.Equal("SCHEDULED", up.Data.Status);
        Assert.True(await Audited(admin.Id, AuditTrail.UpdateBroadcast));
    }

    [Fact, UT("UpdateBroadcastAsync", 'N', "Đợt hẹn giờ", "Sửa và bỏ trống scheduledAt", "200; gửi ngay, status SENT", "Đã gửi thông báo tới 1 người.")]
    public async Task UpdateBroadcast_noSchedule_sendsNow()
    {
        var admin = await User("Admin"); var u = await User();
        var r = await Nt.CreateBroadcastAsync(admin.Id, new() { Title = "T", Body = "B", Target = "USERS", UserIds = new() { u.Id }, ScheduledAt = Now.AddHours(2) }); Is(r, 201);
        var up = await Nt.UpdateBroadcastAsync(admin.Id, r.Data!.Id, new() { Title = "T", Body = "B", Target = "USERS", UserIds = new() { u.Id } });
        Is(up, 200, "Đã gửi thông báo tới 1 người");
        Assert.Equal("SENT", up.Data!.Status);
    }

    [Fact, UT("UpdateBroadcastAsync", 'A', "Đợt đã gửi", "Sửa đợt đó", "400", "Chỉ sửa được đợt đang hẹn giờ (chưa gửi).")]
    public async Task UpdateBroadcast_sent_400()
    {
        var admin = await User("Admin"); var u = await User();
        var r = await Nt.CreateBroadcastAsync(admin.Id, new() { Title = "T", Body = "B", Target = "USERS", UserIds = new() { u.Id } }); Is(r, 201);
        Is(await Nt.UpdateBroadcastAsync(admin.Id, r.Data!.Id, new() { Title = "X", Body = "B", Target = "ALL" }), 400, "Chỉ sửa được");
    }

    [Fact, UT("UpdateBroadcastAsync", 'A', "", "broadcastId không tồn tại", "404", "Không tìm thấy đợt thông báo.")]
    public async Task UpdateBroadcast_notFound_404() { var admin = await User("Admin"); Is(await Nt.UpdateBroadcastAsync(admin.Id, Guid.NewGuid(), new() { Title = "T", Body = "B" }), 404); }

    [Fact, UT("GetBroadcastsAsync", 'N', "2 đợt: 1 đợt USERS tiêu đề chứa mã riêng, 1 đợt khác", "keyword = mã riêng, target = USERS, fromDate = toDate = hôm nay",
        "200; chỉ trả đợt khớp")]
    public async Task GetBroadcasts_filters()
    {
        var admin = await User("Admin"); var u = await User(); var code = Uniq("KM");
        Is(await Nt.CreateBroadcastAsync(admin.Id, new() { Title = "Khuyến mãi " + code, Body = "B", Target = "USERS", UserIds = new() { u.Id } }), 201);
        Is(await Nt.CreateBroadcastAsync(admin.Id, new() { Title = "Khác", Body = "B", Target = "USERS", UserIds = new() { u.Id } }), 201);
        var r = await Nt.GetBroadcastsAsync(new() { Keyword = code.ToLower(), Target = "USERS", FromDate = VietnamTime.Today, ToDate = VietnamTime.Today });
        Is(r, 200);
        Assert.Single(r.Data!.Items); Assert.Contains(code, r.Data.Items.First().Title);
    }

    [Fact, UT("GetBroadcastsAsync", 'A', "", "fromDate > toDate / target = X", "400")]
    public async Task GetBroadcasts_badFilter_400()
    {
        Is(await Nt.GetBroadcastsAsync(new() { FromDate = VietnamTime.Today, ToDate = VietnamTime.Today.AddDays(-1) }), 400);
        Is(await Nt.GetBroadcastsAsync(new() { Target = "X" }), 400);
    }

    // ---------------- TB-5: thống kê theo ngày đếm trên DB
    [Fact, UT("GetStatisticsAsync", 'N', "Hôm nay gửi 1 thông báo cho 1 người", "days = 7", "200; 7 ngày, ngày cuối (hôm nay) Sent ≥ 1, tổng theo ngày = tổng gửi")]
    public async Task Statistics_dailyFromDb()
    {
        var admin = await User("Admin"); var u = await User();
        Is(await Nt.CreateBroadcastAsync(admin.Id, new() { Title = "T", Body = "B", Target = "USERS", UserIds = new() { u.Id } }), 201);
        var r = await Nt.GetStatisticsAsync(7); Is(r, 200);
        Assert.Equal(7, r.Data!.Daily.Count);
        Assert.Equal(VietnamTime.Today.ToString("yyyy-MM-dd"), r.Data.Daily[^1].Date);
        Assert.True(r.Data.Daily[^1].Sent >= 1);
        Assert.Equal(r.Data.TotalSent, r.Data.Daily.Sum(d => d.Sent));
    }

    [Fact, UT("GetStatisticsAsync", 'B', "1 thông báo gửi lúc 18:00 hôm qua (giờ VN, sau 12h trưa)", "days = 7",
        "200; thông báo tính vào ngày hôm qua, không bị đẩy sang hôm nay")]
    public async Task Statistics_afternoonCountsSameDay()
    {
        var admin = await User("Admin"); var u = await User();
        Is(await Nt.CreateBroadcastAsync(admin.Id, new() { Title = "T", Body = "B", Target = "USERS", UserIds = new() { u.Id } }), 201);
        var yesterday18h = new DateTimeOffset(VietnamTime.Today.AddDays(-1).AddHours(18), TimeSpan.FromHours(7)).ToUniversalTime();
        await using (var db = Db())
            await db.NotificationLogs.Where(n => n.UserId == u.Id).ExecuteUpdateAsync(x => x.SetProperty(n => n.CreatedAt, yesterday18h));
        var before = (await Nt.GetStatisticsAsync(7)).Data!;
        Assert.Equal(VietnamTime.Today.AddDays(-1).ToString("yyyy-MM-dd"), before.Daily[^2].Date);
        Assert.True(before.Daily[^2].Sent >= 1);
        Assert.Equal(before.TotalSent, before.Daily.Sum(d => d.Sent));
    }
}
