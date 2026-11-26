using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Socials;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Luồng Cộng đồng sau khi sửa 26/11: tác giả xem bài bị ẩn, đếm bình luận, ẩn bình luận, chia sẻ giải, ảnh, kiểm duyệt</summary>
public class CommunityFixTests(DbFixture fx) : TeamBase(fx)
{
    ICommunityService C => Svc<ICommunityService>();
    IAdminCommunityService A => Svc<IAdminCommunityService>();

    async Task<(Guid author, Guid post)> NewPost(string? content = null)
    {
        var a = await User(); var r = await C.CreatePostAsync(a.Id, new() { Content = content ?? Uniq("Bài ") });
        Is(r, 201); return (a.Id, r.Data!.Id);
    }

    [Fact, UT("GetPostAsync", 'N', "Bài của tôi bị Admin ẩn", "Tác giả / người khác xem chi tiết, bình luận", "Tác giả 200 HIDDEN + lý do, xem được bình luận, không bình luận được; người khác 404")]
    public async Task GetPostAsync_authorSeesHidden()
    {
        var (author, post) = await NewPost(); var other = await User();
        Is(await C.CreateCommentAsync(other.Id, post, new() { Content = "Trước khi ẩn" }), 201);
        Is(await A.SetPostHiddenAsync((await User("Admin")).Id, post, true, "Spam"), 200);

        var mine = await C.GetPostAsync(post, author); Is(mine, 200);
        Assert.Equal("HIDDEN", mine.Data!.Status); Assert.Equal("Spam", mine.Data.HiddenReason);
        Is(await C.GetPostAsync(post, other.Id), 404);
        Is(await C.GetPostAsync(post, null), 404);
        Assert.Single((await C.GetCommentsAsync(post, author, 1, 10)).Data!.Items);
        Is(await C.GetCommentsAsync(post, other.Id, 1, 10), 404);
        Is(await C.CreateCommentAsync(author, post, new() { Content = "x" }), 404);
    }

    [Fact, UT("GetPostAsync", 'N', "Bài của tôi đã xóa", "Tác giả xem chi tiết", "200; status = DELETED")]
    public async Task GetPostAsync_authorSeesDeleted()
    {
        var (author, post) = await NewPost();
        Is(await C.DeletePostAsync(author, post), 200);
        Assert.Equal("DELETED", (await C.GetPostAsync(post, author)).Data!.Status);
    }

    [Fact, UT("GetFeedAsync", 'N', "Bài có 1 bình luận gốc + 1 câu trả lời", "Admin ẩn bình luận gốc", "commentCount 2 → 0 (câu trả lời của gốc bị ẩn không đếm)")]
    public async Task CommentCount_hiddenRootExcludesReplies()
    {
        var (author, post) = await NewPost(); var u = await User(); var v = await User();
        var root = (await C.CreateCommentAsync(u.Id, post, new() { Content = "Gốc" })).Data!.Id;
        Is(await C.CreateCommentAsync(v.Id, post, new() { Content = "Trả lời", ParentCommentId = root }), 201);
        Assert.Equal(2, (await C.GetPostAsync(post, null)).Data!.CommentCount);
        Is(await A.SetCommentHiddenAsync((await User("Admin")).Id, root, true, "Xúc phạm"), 200);
        Assert.Equal(0, (await C.GetPostAsync(post, null)).Data!.CommentCount);
        Assert.Equal(0, (await C.GetFeedAsync(new() { AuthorId = author }, null)).Data!.Items.Single().CommentCount);
    }

    [Fact, UT("GetCommentsAsync", 'N', "Bình luận của tôi bị Admin ẩn", "Người viết / người khác xem bình luận", "Người viết thấy status = HIDDEN + lý do, canEdit = false; người khác không thấy")]
    public async Task GetCommentsAsync_writerSeesHiddenComment()
    {
        var (_, post) = await NewPost(); var u = await User();
        var c = (await C.CreateCommentAsync(u.Id, post, new() { Content = "Xúc phạm" })).Data!.Id;
        Is(await A.SetCommentHiddenAsync((await User("Admin")).Id, c, true, "Ngôn từ thô tục"), 200);

        var mine = (await C.GetCommentsAsync(post, u.Id, 1, 10)).Data!.Items.Single();
        Assert.Equal("HIDDEN", mine.Status); Assert.Equal("Ngôn từ thô tục", mine.HiddenReason); Assert.False(mine.CanEdit);
        Assert.Empty((await C.GetCommentsAsync(post, (await User()).Id, 1, 10)).Data!.Items);
        Assert.Empty((await C.GetCommentsAsync(post, null, 1, 10)).Data!.Items);
    }

    [Fact, UT("GetFeedAsync", 'N', "Bài \"{k}abc\" và \"{k}%\"", "keyword = \"{k}%\"", "Chỉ ra bài có ký tự % thật")]
    public async Task GetFeedAsync_keywordEscapesWildcard()
    {
        var k = Uniq("kw"); await NewPost($"{k}abc"); var (_, literal) = await NewPost($"{k}% giảm giá");
        var items = (await C.GetFeedAsync(new() { Keyword = $"{k}%" }, null)).Data!.Items;
        Assert.Equal(literal, Assert.Single(items).Id);
        Assert.Equal(2, (await C.GetFeedAsync(new() { Keyword = k }, null)).Data!.Items.Count);
    }

    [Fact, UT("CreatePostAsync", 'A', "", "Gửi cả lfgCardId và tournamentId", "400", "Mỗi bài viết chỉ chia sẻ được 1 kèo hoặc 1 giải đấu.")]
    public async Task CreatePostAsync_lfgAndTournament() =>
        Is(await C.CreatePostAsync((await User()).Id, new() { Content = "x", LfgCardId = Guid.NewGuid(), TournamentId = Guid.NewGuid() }), 400, "1 kèo hoặc 1 giải");

    [Fact, UT("CreatePostAsync", 'N', "Giải đang mở, đã duyệt", "tournamentId", "201; sharedTournament có startDate, isJoinable = true")]
    public async Task CreatePostAsync_shareOpenTournament()
    {
        var (_, _, _, tour) = await Tour();
        var r = await C.CreatePostAsync((await User()).Id, new() { Content = "Đăng ký giải nhé", TournamentId = tour });
        Is(r, 201); Assert.True(r.Data!.SharedTournament!.IsJoinable); Assert.NotNull(r.Data.SharedTournament.StartDate);
    }

    [Fact, UT("CreatePostAsync", 'A', "Giải đã hủy", "tournamentId", "400", "Chỉ chia sẻ được giải đấu đang mở.")]
    public async Task CreatePostAsync_shareCancelledTournament()
    {
        var (_, _, _, tour) = await Tour();
        await using (var db = Db()) { (await db.Tournaments.FindAsync(tour))!.Status = TournamentStatus.CANCELLED; await db.SaveChangesAsync(); }
        Is(await C.CreatePostAsync((await User()).Id, new() { Content = "x", TournamentId = tour }), 400, "giải đấu đang mở");
    }

    [Fact, UT("CreatePostAsync", 'A', "", "mediaUrls là link ảnh ngoài hệ thống", "400", "Ảnh phải được tải lên qua hệ thống, không dùng link ảnh bên ngoài.")]
    public async Task CreatePostAsync_externalMedia() =>
        Is(await C.CreatePostAsync((await User()).Id, new() { Content = "x", MediaUrls = new() { "https://example.com/a.png" } }), 400, "tải lên qua hệ thống");

    [Fact, UT("UpdatePostAsync", 'N', "Bài cũ có ảnh link ngoài (dữ liệu trước khi chặn)", "Sửa nội dung, gửi lại đúng danh sách ảnh cũ + 1 ảnh mới trong kho", "200; ảnh cũ được giữ")]
    public async Task UpdatePostAsync_keepsExistingExternalMedia()
    {
        var (author, post) = await NewPost();
        await using (var db = Db()) { (await db.CommunityPosts.FindAsync(post))!.MediaUrls = new() { "https://example.com/old.png" }; await db.SaveChangesAsync(); }
        var r = await C.UpdatePostAsync(author, post, new() { Content = "Sửa", MediaUrls = new() { "https://example.com/old.png", "https://res.cloudinary.com/ut/new.png" } });
        Is(r, 200); Assert.Equal(2, r.Data!.MediaUrls.Count);
        Is(await C.UpdatePostAsync(author, post, new() { MediaUrls = new() { "https://example.com/other.png" } }), 400, "tải lên qua hệ thống");
    }

    [Fact, UT("SetPostHiddenAsync", 'N', "Bài đang hiện", "Admin ẩn rồi bỏ ẩn", "200; ghi 2 AuditLogs (HIDE / UNHIDE) và đẩy realtime 2 thông báo cho tác giả")]
    public async Task SetPostHiddenAsync_auditAndPush()
    {
        var admin = await User("Admin"); var (author, post) = await NewPost();
        Is(await A.SetPostHiddenAsync(admin.Id, post, true, "Spam"), 200);
        Is(await A.SetPostHiddenAsync(admin.Id, post, false, null), 200);
        Assert.Equal(2, Fakes.Pusher.Users.Count(u => u == author));
        await using var db = Db();
        var actions = await db.AuditLogs.Where(l => l.UserId == admin.Id && l.TableName == "CommunityPosts").Select(l => l.Action).ToListAsync();
        Assert.Contains(AuditTrail.HideCommunityPost, actions); Assert.Contains(AuditTrail.UnhideCommunityPost, actions);
    }

    [Fact, UT("SetCommentHiddenAsync", 'A', "Bình luận đã bị ẩn / đang hiện", "Ẩn lần 2; bỏ ẩn bình luận đang hiện", "409 / 409")]
    public async Task SetCommentHiddenAsync_sameState409()
    {
        var admin = await User("Admin"); var (_, post) = await NewPost();
        var c = (await C.CreateCommentAsync((await User()).Id, post, new() { Content = "x" })).Data!.Id;
        Is(await A.SetCommentHiddenAsync(admin.Id, c, false, null), 409, "không cần bỏ ẩn");
        Is(await A.SetCommentHiddenAsync(admin.Id, c, true, "x"), 200);
        Is(await A.SetCommentHiddenAsync(admin.Id, c, true, "x"), 409, "trước đó");
    }

    [Fact, UT("CreateReportAsync", 'A', "Bài viết / bình luận đang bị Admin ẩn", "Báo cáo bài; báo cáo bình luận", "400 / 400", "…đã bị ẩn do vi phạm, không cần báo cáo thêm.")]
    public async Task CreateReportAsync_hiddenContent()
    {
        var admin = await User("Admin"); var reports = Svc<IReportService>(); var reporter = await User();
        var (_, post) = await NewPost();
        var c = (await C.CreateCommentAsync((await User()).Id, post, new() { Content = "x" })).Data!.Id;
        Is(await A.SetCommentHiddenAsync(admin.Id, c, true, "x"), 200);
        Is(await reports.CreateReportAsync(reporter.Id, new() { TargetType = "POST_COMMENT", TargetObjectId = c, Reason = "x", Description = "x" }), 400, "đã bị ẩn");
        Is(await A.SetPostHiddenAsync(admin.Id, post, true, "x"), 200);
        Is(await reports.CreateReportAsync(reporter.Id, new() { TargetType = "COMMUNITY_POST", TargetObjectId = post, Reason = "x", Description = "x" }), 400, "đã bị ẩn");
    }

    [Fact, UT("AdminResolveReportAsync", 'N', "Báo cáo bài viết", "DeleteCommunityPost = true", "200; bài bị ẩn, thông báo cho tác giả được đẩy realtime")]
    public async Task AdminResolveReportAsync_pushesContentNotification()
    {
        var reports = Svc<IReportService>(); var (author, post) = await NewPost();
        var r = await reports.CreateReportAsync((await User()).Id, new() { TargetType = "COMMUNITY_POST", TargetObjectId = post, Reason = "SPAM_OR_INAPPROPRIATE_POST", Description = "x" });
        Is(r, 201);
        Is(await reports.AdminResolveReportAsync((await User("Admin")).Id, r.Data!.Id, new() { Decision = "RESOLVE_NO_REFUND", AdminNote = "Spam", DeleteCommunityPost = true }), 200);
        Assert.Contains(author, Fakes.Pusher.Users);
    }
}
