using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.MasterData;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Admin đổi chính sách hoạt động (môn, thể thức, quy tắc) thì mọi tài khoản nhận thông báo</summary>
[Collection(RuntimeSettingsCollection.Name)]
public class PolicyNoticeTests(DbFixture fx) : TeamBase(fx)
{
    IAdminMasterDataService Md => Svc<IAdminMasterDataService>();
    IAdminNotificationService Nt => Svc<IAdminNotificationService>();
    ISportFormatService Formats => Svc<ISportFormatService>();
    ISystemSettingService Settings => Svc<ISystemSettingService>();

    /// <summary>Nội dung các đợt thông báo chính sách Admin này sinh ra, cũ trước mới sau</summary>
    async Task<List<string>> Notices(Guid admin)
    {
        await using var db = Db();
        return await db.NotificationBroadcasts.Where(b => b.CreatedById == admin && b.Title == PolicyNotice.Title).OrderBy(b => b.CreatedAt).Select(b => b.Body).ToListAsync();
    }
    /// <summary>Số thông báo có nội dung này trong hộp thư của 1 người</summary>
    async Task<int> Inbox(Guid user, string body) { await using var db = Db(); return await db.NotificationLogs.CountAsync(n => n.UserId == user && n.Body == body && n.Type == "SYSTEM"); }

    [Fact, UT("CreateSportAsync + DispatchDueBroadcastsAsync", 'N', "Có người chơi, chủ sân, Admin khác, 1 tài khoản bị khóa", "Admin thêm môn; chạy job gửi 2 lần",
        "Người chơi, chủ sân, Admin khác mỗi người nhận đúng 1 thông báo (cả realtime); Admin vừa thêm và tài khoản bị khóa không nhận")]
    public async Task NewSport_noticeToEveryAccount()
    {
        var admin = await User("Admin"); var other = await User("Admin"); var player = await User(); var owner = await Owner(); var locked = await User(active: false);
        var name = Uniq("Môn "); Is(await Md.CreateSportAsync(new() { Name = name, ScoringRule = "GENERIC_SETS" }, admin.Id), 201);
        var body = Assert.Single(await Notices(admin.Id)); Assert.Equal($"Hệ thống vừa thêm môn thể thao mới: {name}.", body);

        await Nt.DispatchDueBroadcastsAsync(DateTimeOffset.UtcNow); await Nt.DispatchDueBroadcastsAsync(DateTimeOffset.UtcNow);
        foreach (var u in new[] { player, owner, other })
        {
            Assert.Equal(1, await Inbox(u.Id, body));
            Assert.Equal((PolicyNotice.Title, body), (Fx.Fakes.Pusher.BroadcastReceived[u.Id].Title, Fx.Fakes.Pusher.BroadcastReceived[u.Id].Body));
        }
        foreach (var u in new[] { admin, locked }) Assert.Equal(0, await Inbox(u.Id, body));
    }

    [Fact, UT("UpdateSportAsync / DeleteSportAsync / RestoreSportAsync", 'N', "Môn ca 60 phút", "Lưu lại y nguyên; trùng tên môn khác; đổi tên + luật chơi + thời lượng ca; xóa; khôi phục",
        "2 lần đầu không báo; sau đó mỗi thao tác 1 thông báo, nêu đúng phần đã đổi")]
    public async Task SportChanges_oneNoticeEach()
    {
        var admin = await User("Admin"); var s = await Sport(scoring: "GENERIC_SETS"); var taken = await Sport();
        Is(await Md.UpdateSportAsync(s.Id, new() { Name = s.Name, RulesDescription = s.RulesDescription }, admin.Id), 200);
        Is(await Md.UpdateSportAsync(s.Id, new() { Name = taken.Name }, admin.Id), 409);
        Assert.Empty(await Notices(admin.Id));

        var name = s.Name + " mới"; int slot = s.DefaultSlotMinutes == 90 ? 120 : 90;
        Is(await Md.UpdateSportAsync(s.Id, new() { Name = name, RulesDescription = "Luật chơi mới", DefaultSlotMinutes = slot }, admin.Id), 200);
        Is(await Md.DeleteSportAsync(s.Id, admin.Id), 200); Is(await Md.RestoreSportAsync(s.Id, admin.Id), 200);
        Assert.Equal(new[]
        {
            $"Môn {name} vừa cập nhật: tên môn (trước là {s.Name}), mô tả luật chơi, thời lượng ca {s.DefaultSlotMinutes} → {slot} phút.",
            $"Môn {name} đã ngừng hoạt động trên hệ thống.",
            $"Môn {name} đã hoạt động trở lại trên hệ thống."
        }, await Notices(admin.Id));
    }

    [Fact, UT("SportFormatService.CreateAsync / UpdateAsync / DeleteAsync", 'N', "Môn cầu lông đã có thể thức mặc định",
        "Thêm thể thức ẩn; mở ra; lưu y nguyên; đổi điểm mỗi ván; ẩn đi; xóa thể thức đang ẩn", "Chỉ 3 thông báo: có thể thức mới, vừa cập nhật (kèm luật mới), không còn dùng")]
    public async Task FormatChanges_onlyVisibleOnes()
    {
        var admin = await User("Admin"); var s = await Sport(scoring: "BADMINTON"); await Formats.EnsureDefaultsAsync();
        SportFormatRequest Req(int points, bool active) => new() { Name = "Giao hữu", IsActive = active, SetsToWin = 2, PointsToWin = points, WinByTwo = true, PlayersPerSide = 1, MinPlayersPresent = 1 };
        var created = await Formats.CreateAsync(s.Id, Req(11, false), admin.Id); Is(created, 201); var id = created.Data!.Id;
        Assert.Empty(await Notices(admin.Id));
        foreach (var r in new[] { Req(11, true), Req(11, true), Req(15, true), Req(15, false) }) Is(await Formats.UpdateAsync(s.Id, id, r, admin.Id), 200);
        Is(await Formats.DeleteAsync(s.Id, id, admin.Id), 200);

        var notices = await Notices(admin.Id); Assert.Equal(3, notices.Count);
        Assert.StartsWith($"Có thể thức thi đấu mới \"Giao hữu\" của môn {s.Name}: ", notices[0]); Assert.Contains("11 điểm", notices[0]);
        Assert.StartsWith($"Thể thức \"Giao hữu\" của môn {s.Name} vừa cập nhật: ", notices[1]); Assert.Contains("15 điểm", notices[1]); Assert.EndsWith("Giải đã tạo vẫn giữ luật cũ.", notices[1]);
        Assert.StartsWith($"Thể thức \"Giao hữu\" của môn {s.Name} không còn dùng", notices[2]);
    }

    [Fact, UT("SystemSettingService.UpdateAsync", 'N', "Cấu hình mặc định", "Đổi 1 quy tắc tiền; lưu lại giá trị cũ; giá trị sai; đổi 7 quy tắc một lần",
        "Thông báo nêu tên quy tắc, giá trị cũ → mới; không đổi hoặc lỗi thì không báo; 7 quy tắc: liệt kê 5, gộp 2")]
    public async Task SettingChanges_listed()
    {
        var admin = await User("Admin");
        Task Set(int code, params (string Key, decimal Value)[] v) => Task.Run(async () => Is(await Settings.UpdateAsync(admin.Id, new() { Values = v.ToDictionary(x => x.Key, x => x.Value) }), code));
        try
        {
            var min = RuntimeSettings.ByKey[SettingKeys.WalletMinDeposit];
            await Set(200, (min.Key, 20_000)); await Set(200, (min.Key, 20_000)); await Set(400, (min.Key, -1));
            Assert.Equal($"Quy tắc vừa thay đổi, áp dụng từ bây giờ:\n• Tài chính - {min.Label}: 10.000 {min.Unit} → 20.000 {min.Unit}", Assert.Single(await Notices(admin.Id)));

            await Set(200, (SettingKeys.BookingCancelPartialRefundPercent, 70), (SettingKeys.LfgLockMinutes, 1440), (SettingKeys.BookingBanDays, 8), (SettingKeys.OvertimeGraceMinutes, 5),
                (SettingKeys.TeamInvitationExpiryDays, RuntimeSettings.Get(SettingKeys.TeamInvitationExpiryDays) + 1), (SettingKeys.SkillRetakeDays, RuntimeSettings.Get(SettingKeys.SkillRetakeDays) + 1), (SettingKeys.TournamentScoreConfirmMinutes, 6));
            var body = (await Notices(admin.Id))[1]; Assert.Equal(6, body.Count(c => c == '•')); Assert.EndsWith("\n• và 2 thay đổi khác", body); Assert.Contains("80% → 70%", body);
        }
        finally { RuntimeSettings.Load(null, new Dictionary<string, string>()); }
    }

    [Fact, UT("UpdateSettingsAsync (Fair Play, voucher) / UpdateCommissionAsync", 'N', "Các màn cấu hình riêng", "Đổi giờ mở check-in, hoa hồng, % voucher; mỗi màn lưu 2 lần cùng giá trị",
        "Mỗi màn đúng 1 thông báo, chỉ nêu quy tắc thật sự đổi")]
    public async Task OlderSettingScreens_alsoNotify()
    {
        var admin = await User("Admin");
        try
        {
            for (int i = 0; i < 2; i++)
            {
                Is(await Svc<IAdminFairPlayService>().UpdateSettingsAsync(admin.Id, new() { CheckInOpenBeforeMinutes = 45 }), 200);
                Is(await Svc<IAdminWalletService>().UpdateCommissionAsync(admin.Id, new() { BookingFeePercent = 7.5m }), 200);
                Is(await Svc<IVoucherService>().UpdateSettingsAsync(admin.Id, new() { OwnerCancelPercent = 15 }), 200);
            }
            var n = await Notices(admin.Id); Assert.Equal(3, n.Count); Assert.All(n, b => Assert.Single(b, c => c == '•'));
            Assert.EndsWith("30 phút → 45 phút", n[0]); Assert.EndsWith("5% → 7,5%", n[1]); Assert.EndsWith("10% → 15%", n[2]);
        }
        finally { RuntimeSettings.Load(null, new Dictionary<string, string>()); }
    }

    [Fact, UT("CreateBroadcastAsync", 'N', "Có người chơi, chủ sân, Admin khác", "Admin tự gửi (vd đổi điều khoản) với target = EVERYONE; so với target = ALL", "EVERYONE: cả Admin khác nhận, người gửi không nhận; ALL: Admin khác không nhận")]
    public async Task ManualBroadcast_everyone()
    {
        var admin = await User("Admin"); var other = await User("Admin"); var player = await User(); var owner = await Owner(); string all = Uniq("ALL "), every = Uniq("EVERYONE ");
        Is(await Nt.CreateBroadcastAsync(admin.Id, new() { Title = "Điều khoản mới", Body = all, Target = "ALL" }), 201);
        Is(await Nt.CreateBroadcastAsync(admin.Id, new() { Title = "Điều khoản mới", Body = every, Target = "everyone" }), 201);
        Assert.Equal((1, 1, 0, 0), (await Inbox(player.Id, all), await Inbox(owner.Id, all), await Inbox(other.Id, all), await Inbox(admin.Id, all)));
        Assert.Equal((1, 1, 1, 0), (await Inbox(player.Id, every), await Inbox(owner.Id, every), await Inbox(other.Id, every), await Inbox(admin.Id, every)));
        Assert.Contains((await Nt.GetBroadcastsAsync(new() { Target = "EVERYONE" })).Data!.Items, b => b.Body == every);
    }
}
