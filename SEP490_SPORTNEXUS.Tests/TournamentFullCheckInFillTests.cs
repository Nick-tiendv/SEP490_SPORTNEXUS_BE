using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Giải đủ người (isFull), trọng tài điểm danh (vé có isCheckedIn), lấp người demo cho giải</summary>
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

    [Fact, UT("CheckInParticipantAsync", 'N', "Người chơi đã đăng ký giải; 1 tài khoản là trọng tài của giải", "Trọng tài điểm danh người chơi",
        "200; vé QR của người chơi có isCheckedIn = true; người chơi nhận thông báo", "Điểm danh thành công")]
    public async Task Referee_canCheckIn_ticketShowsCheckedIn()
    {
        var (o, _, _, tour) = await Tour(); var player = await User(); var referee = await User();
        Is(await S.RegisterTournamentAsync(player.Id, tour, null), 200);
        Is(await S.AddStaffAsync(o.Id, tour, new() { FullName = "Trọng tài", Phone = "0912345678", Role = "REFEREE", AccountId = referee.Id }), 201);

        Is(await S.CheckInParticipantAsync(referee.Id, tour, new CheckInTournamentRequest { ParticipantId = await Pid(tour, player.Id) }), 200, "Điểm danh thành công");
        var ticket = (TournamentQrTicketResponse)(await S.GetQrTicketAsync(player.Id, tour)).Data!;
        Assert.True(ticket.IsCheckedIn);
        await using var db = Db();
        Assert.True(await db.NotificationLogs.AnyAsync(n => n.UserId == player.Id && n.Title == "Đã điểm danh giải đấu"));
    }

    [Fact, UT("CheckInParticipantAsync", 'A', "Người chơi đã đăng ký giải", "Người không phải BTC / trọng tài điểm danh", "403",
        "Chỉ Ban tổ chức, Quản trị viên hoặc trọng tài của giải mới được điểm danh.")]
    public async Task Stranger_cannotCheckIn()
    {
        var (_, _, _, tour) = await Tour(); var player = await User();
        Is(await S.RegisterTournamentAsync(player.Id, tour, null), 200);
        Is(await S.CheckInParticipantAsync((await User()).Id, tour, new CheckInTournamentRequest { ParticipantId = await Pid(tour, player.Id) }), 403, "trọng tài");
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
}
