using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Giải đủ người (isFull), nhân sự điểm danh (vé có isCheckedIn), lấp người demo cho giải</summary>
public class TournamentFullCheckInFillTests(DbFixture fx) : TeamBase(fx)
{
    ITournamentService S => Tours;

    async Task<string> NameOf(Guid tour) { await using var db = Db(); return (await db.Tournaments.AsNoTracking().FirstAsync(t => t.Id == tour)).Name; }

    [Fact, UT("GetTournamentDetailAsync + SearchTournamentsAsync", 'B', "Giải đơn tối đa 2 người, đã có 2 người đăng ký", "Xem chi tiết; tìm giải registrationOpen = true",
        "isFull = true, isRegistrationOpen = false, registeredCount = 2; không có trong kết quả tìm giải còn nhận đăng ký")]
    public async Task Full_closesRegistration()
    {
        var (_, _, _, tour) = await Tour(max: 2);
        var first = (TournamentDetailResponse)(await S.GetTournamentDetailAsync(tour)).Data!;
        Assert.False(first.IsFull); Assert.True(first.IsRegistrationOpen);

        Is(await S.RegisterTournamentAsync((await User()).Id, tour, null), 200);
        Is(await S.RegisterTournamentAsync((await User()).Id, tour, null), 200);
        var d = (TournamentDetailResponse)(await S.GetTournamentDetailAsync(tour)).Data!;
        Assert.True(d.IsFull); Assert.False(d.IsRegistrationOpen); Assert.Equal(2, d.RegisteredCount);

        var search = (PagedResponse<TournamentListResponse>)(await S.SearchTournamentsAsync(new() { Keyword = await NameOf(tour), RegistrationOpen = true })).Data!;
        Assert.DoesNotContain(search.Items, i => i.Id == tour);
        var all = (PagedResponse<TournamentListResponse>)(await S.SearchTournamentsAsync(new() { Keyword = await NameOf(tour) })).Data!;
        Assert.True(Assert.Single(all.Items, i => i.Id == tour).IsFull);
    }

    [Fact, UT("CheckInParticipantAsync", 'N', "Trận của người chơi đã xếp ca sau 15 phút; 1 tài khoản là nhân sự điểm danh (CHECKIN) của giải", "Nhân sự điểm danh người chơi",
        "200; vé QR của người chơi có isCheckedIn = true; người chơi nhận thông báo", "Điểm danh thành công")]
    public async Task CheckInStaff_canCheckIn_ticketShowsCheckedIn()
    {
        var (o, _, _, tour, _, player, _) = await ScheduledBracket(); var staff = await User();
        Is(await S.AddStaffAsync(o.Id, tour, new() { FullName = "Điểm danh", Phone = "0912345678", Role = "CHECKIN", AccountId = staff.Id }), 201);

        Is(await S.CheckInParticipantAsync(staff.Id, tour, new CheckInTournamentRequest { ParticipantId = await Pid(tour, player.Id) }), 200, "Điểm danh thành công");
        var ticket = (TournamentQrTicketResponse)(await S.GetQrTicketAsync(player.Id, tour)).Data!;
        Assert.True(ticket.IsCheckedIn);
        await using var db = Db();
        Assert.True(await db.NotificationLogs.AnyAsync(n => n.UserId == player.Id && n.Title == "Đã điểm danh giải đấu"));
    }

    [Fact, UT("CheckInParticipantAsync", 'A', "Người chơi đã đăng ký giải", "Người không phải BTC / nhân sự điểm danh điểm danh", "403",
        "Chỉ Ban tổ chức, Quản trị viên hoặc nhân sự điểm danh của giải mới được điểm danh.")]
    public async Task Stranger_cannotCheckIn()
    {
        var (_, _, _, tour) = await Tour(); var player = await User();
        Is(await S.RegisterTournamentAsync(player.Id, tour, null), 200);
        Is(await S.CheckInParticipantAsync((await User()).Id, tour, new CheckInTournamentRequest { ParticipantId = await Pid(tour, player.Id) }), 403, "nhân sự điểm danh");
    }

    [Fact, UT("FillAsync", 'N', "Giải đơn tối đa 4 người, đã có 1 người", "Lấp người (không truyền count)",
        "200; thêm 3 người đã thanh toán, có QR; giải đủ người")]
    public async Task Fill_singles_fillsRemaining()
    {
        var (_, _, _, tour) = await Tour(max: 4);
        Is(await S.RegisterTournamentAsync((await User()).Id, tour, null), 200);
        for (int i = 0; i < 3; i++) await User();

        Is(await Svc<IDemoTournamentFillService>().FillAsync(tour, null), 200, "Đã thêm 3 người");
        await using var db = Db();
        var rows = await db.TournamentParticipants.AsNoTracking().Where(p => p.TournamentId == tour && !p.IsDeleted).ToListAsync();
        Assert.Equal(4, rows.Count);
        Assert.All(rows, p => { Assert.Equal(PaymentStatus.PAID, p.PaymentStatus); Assert.False(string.IsNullOrEmpty(p.QrCode)); });
        Assert.True(((TournamentDetailResponse)(await S.GetTournamentDetailAsync(tour)).Data!).IsFull);
        Is(await Svc<IDemoTournamentFillService>().FillAsync(tour, null), 400, "đủ suất");
    }

    [Fact, UT("FillAsync", 'N', "Giải đội tối đa 2 đội, có 2 đội cùng môn mỗi đội 2 người", "Lấp người count = 1",
        "200; thêm 1 đội (2 thành viên); registeredCount = 1")]
    public async Task Fill_teams_addsWholeTeam()
    {
        var (_, _, _, tour) = await Tour(type: TournamentCategoryType.PREMADE_TEAMS, max: 2, minTeam: 2);
        await Team(await User()); await Team(await User());

        var r = await Svc<IDemoTournamentFillService>().FillAsync(tour, 1);
        Is(r, 200, "Đã thêm 1 đội");
        var d = (TournamentDetailResponse)(await S.GetTournamentDetailAsync(tour)).Data!;
        Assert.Equal(1, d.RegisteredCount); Assert.True(d.CurrentParticipants >= 2); Assert.False(d.IsFull);
    }

    [Fact, UT("FillAsync", 'N', "Giải đội lệ phí 100.000đ, tối đa 3 đội, mỗi đội tối thiểu 3 người, môn chưa có đội nào", "Lấp người createTeams = true",
        "200; lập 3 đội mới (tên thật, hiện bình thường, có Elo đội), mỗi đội 3 người chưa thuộc đội nào của môn; đội trưởng bị trừ lệ phí (FREEZE); giải đủ người")]
    public async Task Fill_teams_createTeams_buildsNewTeams_andChargesFee()
    {
        var (_, _, sport, tour) = await Tour(type: TournamentCategoryType.PREMADE_TEAMS, max: 3, fee: 100_000, minTeam: 3);
        var (cap, existingTeam) = await Team();
        await SetTeamLocked(existingTeam); // đội có sẵn bị khóa: không được lấy, thành viên của nó cũng không được gom vào đội mới

        Is(await Svc<IDemoTournamentFillService>().FillAsync(tour, null), 400, "bật tự tạo");
        var r = await Svc<IDemoTournamentFillService>().FillAsync(tour, null, createTeams: true);
        Is(r, 200, "Đã lập mới 3 đội");

        await using var db = Db();
        var rows = await db.TournamentParticipants.AsNoTracking().Where(p => p.TournamentId == tour && !p.IsDeleted).ToListAsync();
        Assert.Equal(9, rows.Count);
        Assert.DoesNotContain(rows, p => p.UserId == cap.Id);
        var teamIds = rows.Select(p => p.TeamId!.Value).Distinct().ToList();
        Assert.Equal(3, teamIds.Count);
        var teams = await db.Teams.AsNoTracking().Include(t => t.Members).Where(t => teamIds.Contains(t.Id)).ToListAsync();
        Assert.All(teams, t =>
        {
            Assert.Matches("^(FC|CLB|Đội) ", t.Name); Assert.Equal(sport.Id, t.SportCategoryId); Assert.False(t.IsAutoGenerated);
            Assert.Equal(3, t.Members.Count(m => !m.IsDeleted)); Assert.Contains(t.Members, m => m.AccountId == t.CreatedById);
        });
        // Không ai ở 2 đội của cùng môn
        var memberIds = teams.SelectMany(t => t.Members).Select(m => m.AccountId).ToList();
        Assert.Equal(memberIds.Count, memberIds.Distinct().Count());
        Assert.Equal(3, await db.SportRatings.CountAsync(x => x.OwnerType == "TEAM" && teamIds.Contains(x.OwnerId) && x.SportCategoryId == sport.Id));
        // Lệ phí trừ thật vào ví đội trưởng: mỗi đội 1 giao dịch tạm giữ
        var captains = teams.Select(t => t.CreatedById).ToList();
        Assert.Equal(3, await db.Transactions.CountAsync(x => x.ReferenceId == tour && x.Type == TransactionType.FREEZE && x.Amount == 100_000 && captains.Contains(x.Wallet.UserId)));
        Assert.True(((TournamentDetailResponse)(await S.GetTournamentDetailAsync(tour)).Data!).IsFull);
    }

    [Fact, UT("FillAsync", 'N', "Giải đơn lệ phí 50.000đ, tối đa 3 người", "Lấp người createTeams = true",
        "200; 3 người đăng ký qua luồng thật (3 giao dịch tạm giữ lệ phí); tài khoản tạo mới có ví nạp 2.000.000đ, đã làm khảo sát ban đầu và khảo sát Elo của môn, đăng nhập được bằng Demo@123")]
    public async Task Fill_singles_createAccounts_realisticAndPaid()
    {
        var (_, _, sport, tour) = await Tour(max: 3, fee: 50_000);
        var broke = await User(); // không đủ tiền: không được kéo vào

        var r = await Svc<IDemoTournamentFillService>().FillAsync(tour, null, createTeams: true);
        Is(r, 200, "Đã thêm 3 người");

        await using var db = Db();
        var userIds = await db.TournamentParticipants.AsNoTracking().Where(p => p.TournamentId == tour && !p.IsDeleted).Select(p => p.UserId!.Value).ToListAsync();
        Assert.Equal(3, userIds.Count);
        Assert.DoesNotContain(broke.Id, userIds);
        Assert.Equal(3, await db.Transactions.CountAsync(x => x.ReferenceId == tour && x.Type == TransactionType.FREEZE && x.Amount == 50_000));

        var created = await db.Accounts.AsNoTracking().Where(a => userIds.Contains(a.Id) && a.Email.EndsWith("@gmail.com")).ToListAsync();
        Assert.NotEmpty(created);
        foreach (var acc in created)
        {
            Assert.Equal(3, acc.FullName.Split(' ').Length);
            Assert.Matches("^0[0-9]{9}$", acc.Phone);
            Assert.NotNull(acc.OnboardingCompletedAt);
            var wallet = await db.Wallets.AsNoTracking().FirstAsync(w => w.UserId == acc.Id);
            // Ví nạp 2.000.000, mọi lệ phí đã đăng ký (có thể gồm giải của test khác) đang tạm giữ
            var frozen = await db.Transactions.Where(x => x.WalletId == wallet.Id && x.Type == TransactionType.FREEZE).SumAsync(x => x.Amount);
            Assert.True(frozen >= 50_000m); Assert.Equal(2_000_000m - frozen, wallet.Balance); Assert.Equal(frozen, wallet.FrozenBalance);
            Assert.True(await db.Transactions.AnyAsync(x => x.WalletId == wallet.Id && x.Type == TransactionType.DEPOSIT && x.Amount == 2_000_000 && x.Status == "SUCCESS"));
            // Khảo sát ban đầu (hồ sơ môn, lịch rảnh, khu vực) và khảo sát toàn diện lấy Elo của môn
            Assert.True(await db.UserSportProfiles.AnyAsync(x => x.UserId == acc.Id && x.SportCategoryId == sport.Id && !x.IsDeleted));
            Assert.True(await db.UserAvailabilities.AnyAsync(x => x.UserId == acc.Id));
            Assert.True(await db.UserPreferences.AnyAsync(x => x.UserId == acc.Id && x.Latitude != null && x.Goal != null));
            var assessment = await db.SkillAssessments.AsNoTracking().FirstAsync(x => x.UserId == acc.Id && x.SportCategoryId == sport.Id);
            var elo = await db.SportRatings.AsNoTracking().FirstAsync(x => x.OwnerId == acc.Id && x.SportCategoryId == sport.Id && x.RatingType == "PERSONAL");
            Assert.Equal(assessment.AssignedRating, elo.Rating);
            Assert.InRange(elo.Rating, 1000, 1400);
        }
        Is(await Svc<IAuthService>().LoginAsync(new() { Username = created[0].Username, Password = "Demo@123" }), 200);
    }

    [Fact, UT("FillAsync", 'N', "Giải đơn lệ phí 2.500.000đ, tối đa 2 người; 1 người chơi đủ tiền nhưng chưa làm khảo sát ban đầu và chưa có Elo môn", "Lấp 1 người",
        "200; người đó được làm khảo sát ban đầu + khảo sát Elo của môn rồi đăng ký (trừ lệ phí)")]
    public async Task Fill_existingPlayerWithoutSurveys_doesSurveysThenRegisters()
    {
        var (_, _, sport, tour) = await Tour(max: 2, fee: 2_500_000);
        var player = await User(balance: 3_000_000, rated: false);
        await using (var setup = Db())
        {
            var acc = await setup.Accounts.FirstAsync(a => a.Id == player.Id);
            acc.OnboardingCompletedAt = null;
            await setup.SaveChangesAsync();
        }

        var r = await Svc<IDemoTournamentFillService>().FillAsync(tour, 1);
        Is(r, 200, "Đã làm khảo sát ban đầu / khảo sát Elo cho 1 tài khoản");

        await using var db = Db();
        Assert.True(await db.TournamentParticipants.AnyAsync(p => p.TournamentId == tour && p.UserId == player.Id && !p.IsDeleted));
        Assert.NotNull((await db.Accounts.AsNoTracking().FirstAsync(a => a.Id == player.Id)).OnboardingCompletedAt);
        Assert.True(await db.SkillAssessments.AnyAsync(x => x.UserId == player.Id && x.SportCategoryId == sport.Id));
        Assert.True(await db.SportRatings.AnyAsync(x => x.OwnerId == player.Id && x.SportCategoryId == sport.Id && x.RatingType == "PERSONAL"));
        Assert.Equal(500_000m, (await db.Wallets.AsNoTracking().FirstAsync(w => w.UserId == player.Id)).Balance);
    }
}
