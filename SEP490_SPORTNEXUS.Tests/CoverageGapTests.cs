using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.Implementations;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using Xunit;

namespace SportNexus.ServiceTests;

// Test bổ sung cho các hàm interface chưa có test case riêng (Report 5 - Unit Test, 12/2026)

/// <summary>AdminCommunityService.GetHiddenContentAsync, CommunityService.GetEditHistoryAsync</summary>
public class CommunityHiddenEditTests(DbFixture fx) : TestBase(fx)
{
    ICommunityService C => Svc<ICommunityService>();
    IAdminCommunityService A => Svc<IAdminCommunityService>();

    async Task<(Guid author, Guid post)> Post()
    {
        var a = await User(); var r = await C.CreatePostAsync(a.Id, new() { Content = Uniq("Bài ") }); Is(r, 201);
        return (a.Id, r.Data!.Id);
    }

    static JsonElement Json(object? o) => JsonSerializer.SerializeToElement(o);

    [Fact, UT("GetHiddenContentAsync", 'N', "Admin ẩn 1 bài viết (lý do Spam) và 1 bình luận (lý do Xúc phạm)", "",
        "200; posts có bài đã ẩn kèm HiddenReason; comments có bình luận đã ẩn", "Success")]
    public async Task GetHiddenContentAsync_01()
    {
        var admin = await User("Admin"); var (_, post) = await Post(); var (_, post2) = await Post();
        var cmt = (await C.CreateCommentAsync((await User()).Id, post2, new() { Content = "Bình luận" })).Data!.Id;
        Is(await A.SetPostHiddenAsync(admin.Id, post, true, "Spam"), 200);
        Is(await A.SetCommentHiddenAsync(admin.Id, cmt, true, "Xúc phạm"), 200);
        var r = await A.GetHiddenContentAsync(); Is(r, 200);
        var d = Json(r.Data);
        Assert.Contains(d.GetProperty("posts").EnumerateArray(), p => p.GetProperty("Id").GetGuid() == post && p.GetProperty("HiddenReason").GetString() == "Spam");
        Assert.Contains(d.GetProperty("comments").EnumerateArray(), c => c.GetProperty("Id").GetGuid() == cmt && c.GetProperty("HiddenReason").GetString() == "Xúc phạm");
    }

    [Fact, UT("GetHiddenContentAsync", 'A', "Bài viết bị ẩn rồi được Admin hiện lại", "", "200; bài viết không còn trong danh sách ẩn")]
    public async Task GetHiddenContentAsync_02()
    {
        var admin = await User("Admin"); var (_, post) = await Post();
        Is(await A.SetPostHiddenAsync(admin.Id, post, true, "Spam"), 200);
        Is(await A.SetPostHiddenAsync(admin.Id, post, false, null), 200);
        var d = Json((await A.GetHiddenContentAsync()).Data);
        Assert.DoesNotContain(d.GetProperty("posts").EnumerateArray(), p => p.GetProperty("Id").GetGuid() == post);
    }

    [Fact, UT("GetHiddenContentAsync", 'A', "Bài viết bị ẩn rồi bị tác giả xóa", "", "200; bài đã xóa không hiện trong danh sách ẩn")]
    public async Task GetHiddenContentAsync_03()
    {
        var admin = await User("Admin"); var (author, post) = await Post();
        Is(await A.SetPostHiddenAsync(admin.Id, post, true, "Spam"), 200);
        await using (var db = Db()) { (await db.CommunityPosts.FindAsync(post))!.IsDeleted = true; await db.SaveChangesAsync(); }
        var d = Json((await A.GetHiddenContentAsync()).Data);
        Assert.DoesNotContain(d.GetProperty("posts").EnumerateArray(), p => p.GetProperty("Id").GetGuid() == post);
    }

    [Fact, UT("GetEditHistoryAsync", 'N', "Tác giả sửa nội dung bài viết 2 lần", "targetType = POST, targetId = bài viết, người xem khác",
        "200; 2 bản cũ, mới nhất trước", "Success")]
    public async Task GetEditHistoryAsync_01()
    {
        var (author, post) = await Post();
        Is(await C.UpdatePostAsync(author, post, new() { Content = "Sửa lần 1" }), 200);
        Is(await C.UpdatePostAsync(author, post, new() { Content = "Sửa lần 2" }), 200);
        var r = await C.GetEditHistoryAsync("POST", post, (await User()).Id); Is(r, 200, "Success");
        Assert.Equal(2, r.Data!.Count);
        Assert.Equal("Sửa lần 1", r.Data[0].OldContent);
        Assert.True(r.Data[0].EditedAt >= r.Data[1].EditedAt);
    }

    [Fact, UT("GetEditHistoryAsync", 'B', "Bài viết chưa sửa lần nào", "targetType = POST", "200; danh sách rỗng", "Chưa chỉnh sửa lần nào")]
    public async Task GetEditHistoryAsync_02()
    {
        var (_, post) = await Post();
        var r = await C.GetEditHistoryAsync("POST", post, null); Is(r, 200, "Chưa chỉnh sửa");
        Assert.Empty(r.Data!);
    }

    [Fact, UT("GetEditHistoryAsync", 'A', "Bài viết đã bị Admin ẩn", "Người khác xem lịch sử sửa", "404", "Không tìm thấy bài viết.")]
    public async Task GetEditHistoryAsync_03()
    {
        var (_, post) = await Post();
        Is(await A.SetPostHiddenAsync((await User("Admin")).Id, post, true, "Spam"), 200);
        Is(await C.GetEditHistoryAsync("POST", post, (await User()).Id), 404, "bài viết");
    }

    [Fact, UT("GetEditHistoryAsync", 'N', "Bài viết đã bị Admin ẩn", "Chính tác giả xem lịch sử sửa", "200")]
    public async Task GetEditHistoryAsync_04()
    {
        var (author, post) = await Post();
        Is(await A.SetPostHiddenAsync((await User("Admin")).Id, post, true, "Spam"), 200);
        Is(await C.GetEditHistoryAsync("POST", post, author), 200);
    }

    [Fact, UT("GetEditHistoryAsync", 'A', "", "targetType = COMMENT, targetId không tồn tại", "404", "Không tìm thấy bình luận.")]
    public async Task GetEditHistoryAsync_05() => Is(await C.GetEditHistoryAsync("COMMENT", Guid.NewGuid(), null), 404, "bình luận");
}

/// <summary>AdminLfgService.GetStatisticsAsync</summary>
public class AdminLfgStatisticsTests(DbFixture fx) : LfgBase(fx)
{
    IAdminLfgService A => Svc<IAdminLfgService>();

    [Fact, UT("GetStatisticsAsync", 'N', "Có thêm 1 kèo mới, ca sau 72 giờ, cần 2 người", "",
        "200; TotalCards, OpenCards, NewCardsThisMonth tăng 1; tổng slot tăng 3", "Success")]
    public async Task GetStatisticsAsync_01()
    {
        var before = (await A.GetStatisticsAsync()).Data!;
        await Card();
        var r = await A.GetStatisticsAsync(); Is(r, 200);
        Assert.Equal(before.TotalCards + 1, r.Data!.TotalCards);
        Assert.Equal(before.OpenCards + 1, r.Data.OpenCards);
        Assert.Equal(before.NewCardsThisMonth + 1, r.Data.NewCardsThisMonth);
    }

    [Fact, UT("GetStatisticsAsync", 'N', "Có 1 kèo đã hủy", "", "200; CancelledCards tăng 1, OpenCards không đổi; FillRate tính trên kèo chưa hủy")]
    public async Task GetStatisticsAsync_02()
    {
        var before = (await A.GetStatisticsAsync()).Data!;
        var (_, card, _) = await Card();
        await using (var db = Db()) { (await db.LfgCards.FindAsync(card))!.Status = LfgCardStatus.CANCELLED; await db.SaveChangesAsync(); }
        var d = (await A.GetStatisticsAsync()).Data!;
        Assert.Equal(before.CancelledCards + 1, d.CancelledCards);
        Assert.Equal(before.OpenCards, d.OpenCards);
        Assert.InRange(d.FillRate, 0, 100);
    }

    [Fact, UT("GetStatisticsAsync", 'B', "Kèo đang chờ nhưng ca đã bắt đầu", "", "200; tính vào ExpiredCards, không tính vào OpenCards")]
    public async Task GetStatisticsAsync_03()
    {
        var before = (await A.GetStatisticsAsync()).Data!;
        var (_, _, slot) = await Card();
        await using (var db = Db())
        {
            var s = (await db.CourtSlots.FindAsync(slot.Id))!; s.StartTime = Now.AddHours(-1); s.EndTime = Now; await db.SaveChangesAsync();
        }
        var d = (await A.GetStatisticsAsync()).Data!;
        Assert.Equal(before.ExpiredCards + 1, d.ExpiredCards);
        Assert.Equal(before.OpenCards, d.OpenCards);
    }
}

/// <summary>MasterDataService.GetProvincesAsync, GetWardsAsync</summary>
public class MasterDataAreaTests(DbFixture fx) : TestBase(fx)
{
    IMasterDataService S => Svc<IMasterDataService>();

    [Fact, UT("GetProvincesAsync", 'N', "Danh mục tỉnh / thành đã seed", "", "200; có Hà Nội (mã 01), mỗi dòng có Code và Name", "Success")]
    public async Task GetProvincesAsync_01()
    {
        var r = await S.GetProvincesAsync(); Is(r, 200);
        Assert.Contains(r.Data!, p => p.Code == "01");
        Assert.All(r.Data!, p => { Assert.False(string.IsNullOrEmpty(p.Code)); Assert.False(string.IsNullOrEmpty(p.Name)); });
    }

    [Fact, UT("GetWardsAsync", 'N', "Danh mục phường / xã đã seed", "provinceCode = 01", "200; danh sách phường / xã của Hà Nội không rỗng", "Success")]
    public async Task GetWardsAsync_01()
    {
        var r = await S.GetWardsAsync("01"); Is(r, 200);
        Assert.NotEmpty(r.Data!);
    }

    [Fact, UT("GetWardsAsync", 'A', "", "provinceCode = 99 (không tồn tại)", "200; danh sách rỗng")]
    public async Task GetWardsAsync_02() { var r = await S.GetWardsAsync("99"); Is(r, 200); Assert.Empty(r.Data!); }

    [Fact, UT("GetWardsAsync", 'B', "", "provinceCode = chuỗi rỗng", "200; danh sách rỗng")]
    public async Task GetWardsAsync_03() { var r = await S.GetWardsAsync(""); Is(r, 200); Assert.Empty(r.Data!); }
}

/// <summary>PromotionService.GetRecommendationAsync</summary>
public class PromotionRecommendationTests(DbFixture fx) : TestBase(fx)
{
    IPromotionService Promo => Svc<IPromotionService>();

    async Task<(Guid owner, Guid rec, Guid pkg)> Recommended()
    {
        var (o, f, _, _) = await Venue();
        var pkg = await Promo.CreatePackageAsync(new() { Name = Uniq("Gói "), TargetType = PromotionService.Facility, DurationDays = 7, Price = 99_000, IsActive = true });
        Is(pkg, 201);
        var r = await Promo.RecommendAsync((await User("Admin")).Id, f.Id, new() { PromotionPackageId = pkg.Data!.Id, Message = "Thử gói này" });
        Is(r, 201);
        return (o.Id, r.Data!.Id, pkg.Data.Id);
    }

    [Fact, UT("GetRecommendationAsync", 'N', "Admin đã gửi gợi ý gói đẩy tin cho cơ sở của chủ sân", "Chủ sân mở gợi ý",
        "200; có tên cơ sở, gói, lời nhắn; IsPromoted = false", "Success")]
    public async Task GetRecommendationAsync_01()
    {
        var (o, rec, pkg) = await Recommended();
        var r = await Promo.GetRecommendationAsync(o, rec); Is(r, 200, "Success");
        Assert.Equal("Thử gói này", r.Data!.Message); Assert.Equal(pkg, r.Data.Package.Id); Assert.False(r.Data.IsPromoted);
    }

    [Fact, UT("GetRecommendationAsync", 'A', "Gợi ý của chủ sân khác", "Người gọi không phải chủ sân nhận gợi ý", "404", "Không tìm thấy gợi ý")]
    public async Task GetRecommendationAsync_02() { var (_, rec, _) = await Recommended(); Is(await Promo.GetRecommendationAsync((await Owner()).Id, rec), 404); }

    [Fact, UT("GetRecommendationAsync", 'A', "", "recommendationId không tồn tại", "404", "Không tìm thấy gợi ý")]
    public async Task GetRecommendationAsync_03() => Is(await Promo.GetRecommendationAsync(Guid.NewGuid(), Guid.NewGuid()), 404);

    [Fact, UT("GetRecommendationAsync", 'B', "Gói được gợi ý đã ngừng bán sau khi gửi", "Chủ sân mở gợi ý", "200; báo gói đã ngừng bán",
        "Gói đẩy tin được gợi ý đã ngừng bán, vui lòng chọn gói khác")]
    public async Task GetRecommendationAsync_04()
    {
        var (o, rec, pkg) = await Recommended();
        await using (var db = Db()) { (await db.PromotionPackages.FindAsync(pkg))!.IsActive = false; await db.SaveChangesAsync(); }
        Is(await Promo.GetRecommendationAsync(o, rec), 200, "ngừng bán");
    }
}

/// <summary>ShopService.GetFacilityOrdersAsync</summary>
public class ShopFacilityOrdersTests(DbFixture fx) : TestBase(fx)
{
    IShopService S => Svc<IShopService>();

    async Task<(Guid owner, Guid facility, Guid product)> Stocked()
    {
        var o = await Owner(); var f = await Facility(o);
        Is(await S.CreateProductAsync(o.Id, f.Id, new() { Name = "Nước suối", Price = 10_000, Stock = 10 }), 201);
        await using var db = Db(); return (o.Id, f.Id, await db.Products.Where(p => p.FacilityId == f.Id).Select(p => p.Id).FirstAsync());
    }

    static List<JsonElement> Rows(object? data) => JsonSerializer.SerializeToElement(data).EnumerateArray().ToList();

    [Fact, UT("GetFacilityOrdersAsync", 'N', "Cơ sở có 2 đơn đang chờ", "status = null", "200; 2 đơn, có tên sản phẩm và khách, mới nhất trước", "Success")]
    public async Task GetFacilityOrdersAsync_01()
    {
        var (o, f, p) = await Stocked();
        Is(await S.CreateOrderAsync((await User()).Id, new() { ProductId = p, Quantity = 1 }), 201);
        Is(await S.CreateOrderAsync((await User()).Id, new() { ProductId = p, Quantity = 2 }), 201);
        var r = await S.GetFacilityOrdersAsync(o, f, null); Is(r, 200);
        var rows = Rows(r.Data);
        Assert.Equal(2, rows.Count);
        Assert.Equal("Nước suối", rows[0].GetProperty("ProductName").GetString());
        Assert.Equal(2, rows[0].GetProperty("Quantity").GetInt32());
    }

    [Fact, UT("GetFacilityOrdersAsync", 'N', "1 đơn đã bị khách hủy, 1 đơn đang chờ", "status = cancelled (chữ thường)", "200; chỉ 1 đơn CANCELLED")]
    public async Task GetFacilityOrdersAsync_02()
    {
        var (o, f, p) = await Stocked(); var u = await User();
        Is(await S.CreateOrderAsync(u.Id, new() { ProductId = p, Quantity = 1 }), 201);
        Is(await S.CreateOrderAsync((await User()).Id, new() { ProductId = p, Quantity = 1 }), 201);
        Guid id; await using (var db = Db()) id = await db.ProductOrders.Where(x => x.UserId == u.Id).Select(x => x.Id).FirstAsync();
        Is(await S.CancelMyOrderAsync(u.Id, id), 200);
        var rows = Rows((await S.GetFacilityOrdersAsync(o, f, "cancelled")).Data);
        Assert.Equal("CANCELLED", Assert.Single(rows).GetProperty("Status").GetString());
    }

    [Fact, UT("GetFacilityOrdersAsync", 'A', "Cơ sở của chủ sân khác", "ownerId không sở hữu cơ sở", "403", "Bạn không có quyền quản lý cơ sở này.")]
    public async Task GetFacilityOrdersAsync_03() { var (_, f, _) = await Stocked(); Is(await S.GetFacilityOrdersAsync((await Owner()).Id, f, null), 403); }

    [Fact, UT("GetFacilityOrdersAsync", 'B', "Cơ sở có 3 đơn", "page = 2, pageSize = 2", "200; trang 2 còn 1 đơn")]
    public async Task GetFacilityOrdersAsync_04()
    {
        var (o, f, p) = await Stocked();
        for (int i = 0; i < 3; i++) Is(await S.CreateOrderAsync((await User()).Id, new() { ProductId = p, Quantity = 1 }), 201);
        Assert.Single(Rows((await S.GetFacilityOrdersAsync(o, f, null, 2, 2)).Data));
    }
}

/// <summary>SkillRatingService.GetFlaggedAsync, GetQuestionsAsync, DeleteQuestionAsync</summary>
public class SkillRatingAdminGapTests(DbFixture fx) : TestBase(fx)
{
    ISkillRatingService S => Svc<ISkillRatingService>();

    async Task Flag(Guid userId, Guid sportId, string reason)
    {
        await using var db = Db();
        await db.SportRatings.Where(r => r.OwnerType == EloRules.OwnerUser && r.OwnerId == userId && r.SportCategoryId == sportId)
            .ExecuteUpdateAsync(x => x.SetProperty(r => r.IsFlagged, true).SetProperty(r => r.FlagReason, reason).SetProperty(r => r.FlaggedAt, DateTimeOffset.UtcNow));
    }

    [Fact, UT("GetFlaggedAsync", 'N', "Hồ sơ Elo của U ở môn S bị gắn cờ (lý do khai khống)", "sportCategoryId = S",
        "200; 1 dòng: tên U, môn S, lý do gắn cờ", "Success")]
    public async Task GetFlaggedAsync_01()
    {
        var s = await Sport(); var u = await User(); await Flag(u.Id, s.Id, "Thắng đậm liên tục");
        var r = await S.GetFlaggedAsync(s.Id); Is(r, 200, "Success");
        var row = Assert.Single(r.Data!);
        Assert.Equal(u.FullName, row.OwnerName); Assert.Equal(s.Name, row.SportName); Assert.Equal("Thắng đậm liên tục", row.FlagReason);
    }

    [Fact, UT("GetFlaggedAsync", 'B', "Môn S không có hồ sơ nào bị gắn cờ", "sportCategoryId = S", "200; danh sách rỗng", "Không có hồ sơ Elo nào bị gắn cờ")]
    public async Task GetFlaggedAsync_02() { var s = await Sport(); var r = await S.GetFlaggedAsync(s.Id); Is(r, 200, "Không có"); Assert.Empty(r.Data!); }

    [Fact, UT("GetFlaggedAsync", 'B', "Môn S có 3 hồ sơ bị gắn cờ", "page = 0, pageSize = 2", "200; page < 1 coi như trang 1, trả 2 dòng")]
    public async Task GetFlaggedAsync_03()
    {
        var s = await Sport();
        for (int i = 0; i < 3; i++) await Flag((await User()).Id, s.Id, "x");
        Assert.Equal(2, (await S.GetFlaggedAsync(s.Id, 0, 2)).Data!.Count);
    }

    [Fact, UT("GetQuestionsAsync", 'N', "Bộ câu hỏi khảo sát đã seed", "scoringRule = null", "200; có câu hỏi chung, kèm phiên bản form", "Success")]
    public async Task GetQuestionsAsync_01()
    {
        var r = await S.GetQuestionsAsync(null); Is(r, 200);
        Assert.Contains(r.Data!.Questions, q => q.ScoringRule == null);
    }

    [Fact, UT("GetQuestionsAsync", 'N', "", "scoringRule = common (chữ thường)", "200; chỉ câu hỏi chung (ScoringRule = null)")]
    public async Task GetQuestionsAsync_02()
    {
        var r = await S.GetQuestionsAsync("common"); Is(r, 200);
        Assert.NotEmpty(r.Data!.Questions); Assert.All(r.Data.Questions, q => Assert.Null(q.ScoringRule));
    }

    [Fact, UT("GetQuestionsAsync", 'A', "", "scoringRule = KHONG_CO (luật không có câu hỏi)", "200; danh sách rỗng")]
    public async Task GetQuestionsAsync_03() { var r = await S.GetQuestionsAsync("KHONG_CO"); Is(r, 200); Assert.Empty(r.Data!.Questions); }

    [Fact, UT("DeleteQuestionAsync", 'N', "Admin vừa thêm câu chung GAP_DEL", "questionId của câu GAP_DEL",
        "200; câu không còn trong danh sách; phiên bản form tăng", "Đã xóa câu hỏi. Khảo sát đã làm giữ nguyên điểm và Elo.")]
    public async Task DeleteQuestionAsync_01()
    {
        var admin = await User("Admin");
        Is(await S.CreateQuestionAsync(admin.Id, new()
        {
            Code = "GAP_DEL", Text = "Câu tạm", Type = "SINGLE_CHOICE", OrderIndex = 99,
            Options = new() { new() { Value = "A", Label = "a", Points = 0 }, new() { Value = "B", Label = "b", Points = 5 } }
        }), 201);
        var before = (await S.GetQuestionsAsync(null)).Data!;
        var id = before.Questions.Single(q => q.Code == "GAP_DEL").Id;
        Is(await S.DeleteQuestionAsync(admin.Id, id), 200, "Đã xóa câu hỏi");
        var after = (await S.GetQuestionsAsync(null)).Data!;
        Assert.DoesNotContain(after.Questions, q => q.Id == id);
        Assert.NotEqual(before.FormVersion, after.FormVersion);
    }

    [Fact, UT("DeleteQuestionAsync", 'A', "", "questionId không tồn tại", "404", "Không tìm thấy câu hỏi.")]
    public async Task DeleteQuestionAsync_02() => Is(await S.DeleteQuestionAsync((await User("Admin")).Id, Guid.NewGuid()), 404);
}

/// <summary>TournamentService.GetStandingsAsync, GetStaffAsync, RemoveStaffAsync, InviteAsync, GetInvitationsAsync, GetMyInvitationsAsync</summary>
public class TournamentGapTests(DbFixture fx) : TeamBase(fx)
{
    static AddTournamentStaffRequest Staff(string name = "Trọng tài A", string role = "REFEREE") => new() { FullName = name, Phone = "0912345678", Role = role };

    async Task<Guid> StaffId(Guid tour, string name) { await using var db = Db(); return await db.TournamentStaffs.Where(s => s.TournamentId == tour && s.FullName == name).Select(s => s.Id).FirstAsync(); }

    static List<JsonElement> Rows(object? data) => JsonSerializer.SerializeToElement(data).EnumerateArray().ToList();

    // ---------------- GetStandingsAsync
    [Fact, UT("GetStandingsAsync", 'N', "3 người, thể thức ROUND_ROBIN, đã đá 1 trận (3 - 1)", "tournamentId",
        "200; 1 bảng 3 dòng; hạng 1 là người thắng (1 trận, 1 thắng)", "Success")]
    public async Task GetStandingsAsync_01()
    {
        var (o, _, _, t) = await Tour(max: 8);
        for (int i = 0; i < 3; i++) Is(await Tours.RegisterTournamentAsync((await User()).Id, t, null), 200);
        Is(await Tours.GenerateBracketAsync(t, o.Id, false, "ROUND_ROBIN"), 200);
        BracketMatch m; await using (var db = Db()) m = await db.BracketMatches.AsNoTracking().FirstAsync(x => x.TournamentId == t && x.Participant1Id != null && x.Participant2Id != null);
        Is(await Tours.UpdateScoreAndAdvanceAsync(o.Id, m.Id, new() { ScoreP1 = 3, ScoreP2 = 1 }), 200);
        var r = await Tours.GetStandingsAsync(t); Is(r, 200, "Success");
        var rows = Assert.Single(Rows(r.Data)).GetProperty("rows").EnumerateArray().ToList();
        Assert.Equal(3, rows.Count);
        Assert.Equal(m.Participant1Id, rows[0].GetProperty("ParticipantId").GetGuid());
        Assert.Equal(1, rows[0].GetProperty("Won").GetInt32());
    }

    [Fact, UT("GetStandingsAsync", 'B', "Giải loại trực tiếp (không có vòng bảng)", "tournamentId", "200; danh sách rỗng", "Giải không có vòng bảng")]
    public async Task GetStandingsAsync_02() { var (_, _, _, t, _, _, _) = await Bracket(); Is(await Tours.GetStandingsAsync(t), 200, "không có vòng bảng"); }

    [Fact, UT("GetStandingsAsync", 'A', "", "tournamentId không tồn tại", "404", "Giải đấu không tồn tại.")]
    public async Task GetStandingsAsync_03() => Is(await Tours.GetStandingsAsync(Guid.NewGuid()), 404);

    // ---------------- GetStaffAsync
    [Fact, UT("GetStaffAsync", 'N', "Giải có 2 nhân sự: trọng tài và hậu cần", "Ban tổ chức xem", "200; 2 dòng, sắp theo vai trò; AssignedMatches = 0", "Success")]
    public async Task GetStaffAsync_01()
    {
        var (o, _, _, t) = await Tour();
        Is(await Tours.AddStaffAsync(o.Id, t, Staff("Trọng tài A")), 201);
        Is(await Tours.AddStaffAsync(o.Id, t, Staff("Hậu cần B", "OTHER")), 201);
        var rows = Rows((await Tours.GetStaffAsync(o.Id, t)).Data);
        Assert.Equal(new[] { "OTHER", "REFEREE" }, rows.Select(x => x.GetProperty("Role").GetString()));
        Assert.All(rows, x => Assert.Equal(0, x.GetProperty("AssignedMatches").GetInt32()));
    }

    [Fact, UT("GetStaffAsync", 'B', "Giải chưa có nhân sự", "Ban tổ chức xem", "200; danh sách rỗng", "Giải chưa có nhân sự")]
    public async Task GetStaffAsync_02() { var (o, _, _, t) = await Tour(); Is(await Tours.GetStaffAsync(o.Id, t), 200, "chưa có nhân sự"); }

    [Fact, UT("GetStaffAsync", 'A', "", "Người gọi không phải Ban tổ chức, không phải Admin", "403", "Bạn không có quyền quản lý giải đấu này.")]
    public async Task GetStaffAsync_03() { var (_, _, _, t) = await Tour(); Is(await Tours.GetStaffAsync((await User()).Id, t), 403); }

    [Fact, UT("GetStaffAsync", 'N', "", "Admin xem (isAdmin = true)", "200")]
    public async Task GetStaffAsync_04() { var (_, _, _, t) = await Tour(); Is(await Tours.GetStaffAsync((await User("Admin")).Id, t, true), 200); }

    [Fact, UT("GetStaffAsync", 'A', "", "tournamentId không tồn tại", "404", "Giải đấu không tồn tại.")]
    public async Task GetStaffAsync_05() => Is(await Tours.GetStaffAsync(Guid.NewGuid(), Guid.NewGuid()), 404);

    // ---------------- RemoveStaffAsync
    [Fact, UT("RemoveStaffAsync", 'N', "Giải có 1 trọng tài", "Ban tổ chức xóa trọng tài", "200; danh sách nhân sự còn 0", "Đã xóa nhân sự khỏi giải.")]
    public async Task RemoveStaffAsync_01()
    {
        var (o, _, _, t) = await Tour();
        Is(await Tours.AddStaffAsync(o.Id, t, Staff()), 201);
        Is(await Tours.RemoveStaffAsync(o.Id, t, await StaffId(t, "Trọng tài A")), 200, "Đã xóa");
        Assert.Empty(Rows((await Tours.GetStaffAsync(o.Id, t)).Data));
    }

    [Fact, UT("RemoveStaffAsync", 'A', "Trọng tài đã bị xóa", "Xóa lần 2", "404", "Không tìm thấy nhân sự.")]
    public async Task RemoveStaffAsync_02()
    {
        var (o, _, _, t) = await Tour();
        Is(await Tours.AddStaffAsync(o.Id, t, Staff()), 201);
        var id = await StaffId(t, "Trọng tài A");
        Is(await Tours.RemoveStaffAsync(o.Id, t, id), 200);
        Is(await Tours.RemoveStaffAsync(o.Id, t, id), 404, "nhân sự");
    }

    [Fact, UT("RemoveStaffAsync", 'A', "Giải có 1 trọng tài", "Người khác (không phải Ban tổ chức) xóa", "403")]
    public async Task RemoveStaffAsync_03()
    {
        var (o, _, _, t) = await Tour();
        Is(await Tours.AddStaffAsync(o.Id, t, Staff()), 201);
        Is(await Tours.RemoveStaffAsync((await User()).Id, t, await StaffId(t, "Trọng tài A")), 403);
    }

    [Fact, UT("RemoveStaffAsync", 'A', "Trọng tài thuộc giải khác", "staffId của giải khác", "404", "Không tìm thấy nhân sự.")]
    public async Task RemoveStaffAsync_04()
    {
        var (o, _, _, t) = await Tour(); var (o2, _, _, t2) = await Tour();
        Is(await Tours.AddStaffAsync(o2.Id, t2, Staff("Trọng tài X")), 201);
        Is(await Tours.RemoveStaffAsync(o.Id, t, await StaffId(t2, "Trọng tài X")), 404);
    }

    // ---------------- InviteAsync
    [Fact, UT("InviteAsync", 'N', "Giải nội bộ đã duyệt, đang mở đăng ký", "userId của U, lời nhắn", "201; lời mời PENDING; U nhận thông báo", "Đã gửi lời mời tới ...")]
    public async Task InviteAsync_01()
    {
        var (o, _, _, t) = await Tour(purpose: TournamentPurposes.Internal); var u = await User();
        var r = await Tours.InviteAsync(o.Id, t, new() { UserId = u.Id, Message = "Tham gia nhé" }); Is(r, 201, "Đã gửi lời mời");
        Assert.Equal(u.Id, r.Data!.InviteeId);
        await using var db = Db();
        Assert.True(await db.NotificationLogs.AnyAsync(n => n.UserId == u.Id && n.Title == "Lời mời tham gia giải nội bộ"));
    }

    [Fact, UT("InviteAsync", 'N', "Giải nội bộ", "Số điện thoại của U (dạng +84)", "201; mời đúng U")]
    public async Task InviteAsync_02()
    {
        var (o, _, _, t) = await Tour(purpose: TournamentPurposes.Internal); var u = await User();
        var r = await Tours.InviteAsync(o.Id, t, new() { Phone = "+84" + u.Phone[1..] }); Is(r, 201);
        Assert.Equal(u.Id, r.Data!.InviteeId);
    }

    [Fact, UT("InviteAsync", 'A', "Đã mời U, đang chờ phản hồi", "Mời U lần 2", "409", "Đã mời ..., đang chờ phản hồi.")]
    public async Task InviteAsync_03()
    {
        var (o, _, _, t) = await Tour(purpose: TournamentPurposes.Internal); var u = await User();
        Is(await Tours.InviteAsync(o.Id, t, new() { UserId = u.Id }), 201);
        Is(await Tours.InviteAsync(o.Id, t, new() { UserId = u.Id }), 409, "chờ phản hồi");
    }

    [Fact, UT("InviteAsync", 'A', "Giải giao lưu (không phải nội bộ)", "userId của U", "400", "Chỉ giải nội bộ mới mời người tham gia...")]
    public async Task InviteAsync_04() { var (o, _, _, t) = await Tour(); Is(await Tours.InviteAsync(o.Id, t, new() { UserId = (await User()).Id }), 400, "nội bộ"); }

    [Fact, UT("InviteAsync", 'A', "Giải nội bộ", "Người gọi không phải Ban tổ chức", "403", "Bạn không có quyền quản lý giải đấu này.")]
    public async Task InviteAsync_05()
    {
        var (_, _, _, t) = await Tour(purpose: TournamentPurposes.Internal);
        Is(await Tours.InviteAsync((await User()).Id, t, new() { UserId = (await User()).Id }), 403);
    }

    [Fact, UT("InviteAsync", 'A', "Giải nội bộ", "Ban tổ chức tự mời chính mình", "400", "Bạn là Ban tổ chức: tự đăng ký thi đấu bằng nút tham gia, không cần mời.")]
    public async Task InviteAsync_06() { var (o, _, _, t) = await Tour(purpose: TournamentPurposes.Internal); Is(await Tours.InviteAsync(o.Id, t, new() { UserId = o.Id }), 400, "Ban tổ chức"); }

    [Fact, UT("InviteAsync", 'A', "Giải nội bộ", "Không có userId, số điện thoại không tồn tại", "404", "Không tìm thấy vận động viên...")]
    public async Task InviteAsync_07() { var (o, _, _, t) = await Tour(purpose: TournamentPurposes.Internal); Is(await Tours.InviteAsync(o.Id, t, new() { Phone = "0300000000" }), 404); }

    [Fact, UT("InviteAsync", 'B', "Giải nội bộ", "Lời nhắn 501 ký tự", "400", "Lời nhắn tối đa 500 ký tự.")]
    public async Task InviteAsync_08()
    {
        var (o, _, _, t) = await Tour(purpose: TournamentPurposes.Internal);
        Is(await Tours.InviteAsync(o.Id, t, new() { UserId = (await User()).Id, Message = new string('a', 501) }), 400, "500 ký tự");
    }

    [Fact, UT("InviteAsync", 'A', "Giải nội bộ, bảng đấu cá nhân", "Chọn teamId", "400", "Bảng đấu cá nhân: mời theo người (userId hoặc phone), không chọn đội.")]
    public async Task InviteAsync_09() { var (o, _, _, t) = await Tour(purpose: TournamentPurposes.Internal); Is(await Tours.InviteAsync(o.Id, t, new() { TeamId = Guid.NewGuid() }), 400, "không chọn đội"); }

    [Fact, UT("InviteAsync", 'A', "", "tournamentId không tồn tại", "404", "Bảng đấu không tồn tại.")]
    public async Task InviteAsync_10() => Is(await Tours.InviteAsync(Guid.NewGuid(), Guid.NewGuid(), new() { UserId = Guid.NewGuid() }), 404);

    // ---------------- GetInvitationsAsync / GetMyInvitationsAsync
    [Fact, UT("GetInvitationsAsync", 'N', "Giải nội bộ đã mời 2 người", "Ban tổ chức xem", "200; 2 lời mời, mới nhất trước", "Success")]
    public async Task GetInvitationsAsync_01()
    {
        var (o, _, _, t) = await Tour(purpose: TournamentPurposes.Internal); var a = await User(); var b = await User();
        Is(await Tours.InviteAsync(o.Id, t, new() { UserId = a.Id }), 201);
        Is(await Tours.InviteAsync(o.Id, t, new() { UserId = b.Id }), 201);
        var r = await Tours.GetInvitationsAsync(o.Id, t); Is(r, 200);
        Assert.Equal(new[] { b.Id, a.Id }, r.Data!.Select(i => i.InviteeId));
    }

    [Fact, UT("GetInvitationsAsync", 'A', "Giải nội bộ", "Người gọi không phải Ban tổ chức", "403", "Bạn không có quyền quản lý giải đấu này.")]
    public async Task GetInvitationsAsync_02() { var (_, _, _, t) = await Tour(purpose: TournamentPurposes.Internal); Is(await Tours.GetInvitationsAsync((await User()).Id, t), 403); }

    [Fact, UT("GetInvitationsAsync", 'A', "", "tournamentId không tồn tại", "404", "Bảng đấu không tồn tại.")]
    public async Task GetInvitationsAsync_03() => Is(await Tours.GetInvitationsAsync(Guid.NewGuid(), Guid.NewGuid()), 404);

    [Fact, UT("GetMyInvitationsAsync", 'N', "U được mời vào 1 giải nội bộ", "status = pending (chữ thường)", "200; 1 lời mời PENDING", "Success")]
    public async Task GetMyInvitationsAsync_01()
    {
        var (o, _, _, t) = await Tour(purpose: TournamentPurposes.Internal); var u = await User();
        Is(await Tours.InviteAsync(o.Id, t, new() { UserId = u.Id }), 201);
        var r = await Tours.GetMyInvitationsAsync(u.Id, "pending"); Is(r, 200, "Success");
        Assert.Equal(t, Assert.Single(r.Data!).TournamentId);
    }

    [Fact, UT("GetMyInvitationsAsync", 'B', "U chưa có lời mời nào", "status = null", "200; danh sách rỗng", "Bạn chưa có lời mời giải đấu nào")]
    public async Task GetMyInvitationsAsync_02() { var r = await Tours.GetMyInvitationsAsync((await User()).Id, null); Is(r, 200, "chưa có lời mời"); Assert.Empty(r.Data!); }

    [Fact, UT("GetMyInvitationsAsync", 'A', "", "status = EXPIRED", "400", "status chỉ nhận: PENDING, ACCEPTED, DECLINED, CANCELLED.")]
    public async Task GetMyInvitationsAsync_03() => Is(await Tours.GetMyInvitationsAsync((await User()).Id, "EXPIRED"), 400, "status chỉ nhận");

    [Fact, UT("GetMyInvitationsAsync", 'N', "U có 1 lời mời PENDING", "status = ACCEPTED", "200; danh sách rỗng (lọc theo trạng thái)")]
    public async Task GetMyInvitationsAsync_04()
    {
        var (o, _, _, t) = await Tour(purpose: TournamentPurposes.Internal); var u = await User();
        Is(await Tours.InviteAsync(o.Id, t, new() { UserId = u.Id }), 201);
        Assert.Empty((await Tours.GetMyInvitationsAsync(u.Id, "ACCEPTED")).Data!);
    }
}

/// <summary>VoucherService.GetByIdAsync, ValidateAndUseVoucherAsync, IssueOwnerCancellationVouchersAsync</summary>
public class VoucherGapTests(DbFixture fx) : TestBase(fx)
{
    IVoucherService V => Svc<IVoucherService>();

    Task<Voucher> NewVoucher(Guid userId, string status = VoucherStatuses.Active, double days = 7, Guid? facility = null) => Add(new Voucher
    {
        Id = Guid.NewGuid(), UserId = userId, DiscountPercent = 10, Status = status, ExpiredDate = DateTimeOffset.UtcNow.AddDays(days), FacilityId = facility
    });

    /// <summary>Gọi ValidateAndUseVoucherAsync trong transaction như BookingService; trả kết quả và trạng thái voucher sau khi lưu</summary>
    async Task<(string? error, string status)> Use(Guid voucher, Guid user, Guid facility, bool tx = true)
    {
        using var scope = Fx.Provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var svc = scope.ServiceProvider.GetRequiredService<IVoucherService>();
        await using var t = tx ? await db.Database.BeginTransactionAsync() : null;
        var (_, error) = await svc.ValidateAndUseVoucherAsync(voucher, user, facility);
        if (t != null) { await db.SaveChangesAsync(); await t.CommitAsync(); }
        await using var check = Db();
        var v = await check.Vouchers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == voucher);
        return (error, v?.Status ?? "");
    }

    [Fact, UT("GetByIdAsync", 'N', "Voucher 10% của U còn hạn", "id voucher", "200; đúng người sở hữu, 10%, ACTIVE", "Success")]
    public async Task GetByIdAsync_01()
    {
        var u = await User(); var v = await NewVoucher(u.Id);
        var r = await V.GetByIdAsync(v.Id); Is(r, 200);
        Assert.Equal(u.Id, r.Data!.UserId); Assert.Equal(10, r.Data.DiscountPercent); Assert.Equal(VoucherStatuses.Active, r.Data.Status);
    }

    [Fact, UT("GetByIdAsync", 'A', "", "id không tồn tại", "404", "Không tìm thấy voucher")]
    public async Task GetByIdAsync_02() => Is(await V.GetByIdAsync(Guid.NewGuid()), 404);

    [Fact, UT("GetByIdAsync", 'A', "Voucher đã bị xóa", "id voucher", "404", "Không tìm thấy voucher")]
    public async Task GetByIdAsync_03()
    {
        var v = await NewVoucher((await User()).Id);
        await using (var db = Db()) { (await db.Vouchers.FindAsync(v.Id))!.IsDeleted = true; await db.SaveChangesAsync(); }
        Is(await V.GetByIdAsync(v.Id), 404);
    }

    [Fact, UT("ValidateAndUseVoucherAsync", 'N', "Voucher của U còn hạn, không giới hạn cơ sở; đang trong transaction", "voucherId, userId = U, facilityId bất kỳ",
        "Không lỗi; voucher chuyển USED sau khi lưu")]
    public async Task ValidateAndUseVoucherAsync_01()
    {
        var u = await User(); var v = await NewVoucher(u.Id);
        var (err, st) = await Use(v.Id, u.Id, Guid.NewGuid());
        Assert.Null(err); Assert.Equal(VoucherStatuses.Used, st);
    }

    [Fact, UT("ValidateAndUseVoucherAsync", 'A', "Không mở transaction", "voucher hợp lệ", "Lỗi; voucher giữ ACTIVE", "Voucher phải được xử lý trong transaction của Booking")]
    public async Task ValidateAndUseVoucherAsync_02()
    {
        var u = await User(); var v = await NewVoucher(u.Id);
        var (err, st) = await Use(v.Id, u.Id, Guid.NewGuid(), tx: false);
        Assert.Contains("transaction", err); Assert.Equal(VoucherStatuses.Active, st);
    }

    [Fact, UT("ValidateAndUseVoucherAsync", 'A', "Voucher của người khác", "userId = U", "Lỗi", "Voucher không thuộc quyền sở hữu của bạn")]
    public async Task ValidateAndUseVoucherAsync_03()
    {
        var v = await NewVoucher((await User()).Id);
        Assert.Contains("quyền sở hữu", (await Use(v.Id, (await User()).Id, Guid.NewGuid())).error);
    }

    [Fact, UT("ValidateAndUseVoucherAsync", 'A', "Voucher đã dùng (USED)", "voucher của U", "Lỗi", "Voucher không còn khả dụng")]
    public async Task ValidateAndUseVoucherAsync_04()
    {
        var u = await User(); var v = await NewVoucher(u.Id, VoucherStatuses.Used);
        Assert.Contains("không còn khả dụng", (await Use(v.Id, u.Id, Guid.NewGuid())).error);
    }

    [Fact, UT("ValidateAndUseVoucherAsync", 'B', "Voucher hết hạn 1 phút trước", "voucher của U", "Lỗi", "Voucher đã hết hạn")]
    public async Task ValidateAndUseVoucherAsync_05()
    {
        var u = await User(); var v = await NewVoucher(u.Id, days: -1.0 / 1440);
        Assert.Contains("hết hạn", (await Use(v.Id, u.Id, Guid.NewGuid())).error);
    }

    [Fact, UT("ValidateAndUseVoucherAsync", 'A', "Voucher đền bù chỉ dùng ở cơ sở F", "Đặt ở cơ sở khác F", "Lỗi; voucher giữ ACTIVE", "Voucher chỉ áp dụng khi đặt sân tại cơ sở đã hủy đơn của bạn")]
    public async Task ValidateAndUseVoucherAsync_06()
    {
        var u = await User(); var f = await Facility(await Owner()); var v = await NewVoucher(u.Id, facility: f.Id);
        var (err, st) = await Use(v.Id, u.Id, Guid.NewGuid());
        Assert.Contains("cơ sở đã hủy", err); Assert.Equal(VoucherStatuses.Active, st);
    }

    [Fact, UT("ValidateAndUseVoucherAsync", 'N', "Voucher đền bù chỉ dùng ở cơ sở F", "Đặt ở chính cơ sở F", "Không lỗi; voucher USED")]
    public async Task ValidateAndUseVoucherAsync_07()
    {
        var u = await User(); var f = await Facility(await Owner()); var v = await NewVoucher(u.Id, facility: f.Id);
        var (err, st) = await Use(v.Id, u.Id, f.Id);
        Assert.Null(err); Assert.Equal(VoucherStatuses.Used, st);
    }

    [Fact, UT("ValidateAndUseVoucherAsync", 'A', "", "voucherId = Guid.Empty", "Lỗi", "VoucherId hoặc UserId không hợp lệ")]
    public async Task ValidateAndUseVoucherAsync_08() => Assert.Contains("không hợp lệ", (await Use(Guid.Empty, (await User()).Id, Guid.NewGuid())).error);

    [Fact, UT("ValidateAndUseVoucherAsync", 'A', "", "voucherId không tồn tại", "Lỗi", "Không tìm thấy voucher")]
    public async Task ValidateAndUseVoucherAsync_09() => Assert.Contains("Không tìm thấy", (await Use(Guid.NewGuid(), (await User()).Id, Guid.NewGuid())).error);

    [Fact, UT("IssueOwnerCancellationVouchersAsync", 'N', "Đơn đặt sân ở cơ sở F", "bookingId, payerIds = [A, B, A, Guid.Empty]",
        "Trả [A, B]; sau khi lưu có 2 voucher OWNER_CANCEL ACTIVE, gắn cơ sở F và đơn")]
    public async Task IssueOwnerCancellationVouchersAsync_01()
    {
        var (_, f, c, _) = await Venue(); var host = await User(balance: 1_000_000); var sl = await Slot(c, Hour(48));
        Is(await Svc<IBookingService>().CreateBookingAsync(host.Id, new() { CourtSlotId = sl.Id }), 201);
        Guid booking; await using (var db = Db()) booking = await db.Bookings.Where(b => b.CourtSlotId == sl.Id).Select(b => b.Id).FirstAsync();
        var a = await User(); var b2 = await User();
        using (var scope = Fx.Provider.CreateScope())
        {
            var ids = await scope.ServiceProvider.GetRequiredService<IVoucherService>().IssueOwnerCancellationVouchersAsync(booking, new[] { a.Id, b2.Id, a.Id, Guid.Empty });
            Assert.Equal(new[] { a.Id, b2.Id }, ids);
            await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().SaveChangesAsync();
        }
        await using var check = Db();
        var vs = await check.Vouchers.AsNoTracking().Where(v => v.SourceBookingId == booking).ToListAsync();
        Assert.Equal(2, vs.Count);
        Assert.All(vs, v => { Assert.Equal(VoucherSources.OwnerCancel, v.Source); Assert.Equal(VoucherStatuses.Active, v.Status); Assert.Equal(f.Id, v.FacilityId); });
    }

    [Fact, UT("IssueOwnerCancellationVouchersAsync", 'B', "", "payerIds rỗng", "Trả danh sách rỗng, không tạo voucher")]
    public async Task IssueOwnerCancellationVouchersAsync_02()
    {
        var booking = Guid.NewGuid();
        using var scope = Fx.Provider.CreateScope();
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<IVoucherService>().IssueOwnerCancellationVouchersAsync(booking, Array.Empty<Guid>()));
        await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().SaveChangesAsync();
        await using var check = Db();
        Assert.False(await check.Vouchers.AnyAsync(v => v.SourceBookingId == booking));
    }
}

/// <summary>CloudinaryStorageService.UploadPrivateImageAsync, UploadDocumentAsync (không gọi mạng thật: chỉ kiểm tra cấu hình)</summary>
public class CloudinaryUploadGapTests
{
    [Fact, UT("UploadPrivateImageAsync", 'A', "Chưa cấu hình Cloudinary", "stream ảnh CCCD, cccd.jpg, thư mục kyc", "", "Chưa cấu hình Cloudinary (Cloudinary:CloudName, ApiKey, ApiSecret).", "InvalidOperationException")]
    public async Task UploadPrivateImageAsync_01() =>
        await Assert.ThrowsAsync<InvalidOperationException>(() => new CloudinaryStorageService(Cfg.Of()).UploadPrivateImageAsync(new MemoryStream(new byte[] { 1 }), "cccd.jpg", "kyc"));

    [Fact, UT("UploadPrivateImageAsync", 'B', "Có CloudName, ApiSecret nhưng thiếu ApiKey", "stream ảnh", "", "Chưa cấu hình Cloudinary ...", "InvalidOperationException")]
    public async Task UploadPrivateImageAsync_02() =>
        await Assert.ThrowsAsync<InvalidOperationException>(() => new CloudinaryStorageService(Cfg.Of(("Cloudinary:CloudName", "c"), ("Cloudinary:ApiSecret", "s"))).UploadPrivateImageAsync(new MemoryStream(new byte[] { 1 }), "a.jpg", "kyc"));

    [Fact, UT("UploadDocumentAsync", 'A', "Chưa cấu hình Cloudinary", "stream PDF, dieu-le.pdf", "", "Chưa cấu hình Cloudinary ...", "InvalidOperationException")]
    public async Task UploadDocumentAsync_01() =>
        await Assert.ThrowsAsync<InvalidOperationException>(() => new CloudinaryStorageService(Cfg.Of()).UploadDocumentAsync(new MemoryStream(new byte[] { 37, 80, 68, 70 }), "dieu-le.pdf", "tournament-docs"));

    [Fact, UT("UploadDocumentAsync", 'B', "Có CloudName, ApiKey nhưng thiếu ApiSecret", "stream PDF rỗng (0 byte)", "", "Chưa cấu hình Cloudinary ...", "InvalidOperationException")]
    public async Task UploadDocumentAsync_02() =>
        await Assert.ThrowsAsync<InvalidOperationException>(() => new CloudinaryStorageService(Cfg.Of(("Cloudinary:CloudName", "c"), ("Cloudinary:ApiKey", "k"))).UploadDocumentAsync(new MemoryStream(), "a.pdf", "docs"));
}

/// <summary>DemoDataSeedService.SeedAsync: mỗi lớp test có database riêng nên tách 3 lớp</summary>
public class DemoDataSeedDryRunTests(DbFixture fx) : TestBase(fx)
{
    [Fact, UT("SeedAsync", 'N', "Database chưa có dữ liệu mẫu", "dryRun = true", "200; có thống kê số bản ghi, ví mẫu khớp đối soát (WalletIssues = 0); rollback: không còn tài khoản mẫu")]
    public async Task SeedAsync_dryRun()
    {
        var r = await Svc<IDemoDataSeedService>().SeedAsync(Now, dryRun: true); Is(r, 200);
        Assert.NotEmpty(r.Data!.Counts); Assert.Equal(0, r.Data.WalletIssues);
        await using var db = Db();
        Assert.False(await db.Accounts.AnyAsync(a => a.Email == "owner.tuan@gmail.com"));
    }
}

public class DemoDataSeedRunTests(DbFixture fx) : TestBase(fx)
{
    [Fact, UT("SeedAsync", 'N', "Database chưa có dữ liệu mẫu", "dryRun = false, chạy 2 lần",
        "Lần 1: 200, có tài khoản owner.tuan@gmail.com, ví khớp; lần 2: 409 không tạo trùng", "Dữ liệu mẫu đã được seed trước đó ...")]
    public async Task SeedAsync_seedThenRepeat()
    {
        var r = await Svc<IDemoDataSeedService>().SeedAsync(Now); Is(r, 200);
        Assert.Equal(0, r.Data!.WalletIssues); Assert.NotEmpty(r.Data.SampleLogins);
        await using (var db = Db()) Assert.True(await db.Accounts.AnyAsync(a => a.Email == "owner.tuan@gmail.com"));
        Is(await Svc<IDemoDataSeedService>().SeedAsync(Now), 409, "đã được seed");
    }
}

public class DemoDataSeedClashTests(DbFixture fx) : TestBase(fx)
{
    [Fact, UT("SeedAsync", 'A', "Có tài khoản thật dùng SĐT 0938100001 (trùng tài khoản mẫu owner.tuan)", "dryRun = false",
        "409; không tạo dữ liệu mẫu", "Tài khoản \"...\" trùng tên đăng nhập / SĐT / email với dữ liệu mẫu, không thể seed.")]
    public async Task SeedAsync_clash()
    {
        var u = await User();
        await using (var db = Db()) { (await db.Accounts.FindAsync(u.Id))!.Phone = "0938100001"; await db.SaveChangesAsync(); }
        Is(await Svc<IDemoDataSeedService>().SeedAsync(Now), 409, "trùng");
    }
}
