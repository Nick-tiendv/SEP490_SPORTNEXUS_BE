using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.AiAssistant;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Admin quản lý câu trả lời của trợ lý AI: kiến thức, câu trả lời soạn sẵn, lời chào, câu gợi ý, câu hỏi cần xem lại, bật / tắt</summary>
[Collection(RuntimeSettingsCollection.Name)]
public class AiKnowledgeTests(DbFixture fx) : LfgBase(fx), IDisposable
{
    readonly HashSet<string> _keys = new();

    /// <summary>Mỗi test tự tạo nội dung nên xóa hết sau khi chạy, tránh lẫn sang test sau</summary>
    public void Dispose()
    {
        using (var db = Db()) { db.SystemSettings.Where(s => _keys.Contains(s.Key)).ExecuteDelete(); db.AiKnowledgeEntries.ExecuteDelete(); db.AiPromptLogs.ExecuteDelete(); }
        RuntimeSettings.Load(null, new Dictionary<string, string>());
        Fakes.Gemini.Reply = null; Fakes.Gemini.IsConfigured = true;
    }

    IAiKnowledgeService K => Svc<IAiKnowledgeService>();
    IAiAssistantService S => Svc<IAiAssistantService>();

    async Task Set(params (string Key, decimal Value)[] values)
    {
        var admin = await User("Admin"); _keys.UnionWith(values.Select(v => v.Key));
        Is(await Svc<ISystemSettingService>().UpdateAsync(admin.Id, new() { Values = values.ToDictionary(v => v.Key, v => v.Value) }), 200);
    }

    void Gemini(string intent, string reply = "AI tự viết", string? answerId = null, bool? unanswered = null, string? sport = null)
    {
        var json = System.Text.Json.JsonSerializer.Serialize(new { intent, reply, answerId, unanswered, sport });
        Fakes.Gemini.Reply = () => json;
    }

    async Task<AiChatResponse> Ask(Guid userId, string message, Guid? session = null)
    {
        var r = await S.ChatAsync(userId, session, new() { Message = message }); Is(r, 200); return r.Data!;
    }

    async Task<AiKnowledgeEntryResponse> Entry(string kind, string title, string? content = null)
    {
        var r = await K.CreateEntryAsync((await User("Admin")).Id, new() { Kind = kind, Title = title, Content = content }); Is(r, 201); return r.Data!;
    }

    async Task<string> Prompt() { Gemini("OTHER"); await Ask((await User()).Id, "hi"); return Fakes.Gemini.LastSystemInstruction!; }

    // ---------------- Nội dung có sẵn
    [Fact, UT("EnsureDefaultsAsync", 'N', "Chưa có nội dung nào", "Hỏi khi chưa tạo sẵn; tạo sẵn 2 lần; xóa mục Ví rồi tạo lại", "Trợ lý vẫn đủ kiến thức; lần 2 thêm 0; mục đã xóa không quay lại, trợ lý không còn biết")]
    public async Task Defaults_seededOnce_deletedStaysDeleted()
    {
        var before = await Prompt();
        Assert.Equal(AiKnowledge.Defaults.Count, await K.EnsureDefaultsAsync()); Assert.Equal(0, await K.EnsureDefaultsAsync());
        string Body(string p) => p[p.IndexOf("Kiến thức về SportNexus", StringComparison.Ordinal)..];
        var after = await Prompt(); Assert.Equal(Body(before), Body(after));
        Assert.DoesNotContain("{{", after); Assert.Contains("- Ví: nạp tiền qua chuyển khoản", after); Assert.Contains("tối thiểu 10.000 Điểm", after);

        var wallet = (await K.GetEntriesAsync("KNOWLEDGE")).Data!.Single(e => e.Title == "Ví"); Assert.NotNull(wallet.DefaultContent);
        Is(await K.DeleteEntryAsync((await User("Admin")).Id, wallet.Id), 200);
        Assert.Equal(0, await K.EnsureDefaultsAsync());
        Assert.DoesNotContain("- Ví: nạp tiền", await Prompt());
    }

    [Fact, UT("AiKnowledge.Render", 'N', "", "Mọi nội dung có sẵn", "Không có biến sai tên")]
    public void Defaults_placeholdersValid() => Assert.All(AiKnowledge.Defaults, d => Assert.Null(AiKnowledge.UnknownPlaceholder(d.Content)));

    [Fact, UT("ChatAsync", 'N', "Admin đổi mức trừ Fair Play khi chủ kèo hủy từ 10 thành 17", "Người dùng hỏi", "Trợ lý được dạy đúng số mới (trước đây ghi cứng 10)")]
    public async Task Placeholder_followsSettings()
    {
        Assert.Contains("bị trừ 10 điểm Fair Play", await Prompt());
        await Set((SettingKeys.FairPlayLfgHostCancelPenalty, 17));
        Assert.Contains("bị trừ 17 điểm Fair Play", await Prompt());
    }

    // ---------------- Admin sửa nội dung
    [Fact, UT("CreateEntryAsync / UpdateEntryAsync / DeleteEntryAsync", 'N', "", "Thêm kiến thức có biến; sửa; tắt; xóa", "Trợ lý áp dụng ngay từ câu hỏi kế tiếp; có nhật ký")]
    public async Task Crud_appliesImmediately()
    {
        var admin = (await User("Admin")).Id;
        var r = await K.CreateEntryAsync(admin, new() { Kind = "knowledge", Title = "Hạng\nElo", Content = "Bạc từ {{EloRankSilver}} Elo" }); Is(r, 201);
        Assert.Equal(("Hạng Elo", "Bạc từ 1.100 Elo"), (r.Data!.Title, r.Data.RenderedContent)); Assert.Null(r.Data.DefaultContent);
        Assert.Contains("- Hạng Elo: Bạc từ 1.100 Elo", await Prompt());
        Is(await K.UpdateEntryAsync(admin, r.Data.Id, new() { Title = "Hạng Elo", Content = "Đã sửa" }), 200); Assert.Contains("- Hạng Elo: Đã sửa", await Prompt());
        Is(await K.UpdateEntryAsync(admin, r.Data.Id, new() { Title = "Hạng Elo", Content = "Đã sửa", IsActive = false }), 200); Assert.DoesNotContain("Hạng Elo", await Prompt());
        Is(await K.DeleteEntryAsync(admin, r.Data.Id), 200); Is(await K.DeleteEntryAsync(admin, r.Data.Id), 404); Is(await K.UpdateEntryAsync(admin, r.Data.Id, new() { Title = "x", Content = "x" }), 404);
        await using var db = Db(); var actions = await db.AuditLogs.Where(a => a.UserId == admin).Select(a => a.Action).ToListAsync();
        foreach (var a in new[] { AuditTrail.CreateAiKnowledge, AuditTrail.UpdateAiKnowledge, AuditTrail.DeleteAiKnowledge }) Assert.Contains(a, actions);
    }

    [Fact, UT("CreateEntryAsync / UpdateEntryAsync / DeleteEntryAsync", 'A', "Đã có nội dung sẵn", "Loại sai, thiếu tiêu đề, thiếu nội dung, quá dài, biến sai, biến của cấu hình nội bộ, trùng, thêm / xóa lời chào, đổi loại", "400 / 409, không lưu")]
    public async Task Crud_invalid()
    {
        await K.EnsureDefaultsAsync(); var admin = (await User("Admin")).Id;
        Task<ApiResponse<AiKnowledgeEntryResponse?>> New(string? kind, string? title, string? content) => K.CreateEntryAsync(admin, new() { Kind = kind, Title = title, Content = content });
        Is(await New(null, "a", "b"), 400, "kind chỉ nhận"); Is(await New("ANSWER", " ", "b"), 400, "câu hỏi"); Is(await New("KNOWLEDGE", "a", " "), 400, "nội dung");
        Is(await New("KNOWLEDGE", new string('a', 256), "b"), 400, "255"); Is(await New("KNOWLEDGE", "a", new string('b', 4001)), 400, "4000");
        Is(await New("KNOWLEDGE", "a", "{{KhongCo}}"), 400, "KhongCo"); Is(await New("ANSWER", "a", "{{OtpMaxFailedAttempts}}"), 400, "OtpMaxFailedAttempts");
        Is(await New("KNOWLEDGE", "ví", "b"), 409); Is(await New("GREETING", "a", "b"), 400, "Chỉ có 1 lời chào"); Is(await K.CreateEntryAsync(admin, null), 400);
        var greeting = Assert.Single((await K.GetEntriesAsync("GREETING")).Data!);
        Is(await K.DeleteEntryAsync(admin, greeting.Id), 400, "hãy tắt"); Is(await K.UpdateEntryAsync(admin, greeting.Id, new() { Kind = "ANSWER", Title = "a", Content = "b" }), 400, "Không đổi được loại");
        Is(await K.GetEntriesAsync("ABC"), 400);
        Assert.Equal(AiKnowledge.Defaults.Count, (await K.GetEntriesAsync(null)).Data!.Count);
    }

    [Fact, UT("GetPlaceholders", 'N', "", "", "Có giá trị hiện tại; không lộ cấu hình nội bộ")]
    public void Placeholders_publicOnly()
    {
        var list = K.GetPlaceholders().Data!;
        Assert.Equal("10.000", list.Single(p => p.Name == SettingKeys.WalletMinDeposit).Value); Assert.Contains(list, p => p.Name == "RefundTiers" && p.Value.Contains("%"));
        Assert.DoesNotContain(list, p => p.Name is SettingKeys.OtpMaxFailedAttempts or SettingKeys.AiEnabled);
    }

    // ---------------- Câu trả lời soạn sẵn
    [Fact, UT("ChatAsync", 'N', "2 câu trả lời soạn sẵn; Gemini nhận ra câu A2", "Người dùng hỏi hotline", "Đúng nguyên văn Admin viết (giữ link, số điện thoại, thay biến); đếm số lần dùng")]
    public async Task FixedAnswer_verbatim()
    {
        await Entry("ANSWER", "Rút tiền ở đâu?", "Vào Ví > Rút tiền"); var hotline = await Entry("ANSWER", "Hotline là gì?", "Gọi 1900 1234 hoặc https://sportnexus.vn, nạp từ {{WalletMinDeposit}} Điểm");
        Gemini("OTHER", answerId: "a2"); var u = await User(); var r = await Ask(u.Id, "số tổng đài?");
        Assert.Equal("Gọi 1900 1234 hoặc https://sportnexus.vn, nạp từ 10.000 Điểm", r.Reply.Message); Assert.Equal("APP_HELP", r.Reply.Intent!.Intent);
        Assert.Contains("- A1: Rút tiền ở đâu?\n- A2: Hotline là gì?", Fakes.Gemini.LastSystemInstruction!.Replace("\r", "")); Assert.DoesNotContain("1900 1234", Fakes.Gemini.LastSystemInstruction);
        Assert.Equal(new[] { 0, 1 }, (await K.GetEntriesAsync("ANSWER")).Data!.Select(e => e.UsedCount)); Assert.Equal(hotline.Id, (await K.GetEntriesAsync("ANSWER")).Data![1].Id);
    }

    [Theory, UT("ChatAsync", 'A', "1 câu trả lời soạn sẵn", "Gemini trả mã không có / mã hỏng / đang tìm giải", "Dùng câu của Gemini, không gắn nhầm câu soạn sẵn")]
    [InlineData("APP_HELP", "A2")]
    [InlineData("APP_HELP", "A0")]
    [InlineData("APP_HELP", "xyz")]
    [InlineData("SEARCH_TOURNAMENT", "A1")]
    public async Task FixedAnswer_badCodeIgnored(string intent, string code)
    {
        await Entry("ANSWER", "Hotline là gì?", "Gọi 1900 1234"); Gemini(intent, answerId: code);
        Assert.StartsWith("AI tự viết", (await Ask((await User()).Id, "hỏi")).Reply.Message);
    }

    // ---------------- Câu hỏi cần xem lại
    [Fact, UT("GetQuestionsAsync / ReviewQuestionAsync / SetFeedbackAsync", 'N', "1 câu AI chưa trả lời được (có số điện thoại), 1 câu bị chê, 1 câu được thích, 1 câu chưa trả lời được trong cuộc trò chuyện đã xóa",
        "Admin xem danh sách, lọc, đánh dấu đã xử lý", "Chỉ 2 câu đầu; câu hỏi đã che số điện thoại; lọc đúng; xử lý xong thì chuyển sang danh sách đã xử lý")]
    public async Task Questions_listAndReview()
    {
        var u = await User(); var other = await User();
        Gemini("APP_HELP", "Mình chưa rõ", unanswered: true); var a = await Ask(u.Id, "Có bán vợt không? gọi 0901234567");
        Gemini("APP_HELP", "Sai rồi"); var b = await Ask(u.Id, "Hủy sân sao?", a.SessionId); var c = await Ask(u.Id, "Nạp tiền sao?", a.SessionId);
        Gemini("APP_HELP", "Mình chưa rõ", unanswered: true); var gone = await Ask(u.Id, "Câu bị xóa"); Is(await S.DeleteSessionAsync(u.Id, gone.SessionId), 200);
        Is(await S.SetFeedbackAsync(u.Id, b.Reply.Id, "dislike"), 200); Is(await S.SetFeedbackAsync(u.Id, c.Reply.Id, "LIKE"), 200);
        Is(await S.SetFeedbackAsync(u.Id, c.Reply.Id, "LOVE"), 400); Is(await S.SetFeedbackAsync(other.Id, c.Reply.Id, "LIKE"), 404); Is(await S.SetFeedbackAsync(u.Id, c.UserMessage.Id, "LIKE"), 404);
        Assert.Equal("DISLIKE", (await S.GetMessagesAsync(u.Id, a.SessionId)).Data!.Single(m => m.Id == b.Reply.Id).Feedback);

        var all = await K.GetQuestionsAsync(null, false); Is(all, 200);
        Assert.Equal(new[] { "Hủy sân sao?", "Có bán vợt không? gọi" }, all.Data!.Items.Select(q => q.Question));
        Assert.Equal(a.Reply.Id, Assert.Single((await K.GetQuestionsAsync("unanswered", false)).Data!.Items).MessageId);
        Assert.Equal(b.Reply.Id, Assert.Single((await K.GetQuestionsAsync("DISLIKED", false)).Data!.Items).MessageId); Is(await K.GetQuestionsAsync("X", false), 400);

        Is(await K.ReviewQuestionAsync(a.Reply.Id, true), 200); Is(await K.ReviewQuestionAsync(c.Reply.Id, true), 404);
        Assert.Equal(b.Reply.Id, Assert.Single((await K.GetQuestionsAsync(null, false)).Data!.Items).MessageId); Assert.Equal(a.Reply.Id, Assert.Single((await K.GetQuestionsAsync(null, true)).Data!.Items).MessageId);
        Is(await K.ReviewQuestionAsync(a.Reply.Id, false), 200); Assert.Equal(2, (await K.GetQuestionsAsync(null, false)).Data!.TotalItems);
        Is(await S.SetFeedbackAsync(u.Id, b.Reply.Id, null), 200); Assert.Equal(1, (await K.GetQuestionsAsync(null, false)).Data!.TotalItems);

        var stats = await K.GetStatsAsync(null, null); Is(stats, 200); var d = stats.Data!;
        Assert.Equal((4, 1, 2, 1, 0, 1), (d.Questions, d.Users, d.Unanswered, d.Likes, d.Dislikes, d.PendingReview));
        Assert.Equal(("APP_HELP", 4), (Assert.Single(d.Intents).Intent, d.Intents[0].Count));
        Is(await K.GetStatsAsync(DateTime.Today, DateTime.Today.AddDays(-1)), 400); Is(await K.GetStatsAsync(DateTime.Today.AddDays(-400), DateTime.Today), 400);
        Assert.Equal(0, (await K.GetStatsAsync(DateTime.Today.AddDays(-20), DateTime.Today.AddDays(-10))).Data!.Questions);
    }

    [Theory, UT("ChatAsync", 'B', "", "unanswered = true nhưng là câu tìm kiếm / ngoài lề", "Không đưa vào danh sách cần xem")]
    [InlineData("SEARCH_TOURNAMENT")]
    [InlineData("OTHER")]
    public async Task Unanswered_onlyAppHelp(string intent)
    {
        Gemini(intent, unanswered: true); await Ask((await User()).Id, "hỏi"); Assert.Empty((await K.GetQuestionsAsync(null, false)).Data!.Items);
    }

    // ---------------- Màn chat, bật / tắt, giới hạn
    [Fact, UT("GetConfigAsync / ChatAsync / TestAsync", 'N', "Admin sửa lời chào, thêm câu gợi ý, rồi tắt trợ lý", "Mở màn chat; gửi câu hỏi; Admin hỏi thử", "Lời chào và gợi ý mới; tắt: 503 AI_DISABLED; Admin vẫn hỏi thử được, không lưu gì")]
    public async Task Config_disable_test()
    {
        await K.EnsureDefaultsAsync(); var admin = (await User("Admin")).Id; var u = await User();
        var greeting = (await K.GetEntriesAsync("GREETING")).Data!.Single();
        Is(await K.UpdateEntryAsync(admin, greeting.Id, new() { Title = greeting.Title, Content = "Chào bạn!" }), 200); await Entry("SUGGESTION", "Giải nào sắp mở?");
        var c = (await S.GetConfigAsync()).Data!; Assert.Equal((true, "Chào bạn!", 5), (c.Enabled, c.Greeting, c.MessagesPerMinute));
        Assert.Equal(5, c.Suggestions.Count); Assert.Equal("Giải nào sắp mở?", c.Suggestions[^1]);

        await Set((SettingKeys.AiEnabled, 0));
        Assert.False((await S.GetConfigAsync()).Data!.Enabled);
        var off = await S.ChatAsync(u.Id, null, new() { Message = "hi" }); Is(off, 503, "tạm ngưng"); Assert.Equal(ErrorCodes.AiDisabled, off.ErrorCode);

        await Entry("ANSWER", "Hotline là gì?", "Gọi 1900 1234"); Gemini("APP_HELP", answerId: "A1");
        var t = await S.TestAsync("tổng đài?"); Is(t, 200); Assert.Equal(("Gọi 1900 1234", "Hotline là gì?", false), (t.Data!.Reply, t.Data.AnswerTitle, t.Data.IsUnanswered));
        Gemini("APP_HELP", "Mình chưa rõ", unanswered: true); t = await S.TestAsync("câu lạ"); Assert.True(t.Data!.IsUnanswered); Assert.Null(t.Data.AnswerEntryId);
        Is(await S.TestAsync(" "), 400); Fakes.Gemini.IsConfigured = false; Is(await S.TestAsync("hi"), 503);
        await using var db = Db(); Assert.False(await db.AiPromptLogs.AnyAsync());
    }

    [Fact, UT("ChatAsync", 'B', "Admin đặt 1 câu / phút, 1 kết quả; 2 cơ sở còn ca trống", "Hỏi tìm sân; hỏi thêm câu nữa", "Chỉ gợi ý 1 cơ sở; câu thứ 2: 429")]
    public async Task Limits_fromSettings()
    {
        var o = await Owner(); var sp = await Sport();
        for (int i = 0; i < 2; i++) await Slot(await Court(await Facility(o), sp), Hour(30));
        await Set((SettingKeys.AiMessagesPerMinute, 1), (SettingKeys.AiResultCount, 1));
        Gemini("SEARCH_COURT", sport: sp.Name); var u = await User(); var r = await Ask(u.Id, "tìm sân"); Assert.Single(r.Reply.Facilities);
        Is(await S.ChatAsync(u.Id, r.SessionId, new() { Message = "còn không?" }), 429, "quá nhanh");
    }
}
