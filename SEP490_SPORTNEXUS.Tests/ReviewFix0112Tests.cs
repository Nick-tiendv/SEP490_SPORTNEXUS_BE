using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using Xunit;

namespace SportNexus.ServiceTests;

// Sửa lỗi sau rà soát API 01/12: băm mật khẩu, tách ca gộp khi hủy đơn, giới hạn giữ chỗ, 1 người không ở 2 đội cùng giải

/// <summary>Không cần database</summary>
public class PasswordHashingTests
{
    static string Sha(string s) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(s))).ToLowerInvariant();

    [Fact, UT("PasswordHashing.Hash", 'N', "", "password = \"Passw0rd!\"", "Chuỗi PBKDF2-SHA512$..., 2 lần băm khác nhau (salt ngẫu nhiên), Verify đúng")]
    public void Hash_01()
    {
        var a = PasswordHashing.Hash("Passw0rd!"); var b = PasswordHashing.Hash("Passw0rd!");
        Assert.StartsWith("PBKDF2-SHA512$", a);
        Assert.NotEqual(a, b);
        Assert.True(PasswordHashing.Verify("Passw0rd!", a, out var rehash));
        Assert.False(rehash);
    }

    [Fact, UT("PasswordHashing.Verify", 'A', "Hash của \"Passw0rd!\"", "password = \"passw0rd!\"", "false")]
    public void Verify_wrong() => Assert.False(PasswordHashing.Verify("passw0rd!", PasswordHashing.Hash("Passw0rd!")));

    [Fact, UT("PasswordHashing.Verify", 'N', "Hash cũ SHA-256 hex", "Đúng mật khẩu", "true, needsRehash = true")]
    public void Verify_legacy()
    {
        Assert.True(PasswordHashing.Verify("Passw0rd!", Sha("Passw0rd!"), out var rehash));
        Assert.True(rehash);
        Assert.False(PasswordHashing.Verify("Sai", Sha("Passw0rd!")));
    }

    [Fact, UT("PasswordHashing.Verify", 'B', "", "Chuỗi lưu rỗng / hỏng / mật khẩu rỗng", "false")]
    public void Verify_invalid()
    {
        Assert.False(PasswordHashing.Verify("x", ""));
        Assert.False(PasswordHashing.Verify("x", "!seed-demo-no-login"));
        Assert.False(PasswordHashing.Verify("x", "PBKDF2-SHA512$abc$%%%$%%%"));
        Assert.False(PasswordHashing.Verify("", PasswordHashing.Hash("x")));
    }
}

public class ReviewFix0112Tests(DbFixture fx) : TeamBase(fx)
{
    IBookingService B => Svc<IBookingService>();

    // ---------------- Băm mật khẩu

    [Fact, UT("LoginAsync", 'N', "Tài khoản có mật khẩu băm SHA-256 cũ", "Đúng mật khẩu", "200; mật khẩu được băm lại bằng PBKDF2, đăng nhập lần sau vẫn được")]
    public async Task Login_legacyHash_upgraded()
    {
        var u = await User();
        var auth = Svc<IAuthService>();
        Is(await auth.LoginAsync(new LoginRequest { Username = u.Username, Password = Password }), 200);
        await using (var db = Db())
            Assert.StartsWith("PBKDF2-SHA512$", (await db.Accounts.FindAsync(u.Id))!.PasswordHash);
        Is(await auth.LoginAsync(new LoginRequest { Username = u.Username, Password = Password }), 200);
        Is(await auth.LoginAsync(new LoginRequest { Username = u.Username, Password = "SaiMatKhau1" }), 401);
    }

    // ---------------- Tách ca gộp khi hủy đơn

    async Task<(Guid bookingId, Guid ownerId, Guid courtId, DateTimeOffset t)> BookTwoConsecutive(Guid userId)
    {
        var (o, _, c, _) = await Venue(); var t = Hour(30);
        var s1 = await Slot(c, t, 60, 100_000); await Slot(c, t.AddHours(1), 60, 150_000);
        Is(await B.CreateBookingAsync(userId, new() { CourtSlotId = s1.Id, NumberOfSlots = 2 }), 201);
        await using var db = Db();
        var bookingId = await db.Bookings.Where(b => b.HostId == userId).Select(b => b.Id).SingleAsync();
        return (bookingId, o.Id, c.Id, t);
    }

    async Task<List<SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities.CourtSlot>> ActiveSlots(Guid courtId)
    {
        await using var db = Db();
        return await db.CourtSlots.AsNoTracking().Where(s => s.CourtId == courtId && !s.IsDeleted).OrderBy(s => s.StartTime).ToListAsync();
    }

    [Fact, UT("CancelBookingAsync", 'N', "Đơn 2 ca liền nhau (100.000đ + 150.000đ) đã gộp thành 1 ca 2 tiếng", "Người đặt hủy",
        "200; sân có lại 2 ca 1 tiếng đúng giờ, giá cũ, Available; đơn đã hủy vẫn giữ giờ 2 tiếng")]
    public async Task Cancel_mergedBooking_splitsSlots()
    {
        var p = await User(balance: 1_000_000);
        var (bookingId, _, courtId, t) = await BookTwoConsecutive(p.Id);
        Assert.Single(await ActiveSlots(courtId));

        Is(await B.CancelBookingAsync(bookingId, p.Id, null), 200);

        var slots = await ActiveSlots(courtId);
        Assert.Equal(2, slots.Count);
        Assert.Equal((t, t.AddHours(1), 100_000m), (slots[0].StartTime, slots[0].EndTime, slots[0].Price));
        Assert.Equal((t.AddHours(1), t.AddHours(2), 150_000m), (slots[1].StartTime, slots[1].EndTime, slots[1].Price));
        Assert.All(slots, s => Assert.Equal(CourtSlotStatus.Available, s.Status));
        await using var db = Db();
        var history = await db.Bookings.Where(b => b.Id == bookingId).Select(b => new { b.CourtSlot.StartTime, b.CourtSlot.EndTime }).SingleAsync();
        Assert.Equal((t, t.AddHours(2)), (history.StartTime, history.EndTime));
    }

    [Fact, UT("CancelBookingAsync", 'N', "Đơn 2 ca liền nhau đã bị hủy và tách lại", "Người khác đặt riêng ca thứ 2", "201; chỉ trả 150.000đ")]
    public async Task Cancel_mergedBooking_pieceBookableAgain()
    {
        var p = await User(balance: 1_000_000); var other = await User(balance: 1_000_000);
        var (bookingId, _, courtId, _) = await BookTwoConsecutive(p.Id);
        Is(await B.CancelBookingAsync(bookingId, p.Id, null), 200);
        var second = (await ActiveSlots(courtId))[1];
        Is(await B.CreateBookingAsync(other.Id, new() { CourtSlotId = second.Id }), 201);
        Assert.Equal(850_000m, (await WalletOf(other.Id))[0]);
    }

    [Fact, UT("OwnerCancelBookingAsync", 'N', "Đơn 2 ca liền nhau đã gộp", "Chủ sân hủy, LockSlotAfterCancel = true", "200; 2 ca tách lại, đều Maintenance")]
    public async Task OwnerCancel_mergedBooking_lockSplitsToMaintenance()
    {
        var p = await User(balance: 1_000_000);
        var (bookingId, ownerId, courtId, _) = await BookTwoConsecutive(p.Id);
        Is(await B.OwnerCancelBookingAsync(ownerId, bookingId, new OwnerCancelBookingRequest { CancelReasonId = 1, LockSlotAfterCancel = true }), 200);
        var slots = await ActiveSlots(courtId);
        Assert.Equal(2, slots.Count);
        Assert.All(slots, s => Assert.Equal(CourtSlotStatus.Maintenance, s.Status));
    }

    [Fact, UT("CancelBookingAsync", 'B', "Đơn 1 ca (không gộp)", "Người đặt hủy", "200; vẫn là ca cũ, Available")]
    public async Task Cancel_singleSlot_unchanged()
    {
        var (_, _, c, _) = await Venue(); var p = await User(balance: 1_000_000); var sl = await Slot(c, Hour(30));
        Is(await B.CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id }), 201);
        await using (var db = Db())
        {
            var bookingId = await db.Bookings.Where(b => b.HostId == p.Id).Select(b => b.Id).SingleAsync();
            Is(await B.CancelBookingAsync(bookingId, p.Id, null), 200);
        }
        var slots = await ActiveSlots(c.Id);
        Assert.Equal(sl.Id, Assert.Single(slots).Id);
        Assert.Equal(CourtSlotStatus.Available, slots[0].Status);
    }

    // ---------------- Giữ chỗ tạm

    [Fact, UT("HoldSlotsAsync", 'A', "Ca 100.000đ, ví 0đ", "Giữ ca", "400 INSUFFICIENT_BALANCE; ca vẫn Available", "Số dư không đủ để giữ chỗ")]
    public async Task Hold_noBalance_rejected()
    {
        var (_, _, c, _) = await Venue(); var p = await User(); var sl = await Slot(c, Hour(24));
        var r = await B.HoldSlotsAsync(p.Id, new() { CourtSlotId = sl.Id });
        Is(r, 400, "Số dư không đủ để giữ chỗ");
        Assert.Equal(ErrorCodes.InsufficientBalance, r.ErrorCode);
        await using var db = Db();
        Assert.Equal(CourtSlotStatus.Available, (await db.CourtSlots.FindAsync(sl.Id))!.Status);
    }

    [Fact, UT("HoldSlotsAsync", 'B', "Ca 100.000đ, chia tiền với 1 người, ví 50.000đ", "Giữ ca kèm participantIds", "200 (chỉ cần đủ phần của người tạo đơn)")]
    public async Task Hold_split_onlyHostShareRequired()
    {
        var (_, _, c, _) = await Venue(); var p = await User(balance: 50_000); var fr = await User(); var sl = await Slot(c, Hour(24));
        Is(await B.HoldSlotsAsync(p.Id, new() { CourtSlotId = sl.Id, ParticipantIds = new() { fr.Id } }), 200);
    }

    [Fact, UT("HoldSlotsAsync", 'B', "25 ca trống, ví đủ tiền", "courtSlotIds = 25 ca", "400", "tối đa 24 ca")]
    public async Task Hold_tooManySlots_rejected()
    {
        var (_, _, c, _) = await Venue(); var p = await User(balance: 10_000_000);
        var ids = new List<Guid>();
        for (int i = 0; i < 25; i++) ids.Add((await Slot(c, Hour(24 + i * 2))).Id);
        Is(await B.HoldSlotsAsync(p.Id, new() { CourtSlotIds = ids }), 400, "tối đa 24 ca");
    }

    // ---------------- 1 người không ở 2 đội cùng giải

    [Fact, UT("RegisterTournamentAsync", 'A', "Người M ở cả đội A và đội B; đội A đã đăng ký bảng đấu đội", "Đội B đăng ký cùng bảng",
        "400; M chỉ có 1 vé trong giải", "Mỗi người chỉ thi đấu cho 1 đội")]
    public async Task Register_sharedMember_rejected()
    {
        var m = await User();
        var (capA, teamA) = await Team(m); var (capB, teamB) = await Team(m);
        var (_, _, _, tour) = await Tour(TournamentCategoryType.PREMADE_TEAMS);
        Is(await Tours.RegisterTournamentAsync(capA.Id, tour, teamA), 200);
        Is(await Tours.RegisterTournamentAsync(capB.Id, tour, teamB), 400, "Mỗi người chỉ thi đấu cho 1 đội");
        await using var db = Db();
        Assert.Equal(1, await db.TournamentParticipants.CountAsync(p => p.TournamentId == tour && p.UserId == m.Id && !p.IsDeleted));
        Assert.False(await db.TournamentParticipants.AnyAsync(p => p.TournamentId == tour && p.TeamId == teamB && !p.IsDeleted));
    }

    [Fact, UT("RegisterTournamentAsync", 'N', "2 đội không chung thành viên", "Lần lượt đăng ký bảng đấu đội", "200 cả 2")]
    public async Task Register_distinctTeams_ok()
    {
        var (capA, teamA) = await Team(await User()); var (capB, teamB) = await Team(await User());
        var (_, _, _, tour) = await Tour(TournamentCategoryType.PREMADE_TEAMS);
        Is(await Tours.RegisterTournamentAsync(capA.Id, tour, teamA), 200);
        Is(await Tours.RegisterTournamentAsync(capB.Id, tour, teamB), 200);
    }
}
