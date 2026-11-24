using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Chế tài Ban tổ chức tự hủy giải: trừ Fair Play, đếm số lần, cấm tạo giải, báo khẩn khi người ngoài hủy sát ngày</summary>
public class TournamentOrganizerCancelTests(DbFixture fx) : TeamBase(fx)
{
    ITournamentService S => Tours;

    async Task<Account> Acc(Guid id) { await using var db = Db(); return (await db.Accounts.AsNoTracking().FirstAsync(a => a.Id == id)); }

    async Task<Guid> TourOf(Account o, Guid facilityId)
    {
        var name = Uniq("Giải ");
        Is(await S.CreateTournamentAsync(o.Id, new()
        {
            FacilityId = facilityId, CategoryId = (await TeamSport()).Id, Name = name, StartDate = Now.AddDays(14),
            Children = { new() { Name = "Bảng A", CategoryType = TournamentCategoryType.SINGLES, MaxParticipants = 4 } }
        }), 201);
        await using var db = Db();
        return await db.Tournaments.Where(t => t.Name == name && t.ParentTournamentId == null).Select(t => t.Id).FirstAsync();
    }

    async Task Register(Guid parent)
    {
        Guid child; await using (var db = Db()) child = await db.Tournaments.Where(t => t.ParentTournamentId == parent).Select(t => t.Id).FirstAsync();
        Is(await S.RegisterTournamentAsync((await User(balance: 500_000)).Id, child, null), 200);
    }

    [Fact, UT("CancelTournamentAsync", 'N', "Giải đã duyệt, 1 người đã đăng ký", "Ban tổ chức (chủ sân) tự hủy", "200; Ban tổ chức bị trừ 20 điểm Fair Play, OrganizerCancelCount = 1, chưa bị cấm", "Bạn bị trừ 20 điểm Fair Play")]
    public async Task SelfCancel_withRegistrations_penalized()
    {
        var (o, _, _, p, c) = await Tour(); Is(await S.RegisterTournamentAsync((await User()).Id, c, null), 200);
        Is(await S.CancelTournamentAsync(o.Id, p, "Bận việc"), 200, "trừ 20 điểm");
        var a = await Acc(o.Id);
        Assert.Equal(80m, a.FairPlayScore); Assert.Equal(1, a.OrganizerCancelCount); Assert.Null(a.TournamentBannedUntil);
    }

    [Fact, UT("CancelTournamentAsync", 'B', "Giải đã duyệt, chưa ai đăng ký", "Ban tổ chức tự hủy", "200; không bị trừ điểm, không tính lần hủy")]
    public async Task SelfCancel_noRegistrations_notPenalized()
    {
        var (o, _, _, p, _) = await Tour();
        Is(await S.CancelTournamentAsync(o.Id, p, "Đổi kế hoạch"), 200);
        var a = await Acc(o.Id); Assert.Equal(100m, a.FairPlayScore); Assert.Equal(0, a.OrganizerCancelCount);
    }

    [Fact, UT("CancelTournamentAsync", 'B', "Giải đã có người đăng ký", "Admin hủy hộ (isAdmin = true)", "200; Ban tổ chức không bị trừ điểm")]
    public async Task AdminCancel_notPenalized()
    {
        var (o, _, _, p, c) = await Tour(); Is(await S.RegisterTournamentAsync((await User()).Id, c, null), 200);
        Is(await S.CancelTournamentAsync((await User("Admin")).Id, p, "Vi phạm", true), 200);
        Assert.Equal(0, (await Acc(o.Id)).OrganizerCancelCount);
    }

    [Fact, UT("CancelTournamentAsync", 'B', "Ban tổ chức đã hủy 1 giải có người đăng ký trong 60 ngày", "Hủy giải thứ 2 có người đăng ký",
        "200; bị cấm tạo giải 90 ngày; tạo giải mới trả 403", "Bạn bị cấm tạo giải mới đến")]
    public async Task SecondCancelIn60Days_banned()
    {
        var o = await Owner(balance: 1_000_000); var f = await Facility(o);
        var t1 = await TourOf(o, f.Id); await Register(t1);
        Is(await S.CancelTournamentAsync(o.Id, t1, "Lần 1"), 200);
        var t2 = await TourOf(o, f.Id); await Register(t2);
        Is(await S.CancelTournamentAsync(o.Id, t2, "Lần 2"), 200, "cấm tạo giải");
        var a = await Acc(o.Id);
        Assert.Equal(2, a.OrganizerCancelCount); Assert.Equal(60m, a.FairPlayScore);
        Assert.True(a.TournamentBannedUntil > Now.AddDays(89));
        var r = await S.CreateTournamentAsync(o.Id, new()
        {
            FacilityId = f.Id, CategoryId = (await TeamSport()).Id, Name = Uniq("Giải "), StartDate = Now.AddDays(14),
            Children = { new() { Name = "Bảng A", CategoryType = TournamentCategoryType.SINGLES, MaxParticipants = 4 } }
        });
        Is(r, 403, "bị cấm tạo giải");
    }

    [Fact, UT("CreateTournamentAsync", 'A', "Chủ sân có điểm Fair Play 79", "Tạo giải", "403", "Điểm Fair Play của bạn (79) dưới 80 nên không thể tạo giải đấu mới.")]
    public async Task Create_lowFairPlay_forbidden()
    {
        var o = await Owner(balance: 1_000_000); var f = await Facility(o);
        await using (var db = Db()) { var a = await db.Accounts.FindAsync(o.Id); a!.FairPlayScore = 79m; await db.SaveChangesAsync(); }
        var r = await S.CreateTournamentAsync(o.Id, new()
        {
            FacilityId = f.Id, CategoryId = (await TeamSport()).Id, Name = Uniq("Giải "), StartDate = Now.AddDays(14),
            Children = { new() { Name = "Bảng A", CategoryType = TournamentCategoryType.SINGLES, MaxParticipants = 4 } }
        });
        Is(r, 403, "dưới 80");
    }

    [Fact, UT("CancelTournamentAsync", 'N', "Người chơi tổ chức giải (đã duyệt) ở cơ sở của chủ sân khác, bắt đầu sau 5 ngày, đã giữ 1 ca sân",
        "Ban tổ chức tự hủy", "200; chủ sân và Admin nhận thông báo khẩn; ca giữ cho giải được mở lại")]
    public async Task Outsider_cancelWithin7Days_urgent()
    {
        var u = await User(); await Verify(u, "APPROVED"); var owner = await Owner(); var f = await Facility(owner); var sport = await TeamSport(); var admin = await User("Admin");
        var name = Uniq("Giải ");
        Is(await S.CreateTournamentAsync(u.Id, new()
        {
            FacilityId = f.Id, CategoryId = sport.Id, Name = name, StartDate = Now.AddDays(5),
            Children = { new() { Name = "Bảng A", CategoryType = TournamentCategoryType.SINGLES, MaxParticipants = 4 } }
        }), 201);
        Guid parent; await using (var db = Db()) parent = await db.Tournaments.Where(t => t.Name == name && t.ParentTournamentId == null).Select(t => t.Id).FirstAsync();
        Is(await S.OwnerReviewAsync(owner.Id, parent, true, null), 200);
        Is(await Svc<IAdminTournamentService>().ReviewRequestAsync(admin.Id, parent, true, null), 200);
        var sl = await Slot(await Court(f, sport), Hour(96), status: CourtSlotStatus.Reserved);
        await using (var db = Db()) { var s = await db.CourtSlots.FindAsync(sl.Id); s!.TournamentId = parent; await db.SaveChangesAsync(); }

        var r = await S.CancelTournamentAsync(u.Id, parent, "Không thu xếp được");
        Is(r, 200);
        await using var db2 = Db();
        Assert.Equal(CourtSlotStatus.Available, (await db2.CourtSlots.FindAsync(sl.Id))!.Status);
        foreach (var id in new[] { owner.Id, admin.Id })
            Assert.True(await db2.NotificationLogs.AnyAsync(n => n.UserId == id && n.ReferenceId == parent && n.Title.StartsWith("[Khẩn]")), $"Thiếu thông báo khẩn cho {id}");
    }

    [Fact, UT("CancelTournamentAsync", 'B', "Chủ sân tổ chức giải tại cơ sở của mình, bắt đầu sau 5 ngày", "Tự hủy", "Không gửi thông báo khẩn (chỉ áp dụng Ban tổ chức là người ngoài)")]
    public async Task Owner_cancelWithin7Days_noUrgent()
    {
        var o = await Owner(); var f = await Facility(o); var admin = await User("Admin"); var name = Uniq("Giải ");
        Is(await S.CreateTournamentAsync(o.Id, new()
        {
            FacilityId = f.Id, CategoryId = (await TeamSport()).Id, Name = name, StartDate = Now.AddDays(5),
            Children = { new() { Name = "Bảng A", CategoryType = TournamentCategoryType.SINGLES, MaxParticipants = 4 } }
        }), 201);
        Guid parent; await using (var db = Db()) parent = await db.Tournaments.Where(t => t.Name == name && t.ParentTournamentId == null).Select(t => t.Id).FirstAsync();
        Is(await S.CancelTournamentAsync(o.Id, parent, "Đổi lịch"), 200);
        await using var db2 = Db();
        Assert.False(await db2.NotificationLogs.AnyAsync(n => n.UserId == admin.Id && n.ReferenceId == parent && n.Title.StartsWith("[Khẩn]")));
    }

    [Fact, UT("CreateTournamentAsync", 'N', "Chủ sân tạo giải", "rulesFileUrl = link file điều lệ (PDF)", "201; link lưu ở giải mẹ và mọi bảng con; GET chi tiết trả về rulesFileUrl")]
    public async Task Create_rulesFileUrl_persisted()
    {
        var o = await Owner(); var f = await Facility(o); var name = Uniq("Giải ");
        const string url = "https://res.cloudinary.com/demo/raw/upload/sportnexus/tournament-docs/dieu-le.pdf";
        Is(await S.CreateTournamentAsync(o.Id, new()
        {
            FacilityId = f.Id, CategoryId = (await TeamSport()).Id, Name = name, StartDate = Now.AddDays(14), RulesFileUrl = url,
            Children = { new() { Name = "Bảng A", CategoryType = TournamentCategoryType.SINGLES, MaxParticipants = 4 } }
        }), 201);
        Guid parent;
        await using (var db = Db())
        {
            var all = await db.Tournaments.Where(t => t.Name == name || t.ParentTournament!.Name == name).ToListAsync();
            Assert.Equal(2, all.Count);
            Assert.All(all, t => Assert.Equal(url, t.RulesFileUrl));
            parent = all.Single(t => t.ParentTournamentId == null).Id;
        }
        var detail = (SEP490_SPORTNEXUS_BE.Services.ResponseModel.TournamentDetailResponse)(await S.GetTournamentDetailAsync(parent)).Data!;
        Assert.Equal(url, detail.RulesFileUrl);
    }

    [Fact, UT("DecideRegistrationAsync", 'B', "Bảng hết hạn đăng ký mà thiếu người, 1 người đã đăng ký", "Ban tổ chức chọn CANCEL", "200; hủy do thiếu người nên không bị trừ điểm")]
    public async Task ShortfallCancel_notPenalized()
    {
        var (o, _, _, _, c) = await Tour(fee: 50_000); Is(await S.RegisterTournamentAsync((await User(balance: 500_000)).Id, c, null), 200);
        await using (var db = Db()) { (await db.Tournaments.FindAsync(c))!.RegistrationDeadline = Now.AddMinutes(-1); await db.SaveChangesAsync(); }
        await S.ProcessDueAsync(Now);
        Is(await S.DecideRegistrationAsync(o.Id, c, new() { Decision = "CANCEL" }), 200);
        var a = await Acc(o.Id); Assert.Equal(100m, a.FairPlayScore); Assert.Equal(0, a.OrganizerCancelCount);
    }
}
