using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.MasterData;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.Implementations;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System.Net;
using System.Text;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Trợ lý AI: lọc sân / kèo / giải, lịch sử gửi Gemini, lỗi Gemini, giới hạn gửi, prompt</summary>
public class AiAssistantSearchTests(DbFixture fx) : LfgBase(fx)
{
    IAiAssistantService S => Svc<IAiAssistantService>();

    static string Json(string intent, string? sport = null, string? location = null, string? date = null, string? timeFrom = null,
        string? timeTo = null, decimal? maxPrice = null, int? slotsNeeded = null, string reply = "Mình tìm giúp bạn") =>
        System.Text.Json.JsonSerializer.Serialize(new { intent, sport, location, date, timeFrom, timeTo, maxPrice, slotsNeeded, reply });

    async Task<AiChatResponse> Chat(Account u, string geminiJson, string message = "tìm sân", Guid? session = null, double? lat = null, double? lng = null)
    {
        Fakes.Gemini.Reply = () => geminiJson;
        try
        {
            var r = await S.ChatAsync(u.Id, session, new() { Message = message, Lat = lat, Lng = lng });
            Is(r, 200);
            return r.Data!;
        }
        finally { Fakes.Gemini.Reply = null; }
    }

    async Task<(Facility f, Court c)> Place(Account owner, SportCategory sp, bool approved = true, bool locked = false, bool suspended = false)
    {
        var f = await Facility(owner, approved, locked);
        if (suspended) { await using var db = Db(); (await db.Facilities.FindAsync(f.Id))!.IsSuspended = true; await db.SaveChangesAsync(); }
        return (f, await Court(f, sp));
    }

    static List<Guid> SlotIds(AiChatResponse r) => r.Reply.Facilities.SelectMany(f => f.Slots).Select(s => s.CourtSlotId).ToList();

    [Fact, UT("ChatAsync", 'N', "Cùng môn: cơ sở bình thường, cơ sở bị khóa, cơ sở tạm ngưng (khiếu nại quá 48 giờ), cơ sở chưa duyệt, mỗi nơi 1 ca trống",
        "SEARCH_COURT môn đó", "200; chỉ gợi ý cơ sở bình thường")]
    public async Task ChatAsync_court_onlyBookableFacilities()
    {
        var o = await Owner(); var sp = await Sport();
        var ok = await Place(o, sp); var locked = await Place(o, sp, locked: true); var suspended = await Place(o, sp, suspended: true); var pending = await Place(o, sp, approved: false);
        foreach (var p in new[] { ok, locked, suspended, pending }) await Slot(p.c, Hour(30));
        var r = await Chat(await User(), Json("SEARCH_COURT", sp.Name));
        Assert.Equal(new[] { ok.f.Id }, r.Reply.Facilities.Select(f => f.FacilityId).ToArray());
    }

    [Fact, UT("ChatAsync", 'N', "Ca 08:00 và 19:00 (giờ VN) cùng ngày", "SEARCH_COURT ngày đó, khung 18:00-21:00", "200; chỉ gợi ý ca 19:00")]
    public async Task ChatAsync_court_timeRange()
    {
        var sp = await Sport(); var (_, c) = await Place(await Owner(), sp); var day = VietnamTime.Today.AddDays(3);
        var morning = await Slot(c, VietnamTime.ToUtc(day, TimeSpan.FromHours(8))); var evening = await Slot(c, VietnamTime.ToUtc(day, TimeSpan.FromHours(19)));
        var r = await Chat(await User(), Json("SEARCH_COURT", sp.Name, date: day.ToString("yyyy-MM-dd"), timeFrom: "18:00", timeTo: "21:00"));
        Assert.Equal(new[] { evening.Id }, SlotIds(r).ToArray());
        Assert.DoesNotContain(morning.Id, SlotIds(r));
    }

    [Fact, UT("ChatAsync", 'N', "Ca 23:00, 00:30 hôm sau và 05:00 hôm sau", "SEARCH_COURT khung 22:00-01:00 (qua nửa đêm)", "200; gợi ý ca 23:00 và 00:30, không có ca 05:00")]
    public async Task ChatAsync_court_overMidnight()
    {
        var sp = await Sport(); var (_, c) = await Place(await Owner(), sp); var day = VietnamTime.Today.AddDays(2);
        var late = await Slot(c, VietnamTime.ToUtc(day, TimeSpan.FromHours(23)), minutes: 30);
        var night = await Slot(c, VietnamTime.ToUtc(day.AddDays(1), TimeSpan.FromMinutes(30)), minutes: 30);
        var dawn = await Slot(c, VietnamTime.ToUtc(day.AddDays(1), TimeSpan.FromHours(5)));
        var ids = SlotIds(await Chat(await User(), Json("SEARCH_COURT", sp.Name, timeFrom: "22:00", timeTo: "01:00")));
        Assert.Contains(late.Id, ids); Assert.Contains(night.Id, ids); Assert.DoesNotContain(dawn.Id, ids);
    }

    [Fact, UT("ChatAsync", 'N', "2 cơ sở cùng môn, cùng phường", "SEARCH_COURT location = tên 1 cơ sở; location = tên phường; location không khớp",
        "200; tên cơ sở: chỉ cơ sở đó; tên phường: cả 2; không khớp: rỗng + gợi ý đổi khu vực")]
    public async Task ChatAsync_court_location()
    {
        var o = await Owner(); var sp = await Sport(); var a = await Place(o, sp); var b = await Place(o, sp);
        await Slot(a.c, Hour(30)); await Slot(b.c, Hour(30));
        var u = await User();
        Assert.Equal(new[] { a.f.Id }, (await Chat(u, Json("SEARCH_COURT", sp.Name, location: a.f.Name))).Reply.Facilities.Select(f => f.FacilityId).ToArray());
        string ward; await using (var db = Db()) ward = await db.Set<Ward>().Where(w => w.Code == a.f.WardCode).Select(w => w.Name).FirstAsync();
        var byWard = (await Chat(u, Json("SEARCH_COURT", sp.Name, location: ward))).Reply.Facilities.Select(f => f.FacilityId).ToList();
        Assert.Contains(a.f.Id, byWard); Assert.Contains(b.f.Id, byWard);
        var none = await Chat(u, Json("SEARCH_COURT", sp.Name, location: "Khu vực không tồn tại " + Uniq()));
        Assert.Empty(none.Reply.Facilities); Assert.Contains("khu vực", none.Reply.Message);
    }

    [Fact, UT("ChatAsync", 'N', "Ca 120 phút giá 180.000 (90.000/giờ) và ca 60 phút giá 120.000 (120.000/giờ)", "SEARCH_COURT maxPrice = 100.000 (mỗi giờ)",
        "200; chỉ gợi ý ca 120 phút, câu trả lời ghi \"từ 90.000 Điểm/giờ\"")]
    public async Task ChatAsync_court_maxPricePerHour()
    {
        var o = await Owner(); var sp = await Sport(); var a = await Place(o, sp); var b = await Place(o, sp);
        var cheap = await Slot(a.c, Hour(30), minutes: 120, price: 180_000); await Slot(b.c, Hour(30), minutes: 60, price: 120_000);
        var r = await Chat(await User(), Json("SEARCH_COURT", sp.Name, maxPrice: 100_000));
        Assert.Equal(new[] { cheap.Id }, SlotIds(r).ToArray());
        Assert.Equal(90_000m, r.Reply.Facilities.Single().MinPricePerHour);
        Assert.Contains("90.000 Điểm/giờ", r.Reply.Message);
    }

    [Fact, UT("ChatAsync", 'A', "Có sân trống", "\"tìm sân lúc 25h\" (Gemini hiểu SEARCH_COURT)", "200; báo khung giờ không hợp lệ, không gợi ý sân")]
    public async Task ChatAsync_invalidClock()
    {
        var sp = await Sport(); var (_, c) = await Place(await Owner(), sp); await Slot(c, Hour(30));
        var r = await Chat(await User(), Json("SEARCH_COURT", sp.Name), "tìm sân lúc 25h");
        Assert.Contains("không hợp lệ", r.Reply.Message); Assert.Empty(r.Reply.Facilities);
    }

    [Fact, UT("ChatAsync", 'A', "Môn không có trên hệ thống", "SEARCH_COURT sport = môn lạ", "200; báo chưa có sân / kèo cho môn đó, không gợi ý sân")]
    public async Task ChatAsync_unsupportedSport()
    {
        var r = await Chat(await User(), Json("SEARCH_COURT", "Môn lạ " + Uniq()));
        Assert.Contains("chưa có sân / kèo cho môn", r.Reply.Message); Assert.Empty(r.Reply.Facilities);
    }

    [Fact, UT("ChatAsync", 'N', "1 sân có 7 ca trước mốc chốt kèo và 1 ca sau mốc chốt", "CREATE_LFG môn đó, cần thêm 3 người",
        "200; chỉ gợi ý ca sau mốc chốt (trước đây 6 ca sớm nhất bị lọc hết nên báo không có ca)")]
    public async Task ChatAsync_createLfg_onlyAfterLock()
    {
        var sp = await Sport(); var (_, c) = await Place(await Owner(), sp);
        var lockMinutes = LfgRules.LockBefore.TotalMinutes;
        var early = new List<Guid>();
        for (int i = 0; i < 7; i++) early.Add((await Slot(c, Min(lockMinutes * (i + 1) / 10 + i + 5), minutes: 1)).Id);
        var late = await Slot(c, Min(lockMinutes + 24 * 60));
        var r = await Chat(await User(), Json("CREATE_LFG", sp.Name, slotsNeeded: 3), "tạo kèo cần thêm 3 người");
        var ids = SlotIds(r);
        Assert.Contains(late.Id, ids); Assert.DoesNotContain(ids, early.Contains);
        Assert.Equal(3, r.Reply.Intent!.SlotsNeeded);
    }

    [Fact, UT("ChatAsync", 'N', "Có kèo còn suất 3 ngày tới", "SEARCH_LFG môn của kèo; rồi thêm location không khớp", "200; gợi ý đúng kèo; location không khớp: rỗng")]
    public async Task ChatAsync_searchLfg()
    {
        var (_, card, slot) = await Card();
        string sport; await using (var db = Db()) sport = await db.CourtSlots.Where(s => s.Id == slot.Id).Select(s => s.Court.Category.Name).FirstAsync();
        var u = await User();
        var r = await Chat(u, Json("SEARCH_LFG", sport), "tìm kèo");
        Assert.Contains(r.Reply.LfgCards, k => k.LfgCardId == card);
        Assert.Empty((await Chat(u, Json("SEARCH_LFG", sport, location: "Nơi không có " + Uniq()), "tìm kèo")).Reply.LfgCards);
    }

    [Fact, UT("ChatAsync", 'N', "Câu 1 tìm sân có kết quả", "Câu 2 hỏi tiếp trong cùng phiên",
        "Lịch sử gửi Gemini: câu hỏi người dùng + điều kiện đã hiểu (JSON) của trợ lý, không có tên sân / địa chỉ (chống prompt injection gián tiếp)")]
    public async Task ChatAsync_historySentToGemini()
    {
        var sp = await Sport(); var (f, c) = await Place(await Owner(), sp); await Slot(c, Hour(30));
        var u = await User();
        var first = await Chat(u, Json("SEARCH_COURT", sp.Name, timeFrom: "18:00", timeTo: "21:00", reply: "Mình tìm sân tối nay"), "tìm sân tối nay");
        await Chat(u, Json("OTHER", reply: "ok"), "còn tối mai thì sao", first.SessionId);
        var h = Fakes.Gemini.LastHistory;
        Assert.Equal(3, h.Count);
        Assert.Equal(("user", "tìm sân tối nay"), h[0]);
        Assert.Equal("model", h[1].Role);
        Assert.Contains("\"intent\":\"SEARCH_COURT\"", h[1].Text); Assert.Contains("\"timeFrom\":\"18:00\"", h[1].Text);
        Assert.DoesNotContain(f.Name, h[1].Text);
        Assert.Equal(("user", "còn tối mai thì sao"), h[2]);
    }

    [Fact, UT("ChatAsync", 'A', "Gemini quá thời gian chờ (TaskCanceledException) / lỗi kết nối (HttpRequestException)", "Message hợp lệ", "502", "Trợ lý AI tạm thời không phản hồi, vui lòng thử lại sau")]
    public async Task ChatAsync_geminiTimeoutOrNetwork()
    {
        foreach (var ex in new Exception[] { new TaskCanceledException("timeout"), new HttpRequestException("network") })
        {
            Fakes.Gemini.Error = ex;
            try { Is(await S.ChatAsync((await User()).Id, null, new() { Message = "hi" }), 502, "không phản hồi"); }
            finally { Fakes.Gemini.Error = null; }
        }
    }

    [Fact, UT("ChatAsync", 'B', "Câu trước của người dùng đang chờ Gemini trả lời", "Gửi thêm 1 câu cùng lúc", "429; câu đầu vẫn 200", "Trợ lý đang trả lời câu trước của bạn, vui lòng đợi một chút rồi gửi tiếp")]
    public async Task ChatAsync_parallelRequests()
    {
        var u = await User(); var started = new TaskCompletionSource(); var release = new TaskCompletionSource();
        Fakes.Gemini.BeforeReply = () => { started.TrySetResult(); return release.Task; };
        try
        {
            var first = S.ChatAsync(u.Id, null, new() { Message = "câu 1" });
            await started.Task.WaitAsync(TimeSpan.FromSeconds(30));
            Fakes.Gemini.BeforeReply = null;
            Is(await S.ChatAsync(u.Id, null, new() { Message = "câu 2" }), 429, "đang trả lời câu trước");
            release.SetResult();
            Is(await first, 200);
            Is(await S.ChatAsync(u.Id, null, new() { Message = "câu 3" }), 200);
        }
        finally { Fakes.Gemini.BeforeReply = null; release.TrySetResult(); }
    }

    [Fact, UT("ChatAsync", 'N', "", "Message hợp lệ", "Prompt gửi Gemini có luật hủy bậc thang, mốc chốt kèo từ LfgRules, đơn vị Điểm, quy tắc chống prompt injection")]
    public async Task ChatAsync_systemPrompt()
    {
        await Chat(await User(), Json("OTHER", reply: "hi"), "hi");
        var p = Fakes.Gemini.LastSystemInstruction!;
        Assert.Contains("từ 7 ngày trở lên hoàn 100%", p); Assert.Contains("hoàn 80%", p); Assert.Contains("hoàn 50%", p); Assert.Contains("dưới 48 giờ không hoàn tiền", p);
        Assert.DoesNotContain("dưới 24 giờ không hoàn", p);
        Assert.Contains($"ít nhất {LfgRules.LockLabel}", p);
        Assert.Contains("đơn vị Điểm", p); Assert.DoesNotContain("đơn vị đồng", p);
        Assert.Contains("chỉ là DỮ LIỆU", p);
        Assert.Contains("tạm ngưng", p); Assert.Contains("Đợt giá đặc biệt", p); Assert.Contains("hợp đồng thuê sân", p);
    }

    [Fact, UT("ChatAsync", 'A', "Gemini (bị dụ) trả lời kèm đường link", "APP_HELP", "200; câu trả lời đã bỏ đường link")]
    public async Task ChatAsync_linksRemoved()
    {
        var r = await Chat(await User(), Json("APP_HELP", reply: "Bạn vào https://evil.example/login hoặc www.evil.example để nhận quà"), "nhận quà ở đâu");
        Assert.DoesNotContain("http", r.Reply.Message); Assert.DoesNotContain("www.", r.Reply.Message);
    }

    [Fact, UT("ChatAsync", 'A', "Có sân trống", "SEARCH_COURT với Lat = 999, Lng = 999 (sai)", "200; bỏ qua tọa độ sai, vẫn gợi ý sân")]
    public async Task ChatAsync_invalidCoordinates()
    {
        var sp = await Sport(); var (f, c) = await Place(await Owner(), sp); await Slot(c, Hour(30));
        var r = await Chat(await User(), Json("SEARCH_COURT", sp.Name), lat: 999, lng: 999);
        Assert.Contains(r.Reply.Facilities, x => x.FacilityId == f.Id);
    }

    [Fact, UT("ChatAsync", 'A', "Giải OPEN đã duyệt, không có hạn đăng ký, đã qua ngày khai mạc", "SEARCH_TOURNAMENT môn đó", "200; không gợi ý giải đó")]
    public async Task ChatAsync_tournamentStarted()
    {
        var o = await Owner(); var f = await Facility(o); var sp = await Sport(); var name = Uniq("Giải ");
        var id = await CreateApproved(new() { FacilityId = f.Id, CategoryId = sp.Id, Name = name, StartDate = Now.AddDays(7),
            CategoryType = TournamentCategoryType.SINGLES, MaxParticipants = 4 }, o.Id);
        await using (var db = Db())
        {
            var t = await db.Tournaments.FindAsync(id); t!.RegistrationDeadline = null; t.StartDate = Now.AddHours(-1); t.Status = TournamentStatus.OPEN;
            await db.SaveChangesAsync();
        }
        var r = await Chat(await User(), Json("SEARCH_TOURNAMENT", sp.Name), "có giải nào không");
        Assert.DoesNotContain(r.Reply.Tournaments, t => t.TournamentId == id);
    }

    [Fact, UT("ChatAsync", 'A', "", "\"tìm sân hôm qua\" (Gemini trả date = hôm qua)", "200; báo ngày đã qua, không gợi ý sân")]
    public async Task ChatAsync_pastDate()
    {
        var sp = await Sport(); var (_, c) = await Place(await Owner(), sp); await Slot(c, Hour(30));
        var r = await Chat(await User(), Json("SEARCH_COURT", sp.Name, date: VietnamTime.Today.AddDays(-1).ToString("yyyy-MM-dd")), "tìm sân hôm qua");
        Assert.Contains("đã qua", r.Reply.Message); Assert.Empty(r.Reply.Facilities);
    }

    [Theory, UT("ChatAsync", 'B', "Có sân trống", "Câu có \"24h\" đứng riêng / khoảng qua nửa đêm \"21h-1h\" / khoảng trùng \"19h-19h\"",
        "\"24h\", \"21h-1h\": vẫn tìm sân; \"19h-19h\": báo khung giờ không hợp lệ")]
    [InlineData("sân nào mở 24h", true)]
    [InlineData("tìm sân 21h-1h", true)]
    [InlineData("tìm sân 19h-19h", false)]
    public async Task ChatAsync_clockEdges(string message, bool valid)
    {
        var sp = await Sport(); var (_, c) = await Place(await Owner(), sp); await Slot(c, Hour(30));
        var r = await Chat(await User(), Json("SEARCH_COURT", sp.Name), message);
        Assert.Equal(valid, !r.Reply.Message.Contains("không hợp lệ"));
        Assert.Equal(valid, r.Reply.Facilities.Count > 0);
    }

    [Fact, UT("ChatAsync", 'A', "Có kèo còn suất, cơ sở của kèo bị tạm ngưng (khiếu nại quá 48 giờ)", "SEARCH_LFG môn của kèo", "200; không gợi ý kèo đó")]
    public async Task ChatAsync_searchLfg_hidesSuspendedFacility()
    {
        var (_, card, slot) = await Card();
        string sport;
        await using (var db = Db())
        {
            sport = await db.CourtSlots.Where(s => s.Id == slot.Id).Select(s => s.Court.Category.Name).FirstAsync();
            var facilityId = await db.CourtSlots.Where(s => s.Id == slot.Id).Select(s => s.Court.FacilityId).FirstAsync();
            (await db.Facilities.FindAsync(facilityId))!.IsSuspended = true; await db.SaveChangesAsync();
        }
        var r = await Chat(await User(), Json("SEARCH_LFG", sport), "tìm kèo");
        Assert.DoesNotContain(r.Reply.LfgCards, k => k.LfgCardId == card);
    }

    [Fact, UT("GetMessagesAsync", 'N', "AI gợi ý 2 ca, sau đó 1 ca bị người khác đặt", "Tải lại tin nhắn của phiên",
        "200; ca đã bị đặt isAvailable = false, ca còn trống isAvailable = true (câu trả lời mới luôn true)")]
    public async Task GetMessagesAsync_slotAvailability()
    {
        var sp = await Sport(); var (_, c) = await Place(await Owner(), sp); var a = await Slot(c, Hour(30)); var b = await Slot(c, Hour(33));
        var u = await User();
        var r = await Chat(u, Json("SEARCH_COURT", sp.Name));
        Assert.All(r.Reply.Facilities.SelectMany(f => f.Slots), s => Assert.True(s.IsAvailable));
        Is(await Svc<IBookingService>().CreateBookingAsync((await User(balance: 500_000)).Id, new CreateBookingRequest { CourtSlotId = a.Id }), 201);
        var slots = (await S.GetMessagesAsync(u.Id, r.SessionId)).Data!.Single(m => m.Sender == "BOT").Facilities.SelectMany(f => f.Slots).ToList();
        Assert.False(slots.Single(s => s.CourtSlotId == a.Id).IsAvailable);
        Assert.True(slots.Single(s => s.CourtSlotId == b.Id).IsAvailable);
    }

    [Fact, UT("ConfirmBookingAsync", 'A', "AI gợi ý ca S, người khác đã đặt ca S trước", "Xác nhận đặt ca S", "400", "đã có người đặt hoặc đang bảo trì")]
    public async Task ConfirmBookingAsync_slotTaken()
    {
        var sp = await Sport(); var (_, c) = await Place(await Owner(), sp); var sl = await Slot(c, Hour(30));
        var u = await User(balance: 500_000);
        var r = await Chat(u, Json("SEARCH_COURT", sp.Name));
        Assert.Contains(sl.Id, SlotIds(r));
        Is(await Svc<IBookingService>().CreateBookingAsync((await User(balance: 500_000)).Id, new CreateBookingRequest { CourtSlotId = sl.Id }), 201);
        Is(await S.ConfirmBookingAsync(u.Id, r.Reply.Id, new() { CourtSlotId = sl.Id }), 400, "đã có người đặt");
        Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(u.Id));
    }

    // ================= Các lỗi / cải thiện đã sửa =================

    async Task SetAddress(Facility f, string address) { await using var db = Db(); (await db.Facilities.FindAsync(f.Id))!.StreetAddress = address; await db.SaveChangesAsync(); }

    [Fact, UT("ChatAsync", 'A', "Cơ sở A ở \"Quận 1\", cơ sở B ở \"Quận 10\"", "SEARCH_COURT location = \"Quận 1\"", "200; chỉ gợi ý A (trước đây \"q1\" khớp nhầm cả \"q10\")")]
    public async Task ChatAsync_location_numberBoundary()
    {
        var o = await Owner(); var sp = await Sport(); var a = await Place(o, sp); var b = await Place(o, sp);
        var tag = Uniq("Đường ");
        await SetAddress(a.f, $"5 {tag} Quận 1"); await SetAddress(b.f, $"5 {tag} Quận 10");
        await Slot(a.c, Hour(30)); await Slot(b.c, Hour(30));
        var ids = (await Chat(await User(), Json("SEARCH_COURT", sp.Name, location: $"{tag} Quận 1"))).Reply.Facilities.Select(f => f.FacilityId).ToList();
        Assert.Equal(new[] { a.f.Id }, ids.ToArray());
    }

    [Fact, UT("ChatAsync", 'A', "Có kèo ở Hà Nội, người dùng đang ở TP.HCM (GPS)", "SEARCH_LFG location = phường của kèo",
        "200; vẫn gợi ý kèo (trước đây bán kính 30 km quanh GPS lọc mất)")]
    public async Task ChatAsync_searchLfg_locationIgnoresRadius()
    {
        var (_, card, slot) = await Card();
        string sport, ward;
        await using (var db = Db())
        {
            sport = await db.CourtSlots.Where(s => s.Id == slot.Id).Select(s => s.Court.Category.Name).FirstAsync();
            ward = await db.CourtSlots.Where(s => s.Id == slot.Id).Select(s => s.Court.Facility.Ward.Name).FirstAsync();
        }
        var r = await Chat(await User(), Json("SEARCH_LFG", sport, location: ward), "tìm kèo", lat: 10.77, lng: 106.70);
        Assert.Contains(r.Reply.LfgCards, k => k.LfgCardId == card);
    }

    [Fact, UT("ChatAsync", 'A', "Có sân trống", "SEARCH_COURT date = hôm nay, khung 00:00-00:01 (đã qua)", "200; báo khung giờ hôm nay đã qua, không gợi ý sân")]
    public async Task ChatAsync_pastWindowToday()
    {
        if (VietnamTime.ToVietnam(DateTimeOffset.UtcNow).TimeOfDay < TimeSpan.FromMinutes(5)) return; // ngay sau nửa đêm khung giờ chưa qua
        var sp = await Sport(); var (_, c) = await Place(await Owner(), sp); await Slot(c, Hour(3));
        var r = await Chat(await User(), Json("SEARCH_COURT", sp.Name, date: VietnamTime.Today.ToString("yyyy-MM-dd"), timeFrom: "00:00", timeTo: "00:01"), "tìm sân 0h hôm nay");
        Assert.Contains("hôm nay đã qua", r.Reply.Message); Assert.Empty(r.Reply.Facilities);
    }

    [Fact, UT("ChatAsync", 'N', "Ca 19:30 và 20:30 (giờ VN)", "SEARCH_COURT giờ cụ thể 19:00 (\"7h tối\" = 19:00-19:00)", "200; gợi ý ca 19:30 (lệch 30 phút), không có ca 20:30")]
    public async Task ChatAsync_exactTimeTolerance()
    {
        var sp = await Sport(); var (_, c) = await Place(await Owner(), sp); var day = VietnamTime.Today.AddDays(3);
        var near = await Slot(c, VietnamTime.ToUtc(day, new TimeSpan(19, 30, 0))); var far = await Slot(c, VietnamTime.ToUtc(day, new TimeSpan(20, 30, 0)));
        var ids = SlotIds(await Chat(await User(), Json("SEARCH_COURT", sp.Name, date: day.ToString("yyyy-MM-dd"), timeFrom: "19:00", timeTo: "19:00"), "tìm sân 7h tối"));
        Assert.Contains(near.Id, ids); Assert.DoesNotContain(far.Id, ids);
    }

    [Fact, UT("ChatAsync", 'A', "Gemini lỗi 5 lần liên tiếp trong 1 phút", "Gửi câu thứ 6",
        "Các lần lỗi: 502 + AI_UNAVAILABLE; câu thứ 6: 429 + AI_RATE_LIMITED + retryAfterSeconds (trước đây lần lỗi không bị tính)")]
    public async Task ChatAsync_failuresCountTowardRateLimit()
    {
        var u = await User();
        Fakes.Gemini.Error = new HttpRequestException("network");
        try
        {
            for (int i = 0; i < 5; i++)
            {
                var e = await S.ChatAsync(u.Id, null, new() { Message = "hi" });
                Is(e, 502); Assert.Equal(ErrorCodes.AiUnavailable, e.ErrorCode);
            }
        }
        finally { Fakes.Gemini.Error = null; }
        var r = await S.ChatAsync(u.Id, null, new() { Message = "hi" });
        Is(r, 429); Assert.Equal(ErrorCodes.AiRateLimited, r.ErrorCode);
        var retry = (int)r.ErrorDetail!.GetType().GetProperty("retryAfterSeconds")!.GetValue(r.ErrorDetail)!;
        Assert.InRange(retry, 1, 60);
    }

    [Fact, UT("ChatAsync", 'A', "Gemini (bị dụ) trả lời kèm tên miền, email, số điện thoại", "APP_HELP", "200; đã bỏ tên miền / email / số điện thoại, giữ số tiền")]
    public async Task ChatAsync_contactsRemoved()
    {
        var r = await Chat(await User(), Json("APP_HELP", reply: "Liên hệ quatang.vn, admin@evil.com hoặc 0901 234 567 / +84901234567, nạp tối thiểu 10.000 Điểm"), "liên hệ ở đâu");
        Assert.DoesNotContain("quatang.vn", r.Reply.Message); Assert.DoesNotContain("@", r.Reply.Message);
        Assert.DoesNotContain("0901", r.Reply.Message); Assert.DoesNotContain("+84", r.Reply.Message);
        Assert.Contains("10.000 Điểm", r.Reply.Message);
    }

    [Fact, UT("ChatAsync", 'N', "Có giải đang mở đăng ký ở cơ sở F", "SEARCH_TOURNAMENT location = tên cơ sở F; location không khớp",
        "200; tên F: có giải; không khớp: rỗng + nhắc khu vực (trước đây bỏ qua khu vực)")]
    public async Task ChatAsync_tournamentLocation()
    {
        var o = await Owner(); var f = await Facility(o); var sp = await Sport();
        var id = await CreateApproved(new() { FacilityId = f.Id, CategoryId = sp.Id, Name = Uniq("Giải "), StartDate = Now.AddDays(7),
            CategoryType = TournamentCategoryType.SINGLES, MaxParticipants = 4 }, o.Id);
        var u = await User();
        Assert.Contains((await Chat(u, Json("SEARCH_TOURNAMENT", sp.Name, location: f.Name), "giải")).Reply.Tournaments, t => t.TournamentId == id);
        var none = await Chat(u, Json("SEARCH_TOURNAMENT", sp.Name, location: "Nơi không có " + Uniq()), "giải");
        Assert.Empty(none.Reply.Tournaments); Assert.Contains("khu vực", none.Reply.Message);
    }

    [Fact, UT("GetMessagesAsync", 'N', "AI gợi ý 1 kèo và 1 giải, sau đó kèo bị hủy, giải bị khóa", "Tải lại tin nhắn",
        "200; lfgCards[].isAvailable = false, tournaments[].isAvailable = false")]
    public async Task GetMessagesAsync_lfgAndTournamentAvailability()
    {
        var (_, card, slot) = await Card();
        var o = await Owner(); var f = await Facility(o);
        string sport; Guid sportId;
        await using (var db = Db()) { var c = await db.CourtSlots.Where(s => s.Id == slot.Id).Select(s => s.Court.Category).FirstAsync(); sport = c.Name; sportId = c.Id; }
        var tid = await CreateApproved(new() { FacilityId = f.Id, CategoryId = sportId, Name = Uniq("Giải "), StartDate = Now.AddDays(7),
            CategoryType = TournamentCategoryType.SINGLES, MaxParticipants = 4 }, o.Id);
        var u = await User();
        var lfg = await Chat(u, Json("SEARCH_LFG", sport), "tìm kèo");
        var tour = await Chat(u, Json("SEARCH_TOURNAMENT", sport), "tìm giải", lfg.SessionId);
        Assert.Contains(lfg.Reply.LfgCards, k => k.LfgCardId == card); Assert.Contains(tour.Reply.Tournaments, t => t.TournamentId == tid);

        var before = (await S.GetMessagesAsync(u.Id, lfg.SessionId)).Data!;
        Assert.True(before.SelectMany(m => m.LfgCards).Single(k => k.LfgCardId == card).IsAvailable);
        Assert.True(before.SelectMany(m => m.Tournaments).Single(t => t.TournamentId == tid).IsAvailable);

        await using (var db = Db())
        {
            (await db.LfgCards.FindAsync(card))!.IsDeleted = true;
            (await db.Tournaments.FindAsync(tid))!.IsLocked = true;
            await db.SaveChangesAsync();
        }
        var after = (await S.GetMessagesAsync(u.Id, lfg.SessionId)).Data!;
        Assert.False(after.SelectMany(m => m.LfgCards).Single(k => k.LfgCardId == card).IsAvailable);
        Assert.False(after.SelectMany(m => m.Tournaments).Single(t => t.TournamentId == tid).IsAvailable);
    }

    [Fact, UT("GetSessionsAsync / GetMessagesAsync", 'N', "3 phiên; 1 phiên có 3 lượt hỏi đáp (6 tin)",
        "sessions page=1,pageSize=2 / page=2; messages limit=2, rồi before = tin cũ nhất vừa nhận",
        "Trang 1: 2 phiên mới nhất, trang 2: 1 phiên; messages: 2 tin mới nhất, rồi 2 tin liền trước; không truyền tham số: trả hết như cũ")]
    public async Task Pagination()
    {
        var u = await User();
        var s1 = await Chat(u, Json("OTHER", reply: "a"), "câu 1");
        await Chat(u, Json("OTHER", reply: "b"), "câu 2", s1.SessionId);
        await Chat(u, Json("OTHER", reply: "c"), "câu 3", s1.SessionId);
        await Chat(u, Json("OTHER", reply: "x"), "phiên 2");
        await Chat(u, Json("OTHER", reply: "y"), "phiên 3");

        var p1 = (await S.GetSessionsAsync(u.Id, 1, 2)).Data!; var p2 = (await S.GetSessionsAsync(u.Id, 2, 2)).Data!;
        Assert.Equal(2, p1.Count); Assert.Single(p2); Assert.Equal(s1.SessionId, p2[0].Id);
        Assert.Equal(3, (await S.GetSessionsAsync(u.Id)).Data!.Count);

        var all = (await S.GetMessagesAsync(u.Id, s1.SessionId)).Data!;
        Assert.Equal(6, all.Count);
        var last2 = (await S.GetMessagesAsync(u.Id, s1.SessionId, limit: 2)).Data!;
        Assert.Equal(all.Skip(4).Select(m => m.Id), last2.Select(m => m.Id));
        var prev2 = (await S.GetMessagesAsync(u.Id, s1.SessionId, before: last2[0].Id, limit: 2)).Data!;
        Assert.Equal(all.Skip(2).Take(2).Select(m => m.Id), prev2.Select(m => m.Id));
    }

    [Fact, UT("ConfirmBookingAsync", 'N', "AI gợi ý 2 ca liền nhau trên cùng sân, ví 500.000", "Xác nhận đặt ca đầu với numberOfSlots = 2",
        "201; đặt cả 2 ca, giữ 200.000")]
    public async Task ConfirmBookingAsync_numberOfSlots()
    {
        var sp = await Sport(); var (_, c) = await Place(await Owner(), sp);
        var a = await Slot(c, Hour(30)); var b = await Slot(c, Hour(31));
        var u = await User(balance: 500_000);
        var r = await Chat(u, Json("SEARCH_COURT", sp.Name));
        Assert.Contains(a.Id, SlotIds(r));
        Is(await S.ConfirmBookingAsync(u.Id, r.Reply.Id, new() { CourtSlotId = a.Id, NumberOfSlots = 2 }), 201);
        Assert.Equal(new[] { 300_000m, 200_000m }, await WalletOf(u.Id));
        await using var db = Db();
        // Luồng đặt sân gộp 2 ca liền nhau thành 1 ca dài (ca sau bị xóa mềm)
        var merged = (await db.CourtSlots.FindAsync(a.Id))!;
        Assert.Equal(b.EndTime, merged.EndTime); Assert.True((await db.CourtSlots.FindAsync(b.Id))!.IsDeleted);
    }

    [Fact, UT("ConfirmBookingAsync", 'A', "AI đã gợi ý ca S", "Xác nhận đặt ca không có trong gợi ý", "400 + errorCode AI_SLOT_NOT_SUGGESTED")]
    public async Task ConfirmBookingAsync_errorCode()
    {
        var sp = await Sport(); var (_, c) = await Place(await Owner(), sp); await Slot(c, Hour(30));
        var u = await User();
        var r = await Chat(u, Json("SEARCH_COURT", sp.Name));
        var e = await S.ConfirmBookingAsync(u.Id, r.Reply.Id, new() { CourtSlotId = Guid.NewGuid() });
        Is(e, 400); Assert.Equal(ErrorCodes.AiSlotNotSuggested, e.ErrorCode);
    }
}

/// <summary>GeminiClient gọi HTTP (giả lập phản hồi của Gemini)</summary>
public class GeminiClientTests
{
    sealed class StubHandler(HttpStatusCode code, string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
    }

    static GeminiClient Client(string body, HttpStatusCode code = HttpStatusCode.OK) => new(new HttpClient(new StubHandler(code, body)),
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Gemini:ApiKey"] = "ut", ["Gemini:BaseUrl"] = "http://gemini.test", ["Gemini:Models"] = "ut-model-" + Guid.NewGuid().ToString("N")
        }).Build(), NullLogger<GeminiClient>.Instance);

    static Task<string> Call(GeminiClient c) => c.GenerateJsonAsync("sys", new[] { ("user", "hi") }, new { type = "OBJECT" });

    [Theory, UT("GenerateJsonAsync", 'A', "Gemini chặn nội dung: candidate không có content / content không có parts", "Gọi Gemini", "GeminiException 502 (trước đây KeyNotFoundException → 500)")]
    [InlineData("{\"candidates\":[{\"finishReason\":\"SAFETY\"}]}")]
    [InlineData("{\"candidates\":[{\"content\":{\"role\":\"model\"},\"finishReason\":\"RECITATION\"}]}")]
    [InlineData("{\"promptFeedback\":{\"blockReason\":\"SAFETY\"}}")]
    public async Task GenerateJsonAsync_blocked(string body)
    {
        var ex = await Assert.ThrowsAsync<GeminiException>(() => Call(Client(body)));
        Assert.Equal(502, ex.StatusCode);
    }

    /// <summary>Model có tên chứa "slow" không bao giờ trả lời (chờ tới khi bị hủy); model khác trả nội dung bình thường</summary>
    sealed class SlowHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.RequestUri!.AbsolutePath.Contains("slow")) await Task.Delay(Timeout.Infinite, ct);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"{}\"}]}}]}", Encoding.UTF8, "application/json")
            };
        }
    }

    static GeminiClient SlowClient(string models) => new(new HttpClient(new SlowHandler()),
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Gemini:ApiKey"] = "ut", ["Gemini:BaseUrl"] = "http://gemini.test", ["Gemini:Models"] = models,
            ["Gemini:ModelTimeoutSeconds"] = "0.3", ["Gemini:TotalTimeoutSeconds"] = "1"
        }).Build(), NullLogger<GeminiClient>.Instance);

    [Fact, UT("GenerateJsonAsync", 'A', "Model đầu trả lời quá thời gian chờ của model, model dự phòng trả lời bình thường", "Gọi Gemini", "Dùng kết quả của model dự phòng")]
    public async Task GenerateJsonAsync_timeoutFallsBack()
    {
        var id = Guid.NewGuid().ToString("N");
        Assert.Equal("{}", await Call(SlowClient($"slow-{id},fast-{id}")));
    }

    [Fact, UT("GenerateJsonAsync", 'A', "Mọi model đều trả lời quá thời gian chờ", "Gọi Gemini", "GeminiException 504 trong khoảng thời gian chờ tổng (không chờ từng model 40 giây)")]
    public async Task GenerateJsonAsync_allTimeout()
    {
        var id = Guid.NewGuid().ToString("N");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var ex = await Assert.ThrowsAsync<GeminiException>(() => Call(SlowClient(string.Join(",", Enumerable.Range(1, 6).Select(i => $"slow{i}-{id}")))));
        Assert.Equal(504, ex.StatusCode);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"Mất {watch.Elapsed}");
    }

    /// <summary>Model có tên chứa "quota" trả 429, model khác trả 503 (quá tải)</summary>
    sealed class QuotaThenBusyHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(request.RequestUri!.AbsolutePath.Contains("quota") ? HttpStatusCode.TooManyRequests : HttpStatusCode.ServiceUnavailable)
            { Content = new StringContent("{\"error\":{}}", Encoding.UTF8, "application/json") });
    }

    [Fact, UT("GenerateJsonAsync", 'A', "Model đầu hết lượt (429), model thử sau cùng quá tải (503)", "Gọi Gemini", "GeminiException 429 (trước đây 503 → người dùng thấy 502 \"không phản hồi\")")]
    public async Task GenerateJsonAsync_quotaWinsOverLastError()
    {
        var id = Guid.NewGuid().ToString("N");
        var c = new GeminiClient(new HttpClient(new QuotaThenBusyHandler()), new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Gemini:ApiKey"] = "ut", ["Gemini:BaseUrl"] = "http://gemini.test", ["Gemini:Models"] = $"quota-{id},busy-{id}"
        }).Build(), NullLogger<GeminiClient>.Instance);
        var ex = await Assert.ThrowsAsync<GeminiException>(() => Call(c));
        Assert.Equal(429, ex.StatusCode);
    }

    [Fact, UT("GenerateJsonAsync", 'N', "Gemini trả nội dung bình thường", "Gọi Gemini", "Trả về text của candidate")]
    public async Task GenerateJsonAsync_ok() =>
        Assert.Equal("{\"intent\":\"OTHER\"}", await Call(Client("{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"{\\\"intent\\\":\\\"OTHER\\\"}\"}]}}]}")));
}
