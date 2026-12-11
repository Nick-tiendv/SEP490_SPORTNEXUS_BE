using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using Xunit;

namespace SportNexus.ServiceTests;

public abstract class LfgBase(DbFixture fx) : TestBase(fx)
{
    protected ILfgService Lfg => Svc<ILfgService>();

    /// <summary>Kèo của host trên ca sau 'hours' giờ (mặc định 72h, chưa chốt), cần 'slots' người.
    /// Tiền sân = 50.000đ x (slots + 1) nên mỗi người trả 50.000đ. approval = true: bật duyệt thành viên.</summary>
    protected async Task<(Account host, Guid card, CourtSlot slot)> Card(bool approval = false, int slots = 2, double hours = 72)
    {
        var (_, _, c, _) = await Venue(); var h = await User(balance: 1_000_000); var sl = await Slot(c, Hour(hours), price: 50_000 * (slots + 1));
        var r = await Lfg.CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SlotsNeeded = slots, Description = $"Giao lưu {sl.Id:N}" });
        Is(r, 201);
        if (approval) { await using var db = Db(); (await db.LfgCards.FindAsync(r.Data!.Id))!.RequireApproval = true; await db.SaveChangesAsync(); }
        return (h, r.Data!.Id, sl);
    }

    protected async Task<Account> Joined(Guid card, decimal balance = 500_000)
    {
        var p = await User(balance: balance);
        Is(await Lfg.ClaimSlotAsync(p.Id, card), 200);
        return p;
    }

    /// <summary>Tiền người dùng đang góp (HELD) trong đơn sân của kèo</summary>
    protected async Task<decimal> BookingShare(Guid card, Guid userId)
    {
        await using var db = Db();
        var bookingId = await db.LfgCards.Where(c => c.Id == card).Select(c => c.BookingId).FirstAsync();
        return await db.BookingParticipants.Where(b => b.BookingId == bookingId && b.UserId == userId && !b.IsDeleted && b.PaymentStatus == PaymentStatus.HELD)
            .SumAsync(b => b.AmountContributed);
    }

    protected async Task Move(Guid slotId, double startH, double endH)
    {
        await using var db = Db(); var s = await db.CourtSlots.FindAsync(slotId);
        s!.StartTime = DateTimeOffset.UtcNow.AddHours(startH); s.EndTime = DateTimeOffset.UtcNow.AddHours(endH); await db.SaveChangesAsync();
    }

    protected async Task<LfgCardStatus> CardStatus(Guid id) { await using var db = Db(); return (await db.LfgCards.FindAsync(id))!.Status; }
}

public class LfgServiceTests(DbFixture fx) : LfgBase(fx)
{
    ILfgService S => Lfg;

    // ---------------- ConfirmAbsorbAsync
    [Fact, UT("ConfirmAbsorbAsync", 'N', "Kèo cần 2 người, 1 người đã vào, còn 72 giờ", "Host chốt sớm", "200; kèo FILLED, không còn suất trống; người khác nhận suất bị 400", "Đã chốt kèo. Bạn tự gánh 1 suất còn trống")]
    public async Task ConfirmAbsorbAsync_01()
    {
        var (h, card, _) = await Card(); await Joined(card);
        Is(await S.ConfirmAbsorbAsync(h.Id, card), 200, "tự gánh 1 suất");
        await using (var db = Db()) { var c = (await db.LfgCards.FindAsync(card))!; Assert.Equal(LfgCardStatus.FILLED, c.Status); Assert.Equal(0, c.SlotsNeeded); Assert.NotNull(c.HostAbsorbedAt); }
        var x = await User(balance: 500_000); Is(await S.ClaimSlotAsync(x.Id, card), 400, "đủ người");
    }

    [Fact, UT("ConfirmAbsorbAsync", 'A', "Kèo đang mở", "Người gọi không phải chủ kèo", "403", "Chỉ chủ kèo mới có quyền chốt kèo.")]
    public async Task ConfirmAbsorbAsync_02() { var (_, card, _) = await Card(); var x = await User(); Is(await S.ConfirmAbsorbAsync(x.Id, card), 403); }

    [Fact, UT("ConfirmAbsorbAsync", 'A', "Kèo thiếu người, còn 40 giờ (đã qua mốc chốt)", "Host chốt sớm", "400", "Đã qua mốc chốt kèo")]
    public async Task ConfirmAbsorbAsync_03() { var (h, card, sl) = await Card(); await Move(sl.Id, 40, 41); Is(await S.ConfirmAbsorbAsync(h.Id, card), 400, "mốc chốt"); }

    [Fact, UT("ConfirmAbsorbAsync", 'B', "Kèo đã chốt sớm, 1 người đã vào", "Người đó rời kèo trước mốc chốt", "Kèo vẫn FILLED, không mở lại suất")]
    public async Task ConfirmAbsorbAsync_04()
    {
        var (h, card, _) = await Card(); var p = await Joined(card);
        Is(await S.ConfirmAbsorbAsync(h.Id, card), 200);
        Is(await S.LeaveAsync(p.Id, card, "Bận việc đột xuất"), 200);
        await using var db = Db(); var c = (await db.LfgCards.FindAsync(card))!;
        Assert.Equal(LfgCardStatus.FILLED, c.Status); Assert.Equal(0, c.SlotsNeeded);
    }

    [Fact, UT("ConfirmAbsorbAsync", 'N', "Kèo bật duyệt, 1 yêu cầu đang chờ", "Host chốt sớm", "200; yêu cầu đang chờ bị từ chối")]
    public async Task ConfirmAbsorbAsync_05()
    {
        var (h, card, _) = await Card(approval: true); var x = await User(balance: 500_000);
        Is(await S.ClaimSlotAsync(x.Id, card), 200);
        Is(await S.ConfirmAbsorbAsync(h.Id, card), 200);
        await using var db = Db();
        Assert.Equal(LfgParticipantStatus.REJECTED, (await db.LfgParticipants.FirstAsync(p => p.LfgCardId == card && p.UserId == x.Id)).Status);
    }

    [Fact, UT("ConfirmAbsorbAsync", 'A', "Kèo đã chốt sớm", "Host chốt lần 2", "400", "Kèo đã được chốt sớm trước đó.")]
    public async Task ConfirmAbsorbAsync_06() { var (h, card, _) = await Card(); Is(await S.ConfirmAbsorbAsync(h.Id, card), 200); Is(await S.ConfirmAbsorbAsync(h.Id, card), 400, "chốt sớm"); }

    // ---------------- CreateAsync
    [Fact, UT("CreateAsync", 'N', "Host ví 1.000.000đ, ca trống sau 72 giờ (giá 150.000đ)", "SlotsNeeded = 2", "201; host trả tiền sân 150.000đ, kèo PENDING, mỗi người 50.000đ (150.000 / 3)", "Tạo kèo thành công")]
    public async Task CreateAsync_01() { var (h, card, _) = await Card(); Assert.Equal(LfgCardStatus.PENDING, await CardStatus(card)); Assert.Equal(850_000, (await WalletOf(h.Id))[0]); await using var db = Db(); Assert.Equal(50_000, (await db.LfgCards.FindAsync(card))!.PricePerPerson); }

    [Fact, UT("CreateAsync", 'N', "Ca trống sau 72 giờ", "SideSize = 2 (kèo 2v2), SlotsNeeded = 3", "201", "Tạo kèo thành công")]
    public async Task CreateAsync_02() { var (_, _, c, _) = await Venue(); var h = await User(balance: 1_000_000); var sl = await Slot(c, Hour(72)); Is(await S.CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SlotsNeeded = 3, SideSize = 2 }), 201); }

    [Fact, UT("CreateAsync", 'N', "2 ca trống liền nhau 2 tiếng (mỗi ca 200.000đ), host ví 1.000.000đ", "NumberOfSlots = 2, SlotsNeeded = 3", "201; 2 ca gộp thành 1 ca 4 tiếng giá 400.000đ, host trả 400.000đ, mỗi người 100.000đ", "Tạo kèo thành công")]
    public async Task CreateAsync_multiSlot()
    {
        var (_, _, c, _) = await Venue(); var h = await User(balance: 1_000_000); var t = Hour(72);
        var a = await Slot(c, t, 120, 200_000); var b = await Slot(c, t.AddHours(2), 120, 200_000);
        var r = await S.CreateAsync(h.Id, new() { CourtSlotId = a.Id, NumberOfSlots = 2, SlotsNeeded = 3 }); Is(r, 201);
        Assert.Equal(100_000m, r.Data!.PricePerPerson);
        Assert.Equal(600_000m, (await WalletOf(h.Id))[0]);
        await using var db = Db();
        var merged = await db.CourtSlots.FindAsync(a.Id); Assert.Equal(t.AddHours(4), merged!.EndTime); Assert.Equal(400_000m, merged.Price);
        Assert.True((await db.CourtSlots.FindAsync(b.Id))!.IsDeleted);
    }

    [Fact, UT("CreateAsync", 'A', "2 ca liền nhau, ca thứ 2 đã có người đặt", "NumberOfSlots = 2", "400; không gộp, không trừ tiền", "Ca ... đã có người đặt hoặc đang khóa.")]
    public async Task CreateAsync_multiSlotBooked()
    {
        var (_, _, c, _) = await Venue(); var h = await User(balance: 1_000_000); var t = Hour(72);
        var a = await Slot(c, t, 120, 200_000); await Slot(c, t.AddHours(2), 120, 200_000, CourtSlotStatus.Booked);
        Is(await S.CreateAsync(h.Id, new() { CourtSlotId = a.Id, NumberOfSlots = 2, SlotsNeeded = 3 }), 400, "đã có người đặt");
        Assert.Equal(1_000_000m, (await WalletOf(h.Id))[0]);
        await using var db = Db(); Assert.Equal(t.AddHours(2), (await db.CourtSlots.FindAsync(a.Id))!.EndTime);
    }

    [Fact, UT("CreateAsync", 'A', "2 ca liền nhau, host ví 100.000đ (thiếu tiền)", "NumberOfSlots = 2", "400; 2 ca được tách lại như cũ", "Số dư ví không đủ...")]
    public async Task CreateAsync_multiSlotNoBalance()
    {
        var (_, _, c, _) = await Venue(); var h = await User(balance: 100_000); var t = Hour(72);
        var a = await Slot(c, t, 120, 200_000); var b = await Slot(c, t.AddHours(2), 120, 200_000);
        var r = await S.CreateAsync(h.Id, new() { CourtSlotId = a.Id, NumberOfSlots = 2, SlotsNeeded = 3 }); Assert.True(r.StatusCode is 400 or 402, r.Message);
        await using var db = Db();
        var first = await db.CourtSlots.FindAsync(a.Id); Assert.Equal(t.AddHours(2), first!.EndTime); Assert.Equal(200_000m, first.Price);
        Assert.False((await db.CourtSlots.FindAsync(b.Id))!.IsDeleted);
    }

    [Fact, UT("CreateAsync", 'B', "Ca trống sau 30 giờ (< 2 ngày)", "SlotsNeeded = 2", "400", "Kèo phải được tạo trước giờ chơi ít nhất 48 giờ để kịp gom người (mốc chốt mặc định).")]
    public async Task CreateAsync_03() { var (_, _, c, _) = await Venue(); var h = await User(balance: 1_000_000); var sl = await Slot(c, Hour(30)); Is(await S.CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SlotsNeeded = 2 }), 400, "ít nhất 48 giờ"); }

    [Fact, UT("CreateAsync", 'B', "", "SlotsNeeded = 0", "400", "Số người cần tìm phải từ 1 đến 30.")]
    public async Task CreateAsync_04() { var (_, _, c, _) = await Venue(); var h = await User(balance: 1_000_000); var sl = await Slot(c, Hour(72)); Is(await S.CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SlotsNeeded = 0 }), 400, "1 đến 30"); }

    [Fact, UT("CreateAsync", 'B', "", "SlotsNeeded = 31", "400", "Số người cần tìm phải từ 1 đến 30.")]
    public async Task CreateAsync_05() { var (_, _, c, _) = await Venue(); var h = await User(balance: 1_000_000); var sl = await Slot(c, Hour(72)); Is(await S.CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SlotsNeeded = 31 }), 400); }

    [Fact, UT("CreateAsync", 'A', "Host có điểm Fair Play 20 (< 30)", "Kèo hợp lệ", "403", "Điểm Fair Play của bạn ... thấp hơn mức tối thiểu")]
    public async Task CreateAsync_06() { var (_, _, c, _) = await Venue(); var h = await User(balance: 1_000_000, fairPlay: 20); var sl = await Slot(c, Hour(72)); Is(await S.CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SlotsNeeded = 2 }), 403); }

    [Fact, UT("CreateAsync", 'A', "", "FriendIds chứa chính host", "400", "Không thể tự thêm chính mình vào danh sách bạn bè đi cùng.")]
    public async Task CreateAsync_07() { var (_, _, c, _) = await Venue(); var h = await User(balance: 1_000_000); var sl = await Slot(c, Hour(72)); Is(await S.CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SlotsNeeded = 2, FriendIds = new() { h.Id } }), 400, "chính mình"); }

    [Fact, UT("CreateAsync", 'A', "", "FriendPayMode = \"HALF\"", "400", "friendPayMode chỉ nhận: SELF (mỗi người tự trả) hoặc PAYER (chủ kèo trả hộ).")]
    public async Task CreateAsync_08() { var (_, _, c, _) = await Venue(); var h = await User(balance: 1_000_000); var f = await User(); var sl = await Slot(c, Hour(72)); Is(await S.CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SlotsNeeded = 2, FriendIds = new() { f.Id }, FriendPayMode = "HALF" }), 400, "friendPayMode"); }

    [Fact, UT("CreateAsync", 'A', "", "CourtSlotId không tồn tại", "404", "Không tìm thấy ca sân.")]
    public async Task CreateAsync_09() { var h = await User(balance: 1_000_000); Is(await S.CreateAsync(h.Id, new() { CourtSlotId = Guid.NewGuid(), SlotsNeeded = 2 }), 404); }

    [Fact, UT("CreateAsync", 'B', "", "SideSize = 16", "400", "Số người mỗi bên phải từ 1 đến 15.")]
    public async Task CreateAsync_10() { var (_, _, c, _) = await Venue(); var h = await User(balance: 1_000_000); var sl = await Slot(c, Hour(72)); Is(await S.CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SlotsNeeded = 2, SideSize = 16 }), 400, "1 đến 15"); }

    [Fact, UT("CreateAsync", 'A', "Host ví 0đ", "Kèo hợp lệ (phải trả tiền sân)", "400", "Số dư không đủ ...")]
    public async Task CreateAsync_11() { var (_, _, c, _) = await Venue(); var h = await User(balance: 0); var sl = await Slot(c, Hour(72)); Is(await S.CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SlotsNeeded = 2 }), 400, "Số dư"); }

    [Fact, UT("CreateAsync", 'A', "Người tạo là chủ sân (Owner), ví 1.000.000đ", "Kèo hợp lệ", "403; không trừ tiền", "Chỉ tài khoản người chơi mới tạo được kèo.")]
    public async Task CreateAsync_notPlayer()
    {
        var (_, _, c, _) = await Venue(); var o = await User("Owner", balance: 1_000_000); var sl = await Slot(c, Hour(72));
        Is(await S.CreateAsync(o.Id, new() { CourtSlotId = sl.Id, SlotsNeeded = 2 }), 403, "người chơi");
        Assert.Equal(1_000_000m, (await WalletOf(o.Id))[0]);
    }

    [Fact, UT("CreateAsync", 'A', "Host đã có kèo khác lúc 72 giờ tới (sân khác)", "Ca 72 giờ 30 phút tới (trùng một phần)", "409; không trừ thêm tiền", "Bạn đã có lịch chơi khác (đơn đặt sân hoặc kèo) trùng khung giờ ...")]
    public async Task CreateAsync_hostTimeConflict()
    {
        var (h, _, _) = await Card(); var (_, _, c2, _) = await Venue(); var sl2 = await Slot(c2, Hour(72).AddMinutes(30));
        var before = (await WalletOf(h.Id))[0];
        Is(await S.CreateAsync(h.Id, new() { CourtSlotId = sl2.Id, SlotsNeeded = 2 }), 409, "trùng khung giờ");
        Assert.Equal(before, (await WalletOf(h.Id))[0]);
    }

    [Fact, UT("CreateAsync", 'B', "Host đã có kèo 72h - 73h", "Ca bắt đầu đúng lúc kèo cũ kết thúc (73h)", "201 (nối tiếp, không trùng)", "Tạo kèo thành công")]
    public async Task CreateAsync_adjacentNoConflict()
    {
        var (h, _, _) = await Card(); var (_, _, c2, _) = await Venue(); var sl2 = await Slot(c2, Hour(73));
        Is(await S.CreateAsync(h.Id, new() { CourtSlotId = sl2.Id, SlotsNeeded = 2 }), 201);
    }

    [Fact, UT("CreateAsync", 'A', "Bạn đi cùng đang trong kèo khác cùng giờ", "FriendIds = [bạn]", "409; không trừ tiền host", "... đã có lịch chơi khác trùng khung giờ ..., không thể đi cùng.")]
    public async Task CreateAsync_friendTimeConflict()
    {
        var (_, other, _) = await Card(); var f = await Joined(other);
        var (_, _, c, _) = await Venue(); var h = await User(balance: 1_000_000); var sl = await Slot(c, Hour(72));
        Is(await S.CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SlotsNeeded = 2, FriendIds = new() { f.Id }, FriendPayMode = "PAYER" }), 409, f.FullName);
        Assert.Equal(1_000_000m, (await WalletOf(h.Id))[0]);
    }

    [Fact, UT("CreateAsync", 'N', "Bạn đi cùng đã vào rồi rời kèo khác cùng giờ", "FriendIds = [bạn]", "201 (đã rời kèo thì không còn bận)", "Tạo kèo thành công")]
    public async Task CreateAsync_friendLeftNoConflict()
    {
        var (_, other, _) = await Card(); var f = await Joined(other); Is(await S.LeaveAsync(f.Id, other, "Bận việc đột xuất"), 200);
        var (_, _, c, _) = await Venue(); var h = await User(balance: 1_000_000); var sl = await Slot(c, Hour(72));
        Is(await S.CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SlotsNeeded = 2, FriendIds = new() { f.Id }, FriendPayMode = "PAYER" }), 201);
    }

    [Fact, UT("CreateAsync", 'A', "Bạn đi cùng chưa làm khảo sát người chơi", "FriendIds = [bạn]", "400", "... chưa hoàn thành khảo sát người chơi nên chưa thể vào kèo.")]
    public async Task CreateAsync_friendNotOnboarded()
    {
        var (_, _, c, _) = await Venue(); var h = await User(balance: 1_000_000); var f = await User(); var sl = await Slot(c, Hour(72));
        await using (var db = Db()) { (await db.Accounts.FindAsync(f.Id))!.OnboardingCompletedAt = null; await db.SaveChangesAsync(); }
        Is(await S.CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SlotsNeeded = 2, FriendIds = new() { f.Id } }), 400, "khảo sát");
    }

    [Fact, UT("CreateAsync", 'A', "Bạn đi cùng là tài khoản chủ sân", "FriendIds = [chủ sân]", "400", "... không phải tài khoản người chơi, không thể đi cùng.")]
    public async Task CreateAsync_friendNotPlayer()
    {
        var (_, _, c, _) = await Venue(); var h = await User(balance: 1_000_000); var o = await User("Owner"); var sl = await Slot(c, Hour(72));
        Is(await S.CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SlotsNeeded = 2, FriendIds = new() { o.Id } }), 400, "người chơi");
    }

    [Fact, UT("CreateAsync", 'A', "Đặt sân thành công nhưng lưu kèo lỗi (Description 1001 ký tự, vượt cột DB khi gọi thẳng service)", "Description dài 1001 ký tự", "500; đơn sân bị hủy, host được hoàn 100%, ca trống lại, không có kèo", "Tạo kèo thất bại do lỗi hệ thống. Đơn đặt sân vừa tạo đã được hủy và hoàn 100% tiền sân vào ví...")]
    public async Task CreateAsync_saveFailRefund()
    {
        var (_, _, c, _) = await Venue(); var h = await User(balance: 1_000_000); var sl = await Slot(c, Hour(72), price: 150_000);
        Is(await S.CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SlotsNeeded = 2, Description = new string('x', 1001) }), 500, "hoàn 100%");
        Assert.Equal(new[] { 1_000_000m, 0m }, await WalletOf(h.Id));
        await using var db = Db();
        Assert.Equal(CourtSlotStatus.Available, (await db.CourtSlots.FindAsync(sl.Id))!.Status);
        Assert.Equal(BookingStatus.CANCELLED, await db.Bookings.Where(b => b.CourtSlotId == sl.Id).Select(b => b.Status).SingleAsync());
        Assert.False(await db.LfgCards.AnyAsync(x => x.HostId == h.Id));
    }

    [Fact, UT("CreateAsync", 'N', "Host mang 1 bạn, chế độ SELF", "SlotsNeeded = 2, FriendIds = [bạn], FriendPayMode = SELF", "201; bạn INVITED có hạn xác nhận, kèo PENDING, TotalSlots 3 / còn 2 suất", "Đã gửi lời mời cho 1 người đi cùng ...")]
    public async Task CreateAsync_selfFriend()
    {
        var (_, _, c, _) = await Venue(); var h = await User(balance: 1_000_000); var f = await User(); var sl = await Slot(c, Hour(72), price: 200_000);
        var r = await S.CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SlotsNeeded = 2, FriendIds = new() { f.Id }, FriendPayMode = "SELF" }); Is(r, 201, "lời mời");
        Assert.Equal((3, 2, 50_000m), (r.Data!.TotalSlots, r.Data.RemainingSlots, r.Data.PricePerPerson));
        await using var db = Db();
        var p = await db.LfgParticipants.SingleAsync(x => x.LfgCardId == r.Data.Id && x.UserId == f.Id);
        Assert.Equal(LfgParticipantStatus.INVITED, p.Status); Assert.NotNull(p.InviteExpiresAt);
    }

    [Fact, UT("CreateAsync", 'B', "Host chỉ đi cùng 1 bạn, chế độ PAYER", "SlotsNeeded = 0, FriendIds = [bạn], FriendPayMode = PAYER", "201; kèo FILLED ngay, bạn ACCEPTED", "Tạo kèo thành công")]
    public async Task CreateAsync_onlyFriends()
    {
        var (_, _, c, _) = await Venue(); var h = await User(balance: 1_000_000); var f = await User(); var sl = await Slot(c, Hour(72));
        var r = await S.CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SlotsNeeded = 0, FriendIds = new() { f.Id }, FriendPayMode = "PAYER" }); Is(r, 201);
        Assert.Equal(LfgCardStatus.FILLED, await CardStatus(r.Data!.Id));
        await using var db = Db(); Assert.Equal(LfgParticipantStatus.ACCEPTED, (await db.LfgParticipants.SingleAsync(x => x.LfgCardId == r.Data.Id)).Status);
    }

    [Fact, UT("CreateAsync", 'N', "Ca trống sau 72 giờ", "SideSize = 2, bỏ trống SlotsNeeded", "201; hệ thống tự tính cần 3 người", "Tạo kèo thành công")]
    public async Task CreateAsync_autoSlots()
    {
        var (_, _, c, _) = await Venue(); var h = await User(balance: 1_000_000); var sl = await Slot(c, Hour(72));
        var r = await S.CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SideSize = 2 }); Is(r, 201);
        Assert.Equal((3, 3), (r.Data!.TotalSlots, r.Data.RemainingSlots));
    }


    // ---------------- SearchAsync / GetDetailAsync / GetMyCardsAsync / GetJoinedCardsAsync
    [Fact, UT("SearchAsync", 'N', "Có kèo đang mở của người khác", "Không lọc, viewer khác host", "200 + có kèo đó", "Success")]
    public async Task SearchAsync_01() { var (_, card, sl) = await Card(); var v = await User(); var r = await S.SearchAsync(new() { Keyword = sl.Id.ToString("N") }, v.Id); Is(r, 200); Assert.Contains(r.Data!.Items, x => x.Id == card); }

    [Fact, UT("SearchAsync", 'N', "Host xem danh sách kèo", "viewerId = host", "200, không hiện kèo của chính mình")]
    public async Task SearchAsync_02() { var (h, card, sl) = await Card(); var r = await S.SearchAsync(new() { Keyword = sl.Id.ToString("N") }, h.Id); Assert.DoesNotContain(r.Data!.Items, x => x.Id == card); }

    [Fact, UT("SearchAsync", 'N', "Có kèo 50.000đ / người", "MaxPricePerPerson = 40.000", "200, không có kèo 50.000đ")]
    public async Task SearchAsync_03() { var (_, card, sl) = await Card(); var r = await S.SearchAsync(new() { Keyword = sl.Id.ToString("N"), MaxPricePerPerson = 40_000 }); Assert.DoesNotContain(r.Data!.Items, x => x.Id == card); }

    [Fact, UT("SearchAsync", 'A', "", "RadiusKm = 5, không có lat/lng", "400", "Lọc theo bán kính cần truyền vị trí lat/lng")]
    public async Task SearchAsync_04() => Is(await S.SearchAsync(new() { RadiusKm = 5 }), 400);

    [Fact, UT("SearchAsync", 'A', "", "SortBy = \"x\"", "400", "sortBy chỉ nhận: ...")]
    public async Task SearchAsync_05() => Is(await S.SearchAsync(new() { SortBy = "x" }), 400);

    [Fact, UT("GetDetailAsync", 'N', "Kèo tồn tại", "cardId", "200 + chi tiết kèo, người tham gia, phe")]
    public async Task GetDetailAsync_01() { var (_, card, _) = await Card(); Is(await S.GetDetailAsync(card, null), 200); }

    [Fact, UT("GetDetailAsync", 'A', "", "cardId không tồn tại", "404", "Không tìm thấy kèo.")]
    public async Task GetDetailAsync_02() => Is(await S.GetDetailAsync(Guid.NewGuid(), null), 404);

    [Fact, UT("GetMyCardsAsync", 'N', "Host có 1 kèo", "status = null", "200 + 1 kèo", "Success")]
    public async Task GetMyCardsAsync_01() { var (h, _, _) = await Card(); Assert.Single((await S.GetMyCardsAsync(h.Id, null)).Data!); }

    [Fact, UT("GetMyCardsAsync", 'B', "Người chơi chưa tạo kèo", "status = null", "200 + rỗng", "Bạn chưa tạo kèo nào")]
    public async Task GetMyCardsAsync_02() { var u = await User(); Is(await S.GetMyCardsAsync(u.Id, null), 200, "chưa tạo kèo"); }

    [Fact, UT("GetMyCardsAsync", 'A', "", "status = \"X\"", "400", "status chỉ nhận: ...")]
    public async Task GetMyCardsAsync_03() { var u = await User(); Is(await S.GetMyCardsAsync(u.Id, "X"), 400); }

    [Fact, UT("GetJoinedCardsAsync", 'N', "Người chơi đã vào 1 kèo", "status = ACCEPTED", "200 + 1 kèo", "Success")]
    public async Task GetJoinedCardsAsync_01() { var (_, card, _) = await Card(); var p = await Joined(card); Assert.Single((await S.GetJoinedCardsAsync(p.Id, "ACCEPTED")).Data!); }

    [Fact, UT("GetJoinedCardsAsync", 'A', "", "status = \"JOINED\"", "400", "status chỉ nhận: PENDING, ACCEPTED, INVITED, DECLINED, REJECTED, LEFT, REMOVED, CANCELLED.")]
    public async Task GetJoinedCardsAsync_02() { var u = await User(); Is(await S.GetJoinedCardsAsync(u.Id, "JOINED"), 400); }

    [Fact, UT("GetJoinedCardsAsync", 'B', "Người chơi chưa vào kèo nào", "status = null", "200 + rỗng", "Bạn chưa tham gia kèo nào")]
    public async Task GetJoinedCardsAsync_03() { var u = await User(); Is(await S.GetJoinedCardsAsync(u.Id, null), 200, "chưa tham gia"); }

    // ---------------- UpdateAsync
    [Fact, UT("UpdateAsync", 'N', "Kèo chưa có ai tham gia", "Description, SkillLevelTag", "200", "Cập nhật kèo thành công.")]
    public async Task UpdateAsync_01() { var (h, card, _) = await Card(); Is(await S.UpdateAsync(h.Id, card, new() { Description = "Mới", SkillLevelTag = "INTERMEDIATE" }), 200); }

    [Fact, UT("UpdateAsync", 'A', "Kèo của người khác", "Description", "403", "Chỉ chủ kèo mới có quyền sửa kèo.")]
    public async Task UpdateAsync_02() { var (_, card, _) = await Card(); var x = await User(); Is(await S.UpdateAsync(x.Id, card, new() { Description = "x" }), 403); }

    [Fact, UT("UpdateAsync", 'A', "Kèo tồn tại", "Không truyền trường nào", "400", "Vui lòng nhập thông tin cần sửa.")]
    public async Task UpdateAsync_03() { var (h, card, _) = await Card(); Is(await S.UpdateAsync(h.Id, card, new()), 400, "thông tin cần sửa"); }

    [Fact, UT("UpdateAsync", 'A', "Kèo đã chốt (trong 48 giờ trước giờ chơi)", "TotalSlots = 5", "400", "Kèo đã chốt, không thể đổi số người.")]
    public async Task UpdateAsync_04() { var (h, card, sl) = await Card(); await Move(sl.Id, 30, 31); Is(await S.UpdateAsync(h.Id, card, new() { TotalSlots = 5 }), 400, "đã chốt"); }

    [Fact, UT("UpdateAsync", 'A', "Kèo đã bị hủy", "Description", "400", "Kèo đã bị hủy.")]
    public async Task UpdateAsync_05() { var (h, card, _) = await Card(); await S.CancelAsync(h.Id, card, null); Is(await S.UpdateAsync(h.Id, card, new() { Description = "x" }), 400, "đã bị hủy"); }

    [Fact, UT("UpdateAsync", 'A', "", "cardId không tồn tại", "404", "Không tìm thấy kèo.")]
    public async Task UpdateAsync_06() { var h = await User(); Is(await S.UpdateAsync(h.Id, Guid.NewGuid(), new() { Description = "x" }), 404); }

    // ---------------- CancelAsync
    [Fact, UT("CancelAsync", 'N', "Kèo còn 8 ngày, 1 người đã vào (giữ 50.000đ), tiền sân 150.000đ", "Host hủy kèo", "200; người chơi hoàn 50.000đ + mã giảm 5% (LFG_HOST_CANCEL, mọi cơ sở); host hoàn 100% tiền sân; -10 Fair Play", "Đã hủy kèo")]
    public async Task CancelAsync_01()
    {
        var (h, card, sl) = await Card(); var p = await Joined(card); await Move(sl.Id, 24 * 8, 24 * 8 + 1);
        Is(await S.CancelAsync(h.Id, card, new() { Reason = "Thời tiết xấu" }), 200, "hoàn 100%");
        Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(p.Id));
        Assert.Equal(new[] { 1_000_000m, 0m }, await WalletOf(h.Id));
        await using var db = Db();
        Assert.Equal(90m, (await db.Accounts.FindAsync(h.Id))!.FairPlayScore);
        var v = await db.Vouchers.SingleAsync(x => x.UserId == p.Id);
        Assert.Equal((5, VoucherSources.LfgHostCancel, (Guid?)null), (v.DiscountPercent, v.Source, v.FacilityId));
    }

    [Fact, UT("CancelAsync", 'N', "Kèo còn 60 giờ (bậc 50%), 2 người đã vào (mỗi người giữ 50.000đ), tiền sân 150.000đ", "Host hủy", "200; mỗi người hoàn 50.000đ + mã 5%; host hoàn 75.000đ; chủ sân nhận 75.000đ - 5% giá gốc (67.500đ); -10 Fair Play", "hoàn 50%")]
    public async Task CancelAsync_tier50()
    {
        var (o, _, c, _) = await Venue(); var h = await User(balance: 1_000_000); var sl = await Slot(c, Hour(72), price: 150_000);
        var card = (await S.CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SlotsNeeded = 2, Description = $"Giao lưu {sl.Id:N}" })).Data!.Id;
        var p1 = await Joined(card); var p2 = await Joined(card); await Move(sl.Id, 60, 61);
        Is(await S.CancelAsync(h.Id, card, new() { Reason = "Bận việc đột xuất" }), 200, "hoàn 50%");
        foreach (var p in new[] { p1, p2 }) Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(p.Id));
        Assert.Equal(new[] { 925_000m, 0m }, await WalletOf(h.Id));
        Assert.Equal(67_500m, (await WalletOf(o.Id))[0]);
        Assert.Equal(LfgCardStatus.CANCELLED, await CardStatus(card));
        await using var db = Db(); Assert.Equal(90m, (await db.Accounts.FindAsync(h.Id))!.FairPlayScore);
        Assert.Equal(2, await db.Vouchers.CountAsync(v => v.Source == VoucherSources.LfgHostCancel && (v.UserId == p1.Id || v.UserId == p2.Id)));
    }

    [Fact, UT("CancelAsync", 'B', "Kèo đã chốt (còn 30 giờ), host trả hộ bạn F (PAYER), người chơi P tự trả 50.000đ, tiền sân 150.000đ", "Host hủy", "200; P hoàn 50.000đ; F không bị đổi ví; cả P và F nhận mã 5%; host không được hoàn tiền sân (dưới 48 giờ)", "hoàn 0%")]
    public async Task CancelAsync_lockedHostPaidFriend()
    {
        var (_, _, c, _) = await Venue(); var h = await User(balance: 1_000_000); var f = await User(); var sl = await Slot(c, Hour(72), price: 150_000);
        var r = await S.CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SlotsNeeded = 2, Description = $"Giao lưu {sl.Id:N}", FriendIds = new() { f.Id }, FriendPayMode = "PAYER" });
        Is(r, 201); var card = r.Data!.Id;
        var fBefore = await WalletOf(f.Id); var p = await Joined(card); await Move(sl.Id, 30, 31);
        Is(await S.CancelAsync(h.Id, card, new() { Reason = "Bận việc đột xuất" }), 200, "hoàn 0%");
        Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(p.Id));
        Assert.Equal(fBefore, await WalletOf(f.Id));
        await using var db = Db();
        Assert.Equal(2, await db.Vouchers.CountAsync(v => v.Source == VoucherSources.LfgHostCancel && (v.UserId == p.Id || v.UserId == f.Id)));
        Assert.False(await db.Transactions.AnyAsync(t => t.ReferenceId == card && t.Status == "LFG_HOST_CANCEL_COMP"));
    }

    [Fact, UT("CancelAsync", 'B', "Kèo đã chốt (còn 20 giờ), chưa ai vào, tiền sân 150.000đ", "Host hủy", "200; host không được hoàn tiền sân (dưới 48 giờ); chủ sân nhận 150.000đ - 5% (142.500đ); -10 Fair Play", "Đã hủy kèo")]
    public async Task CancelAsync_lockedNoJoiner()
    {
        var (o, _, c, _) = await Venue(); var h = await User(balance: 1_000_000); var sl = await Slot(c, Hour(72), price: 150_000);
        var card = (await S.CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SlotsNeeded = 2, Description = $"Giao lưu {sl.Id:N}" })).Data!.Id;
        await Move(sl.Id, 20, 21);
        Is(await S.CancelAsync(h.Id, card, null), 200, "Đã hủy kèo");
        Assert.Equal(new[] { 850_000m, 0m }, await WalletOf(h.Id));
        Assert.Equal(142_500m, (await WalletOf(o.Id))[0]);
        await using var db = Db(); Assert.Equal(90m, (await db.Accounts.FindAsync(h.Id))!.FairPlayScore);
    }

    [Fact, UT("CancelAsync", 'A', "Kèo của người khác", "Hủy kèo", "403", "Chỉ chủ kèo mới có quyền hủy kèo.")]
    public async Task CancelAsync_03() { var (_, card, _) = await Card(); var x = await User(); Is(await S.CancelAsync(x.Id, card, null), 403); }

    [Fact, UT("CancelAsync", 'A', "Kèo đã hủy", "Hủy lần 2", "400", "Kèo đã bị hủy trước đó.")]
    public async Task CancelAsync_04() { var (h, card, _) = await Card(); await S.CancelAsync(h.Id, card, null); Is(await S.CancelAsync(h.Id, card, null), 400, "trước đó"); }

    [Fact, UT("CancelAsync", 'A', "", "cardId không tồn tại", "404", "Không tìm thấy kèo.")]
    public async Task CancelAsync_05() { var h = await User(); Is(await S.CancelAsync(h.Id, Guid.NewGuid(), null), 404); }

    // ---------------- ClaimSlotAsync
    [Fact, UT("ClaimSlotAsync", 'N', "Kèo mở, không cần duyệt, người chơi ví 500.000đ", "Nhận 1 suất", "200; người chơi ACCEPTED, giữ 50.000đ (escrow)", "Tham gia kèo thành công")]
    public async Task ClaimSlotAsync_01() { var (_, card, _) = await Card(); var p = await Joined(card); Assert.Equal(new[] { 450_000m, 50_000m }, await WalletOf(p.Id)); }

    [Fact, UT("ClaimSlotAsync", 'N', "Kèo mở, không cần duyệt, người chơi đã xác thực email", "Nhận 1 suất", "200; email vé kèo kèm ảnh QR (cid:ticket-qr) và mã vé tĩnh LFG-")]
    public async Task ClaimSlotAsync_ticketEmailHasQr()
    {
        var (_, card, _) = await Card(); var p = await User(balance: 500_000); await VerifyEmail(p);
        Is(await S.ClaimSlotAsync(p.Id, card), 200);
        string code; await using (var db = Db()) code = await db.LfgParticipants.Where(x => x.LfgCardId == card && x.UserId == p.Id).Select(x => x.QrCode!).FirstAsync();
        Assert.StartsWith(QrTokens.LfgPrefix + "-", code);
        AssertTicketEmail(p, "Vé kèo LFG SportNexus", code);
    }

    [Fact, UT("ClaimSlotAsync", 'B', "Kèo cần duyệt, người chơi đã xác thực email", "Xin vào kèo", "200; chưa được duyệt nên chưa có vé, không gửi email vé")]
    public async Task ClaimSlotAsync_pendingApproval_noTicketEmail()
    {
        var (_, card, _) = await Card(approval: true); var p = await User(balance: 500_000); await VerifyEmail(p);
        Is(await S.ClaimSlotAsync(p.Id, card), 200);
        lock (Fakes.Email.Sent) Assert.DoesNotContain(Fakes.Email.Sent, m => m.To == p.Email);
    }

    [Fact, UT("ClaimSlotAsync", 'N', "Kèo bật duyệt thành viên", "Nhận 1 suất", "200; yêu cầu PENDING chờ duyệt, chưa tạm giữ tiền", "Đã gửi yêu cầu tham gia, vui lòng chờ chủ kèo duyệt. Tiền chỉ bị tạm giữ khi được duyệt.")]
    public async Task ClaimSlotAsync_02() { var (_, card, _) = await Card(approval: true); var p = await Joined(card); Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(p.Id)); }

    [Fact, UT("ClaimSlotAsync", 'N', "Kèo cần 2 người, đã có 1", "Người thứ 2 nhận suất", "200; kèo FILLED (đủ người)", "Tham gia kèo thành công")]
    public async Task ClaimSlotAsync_03() { var (_, card, _) = await Card(); await Joined(card); await Joined(card); Assert.Equal(LfgCardStatus.FILLED, await CardStatus(card)); }

    [Fact, UT("ClaimSlotAsync", 'A', "Kèo đã đủ người", "Người thứ 3 nhận suất", "400", "Kèo đã đủ người.")]
    public async Task ClaimSlotAsync_04() { var (_, card, _) = await Card(slots: 1); await Joined(card); var x = await User(balance: 500_000); Is(await S.ClaimSlotAsync(x.Id, card), 400, "đủ người"); }

    [Fact, UT("ClaimSlotAsync", 'A', "Kèo mở", "Host tự nhận suất", "400", "Bạn là chủ kèo, không thể tự nhận suất.")]
    public async Task ClaimSlotAsync_05() { var (h, card, _) = await Card(); Is(await S.ClaimSlotAsync(h.Id, card), 400, "chủ kèo"); }

    [Fact, UT("ClaimSlotAsync", 'A', "Người chơi đã tham gia kèo", "Nhận suất lần 2", "409", "Bạn đã tham gia kèo này.")]
    public async Task ClaimSlotAsync_06() { var (_, card, _) = await Card(slots: 3); var p = await Joined(card); Is(await S.ClaimSlotAsync(p.Id, card), 409); }

    [Fact, UT("ClaimSlotAsync", 'B', "Người chơi ví 49.999đ, giá suất 50.000đ", "Nhận suất", "400", "Số dư không đủ ...")]
    public async Task ClaimSlotAsync_07() { var (_, card, _) = await Card(); var p = await User(balance: 49_999); Is(await S.ClaimSlotAsync(p.Id, card), 400, "Số dư"); }

    [Fact, UT("ClaimSlotAsync", 'A', "Người chơi bị cấm nhận suất (claim ban)", "Nhận suất", "403", "Bạn đang bị cấm nhận suất ...")]
    public async Task ClaimSlotAsync_08()
    {
        var (_, card, _) = await Card(); var p = await User(balance: 500_000);
        await using (var db = Db()) { var a = await db.Accounts.FindAsync(p.Id); a!.IsClaimBanned = true; a.ClaimBanReason = "Bùng kèo"; await db.SaveChangesAsync(); }
        Is(await S.ClaimSlotAsync(p.Id, card), 403);
    }

    [Fact, UT("ClaimSlotAsync", 'A', "Kèo mở", "Side = \"C\"", "400", "side chỉ nhận A (cùng phe chủ kèo) hoặc B (đối thủ).")]
    public async Task ClaimSlotAsync_09() { var (_, card, _) = await Card(); var p = await User(balance: 500_000); Is(await S.ClaimSlotAsync(p.Id, card, new() { Side = "C" }), 400, "side"); }

    [Fact, UT("ClaimSlotAsync", 'A', "Kèo đã bị hủy", "Nhận suất", "400", "Kèo đã bị hủy.")]
    public async Task ClaimSlotAsync_10() { var (h, card, _) = await Card(); await S.CancelAsync(h.Id, card, null); var p = await User(balance: 500_000); Is(await S.ClaimSlotAsync(p.Id, card), 400, "đã bị hủy"); }

    [Fact, UT("ClaimSlotAsync", 'A', "", "cardId không tồn tại", "404", "Không tìm thấy kèo.")]
    public async Task ClaimSlotAsync_11() { var p = await User(balance: 500_000); Is(await S.ClaimSlotAsync(p.Id, Guid.NewGuid()), 404); }

    [Fact, UT("ClaimSlotAsync", 'N', "Kèo cần 3 người", "Kéo theo 1 bạn, FriendPayMode = PAYER (trả hộ)", "200; người nhận suất giữ 100.000đ cho 2 người, bạn được mời (INVITED)", "Tham gia kèo thành công")]
    public async Task ClaimSlotAsync_12() { var (_, card, _) = await Card(slots: 3); var p = await User(balance: 500_000); var f = await User(); Is(await S.ClaimSlotAsync(p.Id, card, new() { FriendIds = new() { f.Id }, FriendPayMode = "PAYER" }), 200); }

    [Fact, UT("ClaimSlotAsync", 'A', "Người chơi chưa làm khảo sát người chơi", "Nhận suất", "403; không giữ tiền", "Vui lòng hoàn thành khảo sát người chơi (môn, trình độ, lịch rảnh) trước khi tham gia.")]
    public async Task ClaimSlotAsync_13()
    {
        var (_, card, _) = await Card(); var p = await User(balance: 500_000);
        await using (var db = Db()) { (await db.Accounts.FindAsync(p.Id))!.OnboardingCompletedAt = null; await db.SaveChangesAsync(); }
        var r = await S.ClaimSlotAsync(p.Id, card); Is(r, 403, "khảo sát"); Assert.Equal(ErrorCodes.OnboardingRequired, r.ErrorCode); Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(p.Id));
    }

    // ---------------- ApproveAsync / RejectAsync
    [Fact, UT("ApproveAsync", 'N', "Kèo cần duyệt, có 1 yêu cầu PENDING", "Host duyệt", "200; người chơi ACCEPTED, giữ 50.000đ", "Đã duyệt người chơi vào kèo.")]
    public async Task ApproveAsync_01() { var (h, card, _) = await Card(approval: true); var p = await Joined(card); Is(await S.ApproveAsync(h.Id, card, p.Id), 200, "Đã duyệt"); Assert.Equal(new[] { 450_000m, 50_000m }, await WalletOf(p.Id)); }

    [Fact, UT("ApproveAsync", 'A', "Có yêu cầu PENDING", "Người duyệt không phải host", "403", "Chỉ chủ kèo mới có quyền duyệt.")]
    public async Task ApproveAsync_02() { var (_, card, _) = await Card(approval: true); var p = await Joined(card); var x = await User(); Is(await S.ApproveAsync(x.Id, card, p.Id), 403); }

    [Fact, UT("ApproveAsync", 'A', "Không có yêu cầu của người này", "userId lạ", "404", "Không có yêu cầu tham gia đang chờ duyệt của người này.")]
    public async Task ApproveAsync_03() { var (h, card, _) = await Card(approval: true); Is(await S.ApproveAsync(h.Id, card, Guid.NewGuid()), 404); }

    [Fact, UT("ApproveAsync", 'A', "Người xin vào đã tiêu hết tiền sau khi gửi yêu cầu", "Host duyệt", "400", "Không thể duyệt vì người chơi không đủ tiền.")]
    public async Task ApproveAsync_04()
    {
        var (h, card, _) = await Card(approval: true); var p = await Joined(card);
        await using (var db = Db()) { var w = await db.Wallets.FirstAsync(x => x.UserId == p.Id); w.Balance = 0; await db.SaveChangesAsync(); }
        Is(await S.ApproveAsync(h.Id, card, p.Id), 400, "không đủ tiền");
    }

    [Fact, UT("ApproveAsync", 'A', "Kèo đã hủy", "Host duyệt", "400", "Kèo đã bị hủy.")]
    public async Task ApproveAsync_05() { var (h, card, _) = await Card(approval: true); var p = await Joined(card); await S.CancelAsync(h.Id, card, null); Is(await S.ApproveAsync(h.Id, card, p.Id), 400); }

    [Fact, UT("RejectAsync", 'N', "Có yêu cầu PENDING", "Host từ chối", "200; yêu cầu REJECTED", "Đã từ chối")]
    public async Task RejectAsync_01() { var (h, card, _) = await Card(approval: true); var p = await Joined(card); Is(await S.RejectAsync(h.Id, card, p.Id), 200); }

    [Fact, UT("RejectAsync", 'A', "Có yêu cầu PENDING", "Người từ chối không phải host", "403", "Chỉ chủ kèo mới có quyền từ chối.")]
    public async Task RejectAsync_02() { var (_, card, _) = await Card(approval: true); var p = await Joined(card); var x = await User(); Is(await S.RejectAsync(x.Id, card, p.Id), 403); }

    [Fact, UT("RejectAsync", 'A', "Không có yêu cầu của người này", "userId lạ", "404", "Không có yêu cầu tham gia đang chờ duyệt của người này.")]
    public async Task RejectAsync_03() { var (h, card, _) = await Card(approval: true); Is(await S.RejectAsync(h.Id, card, Guid.NewGuid()), 404); }

    [Fact, UT("RejectAsync", 'A', "", "cardId không tồn tại", "404", "Không tìm thấy kèo.")]
    public async Task RejectAsync_04() { var h = await User(); Is(await S.RejectAsync(h.Id, Guid.NewGuid(), Guid.NewGuid()), 404); }

    // ---------------- AcceptInvitationAsync / DeclineInvitationAsync (bạn được kéo theo)
    async Task<(Guid card, Account leader, Account friend)> Invited()
    {
        var (_, card, _) = await Card(slots: 3); var p = await User(balance: 500_000); var f = await User(balance: 500_000);
        Is(await S.ClaimSlotAsync(p.Id, card, new() { FriendIds = new() { f.Id }, FriendPayMode = "SELF" }), 200);
        return (card, p, f);
    }

    [Fact, UT("AcceptInvitationAsync", 'N', "Được bạn kéo vào kèo (tự trả)", "Xác nhận lời mời", "200; ACCEPTED, giữ 50.000đ", "Đã xác nhận tham gia kèo")]
    public async Task AcceptInvitationAsync_01() { var (card, _, f) = await Invited(); Is(await S.AcceptInvitationAsync(f.Id, card), 200); Assert.Equal(50_000, (await WalletOf(f.Id))[1]); }

    [Fact, UT("AcceptInvitationAsync", 'A', "Không có lời mời", "Xác nhận", "404", "Bạn không có lời mời đang chờ xác nhận trong kèo này.")]
    public async Task AcceptInvitationAsync_02() { var (_, card, _) = await Card(); var x = await User(); Is(await S.AcceptInvitationAsync(x.Id, card), 404); }

    [Fact, UT("AcceptInvitationAsync", 'B', "Được mời nhưng ví 0đ", "Xác nhận", "400", "Số dư không đủ ...")]
    public async Task AcceptInvitationAsync_03()
    {
        var (card, _, f) = await Invited();
        await using (var db = Db()) { var w = await db.Wallets.FirstAsync(x => x.UserId == f.Id); w.Balance = 0; await db.SaveChangesAsync(); }
        Is(await S.AcceptInvitationAsync(f.Id, card), 400);
    }

    [Fact, UT("AcceptInvitationAsync", 'A', "Kèo đã bị hủy", "Xác nhận", "400", "Kèo đã bị hủy.")]
    public async Task AcceptInvitationAsync_04() { var (card, _, f) = await Invited(); var h = (await Db().LfgCards.FindAsync(card))!.HostId; await S.CancelAsync(h, card, null); Is(await S.AcceptInvitationAsync(f.Id, card), 400); }

    [Fact, UT("DeclineInvitationAsync", 'N', "Có lời mời đang chờ", "Từ chối", "200", "Đã từ chối lời mời vào kèo.")]
    public async Task DeclineInvitationAsync_01() { var (card, _, f) = await Invited(); Is(await S.DeclineInvitationAsync(f.Id, card), 200, "Đã từ chối"); }

    [Fact, UT("DeclineInvitationAsync", 'A', "Không có lời mời", "Từ chối", "404", "Bạn không có lời mời đang chờ xác nhận trong kèo này.")]
    public async Task DeclineInvitationAsync_02() { var (_, card, _) = await Card(); var x = await User(); Is(await S.DeclineInvitationAsync(x.Id, card), 404); }

    [Fact, UT("DeclineInvitationAsync", 'A', "", "cardId không tồn tại", "404", "Không tìm thấy kèo.")]
    public async Task DeclineInvitationAsync_03() { var x = await User(); Is(await S.DeclineInvitationAsync(x.Id, Guid.NewGuid()), 404); }

    // ---------------- RemoveGroupMemberAsync / RemoveParticipantAsync
    [Fact, UT("RemoveGroupMemberAsync", 'N', "Người dẫn nhóm kéo theo 1 bạn (đang được mời)", "Người dẫn bỏ bạn khỏi nhóm", "200", "Đã bỏ")]
    public async Task RemoveGroupMemberAsync_01() { var (card, leader, f) = await Invited(); Is(await S.RemoveGroupMemberAsync(leader.Id, card, f.Id), 200); }

    [Fact, UT("RemoveGroupMemberAsync", 'A', "Bạn không do mình mời", "Người chơi khác bỏ người đó", "403", "Bạn chỉ được bỏ những người do chính bạn mời đi cùng.")]
    public async Task RemoveGroupMemberAsync_02() { var (card, _, f) = await Invited(); var x = await Joined(card); Is(await S.RemoveGroupMemberAsync(x.Id, card, f.Id), 403); }

    [Fact, UT("RemoveGroupMemberAsync", 'A', "", "cardId không tồn tại", "404", "Không tìm thấy kèo.")]
    public async Task RemoveGroupMemberAsync_03() { var x = await User(); Is(await S.RemoveGroupMemberAsync(x.Id, Guid.NewGuid(), Guid.NewGuid()), 404); }

    [Fact, UT("RemoveParticipantAsync", 'N', "Kèo chưa chốt, 1 người đã vào", "Host loại người chơi", "200; hoàn 50.000đ cho người bị loại", "Đã loại người chơi")]
    public async Task RemoveParticipantAsync_01() { var (h, card, _) = await Card(); var p = await Joined(card); Is(await S.RemoveParticipantAsync(h.Id, card, p.Id), 200); Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(p.Id)); }

    [Fact, UT("RemoveParticipantAsync", 'A', "Kèo đã chốt (trong 48 giờ)", "Host loại người chơi", "400", "Kèo đã chốt (trong 48 giờ trước giờ chơi), không thể loại người chơi.")]
    public async Task RemoveParticipantAsync_02() { var (h, card, sl) = await Card(); var p = await Joined(card); await Move(sl.Id, 30, 31); Is(await S.RemoveParticipantAsync(h.Id, card, p.Id), 400, "đã chốt"); }

    [Fact, UT("RemoveParticipantAsync", 'A', "1 người đã vào", "Người loại không phải host", "403", "Chỉ chủ kèo mới có quyền loại người chơi.")]
    public async Task RemoveParticipantAsync_03() { var (_, card, _) = await Card(); var p = await Joined(card); var x = await User(); Is(await S.RemoveParticipantAsync(x.Id, card, p.Id), 403); }

    [Fact, UT("RemoveParticipantAsync", 'A', "Người này không có trong kèo", "userId lạ", "404", "Người này không có trong kèo.")]
    public async Task RemoveParticipantAsync_04() { var (h, card, _) = await Card(); Is(await S.RemoveParticipantAsync(h.Id, card, Guid.NewGuid()), 404); }

    // ---------------- LeaveAsync
    [Fact, UT("LeaveAsync", 'N', "Kèo còn 8 ngày, người chơi đã vào", "Rời kèo", "200; hoàn 100% (50.000đ)", "Đã hủy suất")]
    public async Task LeaveAsync_01() { var (_, card, sl) = await Card(); var p = await Joined(card); await Move(sl.Id, 24 * 8, 24 * 8 + 1); Is(await S.LeaveAsync(p.Id, card, "Bận"), 200); Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(p.Id)); }

    [Fact, UT("LeaveAsync", 'N', "Kèo còn 5 ngày, người chơi đã vào (giữ 50.000đ)", "Rời kèo", "200; hoàn 80% (40.000đ), 10.000đ chuyển cho host; suất mở lại", "hoàn 40,000 Điểm (80%")]
    public async Task LeaveAsync_tier80()
    {
        var (h, card, sl) = await Card(); var p = await Joined(card); await Move(sl.Id, 24 * 5, 24 * 5 + 1);
        Is(await S.LeaveAsync(p.Id, card, "Bận"), 200, "80%");
        Assert.Equal(new[] { 490_000m, 0m }, await WalletOf(p.Id));
        Assert.Equal(860_000m, (await WalletOf(h.Id))[0]);
        await using var db = Db(); Assert.Equal(2, (await db.LfgCards.FindAsync(card))!.SlotsNeeded);
    }

    [Fact, UT("LeaveAsync", 'N', "Kèo cần duyệt, yêu cầu đang PENDING", "Rút yêu cầu", "200", "Đã hủy yêu cầu tham gia kèo.")]
    public async Task LeaveAsync_02() { var (_, card, _) = await Card(approval: true); var p = await Joined(card); Is(await S.LeaveAsync(p.Id, card), 200, "Đã hủy yêu cầu"); }

    [Fact, UT("LeaveAsync", 'N', "Kèo đã chốt (còn 30 giờ, giữa 48 giờ và 24 giờ)", "Rời kèo, reason hợp lệ", "200; không hoàn tiền; 50.000đ tạm giữ của người rời chuyển thẳng vào số dư host (đền bù), không gắn vào đơn sân; trừ 10 điểm Fair Play", "Đã hủy suất. Kèo đã chốt (trong vòng 48 giờ trước giờ chơi) nên tiền không được hoàn; 50.000đ đã chuyển cho chủ kèo để đền bù.")]
    public async Task LeaveAsync_03()
    {
        var (h, card, sl) = await Card(); var p = await Joined(card); await Move(sl.Id, 30, 31);
        Is(await S.LeaveAsync(p.Id, card, "Ốm"), 200, "đền bù");
        Assert.Equal(new[] { 450_000m, 0m }, await WalletOf(p.Id));
        Assert.Equal(new[] { 900_000m, 150_000m }, await WalletOf(h.Id));
        Assert.Equal(0m, await BookingShare(card, p.Id));
        await using var db = Db();
        Assert.Equal(90m, (await db.Accounts.FindAsync(p.Id))!.FairPlayScore);
        Assert.True(await db.Transactions.AnyAsync(t => t.ReferenceId == card && t.Status == "LFG_FORFEIT" && t.Type == TransactionType.DEPOSIT && t.Amount == 50_000));
    }

    [Fact, UT("LeaveAsync", 'B', "Kèo đã chốt, còn 10 giờ", "Rời kèo", "200; không hoàn tiền, host được đền bù 50.000đ, trừ điểm Fair Play", "Bị trừ ... điểm Fair Play vì hủy suất kèo đã chốt.")]
    public async Task LeaveAsync_04()
    {
        var (h, card, sl) = await Card(); var p = await Joined(card); await Move(sl.Id, 10, 11);
        Is(await S.LeaveAsync(p.Id, card, "Ốm"), 200, "Fair Play");
        Assert.Equal(new[] { 450_000m, 0m }, await WalletOf(p.Id)); Assert.Equal(900_000m, (await WalletOf(h.Id))[0]);
    }

    [Fact, UT("LeaveAsync", 'B', "Kèo cần 3 người, người A trả hộ bạn B (PAYER), kèo đã chốt (còn 30 giờ)", "B rời kèo", "200; 50.000đ (phần của B) trong tiền tạm giữ của A chuyển cho host, A vẫn giữ 50.000đ phần của mình", "Đã hủy suất ... 50.000đ đã chuyển cho chủ kèo để đền bù.")]
    public async Task LeaveAsync_paidFriendLocked()
    {
        var (h, card, sl) = await Card(slots: 3); var a = await User(balance: 500_000); var b = await User(balance: 500_000);
        Is(await S.ClaimSlotAsync(a.Id, card, new() { FriendIds = new() { b.Id }, FriendPayMode = "PAYER" }), 200); // B vào kèo luôn (được trả hộ)
        await Move(sl.Id, 30, 31);
        Is(await S.LeaveAsync(b.Id, card, "Bận"), 200, "đền bù");
        Assert.Equal(new[] { 400_000m, 50_000m }, await WalletOf(a.Id));
        Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(b.Id));
        Assert.Equal(new[] { 850_000m, 200_000m }, await WalletOf(h.Id));
    }

    [Fact, UT("LeaveAsync", 'A', "Host của kèo", "Rời kèo", "400", "Chủ kèo không thể rời kèo.")]
    public async Task LeaveAsync_05() { var (h, card, _) = await Card(); Is(await S.LeaveAsync(h.Id, card, "x"), 400, "Chủ kèo"); }

    [Fact, UT("LeaveAsync", 'A', "Người không tham gia kèo", "Rời kèo", "404", "Bạn không tham gia kèo này.")]
    public async Task LeaveAsync_06() { var (_, card, _) = await Card(); var x = await User(); Is(await S.LeaveAsync(x.Id, card, "x"), 404); }

    [Fact, UT("LeaveAsync", 'A', "Kèo đã chốt", "Không nhập lý do", "400", "Vui lòng nhập lý do ...")]
    public async Task LeaveAsync_07() { var (_, card, sl) = await Card(); var p = await Joined(card); await Move(sl.Id, 30, 31); Is(await S.LeaveAsync(p.Id, card, null), 400); }

    // ---------------- GetCancelReasons
    [Fact, UT("GetCancelReasons", 'N', "", "", "200 + danh sách lý do hủy kèo mẫu", "Success")]
    public void GetCancelReasons_01() { var r = S.GetCancelReasons(); Assert.Equal(200, r.StatusCode); Assert.NotEmpty(r.Data!); }

    // ---------------- GetQrTicketAsync
    [Fact, UT("GetQrTicketAsync", 'N', "Người chơi đã ACCEPTED", "cardId", "200 + vé QR của người chơi")]
    public async Task GetQrTicketAsync_01() { var (_, card, _) = await Card(); var p = await Joined(card); Is(await S.GetQrTicketAsync(p.Id, card), 200); }

    [Fact, UT("GetQrTicketAsync", 'A', "Host của kèo", "cardId", "400", "Chủ kèo dùng vé của đơn đặt sân")]
    public async Task GetQrTicketAsync_02() { var (h, card, _) = await Card(); Is(await S.GetQrTicketAsync(h.Id, card), 400, "Chủ kèo"); }

    [Fact, UT("GetQrTicketAsync", 'A', "Kèo đã bị hủy", "cardId", "400", "Kèo đã bị hủy.")]
    public async Task GetQrTicketAsync_03() { var (h, card, _) = await Card(); var p = await Joined(card); await S.CancelAsync(h.Id, card, null); Is(await S.GetQrTicketAsync(p.Id, card), 400); }

    [Fact, UT("GetQrTicketAsync", 'A', "", "cardId không tồn tại", "404", "Không tìm thấy kèo.")]
    public async Task GetQrTicketAsync_04() { var x = await User(); Is(await S.GetQrTicketAsync(x.Id, Guid.NewGuid()), 404); }
}

public class LfgSettlementServiceTests(DbFixture fx) : LfgBase(fx)
{
    [Fact, UT("ReleaseDueAsync", 'N', "Kèo đã chơi xong, 1 người ACCEPTED giữ 50.000đ (sân 150.000đ, host trả trước)", "now", "Giải ngân >= 1; 50.000đ của người chơi vẫn giữ nhưng thành phần góp tiền sân của họ; host được hoàn 50.000đ (không có tiền chuyển giữa người chơi)")]
    public async Task ReleaseDueAsync_01()
    {
        var (h, card, sl) = await Card(); var p = await Joined(card); await Move(sl.Id, -3, -2);
        Assert.True(await Svc<ILfgSettlementService>().ReleaseDueAsync(Now) >= 1);
        Assert.Equal(new[] { 450_000m, 50_000m }, await WalletOf(p.Id));
        Assert.Equal(new[] { 900_000m, 100_000m }, await WalletOf(h.Id));
        Assert.Equal(50_000m, await BookingShare(card, p.Id));
    }

    [Fact, UT("ReleaseDueAsync", 'N', "Như trên, sau đó đơn sân hết hạn khiếu nại (hết ca 25 giờ trước)", "Giải ngân kèo rồi chốt đơn sân", "Chủ sân nhận 142.500đ (150.000đ trừ 5%) từ host và người chơi; không còn tiền tạm giữ")]
    public async Task ReleaseDueAsync_03()
    {
        var (h, card, sl) = await Card(); var p = await Joined(card); await Move(sl.Id, -3, -2);
        await Svc<ILfgSettlementService>().ReleaseDueAsync(Now);
        await Move(sl.Id, -26, -25);
        Assert.True(await Svc<IBookingSettlementService>().SettleDueAsync(Now) >= 1);
        Assert.Equal(new[] { 450_000m, 0m }, await WalletOf(p.Id));
        Assert.Equal(new[] { 900_000m, 0m }, await WalletOf(h.Id));
        Guid ownerId; await using (var db = Db()) ownerId = await db.LfgCards.Where(c => c.Id == card).Select(c => c.Booking.CourtSlot.Court.Facility.OwnerId).FirstAsync();
        Assert.Equal(142_500m, (await WalletOf(ownerId))[0]);
    }

    [Fact, UT("ReleaseDueAsync + SettleDueAsync", 'N', "Kèo đủ người: sân 150.000đ, host trả trước, 2 người góp 50.000đ mỗi người; giải ngân kèo rồi chốt đơn sân", "Cả luồng tới khi chủ sân nhận tiền",
        "Phí nền tảng 7.500đ (5% của 150.000đ) tính 1 lần trên đơn; chủ sân nhận 142.500đ; doanh thu nền tảng nguồn LFG +7.500đ; đối soát ví khớp; tổng tiền bảo toàn")]
    public async Task LfgFullCycle_platformFeeOnce()
    {
        var (h, card, sl) = await Card(); var p1 = await Joined(card); var p2 = await Joined(card);
        Guid ownerId, bookingId;
        await using (var db = Db())
        {
            var info = await db.LfgCards.Where(c => c.Id == card).Select(c => new { c.BookingId, c.Booking.CourtSlot.Court.Facility.OwnerId }).FirstAsync();
            ownerId = info.OwnerId; bookingId = info.BookingId;
        }
        var admin = Svc<IAdminDashboardService>();
        var today = SEP490_SPORTNEXUS_BE.Services.Helpers.VietnamTime.Today;
        async Task<decimal> AdminLfgRevenue() => (await admin.GetRevenueStatsAsync(new() { FromDate = today, ToDate = today })).Data!
            .RevenueBySource.Where(s => s.Source == SEP490_SPORTNEXUS_BE.Services.Implementations.RevenueStats.SourceLfg).Sum(s => s.Revenue);
        decimal lfgBefore = await AdminLfgRevenue();

        await Move(sl.Id, -3, -2);
        await Svc<ILfgSettlementService>().ReleaseDueAsync(Now);
        await Move(sl.Id, -26, -25);
        Assert.True(await Svc<IBookingSettlementService>().SettleDueAsync(Now) >= 1);

        await using (var db = Db())
        {
            var b = await db.Bookings.AsNoTracking().FirstAsync(x => x.Id == bookingId);
            Assert.Equal(150_000m, b.PaidAmount); Assert.Equal(7_500m, b.PlatformFee); Assert.Equal(142_500m, b.OwnerEarning);
            Assert.Equal(b.PaidAmount, b.OwnerEarning + b.PlatformFee + b.RefundedAmount);
            // Chỉ 1 lần ghi tiền cho chủ sân trên đơn (không có phí / tiền thu riêng trên tiền góp của người chơi)
            var ownerWalletId = await db.Wallets.Where(w => w.UserId == ownerId).Select(w => w.Id).FirstAsync();
            Assert.Single(await db.Transactions.Where(t => t.WalletId == ownerWalletId && t.ReferenceId == bookingId).ToListAsync());
        }
        Assert.Equal(new[] { 950_000m, 0m }, await WalletOf(h.Id));
        Assert.Equal(new[] { 450_000m, 0m }, await WalletOf(p1.Id));
        Assert.Equal(new[] { 450_000m, 0m }, await WalletOf(p2.Id));
        Assert.Equal(new[] { 142_500m, 0m }, await WalletOf(ownerId));
        // Bảo toàn: 2.000.000đ ban đầu = 1.992.500đ còn trong ví + 7.500đ phí nền tảng
        var all = new[] { await WalletOf(h.Id), await WalletOf(p1.Id), await WalletOf(p2.Id), await WalletOf(ownerId) };
        Assert.Equal(2_000_000m, all.Sum(w => w[0] + w[1]) + 7_500m);

        var ownerStats = (await Svc<IOwnerDashboardService>().GetRevenueStatsAsync(ownerId, new() { FromDate = today, ToDate = today })).Data!;
        Assert.Equal(142_500m, ownerStats.TotalRevenue); Assert.Equal(150_000m, ownerStats.GrossRevenue); Assert.Equal(7_500m, ownerStats.PlatformFee);
        Assert.Equal(142_500m, ownerStats.RevenueBySource.Single(s => s.Source == SEP490_SPORTNEXUS_BE.Services.Implementations.RevenueStats.SourceLfg).Revenue);
        Assert.Equal(7_500m, await AdminLfgRevenue() - lfgBefore);

        var rec = Svc<IWalletReconciliationService>();
        // Số dư ban đầu của test được ghi thẳng vào ví (không có giao dịch nạp) nên lệch sổ đúng bằng số dư ban đầu; tạm giữ phải khớp tuyệt đối
        foreach (var (id, seeded) in new[] { (h.Id, 1_000_000m), (p1.Id, 500_000m), (p2.Id, 500_000m), (ownerId, 0m) })
        {
            var w = Assert.Single((await rec.ReconcileAsync(id, true)).Data!.Wallets);
            Assert.Equal(seeded, w.BalanceDifference); Assert.Equal(0m, w.FrozenDifference); Assert.Equal(0m, w.ExpectedFrozenBalance);
        }
    }

    [Fact, UT("ReleaseDueAsync", 'A', "Đã giải ngân vào đơn sân, sau đó Admin hủy kèo (giữ đơn sân, force = true vì đã qua giờ chơi)", "CancelCardAsync", "Người chơi được hoàn 50.000đ từ phần góp tiền sân; host giữ lại 50.000đ như lúc trả trước")]
    public async Task ReleaseDueAsync_04()
    {
        var (h, card, sl) = await Card(); var p = await Joined(card); await Move(sl.Id, -3, -2);
        await Svc<ILfgSettlementService>().ReleaseDueAsync(Now);
        Is(await Svc<IAdminLfgService>().CancelCardAsync((await User("Admin")).Id, card, new() { Reason = "Vi phạm", Force = true }), 200);
        Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(p.Id));
        Assert.Equal(new[] { 850_000m, 150_000m }, await WalletOf(h.Id));
        Assert.Equal(0m, await BookingShare(card, p.Id));
    }

    [Fact, UT("ReleaseDueAsync", 'B', "Kèo chưa diễn ra", "now", "Không giải ngân; tiền vẫn giữ")]
    public async Task ReleaseDueAsync_02() { var (_, card, _) = await Card(); var p = await Joined(card); await Svc<ILfgSettlementService>().ReleaseDueAsync(Now); Assert.Equal(50_000, (await WalletOf(p.Id))[1]); }
}

public partial class BookingSettlementServiceTests
{
    async Task MoveSlot(Guid slotId, double startH) { await using var db = Db(); var s = await db.CourtSlots.FindAsync(slotId); s!.StartTime = Now.AddHours(startH); s.EndTime = Now.AddHours(startH + 1); await db.SaveChangesAsync(); }

    [Fact, UT("ExpireUnfilledLfgAsync", 'N', "Kèo còn thiếu người khi đã tới mốc chốt (48 giờ trước giờ chơi), tiền sân 100.000đ", "now", "Kèo tự hủy; người tham gia hoàn 100%; host hoàn 50% (50.000đ); chủ sân nhận 50.000đ trừ phí 5% giá gốc (45.000đ); ca mở lại")]
    public async Task ExpireUnfilledLfgAsync_01()
    {
        var (o, _, c, _) = await Venue(); var h = await User(balance: 1_000_000); var sl = await Slot(c, Hour(72));
        var card = (await Svc<ILfgService>().CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SlotsNeeded = 3 })).Data!.Id;
        var p = await User(balance: 500_000); Is(await Svc<ILfgService>().ClaimSlotAsync(p.Id, card), 200);
        await MoveSlot(sl.Id, 40);
        Assert.True(await S.ExpireUnfilledLfgAsync(Now) >= 1);
        await using var db2 = Db();
        Assert.Equal(LfgCardStatus.CANCELLED, (await db2.LfgCards.FindAsync(card))!.Status);
        Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(p.Id));
        Assert.Equal(950_000m, (await WalletOf(h.Id))[0]);
        Assert.Equal(45_000m, (await WalletOf(o.Id))[0]);
        var b = await db2.Bookings.FirstAsync(x => x.CourtSlotId == sl.Id);
        Assert.Equal(BookingStatus.CANCELLED, b.Status); Assert.Equal(5_000m, b.PlatformFee);
        Assert.Equal(b.PaidAmount, b.RefundedAmount + b.OwnerEarning + b.PlatformFee);
        Assert.Equal(CourtSlotStatus.Available, (await db2.CourtSlots.FindAsync(sl.Id))!.Status);
    }

    [Fact, UT("ExpireUnfilledLfgAsync", 'B', "Kèo thiếu người nhưng chủ kèo đã chốt sớm (confirm-absorb), đã tới mốc chốt", "now", "Kèo không bị hủy, host không bị trừ tiền")]
    public async Task ExpireUnfilledLfgAsync_absorbedSkipped()
    {
        var (_, _, c, _) = await Venue(); var h = await User(balance: 1_000_000); var sl = await Slot(c, Hour(72));
        var card = (await Svc<ILfgService>().CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SlotsNeeded = 3 })).Data!.Id;
        Is(await Svc<ILfgService>().ConfirmAbsorbAsync(h.Id, card), 200);
        await MoveSlot(sl.Id, 40);
        await S.ExpireUnfilledLfgAsync(Now);
        await using var db = Db();
        Assert.Equal(LfgCardStatus.FILLED, (await db.LfgCards.FindAsync(card))!.Status);
        Assert.Equal(900_000m, (await WalletOf(h.Id))[0]);
    }

    [Fact, UT("RemindUnfilledLfgHostsAsync", 'N', "Kèo còn thiếu người, còn 50 giờ tới giờ chơi (trong 6 giờ trước mốc chốt)", "Chạy job 2 lần", "Host nhận đúng 1 thông báo nhắc")]
    public async Task RemindUnfilledLfgHostsAsync_01()
    {
        var (_, _, c, _) = await Venue(); var h = await User(balance: 1_000_000); var sl = await Slot(c, Hour(72));
        var card = (await Svc<ILfgService>().CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SlotsNeeded = 3 })).Data!.Id;
        await MoveSlot(sl.Id, 50);
        Assert.True(await S.RemindUnfilledLfgHostsAsync(Now) >= 1);
        await S.RemindUnfilledLfgHostsAsync(Now.AddMinutes(1));
        await using var db = Db();
        Assert.Equal(1, await db.NotificationLogs.CountAsync(x => x.UserId == h.Id && x.ReferenceId == card && x.Title == "Kèo sắp tới hạn chốt nhưng còn thiếu người"));
        Assert.NotNull((await db.LfgCards.FindAsync(card))!.AbsorbReminderSentAt);
    }

    [Fact, UT("RemindUnfilledLfgHostsAsync", 'B', "Kèo còn thiếu người, còn 60 giờ tới giờ chơi", "Chạy job", "Chưa nhắc (chưa tới mốc 54 giờ)")]
    public async Task RemindUnfilledLfgHostsAsync_02()
    {
        var (_, _, c, _) = await Venue(); var h = await User(balance: 1_000_000); var sl = await Slot(c, Hour(72));
        var card = (await Svc<ILfgService>().CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SlotsNeeded = 3 })).Data!.Id;
        await MoveSlot(sl.Id, 60);
        await S.RemindUnfilledLfgHostsAsync(Now);
        await using var db = Db(); Assert.Null((await db.LfgCards.FindAsync(card))!.AbsorbReminderSentAt);
    }

    [Fact, UT("ExpireUnfilledLfgAsync", 'B', "Kèo thiếu người nhưng còn > 48 giờ", "now", "Kèo vẫn mở")]
    public async Task ExpireUnfilledLfgAsync_02()
    {
        var (_, _, c, _) = await Venue(); var h = await User(balance: 1_000_000); var sl = await Slot(c, Hour(72));
        var card = (await Svc<ILfgService>().CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SlotsNeeded = 3 })).Data!.Id;
        await S.ExpireUnfilledLfgAsync(Now);
        await using var db = Db();
        Assert.Equal(LfgCardStatus.PENDING, (await db.LfgCards.FindAsync(card))!.Status);
    }
}

public class AdminLfgServiceTests(DbFixture fx) : LfgBase(fx)
{
    IAdminLfgService S => Svc<IAdminLfgService>();

    [Fact, UT("GetCardsAsync", 'N', "Có kèo của host X", "HostId = X, Status = open", "200 + kèo của X", "Success")]
    public async Task GetCardsAsync_01() { var (h, _, _) = await Card(); var r = await S.GetCardsAsync(new() { HostId = h.Id, Status = "open" }); Is(r, 200); Assert.Single(r.Data!.Items); }

    [Fact, UT("GetCardsAsync", 'A', "", "Status = \"done\"", "400", "status chỉ nhận: all, open, filled, cancelled, expired.")]
    public async Task GetCardsAsync_02() => Is(await S.GetCardsAsync(new() { Status = "done" }), 400);

    [Fact, UT("GetCardsAsync", 'A', "", "FromDate sau ToDate", "400", "Ngày bắt đầu không được lớn hơn ngày kết thúc.")]
    public async Task GetCardsAsync_03() => Is(await S.GetCardsAsync(new() { FromDate = Now, ToDate = Now.AddDays(-1) }), 400);

    [Fact, UT("GetCardsAsync", 'B', "Người chơi chưa tạo kèo", "HostId = người đó", "200 + rỗng", "Không có kèo nào phù hợp")]
    public async Task GetCardsAsync_04() { var u = await User(); Is(await S.GetCardsAsync(new() { HostId = u.Id }), 200, "Không có kèo"); }

    [Fact, UT("GetCardDetailAsync", 'N', "Kèo tồn tại", "cardId", "200 + chi tiết, người tham gia, giao dịch")]
    public async Task GetCardDetailAsync_01() { var (_, card, _) = await Card(); Is(await S.GetCardDetailAsync(card), 200); }

    [Fact, UT("GetCardDetailAsync", 'A', "", "cardId không tồn tại", "404", "Không tìm thấy kèo.")]
    public async Task GetCardDetailAsync_02() => Is(await S.GetCardDetailAsync(Guid.NewGuid()), 404);

    [Fact, UT("GetStatisticsAsync", 'N', "Có kèo trong hệ thống", "", "200 + số kèo theo trạng thái")]
    public async Task GetStatisticsAsync_01() { await Card(); Is(await S.GetStatisticsAsync(), 200); }

    [Fact, UT("CancelCardAsync", 'N', "Kèo mở, 1 người đã vào", "Reason, CancelBooking = false", "200; hoàn tiền người tham gia, giữ đơn đặt sân của host", "Đã hủy kèo, hoàn 50,000 Điểm cho 1 người tham gia. Đơn đặt sân của chủ kèo được giữ nguyên.")]
    public async Task CancelCardAsync_01() { var a = await User("Admin"); var (_, card, _) = await Card(); var p = await Joined(card); Is(await S.CancelCardAsync(a.Id, card, new() { Reason = "Vi phạm" }), 200, "giữ nguyên"); Assert.Equal(500_000, (await WalletOf(p.Id))[0]); }

    [Fact, UT("CancelCardAsync", 'N', "Kèo mở", "CancelBooking = true, hoàn 100%", "200; hủy cả kèo và đơn đặt sân", "Đã hủy kèo và đơn đặt sân.")]
    public async Task CancelCardAsync_02() { var a = await User("Admin"); var (_, card, _) = await Card(); Is(await S.CancelCardAsync(a.Id, card, new() { Reason = "Vi phạm", CancelBooking = true }), 200, "đơn đặt sân"); }

    [Fact, UT("CancelCardAsync", 'A', "Kèo mở", "Reason rỗng", "400", "Vui lòng nhập lý do hủy kèo.")]
    public async Task CancelCardAsync_03() { var a = await User("Admin"); var (_, card, _) = await Card(); Is(await S.CancelCardAsync(a.Id, card, new() { Reason = "" }), 400); }

    [Fact, UT("CancelCardAsync", 'B', "Kèo mở", "CancelBooking = true, BookingRefundPercentage = 101", "400", "Tỷ lệ hoàn tiền phải từ 0 đến 100.")]
    public async Task CancelCardAsync_04() { var a = await User("Admin"); var (_, card, _) = await Card(); Is(await S.CancelCardAsync(a.Id, card, new() { Reason = "x", CancelBooking = true, BookingRefundPercentage = 101 }), 400); }

    [Fact, UT("CancelCardAsync", 'A', "Kèo đã hủy", "Hủy lần 2", "400", "Kèo đã bị hủy trước đó.")]
    public async Task CancelCardAsync_05() { var a = await User("Admin"); var (h, card, _) = await Card(); await Lfg.CancelAsync(h.Id, card, null); Is(await S.CancelCardAsync(a.Id, card, new() { Reason = "x" }), 400); }

    [Fact, UT("CancelCardAsync", 'A', "", "cardId không tồn tại", "404", "Không tìm thấy kèo.")]
    public async Task CancelCardAsync_06() { var a = await User("Admin"); Is(await S.CancelCardAsync(a.Id, Guid.NewGuid(), new() { Reason = "x" }), 404); }
}

public class FairPlayServiceTests(DbFixture fx) : LfgBase(fx)
{
    IFairPlayService S => Svc<IFairPlayService>();

    [Fact, UT("GetMyHistoryAsync", 'N', "Người chơi có lịch sử điểm (đã bị Admin điều chỉnh)", "page 1", "200 + điểm hiện tại, lịch sử thay đổi")]
    public async Task GetMyHistoryAsync_01() { var a = await User("Admin"); var u = await User(fairPlay: 80); await Svc<IAdminFairPlayService>().AdjustAsync(a.Id, u.Id, new() { Delta = 5, Reason = "Thưởng" }); var r = await S.GetMyHistoryAsync(u.Id, 1, 20); Is(r, 200); }

    [Fact, UT("GetMyHistoryAsync", 'A', "", "userId không tồn tại", "404", "Không tìm thấy tài khoản")]
    public async Task GetMyHistoryAsync_02() => Is(await S.GetMyHistoryAsync(Guid.NewGuid(), 1, 20), 404);

    [Fact, UT("GetPendingRatingsAsync", 'B', "Người chơi chưa chơi trận nào", "userId", "200 + rỗng", "Không có trận nào đang chờ bạn đánh giá")]
    public async Task GetPendingRatingsAsync_01() { var u = await User(); Is(await S.GetPendingRatingsAsync(u.Id), 200, "Không có trận nào"); }

    [Fact, UT("GetPendingRatingsAsync", 'N', "Hai người cùng check-in một trận vừa kết thúc", "userId host", "200 + 1 trận chờ đánh giá (kèm FacilityId)")]
    public async Task GetPendingRatingsAsync_02()
    {
        var (o, _, c, _) = await Venue(); var h = await User(balance: 500_000); var fr = await User(balance: 500_000); var sl = await Slot(c, Min(20));
        var bs = Svc<IBookingService>();
        Is(await bs.CreateBookingAsync(h.Id, new() { CourtSlotId = sl.Id, IsSplitPayment = true, ParticipantIds = new() { fr.Id } }), 201);
        Guid b; await using (var db = Db()) b = await db.Bookings.Where(x => x.CourtSlotId == sl.Id).Select(x => x.Id).FirstAsync();
        await bs.JoinBookingAsync(fr.Id, b); Is(await bs.OwnerManualCheckInAsync(o.Id, b, new()), 200);
        await Move(sl.Id, -2, -1);
        var r = await S.GetPendingRatingsAsync(h.Id); Is(r, 200); Assert.NotEmpty(r.Data!);
    }

    [Fact, UT("ProcessDueAsync", 'N', "Có trận đã hết hạn đánh giá", "now", "Số trận được tổng kết điểm >= 0, không lỗi")]
    public async Task ProcessDueAsync_01() => Assert.True(await S.ProcessDueAsync(Now) >= 0);
}

public class AdminFairPlayServiceTests(DbFixture fx) : TestBase(fx)
{
    IAdminFairPlayService S => Svc<IAdminFairPlayService>();

    [Fact, UT("GetUsersAsync", 'N', "Có người chơi điểm 40", "maxScore = 50, keyword = email", "200 + người chơi đó")]
    public async Task GetUsersAsync_01() { var u = await User(fairPlay: 40); var r = await S.GetUsersAsync(u.Email, 50, null, null, 1, 20); Is(r, 200); Assert.Single(r.Data!.Items); }

    [Fact, UT("GetUsersAsync", 'N', "Có người bị cấm nhận suất", "claimBlocked = true", "200")]
    public async Task GetUsersAsync_02() => Is(await S.GetUsersAsync(null, null, true, "score_asc", 1, 20), 200);

    [Fact, UT("GetUserDetailAsync", 'N', "Người chơi tồn tại", "userId", "200 + điểm, lịch sử, đánh giá nhận được")]
    public async Task GetUserDetailAsync_01() { var u = await User(); Is(await S.GetUserDetailAsync(u.Id), 200); }

    [Fact, UT("GetUserDetailAsync", 'A', "", "userId không tồn tại", "404", "Không tìm thấy tài khoản")]
    public async Task GetUserDetailAsync_02() => Is(await S.GetUserDetailAsync(Guid.NewGuid()), 404);

    [Fact, UT("GetRatingsAsync", 'N', "", "maxStars = 2, hidden = false", "200 + danh sách đánh giá thấp")]
    public async Task GetRatingsAsync_01() => Is(await S.GetRatingsAsync(null, 2, false, 1, 20), 200);

    [Fact, UT("AdjustAsync", 'N', "Người chơi điểm 80", "Delta = +10, Reason", "200; điểm 90, ghi lịch sử", "Đã điều chỉnh điểm")]
    public async Task AdjustAsync_01() { var a = await User("Admin"); var u = await User(fairPlay: 80); var r = await S.AdjustAsync(a.Id, u.Id, new() { Delta = 10, Reason = "Thưởng" }); Is(r, 200); Assert.Equal(90, r.Data!.FairPlayScore); }

    [Fact, UT("AdjustAsync", 'B', "Người chơi điểm 100 (tối đa)", "Delta = +5", "400", "Điểm đã ở mức tối đa, không thể điều chỉnh thêm")]
    public async Task AdjustAsync_02() { var a = await User("Admin"); var u = await User(fairPlay: 100); Is(await S.AdjustAsync(a.Id, u.Id, new() { Delta = 5, Reason = "x" }), 400, "tối đa"); }

    [Fact, UT("AdjustAsync", 'B', "", "Delta = 0", "400", "Số điểm điều chỉnh phải khác 0")]
    public async Task AdjustAsync_03() { var a = await User("Admin"); var u = await User(); Is(await S.AdjustAsync(a.Id, u.Id, new() { Delta = 0, Reason = "x" }), 400, "khác 0"); }

    [Fact, UT("AdjustAsync", 'B', "", "Delta = 101", "400", "Mỗi lần chỉ điều chỉnh tối đa 100 điểm")]
    public async Task AdjustAsync_04() { var a = await User("Admin"); var u = await User(); Is(await S.AdjustAsync(a.Id, u.Id, new() { Delta = 101, Reason = "x" }), 400, "tối đa 100"); }

    [Fact, UT("AdjustAsync", 'A', "", "Reason rỗng", "400", "Vui lòng nhập lý do điều chỉnh")]
    public async Task AdjustAsync_05() { var a = await User("Admin"); var u = await User(); Is(await S.AdjustAsync(a.Id, u.Id, new() { Delta = -5 }), 400, "lý do"); }

    [Fact, UT("AdjustAsync", 'A', "Tài khoản Admin", "Delta = -5", "400", "Không áp dụng điểm Fair Play cho Quản trị viên")]
    public async Task AdjustAsync_06() { var a = await User("Admin"); var b = await User("Admin"); Is(await S.AdjustAsync(a.Id, b.Id, new() { Delta = -5, Reason = "x" }), 400, "Quản trị viên"); }

    [Fact, UT("AdjustAsync", 'A', "", "userId không tồn tại", "404", "Không tìm thấy tài khoản")]
    public async Task AdjustAsync_07() { var a = await User("Admin"); Is(await S.AdjustAsync(a.Id, Guid.NewGuid(), new() { Delta = 5, Reason = "x" }), 404); }

    [Fact, UT("SetClaimBanAsync", 'N', "Người chơi chưa bị cấm", "ban = true, Days = 7, Reason", "200; cấm nhận suất 7 ngày", "Đã cấm")]
    public async Task SetClaimBanAsync_01() { var a = await User("Admin"); var u = await User(); Is(await S.SetClaimBanAsync(a.Id, u.Id, true, new() { Reason = "Bùng kèo", Days = 7 }), 200); }

    [Fact, UT("SetClaimBanAsync", 'N', "Người chơi đang bị cấm", "ban = false", "200; gỡ cấm", "Đã gỡ")]
    public async Task SetClaimBanAsync_02() { var a = await User("Admin"); var u = await User(); await S.SetClaimBanAsync(a.Id, u.Id, true, new() { Reason = "x" }); Is(await S.SetClaimBanAsync(a.Id, u.Id, false, null), 200); }

    [Fact, UT("SetClaimBanAsync", 'A', "Người chơi chưa bị cấm", "ban = false", "400", "Tài khoản không bị cấm nhận suất")]
    public async Task SetClaimBanAsync_03() { var a = await User("Admin"); var u = await User(); Is(await S.SetClaimBanAsync(a.Id, u.Id, false, null), 400, "không bị cấm"); }

    [Fact, UT("SetClaimBanAsync", 'B', "", "ban = true, Days = 366", "400", "Số ngày cấm từ 1 đến 365 (bỏ trống = vô thời hạn)")]
    public async Task SetClaimBanAsync_04() { var a = await User("Admin"); var u = await User(); Is(await S.SetClaimBanAsync(a.Id, u.Id, true, new() { Reason = "x", Days = 366 }), 400, "365"); }

    [Fact, UT("SetClaimBanAsync", 'A', "", "ban = true, Reason rỗng", "400", "Vui lòng nhập lý do cấm")]
    public async Task SetClaimBanAsync_05() { var a = await User("Admin"); var u = await User(); Is(await S.SetClaimBanAsync(a.Id, u.Id, true, new() { Reason = "" }), 400); }

    [Fact, UT("SetClaimBanAsync", 'A', "", "userId không tồn tại", "404", "Không tìm thấy tài khoản")]
    public async Task SetClaimBanAsync_06() { var a = await User("Admin"); Is(await S.SetClaimBanAsync(a.Id, Guid.NewGuid(), true, new() { Reason = "x" }), 404); }

    [Fact, UT("SetRatingHiddenAsync", 'A', "", "ratingId không tồn tại", "404", "Không tìm thấy đánh giá")]
    public async Task SetRatingHiddenAsync_01() { var a = await User("Admin"); Is(await S.SetRatingHiddenAsync(a.Id, Guid.NewGuid(), true, "x"), 404); }

    async Task<Guid> Rating()
    {
        var r = await User(); var e = await User();
        return (await Add(new SEP490_SPORTNEXUS_BE.Repositories.Entities.Socials.FairPlayRating { Id = Guid.NewGuid(), ReviewerId = r.Id, RevieweeId = e.Id, ContextId = Guid.NewGuid(), Score = 1, Comment = "Chửi bậy" })).Id;
    }

    [Fact, UT("SetRatingHiddenAsync", 'N', "Có đánh giá đang hiển thị", "hidden = true, reason", "200; đánh giá bị ẩn", "Đã ẩn đánh giá")]
    public async Task SetRatingHiddenAsync_02() { var a = await User("Admin"); var id = await Rating(); Is(await S.SetRatingHiddenAsync(a.Id, id, true, "Ngôn từ không phù hợp"), 200); }

    [Fact, UT("SetRatingHiddenAsync", 'A', "Có đánh giá đang hiển thị", "hidden = true, reason rỗng", "400", "Vui lòng nhập lý do ẩn đánh giá")]
    public async Task SetRatingHiddenAsync_03() { var a = await User("Admin"); var id = await Rating(); Is(await S.SetRatingHiddenAsync(a.Id, id, true, ""), 400); }

    [Fact, UT("SetRatingHiddenAsync", 'A', "Đánh giá đang hiển thị", "hidden = false", "400", "Đánh giá đang hiển thị")]
    public async Task SetRatingHiddenAsync_04() { var a = await User("Admin"); var id = await Rating(); Is(await S.SetRatingHiddenAsync(a.Id, id, false, null), 400, "đang hiển thị"); }

    [Fact, UT("GetStatisticsAsync", 'N', "", "", "200 + phân bố điểm, số người bị chặn")]
    public async Task GetStatisticsAsync_01() => Is(await S.GetStatisticsAsync(), 200);

    [Fact, UT("GetSettingsAsync", 'N', "", "", "200 + điểm tối thiểu nhận suất (mặc định 30)")]
    public async Task GetSettingsAsync_01() { var r = await S.GetSettingsAsync(); Is(r, 200); Assert.Equal(30, r.Data!.MinClaimScore); }

    [Fact, UT("UpdateSettingsAsync", 'N', "", "MinClaimScore = 40", "200; điểm tối thiểu 40", "Đã cập nhật")]
    public async Task UpdateSettingsAsync_01() { var a = await User("Admin"); Is(await S.UpdateSettingsAsync(a.Id, new() { MinClaimScore = 40 }), 200); await S.UpdateSettingsAsync(a.Id, new() { MinClaimScore = 30 }); }

    [Fact, UT("UpdateSettingsAsync", 'B', "", "MinClaimScore = 101", "400", "Điểm tối thiểu phải từ 0 đến 100 (0 = không chặn)")]
    public async Task UpdateSettingsAsync_02() { var a = await User("Admin"); Is(await S.UpdateSettingsAsync(a.Id, new() { MinClaimScore = 101 }), 400); }
}

public class LfgRecommendTests(DbFixture fx) : LfgBase(fx)
{
    ILfgService S => Lfg;

    /// <summary>Người chơi đã khảo sát môn sport, trình độ level, rảnh cả ngày của thứ day (giờ VN)</summary>
    async Task<Account> Surveyed(Guid sport, int day, string level = "BEGINNER")
    {
        var u = await User(balance: 500_000);
        await using var db = Db();
        db.Add(new SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities.UserSportProfile { Id = Guid.NewGuid(), UserId = u.Id, SportCategoryId = sport, SkillLevel = level });
        db.Add(new SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities.UserAvailability { Id = Guid.NewGuid(), UserId = u.Id, DayOfWeek = day, StartTime = new TimeOnly(0, 0), EndTime = TimeOnly.MaxValue });
        await db.SaveChangesAsync();
        return u;
    }

    async Task<(Guid sport, int day)> CardSport(Guid card)
    {
        await using var db = Db();
        var x = await db.LfgCards.Where(c => c.Id == card).Select(c => new { c.Booking.CourtSlot.Court.CategoryId, c.Booking.CourtSlot.StartTime }).FirstAsync();
        return (x.CategoryId, (int)SEP490_SPORTNEXUS_BE.Services.Helpers.VietnamTime.ToVietnam(x.StartTime).DayOfWeek);
    }

    [Fact, UT("GetRecommendedAsync", 'N', "Kèo đang mở môn S; người chơi khảo sát môn S, rảnh đúng thứ của kèo", "userId", "200 + kèo đó, có lý do khung giờ", "Success")]
    public async Task GetRecommendedAsync_01()
    {
        var (_, card, _) = await Card(); var (sport, day) = await CardSport(card); var u = await Surveyed(sport, day);
        var r = await S.GetRecommendedAsync(u.Id); Is(r, 200);
        var hit = Assert.Single(r.Data!, x => x.Card.Id == card); Assert.Contains(hit.Reasons, x => x.Contains("khung giờ"));
    }

    [Fact, UT("GetRecommendedAsync", 'B', "Người chơi chỉ khảo sát môn khác", "userId", "200 + không có kèo môn S")]
    public async Task GetRecommendedAsync_02()
    {
        var (_, card, _) = await Card(); var (_, day) = await CardSport(card); var u = await Surveyed((await Sport()).Id, day);
        var r = await S.GetRecommendedAsync(u.Id); Is(r, 200); Assert.DoesNotContain(r.Data!, x => x.Card.Id == card);
    }

    [Fact, UT("CreateAsync", 'N', "Có người chơi đã khảo sát cùng môn, cùng trình độ, rảnh đúng thứ của ca", "Tạo kèo trình độ BEGINNER", "201; người phù hợp nhận thông báo \"Có kèo phù hợp với bạn\"")]
    public async Task CreateAsync_notifiesMatches()
    {
        var (_, _, c, _) = await Venue(); var h = await User(balance: 1_000_000); var sl = await Slot(c, Hour(72), price: 150_000);
        int day = (int)SEP490_SPORTNEXUS_BE.Services.Helpers.VietnamTime.ToVietnam(sl.StartTime).DayOfWeek;
        Guid sport; await using (var db = Db()) sport = (await db.Courts.FindAsync(c.Id))!.CategoryId;
        var u = await Surveyed(sport, day);
        Is(await S.CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SlotsNeeded = 2, SkillLevelTag = "beginner" }), 201);
        await using var db2 = Db(); Assert.True(await db2.NotificationLogs.AnyAsync(n => n.UserId == u.Id && n.Title == "Có kèo phù hợp với bạn"));
    }

    [Fact, UT("GetRecommendedAsync", 'B', "Kèo của host Elo 1000; người chơi khảo sát đúng môn, rảnh đúng thứ nhưng Elo 1301 (chênh 301)", "userId", "200 + không có kèo đó (không nhận được vì lệch Elo quá ±300)")]
    public async Task GetRecommendedAsync_eloGap()
    {
        var (_, card, _) = await Card(); var (sport, day) = await CardSport(card); var u = await Surveyed(sport, day);
        await SetElo(u.Id, sport, 1301);
        var r = await S.GetRecommendedAsync(u.Id); Is(r, 200); Assert.DoesNotContain(r.Data!, x => x.Card.Id == card);
        await SetElo(u.Id, sport, 1300);
        r = await S.GetRecommendedAsync(u.Id); Assert.Contains(r.Data!, x => x.Card.Id == card);
    }

    [Fact, UT("CreateAsync", 'B', "Người chơi khảo sát cùng môn, rảnh đúng thứ của ca nhưng Elo 1400 (host 1000)", "Tạo kèo", "201; người đó không nhận thông báo \"Có kèo phù hợp với bạn\"")]
    public async Task CreateAsync_notifySkipsEloGap()
    {
        var (_, _, c, _) = await Venue(); var h = await User(balance: 1_000_000); var sl = await Slot(c, Hour(72), price: 150_000);
        int day = (int)SEP490_SPORTNEXUS_BE.Services.Helpers.VietnamTime.ToVietnam(sl.StartTime).DayOfWeek;
        Guid sport; await using (var db = Db()) sport = (await db.Courts.FindAsync(c.Id))!.CategoryId;
        var u = await Surveyed(sport, day); await SetElo(u.Id, sport, 1400);
        Is(await S.CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SlotsNeeded = 2 }), 201);
        await using var db2 = Db(); Assert.False(await db2.NotificationLogs.AnyAsync(n => n.UserId == u.Id && n.Title == "Có kèo phù hợp với bạn"));
    }

    [Fact, UT("CreateAsync", 'A', "", "SkillLevelTag = \"Trung bình khá\"", "400", "Trình độ kèo chỉ nhận: BEGINNER, INTERMEDIATE, ADVANCED, PROFESSIONAL.")]
    public async Task CreateAsync_badSkillTag()
    {
        var (_, _, c, _) = await Venue(); var h = await User(balance: 1_000_000); var sl = await Slot(c, Hour(72), price: 150_000);
        Is(await S.CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SlotsNeeded = 2, SkillLevelTag = "Trung bình khá" }), 400, "Trình độ kèo");
    }
}

/// <summary>Lỗi validation tự động của API trả cùng dạng ApiResponse (không cần DB)</summary>
public class ValidationErrorResponseTests
{
    [Fact, UT("ValidationErrorResponse.Build", 'A', "", "ModelState lỗi SlotsNeeded", "400; message = lỗi đầu tiên, errors giữ theo field")]
    public void ValidationErrorResponse_01()
    {
        var ms = new Microsoft.AspNetCore.Mvc.ModelBinding.ModelStateDictionary(); ms.AddModelError("SlotsNeeded", "Số người cần tìm phải từ 0 đến 30.");
        var body = (SEP490_SPORTNEXUS_BE.API.ValidationErrorResponse.Body)SEP490_SPORTNEXUS_BE.API.ValidationErrorResponse.Build(ms);
        Assert.Equal(400, body.StatusCode); Assert.Equal("Số người cần tìm phải từ 0 đến 30.", body.Message); Assert.Null(body.Data);
        Assert.Equal(new[] { "Số người cần tìm phải từ 0 đến 30." }, body.Errors["SlotsNeeded"]);
    }
}
