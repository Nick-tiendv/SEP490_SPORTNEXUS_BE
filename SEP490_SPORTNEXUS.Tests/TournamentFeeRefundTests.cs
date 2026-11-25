using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Lệ phí giải đấu: chặn rút khi đã chốt sổ, hủy giải (BTC / Admin) hoàn đủ 100% cho mọi người tham gia, không hoàn trùng</summary>
public class TournamentFeeRefundTests(DbFixture fx) : TeamBase(fx)
{
    ITournamentService S => Tours;

    /// <summary>
    /// 2 giải của cùng chủ sân: giải đơn phí 50.000 (u1, u2 đăng ký, đã sinh sơ đồ = IN_PROGRESS) và giải đội phí 100.000
    /// (đội trưởng cap trả cho đội cap + mem). Mọi người chơi ví ban đầu 500.000, riêng mem 0
    /// </summary>
    async Task<(Account owner, Guid singles, Guid teams, Account u1, Account u2, Account cap, Account mem)> Setup()
    {
        var o = await Owner(balance: 1_000_000); var f = await Facility(o);
        async Task<Guid> Create(TournamentCategoryType type, decimal fee)
        {
            var created = await S.CreateTournamentAsync(o.Id, new()
            {
                FacilityId = f.Id, CategoryId = (await TeamSport()).Id, Name = Uniq("Giải "), StartDate = Now.AddDays(7),
                CategoryType = type, MaxParticipants = 4, EntryFee = fee
            });
            Is(created, 201);
            var id = TournamentIdOf(created); await ApproveTournament(id);
            return id;
        }
        var singles = await Create(TournamentCategoryType.SINGLES, 50_000);
        var teams = await Create(TournamentCategoryType.PREMADE_TEAMS, 100_000);
        var u1 = await User(balance: 500_000); var u2 = await User(balance: 500_000);
        Is(await S.RegisterTournamentAsync(u1.Id, singles, null), 200);
        Is(await S.RegisterTournamentAsync(u2.Id, singles, null), 200);
        var mem = await User(); var (cap, team) = await Team(mem);
        Is(await S.RegisterTournamentAsync(cap.Id, teams, team), 200);
        Is(await S.GenerateBracketAsync(singles, o.Id), 200);
        return (o, singles, teams, u1, u2, cap, mem);
    }

    async Task<int> RefundCount(Guid userId, params Guid[] tournamentIds)
    {
        await using var db = Db();
        var walletId = await db.Wallets.Where(w => w.UserId == userId).Select(w => w.Id).FirstAsync();
        return await db.Transactions.CountAsync(t => t.WalletId == walletId && t.Type == TransactionType.REFUND && t.Status == "SUCCESS" && tournamentIds.Contains(t.ReferenceId!.Value));
    }

    async Task AssertAllRefunded(Account u1, Account u2, Account cap, Account mem, Guid singles, Guid teams)
    {
        Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(u1.Id));
        Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(u2.Id));
        Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(cap.Id));   // đội trưởng đã trả cho cả đội: hoàn đủ về ví đội trưởng
        Assert.Equal(new[] { 0m, 0m }, await WalletOf(mem.Id));
        Assert.Equal(1, await RefundCount(u1.Id, singles, teams));
        Assert.Equal(1, await RefundCount(u2.Id, singles, teams));
        Assert.Equal(1, await RefundCount(cap.Id, singles, teams));
        await using var db = Db();
        Assert.All(await db.TournamentParticipants.Where(p => (p.TournamentId == singles || p.TournamentId == teams) && !p.IsDeleted).ToListAsync(),
            p => Assert.Equal(PaymentStatus.REFUNDED, p.PaymentStatus));
    }

    [Fact, UT("CancelRegistrationAsync", 'A', "Bảng phí 50.000 đã sinh sơ đồ (IN_PROGRESS), U đã đóng phí", "U rút đăng ký", "400; lệ phí vẫn tạm giữ, U vẫn trong giải", "Giải đã chốt sổ, không được rút.")]
    public async Task Withdraw_inProgress_blocked()
    {
        var (_, singles, _, u1, _, _, _) = await Setup();
        Is(await S.CancelRegistrationAsync(u1.Id, singles), 400, "Giải đã chốt sổ, không được rút");
        Assert.Equal(new[] { 450_000m, 50_000m }, await WalletOf(u1.Id));
        await using var db = Db();
        Assert.True(await db.TournamentParticipants.AnyAsync(p => p.TournamentId == singles && p.UserId == u1.Id && !p.IsDeleted));
    }

    [Fact, UT("CancelTournamentAsync", 'N', "Giải đơn IN_PROGRESS (2 người) và giải đội (đội trưởng trả cho đội 2 người)", "Ban tổ chức hủy từng giải",
        "200; hoàn 100% lệ phí đang giữ về đúng ví đã trả, mọi người tham gia REFUNDED, mỗi ví 1 giao dịch hoàn")]
    public async Task OrganizerCancel_refundsEveryone_includingTeams()
    {
        var (o, singles, teams, u1, u2, cap, mem) = await Setup();
        Is(await S.CancelTournamentAsync(o.Id, singles, "Ban tổ chức bỏ giải"), 200, "hoàn lệ phí");
        Is(await S.CancelTournamentAsync(o.Id, teams, "Ban tổ chức bỏ giải"), 200, "hoàn lệ phí");
        await AssertAllRefunded(u1, u2, cap, mem, singles, teams);
    }

    [Fact, UT("CancelTournamentAsync", 'N', "2 giải như trên", "Admin hủy từng giải (isAdmin = true)", "200; hoàn đủ 100% cho mọi người tham gia")]
    public async Task AdminCancel_refundsEveryone()
    {
        var (_, singles, teams, u1, u2, cap, mem) = await Setup(); var admin = await User("Admin");
        Is(await S.CancelTournamentAsync(admin.Id, singles, "Ban tổ chức ôm tiền bỏ trốn", true), 200);
        Is(await S.CancelTournamentAsync(admin.Id, teams, "Ban tổ chức ôm tiền bỏ trốn", true), 200);
        await AssertAllRefunded(u1, u2, cap, mem, singles, teams);
    }

    [Fact, UT("CancelTournamentAsync", 'N', "Người chơi rút sau hạn đăng ký (không được hoàn, lệ phí vẫn tạm giữ)", "Ban tổ chức hủy giải", "200; lệ phí còn giữ của người đã rút cũng được hoàn 100%")]
    public async Task Cancel_refundsFeeHeldAfterLateWithdraw()
    {
        var (o, _, _, c) = await Tour(fee: 50_000); var u = await User(balance: 500_000);
        Is(await S.RegisterTournamentAsync(u.Id, c, null), 200);
        await using (var db = Db()) { (await db.Tournaments.FindAsync(c))!.RegistrationDeadline = Now.AddMinutes(-1); await db.SaveChangesAsync(); }
        Is(await S.CancelRegistrationAsync(u.Id, c), 200, "không được hoàn");
        Assert.Equal(new[] { 450_000m, 50_000m }, await WalletOf(u.Id));
        Is(await S.CancelTournamentAsync(o.Id, c, "Hủy"), 200);
        Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(u.Id));
    }

    [Fact, UT("CancelTournamentAsync", 'B', "Giải đã bị hủy và hoàn phí", "Admin hủy lần 2", "400; không hoàn thêm", "Giải đấu đã bị hủy trước đó.")]
    public async Task CancelTwice_noDoubleRefund()
    {
        var (o, singles, teams, u1, u2, cap, mem) = await Setup(); var admin = await User("Admin");
        foreach (var t in new[] { singles, teams })
        {
            Is(await S.CancelTournamentAsync(o.Id, t, "Lần 1"), 200);
            Is(await S.CancelTournamentAsync(admin.Id, t, "Lần 2", true), 400, "đã bị hủy trước đó");
        }
        await AssertAllRefunded(u1, u2, cap, mem, singles, teams);
    }

    [Fact, UT("CancelTournamentAsync", 'B', "2 giải như trên", "Ban tổ chức và Admin bấm hủy cùng lúc (mỗi giải 3 lượt)", "Mỗi giải đúng 1 lượt 200, lượt còn lại 400; mỗi người chỉ được hoàn 1 lần")]
    public async Task ConcurrentCancels_noDoubleRefund()
    {
        var (o, singles, teams, u1, u2, cap, mem) = await Setup();
        var admin = await User("Admin");
        foreach (var t in new[] { singles, teams })
        {
            var results = await Task.WhenAll(
                S.CancelTournamentAsync(o.Id, t, "BTC hủy"),
                S.CancelTournamentAsync(admin.Id, t, "Admin hủy", true),
                S.CancelTournamentAsync(admin.Id, t, "Admin hủy lần nữa", true));
            Assert.Equal(1, results.Count(r => r.StatusCode == 200));
            Assert.All(results.Where(r => r.StatusCode != 200), r => Assert.Equal(400, r.StatusCode));
        }
        await AssertAllRefunded(u1, u2, cap, mem, singles, teams);
    }

    [Fact, UT("CancelTournamentAsync", 'B', "U đã đóng phí 50.000, còn trước hạn", "U rút đăng ký đúng lúc Ban tổ chức hủy giải", "U chỉ được hoàn đúng 50.000 (1 lần)")]
    public async Task WithdrawAndCancelConcurrently_noDoubleRefund()
    {
        for (int i = 0; i < 3; i++)
        {
            var (o, _, _, c) = await Tour(fee: 50_000); var u = await User(balance: 500_000);
            Is(await S.RegisterTournamentAsync(u.Id, c, null), 200);
            await Task.WhenAll(S.CancelRegistrationAsync(u.Id, c), S.CancelTournamentAsync(o.Id, c, "Hủy"));
            Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(u.Id));
            Assert.Equal(1, await RefundCount(u.Id, c));
        }
    }

    /// <summary>Giải cũ còn giữ quỹ thưởng trong ví chủ sân (FrozenBalance)</summary>
    async Task HoldPrizeFund(Guid child, Guid ownerId, decimal amount)
    {
        await using var db = Db();
        (await db.Tournaments.FindAsync(child))!.PrizeFundAmount = amount;
        var w = await db.Wallets.FirstAsync(x => x.UserId == ownerId); w.Balance -= amount; w.FrozenBalance += amount;
        await db.SaveChangesAsync();
    }

    async Task<int> PrizeReturnCount(Guid ownerId, Guid child)
    {
        await using var db = Db();
        var walletId = await db.Wallets.Where(w => w.UserId == ownerId).Select(w => w.Id).FirstAsync();
        return await db.Transactions.CountAsync(t => t.WalletId == walletId && t.ReferenceId == child && t.Status == "PRIZE_FUND_RETURN");
    }

    [Fact, UT("UpdateScoreAndAdvanceAsync", 'B', "Bảng phí 50.000 đã sinh sơ đồ (2 người), chủ sân giữ quỹ thưởng 300.000", "Nhập điểm chung kết đúng lúc Ban tổ chức hủy giải",
        "Đúng 1 lượt 200; hủy thắng: CANCELLED, hoàn phí; chung kết thắng: FINISHED, quyết toán; quỹ thưởng chỉ trả 1 lần")]
    public async Task FinalScoreAndCancelConcurrently_settledOnce()
    {
        for (int i = 0; i < 3; i++)
        {
            var (o, _, _, c) = await Tour(fee: 50_000);
            var a = await User(balance: 500_000); var b = await User(balance: 500_000);
            Is(await S.RegisterTournamentAsync(a.Id, c, null), 200);
            Is(await S.RegisterTournamentAsync(b.Id, c, null), 200);
            Is(await S.GenerateBracketAsync(c, o.Id), 200);
            await HoldPrizeFund(c, o.Id, 300_000);
            Guid match; await using (var db = Db()) match = await db.BracketMatches.Where(m => m.TournamentId == c).Select(m => m.Id).FirstAsync();

            var res = await Task.WhenAll(
                S.UpdateScoreAndAdvanceAsync(o.Id, match, new() { ScoreP1 = 3, ScoreP2 = 1 }),
                S.CancelTournamentAsync(o.Id, c, "Hủy"));
            Assert.Equal(1, res.Count(r => r.StatusCode == 200));

            bool cancelled = res[1].StatusCode == 200;
            await using (var db = Db())
            {
                var t = await db.Tournaments.AsNoTracking().FirstAsync(x => x.Id == c);
                Assert.Equal(cancelled ? TournamentStatus.CANCELLED : TournamentStatus.FINISHED, t.Status);
                Assert.Equal(new[] { 1_000_000m + (cancelled ? 0 : 100_000m - t.PlatformFee), 0m }, await WalletOf(o.Id));
            }
            Assert.Equal(1, await PrizeReturnCount(o.Id, c));
            var player = cancelled ? new[] { 500_000m, 0m } : new[] { 450_000m, 0m };
            Assert.Equal(player, await WalletOf(a.Id));
            Assert.Equal(player, await WalletOf(b.Id));
        }
    }

    [Fact, UT("DeleteTournamentAsync", 'B', "Giải chưa ai đăng ký, chủ sân giữ quỹ thưởng 300.000", "Xóa giải đúng lúc hủy giải", "Quỹ thưởng chỉ trả về ví chủ sân 1 lần")]
    public async Task DeleteAndCancelConcurrently_prizeReturnedOnce()
    {
        for (int i = 0; i < 3; i++)
        {
            var (o, _, _, c) = await Tour();
            await HoldPrizeFund(c, o.Id, 300_000);
            await Task.WhenAll(S.DeleteTournamentAsync(o.Id, c), S.CancelTournamentAsync(o.Id, c, "Hủy"));
            Assert.Equal(new[] { 1_000_000m, 0m }, await WalletOf(o.Id));
            Assert.Equal(1, await PrizeReturnCount(o.Id, c));
        }
    }

    [Fact, UT("RegisterTournamentAsync", 'B', "Bảng phí 50.000 đang mở", "Người chơi đăng ký đúng lúc Ban tổ chức xóa / hủy giải",
        "Giải đã xóa / hủy thì người chơi không bị giữ lệ phí (ví 500.000, tạm giữ 0)")]
    public async Task RegisterAndDeleteOrCancelConcurrently_noFeeStuck()
    {
        for (int i = 0; i < 4; i++)
        {
            bool delete = i % 2 == 0;
            var (o, _, _, c) = await Tour(fee: 50_000); var u = await User(balance: 500_000);
            var res = await Task.WhenAll(
                S.RegisterTournamentAsync(u.Id, c, null),
                delete ? S.DeleteTournamentAsync(o.Id, c) : S.CancelTournamentAsync(o.Id, c, "Hủy"));
            Assert.Contains(res, r => r.StatusCode == 200);
            await using var db = Db();
            var t = await db.Tournaments.AsNoTracking().FirstAsync(x => x.Id == c);
            if (t.IsDeleted || t.Status == TournamentStatus.CANCELLED) Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(u.Id));
            else Assert.Equal(new[] { 450_000m, 50_000m }, await WalletOf(u.Id));
        }
    }
}
