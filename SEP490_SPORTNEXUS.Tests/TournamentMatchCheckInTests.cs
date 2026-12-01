using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.MasterData;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Điểm danh giải theo từng trận (mỗi trận 1 mã QR), nhân sự điểm danh (CHECKIN) và chặn chủ sân quét vé giải của người khác</summary>
public class TournamentMatchCheckInTests(DbFixture fx) : TeamBase(fx)
{
    ICheckInService CheckIn => Svc<ICheckInService>();

    async Task<string> MatchQr(Guid userId, Guid tour) =>
        Assert.Single(Assert.Single((await CheckIn.GetMyTicketsAsync(userId)).Data!, t => t.TicketType == "TOURNAMENT" && t.RefId == tour).Matches).QrCode!;

    async Task<Account> CheckInStaff(Guid organizer, Guid tour)
    {
        var staff = await User();
        Is(await Tours.AddStaffAsync(organizer, tour, new() { FullName = "Điểm danh", Phone = "0912345678", Role = "CHECKIN", AccountId = staff.Id }), 201);
        return staff;
    }

    [Fact, UT("GetMyTicketsAsync", 'N', "Trận chung kết của U đã xếp ca sau 15 phút", "Lấy my-tickets", "Vé giải có 1 trận, mã TM- riêng, ACTIVE")]
    public async Task MyTickets_matchHasOwnQr()
    {
        var (_, _, _, tour, match, p1, p2) = await ScheduledBracket();
        var ticket = Assert.Single((await CheckIn.GetMyTicketsAsync(p1.Id)).Data!, t => t.TicketType == "TOURNAMENT" && t.RefId == tour);
        var m = Assert.Single(ticket.Matches);
        Assert.Equal(match, m.MatchId); Assert.Equal("ACTIVE", m.Status); Assert.Equal(p2.FullName, m.OpponentName);
        Assert.StartsWith(QrTokens.TournamentMatchPrefix + "-", m.QrCode);
        Assert.NotEqual(m.QrCode, await MatchQr(p2.Id, tour));
    }

    [Fact, UT("CheckInParticipantAsync", 'N', "Trận đã xếp ca sau 15 phút; tài khoản S là nhân sự điểm danh", "S quét mã TM- của trận trên vé U, rồi quét lại",
        "200 lần đầu (log ghi trận), 400 lần 2", "Người tham gia này đã được điểm danh cho trận này trước đó.")]
    public async Task Staff_scansMatchQr_oncePerMatch()
    {
        var (o, _, _, tour, match, p1, _) = await ScheduledBracket();
        var staff = await CheckInStaff(o.Id, tour);
        var qr = await MatchQr(p1.Id, tour);
        Is(await Tours.CheckInParticipantAsync(staff.Id, tour, new() { QrCode = qr }), 200, "Điểm danh thành công");
        Is(await Tours.CheckInParticipantAsync(staff.Id, tour, new() { QrCode = qr }), 400, "cho trận này");
        await using var db = Db();
        Assert.True(await db.CheckInLogs.AnyAsync(l => l.TournamentParticipant!.UserId == p1.Id && l.BracketMatchId == match && l.ScannedById == staff.Id));
        var m = Assert.Single(Assert.Single((await CheckIn.GetMyTicketsAsync(p1.Id)).Data!, t => t.RefId == tour).Matches);
        Assert.Equal("CHECKED_IN", m.Status);
    }

    [Fact, UT("CheckInParticipantAsync", 'A', "Trận đã xếp ca", "Mã TM- bị sửa chữ ký", "400", "Mã QR không hợp lệ hoặc đã hết hạn, vui lòng mở lại vé trên ứng dụng.")]
    public async Task MatchQr_tampered_rejected()
    {
        var (o, _, _, tour, _, p1, _) = await ScheduledBracket();
        var qr = await MatchQr(p1.Id, tour);
        Is(await Tours.CheckInParticipantAsync(o.Id, tour, new() { QrCode = qr[..^2] + (qr[^1] == 'A' ? "BB" : "AA") }), 400, "hết hạn");
    }

    [Fact, UT("CheckInParticipantAsync", 'A', "Trận đã xếp ca; tài khoản R là trọng tài của giải", "R điểm danh U", "403",
        "Chỉ Ban tổ chức, Quản trị viên hoặc nhân sự điểm danh của giải mới được điểm danh.")]
    public async Task Referee_cannotCheckIn()
    {
        var (o, _, _, tour, _, p1, _) = await ScheduledBracket();
        var referee = await User();
        Is(await Tours.AddStaffAsync(o.Id, tour, new() { FullName = "Trọng tài", Phone = "0912345678", Role = "REFEREE", AccountId = referee.Id }), 201);
        Is(await Tours.CheckInParticipantAsync(referee.Id, tour, new() { ParticipantId = await Pid(tour, p1.Id) }), 403, "nhân sự điểm danh");
    }

    [Fact, UT("CheckInParticipantAsync", 'A', "U đã đăng ký, giải chưa sinh sơ đồ", "BTC điểm danh bằng participantId", "400",
        "Đấu thủ / đội chưa có trận nào được xếp lịch để điểm danh.")]
    public async Task NoScheduledMatch_rejected()
    {
        var (o, _, _, tour) = await Tour(); var u = await User();
        Is(await Tours.RegisterTournamentAsync(u.Id, tour, null), 200);
        Is(await Tours.CheckInParticipantAsync(o.Id, tour, new() { ParticipantId = await Pid(tour, u.Id) }), 400, "chưa có trận nào");
    }

    [Fact, UT("AddStaffAsync", 'A', "", "Nhân sự CHECKIN không có tài khoản", "400",
        "Nhân sự điểm danh cần có tài khoản SportNexus (accountId hoặc usernameOrEmail) để quét mã QR.")]
    public async Task CheckInStaff_needsAccount()
    {
        var (o, _, _, tour) = await Tour();
        Is(await Tours.AddStaffAsync(o.Id, tour, new() { FullName = "Điểm danh", Phone = "0912345678", Role = "CHECKIN" }), 400, "cần có tài khoản");
    }

    [Fact, UT("AddStaffAsync", 'B', "Giải không có lịch sân, cơ sở có 1 sân con cùng môn", "Thêm 3 nhân sự CHECKIN", "2 người đầu 201, người thứ 3 400",
        "Tối đa 2 nhân sự điểm danh (số sân × 2).")]
    public async Task CheckInStaff_limitCourtsTimesTwo()
    {
        var (o, f, s, tour) = await Tour();
        await Court(f, s);
        await CheckInStaff(o.Id, tour);
        await CheckInStaff(o.Id, tour);
        Is(await Tours.AddStaffAsync(o.Id, tour, new() { FullName = "Điểm danh", Phone = "0912345678", Role = "CHECKIN", AccountId = (await User()).Id }), 400, "Tối đa 2");
    }

    [Fact, UT("CreateTournamentAsync", 'A', "Cơ sở có 1 sân con cùng môn, giải không có lịch sân", "Form có 3 nhân sự CHECKIN", "400", "Tối đa 2 nhân sự điểm danh (số sân × 2).")]
    public async Task CreateForm_checkInStaffOverLimit()
    {
        var o = await Owner(balance: 1_000_000); var f = await Facility(o); var s = await TeamSport(); await Court(f, s);
        var staffs = new List<AddTournamentStaffRequest>();
        for (int i = 0; i < 3; i++) staffs.Add(new() { Role = "CHECKIN", AccountId = (await User()).Id, Phone = "0912345678" });
        Is(await Tours.CreateTournamentAsync(o.Id, new()
        {
            FacilityId = f.Id, CategoryId = s.Id, Name = Uniq("Giải "), StartDate = Now.AddDays(7),
            CategoryType = TournamentCategoryType.SINGLES, MaxParticipants = 4, Staffs = staffs
        }), 400, "Tối đa 2");
    }

    [Fact, UT("CreateTournamentAsync", 'N', "Cơ sở có 1 sân con cùng môn", "Form có 1 trọng tài và 2 nhân sự CHECKIN", "201; lưu 3 nhân sự, nhân sự có tài khoản nhận thông báo")]
    public async Task CreateForm_savesStaff()
    {
        var o = await Owner(balance: 1_000_000); var f = await Facility(o); var s = await TeamSport(); await Court(f, s);
        var a = await User(); var b = await User();
        var r = await Tours.CreateTournamentAsync(o.Id, new()
        {
            FacilityId = f.Id, CategoryId = s.Id, Name = Uniq("Giải "), StartDate = Now.AddDays(7),
            CategoryType = TournamentCategoryType.SINGLES, MaxParticipants = 4,
            Staffs = new()
            {
                new() { FullName = "Trọng tài", Phone = "0912345678", Role = "REFEREE" },
                new() { Role = "CHECKIN", AccountId = a.Id, Phone = "0912345678" },
                new() { Role = "CHECKIN", AccountId = b.Id, Phone = "0912345678" }
            }
        });
        Is(r, 201);
        var tour = TournamentIdOf(r);
        await using var db = Db();
        Assert.Equal(2, await db.TournamentStaffs.CountAsync(x => x.TournamentId == tour && x.Role == "CHECKIN" && !x.IsDeleted));
        Assert.Equal(3, await db.TournamentStaffs.CountAsync(x => x.TournamentId == tour && !x.IsDeleted));
        Assert.True(await db.NotificationLogs.AnyAsync(n => n.UserId == a.Id && n.ReferenceId == tour));
    }

    [Fact, UT("ScanQrCodeAsync", 'A', "Giải tại cơ sở của chủ sân nhưng Ban tổ chức là người khác", "Chủ sân quét mã TM- của VĐV", "400",
        "Bạn không thể check-in cho người dùng này vì người này tham gia giải đấu và Ban tổ chức là người có thẩm quyền check-in.")]
    public async Task OwnerScan_otherOrganizer_rejected()
    {
        var (o, f, _, tour, _, p1, _) = await ScheduledBracket();
        var qr = await MatchQr(p1.Id, tour);
        var organizer = await User();
        await using (var db = Db()) { (await db.Tournaments.FindAsync(tour))!.OrganizerId = organizer.Id; await db.SaveChangesAsync(); }
        Is(await CheckIn.ScanQrCodeAsync(o.Id, f.Id, qr), 400, "Ban tổ chức là người có thẩm quyền");
        var preview = await CheckIn.PreviewQrCodeAsync(o.Id, f.Id, qr);
        Is(preview, 200, "Ban tổ chức là người có thẩm quyền");
    }

    [Fact, UT("ScanQrCodeAsync", 'N', "Chủ sân tự tổ chức giải, trận đã xếp ca sau 15 phút", "Chủ sân quét mã TM- của VĐV", "200; log ghi trận", "Check-in Giải đấu thành công!")]
    public async Task OwnerScan_ownTournament_ok()
    {
        var (o, f, _, tour, match, p1, _) = await ScheduledBracket();
        Is(await CheckIn.ScanQrCodeAsync(o.Id, f.Id, await MatchQr(p1.Id, tour)), 200, "Check-in Giải đấu thành công");
        await using var db = Db();
        Assert.True(await db.CheckInLogs.AnyAsync(l => l.TournamentParticipant!.UserId == p1.Id && l.BracketMatchId == match));
    }

    [Fact, UT("ProcessDueAsync", 'N', "Trận bắt đầu 20 phút trước; chỉ đấu thủ 1 đã điểm danh trận này", "Chạy job", "Trận xử thắng cho đấu thủ 1 (WALKOVER)")]
    public async Task NoShow_usesMatchCheckIn()
    {
        var (o, _, _, tour, match, p1, _) = await ScheduledBracket(startMinutes: -20);
        Is(await Tours.CheckInParticipantAsync(o.Id, tour, new() { QrCode = await MatchQr(p1.Id, tour) }), 200);
        await Tours.ProcessDueAsync(DateTimeOffset.UtcNow);
        await using var db = Db();
        var m = await db.BracketMatches.AsNoTracking().FirstAsync(x => x.Id == match);
        Assert.Equal("FINISHED", m.Status); Assert.Equal(MatchResultTypes.Walkover, m.ResultType);
        Assert.Equal(await Pid(tour, p1.Id), m.WinnerId);
    }

    /// <summary>Thêm 1 trận vòng bảng của 2 đấu thủ trận matchOf, xếp ca bắt đầu sau startMinutes phút</summary>
    async Task<Guid> SecondMatch(Facility f, SportCategory s, Guid tour, Guid matchOf, double startMinutes)
    {
        var sl = await Slot(await Court(f, s), DateTimeOffset.UtcNow.AddMinutes(startMinutes), status: CourtSlotStatus.Reserved);
        await using var db = Db();
        var first = await db.BracketMatches.AsNoTracking().FirstAsync(x => x.Id == matchOf);
        var m = new BracketMatch
        {
            Id = Guid.NewGuid(), TournamentId = tour, MatchIndex = 1001, Stage = BracketStages.Group, GroupName = "A", RoundName = "Vòng bảng",
            Status = "SCHEDULED", Participant1Id = first.Participant1Id, Participant2Id = first.Participant2Id, CourtSlotId = sl.Id
        };
        db.BracketMatches.Add(m);
        await db.SaveChangesAsync();
        return m.Id;
    }

    static object? Prop(object? o, string name) => o!.GetType().GetProperty(name)!.GetValue(o);

    [Fact, UT("CheckInParticipantAsync", 'N', "U có 2 trận đã xếp ca (sau 15 và 30 phút), đã điểm danh trận đầu, trận đầu chưa có kết quả", "BTC điểm danh lại bằng participantId",
        "200; điểm danh trận thứ 2 (trận chưa điểm danh sớm nhất)", "Điểm danh thành công cho '...'.")]
    public async Task Manual_picksNextUncheckedMatch()
    {
        var (o, f, s, tour, first, p1, _) = await ScheduledBracket();
        var second = await SecondMatch(f, s, tour, first, 30);
        var pid = await Pid(tour, p1.Id);
        Is(await Tours.CheckInParticipantAsync(o.Id, tour, new() { ParticipantId = pid }), 200);
        Is(await Tours.CheckInParticipantAsync(o.Id, tour, new() { ParticipantId = pid }), 200);
        await using var db = Db();
        Assert.True(await db.CheckInLogs.AnyAsync(l => l.TournamentParticipantId == pid && l.BracketMatchId == first));
        Assert.True(await db.CheckInLogs.AnyAsync(l => l.TournamentParticipantId == pid && l.BracketMatchId == second));
    }

    [Fact, UT("GetQrTicketAsync + GetMyRegistrationsAsync", 'N', "U có 2 trận đã xếp ca", "Lấy vé trước / sau khi điểm danh trận đầu, rồi sau khi trận đầu có kết quả",
        "Vé có 2 mã trận; isCheckedIn false → true (đã điểm danh trận hiện tại) → false (trận hiện tại chuyển sang trận sau)")]
    public async Task QrTicket_matchesAndCurrentFlag()
    {
        var (o, f, s, tour, first, p1, _) = await ScheduledBracket();
        await SecondMatch(f, s, tour, first, 30);
        static TournamentQrTicketResponse Ticket(ApiResponse<object?> r) => (TournamentQrTicketResponse)r.Data!;
        var before = Ticket(await Tours.GetQrTicketAsync(p1.Id, tour));
        Assert.Equal(2, before.Matches.Count); Assert.False(before.IsCheckedIn);
        Assert.All(before.Matches, m => Assert.StartsWith(QrTokens.TournamentMatchPrefix + "-", m.QrCode));
        Is(await Tours.CheckInParticipantAsync(o.Id, tour, new() { QrCode = before.Matches[0].QrCode }), 200);
        var after = Ticket(await Tours.GetQrTicketAsync(p1.Id, tour));
        Assert.True(after.IsCheckedIn); Assert.True(after.Matches[0].IsCheckedIn); Assert.False(after.Matches[1].IsCheckedIn);
        await using (var db = Db()) { (await db.BracketMatches.FindAsync(first))!.Status = "FINISHED"; await db.SaveChangesAsync(); }
        Assert.False(Ticket(await Tours.GetQrTicketAsync(p1.Id, tour)).IsCheckedIn);
        var reg = Assert.Single((List<MyTournamentRegistrationResponse>)(await Tours.GetMyRegistrationsAsync(p1.Id)).Data!, x => x.TournamentId == tour);
        Assert.Equal(2, reg.Matches.Count);
    }

    [Fact, UT("GetMyMatchesAsync", 'N', "Trận chung kết của U đã xếp ca sau 15 phút", "Lấy lịch thi đấu của tôi trước / sau khi điểm danh", "Trận có mã TM- riêng; isCheckedIn = true sau khi điểm danh")]
    public async Task MyMatches_hasQr()
    {
        var (o, _, _, tour, match, p1, _) = await ScheduledBracket();
        var m = Assert.Single((List<MyMatchResponse>)(await Tours.GetMyMatchesAsync(p1.Id, null, null)).Data!, x => x.MatchId == match);
        Assert.StartsWith(QrTokens.TournamentMatchPrefix + "-", m.QrCode); Assert.False(m.IsCheckedIn);
        Is(await Tours.CheckInParticipantAsync(o.Id, tour, new() { QrCode = m.QrCode }), 200);
        Assert.True(Assert.Single((List<MyMatchResponse>)(await Tours.GetMyMatchesAsync(p1.Id, null, null)).Data!, x => x.MatchId == match).IsCheckedIn);
    }

    [Fact, UT("GetMatchDetailAsync + GetMyStaffMatchesAsync + GetTournamentParticipantsAsync", 'N', "Trận đã xếp ca; chỉ đấu thủ 1 đã điểm danh trận",
        "BTC / nhân sự điểm danh xem trận và danh sách người tham gia", "participant1CheckedIn = true, participant2CheckedIn = false; danh sách: chỉ đấu thủ 1 isCheckedIn = true")]
    public async Task Presence_perMatch()
    {
        var (o, _, _, tour, match, p1, p2) = await ScheduledBracket();
        var staff = await CheckInStaff(o.Id, tour);
        Is(await Tours.CheckInParticipantAsync(staff.Id, tour, new() { QrCode = await MatchQr(p1.Id, tour) }), 200);
        var d = (MatchDetailResponse)(await Tours.GetMatchDetailAsync(match, o.Id)).Data!;
        Assert.True(d.Participant1CheckedIn); Assert.False(d.Participant2CheckedIn);
        var sm = Assert.Single((List<StaffMatchResponse>)(await Tours.GetMyStaffMatchesAsync(staff.Id)).Data!, x => x.MatchId == match);
        Assert.Equal("CHECKIN", sm.StaffRole); Assert.True(sm.Participant1CheckedIn); Assert.False(sm.Participant2CheckedIn);
        var ps = (List<TournamentParticipantResponse>)(await Tours.GetTournamentParticipantsAsync(tour, o.Id)).Data!;
        Assert.True(ps.Single(x => x.UserId == p1.Id).IsCheckedIn); Assert.False(ps.Single(x => x.UserId == p2.Id).IsCheckedIn);
    }

    [Fact, UT("PreviewCheckInParticipantAsync", 'N', "Trận đã xếp ca; S là nhân sự điểm danh", "S kiểm tra mã TM- trước và sau khi điểm danh; người lạ kiểm tra",
        "200 canCheckIn = true kèm họ tên, trận (không ghi log); sau khi điểm danh: 200 canCheckIn = false + lý do; người lạ 403", "Vé hợp lệ, bấm Điểm danh để xác nhận.")]
    public async Task Preview_doesNotWrite()
    {
        var (o, _, _, tour, match, p1, _) = await ScheduledBracket();
        var staff = await CheckInStaff(o.Id, tour);
        var qr = await MatchQr(p1.Id, tour);
        var r = await Tours.PreviewCheckInParticipantAsync(staff.Id, tour, new() { QrCode = qr });
        Is(r, 200, "Vé hợp lệ");
        Assert.Equal((object?)true, Prop(r.Data, "canCheckIn")); Assert.Equal((object?)match, Prop(r.Data, "matchId")); Assert.Equal((object?)p1.FullName, Prop(r.Data, "fullName"));
        await using (var db = Db()) Assert.False(await db.CheckInLogs.AnyAsync(l => l.BracketMatchId == match));
        Is(await Tours.CheckInParticipantAsync(staff.Id, tour, new() { QrCode = qr }), 200);
        var again = await Tours.PreviewCheckInParticipantAsync(staff.Id, tour, new() { QrCode = qr });
        Is(again, 200, "cho trận này"); Assert.Equal((object?)false, Prop(again.Data, "canCheckIn"));
        Is(await Tours.PreviewCheckInParticipantAsync((await User()).Id, tour, new() { QrCode = qr }), 403);
    }

    [Fact, UT("ProcessDueAsync", 'N', "Trận đã xếp ca bắt đầu sau 30 phút, chưa nhắc", "Chạy job 2 lần", "Người thi đấu 2 bên nhận đúng 1 thông báo nhắc mở mã QR của trận")]
    public async Task Reminder_oncePerMatch()
    {
        var (_, _, _, _, match, p1, p2) = await ScheduledBracket(startMinutes: 30);
        await Tours.ProcessDueAsync(DateTimeOffset.UtcNow);
        await Tours.ProcessDueAsync(DateTimeOffset.UtcNow);
        await using var db = Db();
        Assert.Equal(1, await db.NotificationLogs.CountAsync(n => n.UserId == p1.Id && n.Title == "Trận đấu sắp bắt đầu"));
        Assert.Equal(1, await db.NotificationLogs.CountAsync(n => n.UserId == p2.Id && n.Title == "Trận đấu sắp bắt đầu"));
        Assert.NotNull((await db.BracketMatches.AsNoTracking().FirstAsync(x => x.Id == match)).CheckInRemindedAt);
    }

    [Fact, UT("ProcessDueAsync", 'B', "Trận bắt đầu 20 phút trước; đấu thủ 1 điểm danh trận, đấu thủ 2 chỉ có lượt điểm danh cả giải kiểu cũ", "Chạy job",
        "Không tự xử thua (Ban tổ chức tự xử lý)")]
    public async Task NoShow_legacyCheckIn_notWalkover()
    {
        var (o, f, _, tour, match, p1, p2) = await ScheduledBracket(startMinutes: -20);
        Is(await Tours.CheckInParticipantAsync(o.Id, tour, new() { QrCode = await MatchQr(p1.Id, tour) }), 200);
        var p2Pid = await Pid(tour, p2.Id);
        await using (var db = Db())
        {
            db.CheckInLogs.Add(new CheckInLog { Id = Guid.NewGuid(), FacilityId = f.Id, TournamentParticipantId = p2Pid, CheckedInAt = DateTimeOffset.UtcNow.AddDays(-1) });
            await db.SaveChangesAsync();
        }
        await Tours.ProcessDueAsync(DateTimeOffset.UtcNow);
        await using var db2 = Db();
        Assert.Equal("SCHEDULED", (await db2.BracketMatches.AsNoTracking().FirstAsync(x => x.Id == match)).Status);
    }

    [Fact, UT("GetMyHistoryAsync", 'N', "U đã được điểm danh trận chung kết", "Lấy lịch sử check-in loại TOURNAMENT", "1 dòng có matchId, tên vòng, giờ và sân của trận")]
    public async Task History_hasMatchInfo()
    {
        var (o, _, _, tour, match, p1, _) = await ScheduledBracket();
        Is(await Tours.CheckInParticipantAsync(o.Id, tour, new() { QrCode = await MatchQr(p1.Id, tour) }), 200);
        var item = Assert.Single((await CheckIn.GetMyHistoryAsync(p1.Id, "TOURNAMENT", 1, 20)).Data!.Items);
        Assert.Equal(match, item.MatchId); Assert.False(string.IsNullOrEmpty(item.RoundName)); Assert.NotNull(item.StartTime); Assert.NotNull(item.CourtName);
    }

    [Fact, UT("AddStaffAsync", 'N', "", "Thêm nhân sự OTHER có tài khoản", "201; thông báo không hứa quyền nhập tỉ số")]
    public async Task OtherStaff_noticeHasNoScoring()
    {
        var (o, _, _, tour) = await Tour(); var u = await User();
        Is(await Tours.AddStaffAsync(o.Id, tour, new() { FullName = "Hậu cần", Phone = "0912345678", Role = "OTHER", AccountId = u.Id }), 201);
        await using var db = Db();
        var n = await db.NotificationLogs.FirstAsync(x => x.UserId == u.Id && x.ReferenceId == tour);
        Assert.DoesNotContain("nhập tỉ số", n.Body);
    }
}
