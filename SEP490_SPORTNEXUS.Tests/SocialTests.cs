using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Implementations;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using Xunit;

namespace SportNexus.ServiceTests;

public class CommunityServiceTests(DbFixture fx) : TestBase(fx)
{
    ICommunityService S => Svc<ICommunityService>();

    async Task<(Account author, Guid post)> Post(string? content = null)
    {
        var a = await User(); var r = await S.CreatePostAsync(a.Id, new() { Content = content ?? Uniq("Bài viết ") });
        Is(r, 201); return (a, r.Data!.Id);
    }

    // ---------------- CreatePostAsync
    [Fact, UT("CreatePostAsync", 'N', "Người chơi đăng nhập", "Content hợp lệ, 2 ảnh https", "201", "Đăng bài thành công.")]
    public async Task CreatePostAsync_01() { var a = await User(); Is(await S.CreatePostAsync(a.Id, new() { Content = "Tìm bạn đá bóng", MediaUrls = new() { "https://res.cloudinary.com/ut/a.png", "https://res.cloudinary.com/ut/b.png" } }), 201, "Đăng bài"); }

    [Fact, UT("CreatePostAsync", 'N', "Có kèo LFG đang mở", "Content, LfgCardId", "201; bài viết đính kèm kèo", "Đăng bài thành công.")]
    public async Task CreatePostAsync_02()
    {
        var (_, _, c, _) = await Venue(); var h = await User(balance: 1_000_000); var sl = await Slot(c, Hour(72));
        var card = (await Svc<ILfgService>().CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SlotsNeeded = 2 })).Data!.Id;
        Is(await S.CreatePostAsync(h.Id, new() { Content = "Vào kèo nhé", LfgCardId = card }), 201);
    }

    [Fact, UT("CreatePostAsync", 'A', "", "Content = \"\"", "400", "Nội dung bài viết không được để trống.")]
    public async Task CreatePostAsync_03() { var a = await User(); Is(await S.CreatePostAsync(a.Id, new() { Content = "" }), 400, "không được để trống"); }

    [Fact, UT("CreatePostAsync", 'B', "", "Content 5001 ký tự", "400", "Nội dung bài viết tối đa 5000 ký tự.")]
    public async Task CreatePostAsync_04() { var a = await User(); Is(await S.CreatePostAsync(a.Id, new() { Content = new string('a', 5001) }), 400, "5000"); }

    [Fact, UT("CreatePostAsync", 'B', "", "11 ảnh", "400", "Mỗi bài viết tối đa 10 ảnh.")]
    public async Task CreatePostAsync_05() { var a = await User(); Is(await S.CreatePostAsync(a.Id, new() { Content = "x", MediaUrls = Enumerable.Range(0, 11).Select(i => $"https://img/{i}.png").ToList() }), 400, "10 ảnh"); }

    [Fact, UT("CreatePostAsync", 'A', "", "MediaUrls = [\"ftp://a\"]", "400", "Link ảnh không hợp lệ (phải là http/https).")]
    public async Task CreatePostAsync_06() { var a = await User(); Is(await S.CreatePostAsync(a.Id, new() { Content = "x", MediaUrls = new() { "ftp://a" } }), 400, "Link ảnh"); }

    [Fact, UT("CreatePostAsync", 'A', "", "SportCategoryId không tồn tại", "404", "Không tìm thấy môn thể thao.")]
    public async Task CreatePostAsync_07() { var a = await User(); Is(await S.CreatePostAsync(a.Id, new() { Content = "x", SportCategoryId = Guid.NewGuid() }), 404, "môn thể thao"); }

    [Fact, UT("CreatePostAsync", 'A', "", "LfgCardId không tồn tại", "404", "Không tìm thấy kèo LFG.")]
    public async Task CreatePostAsync_08() { var a = await User(); Is(await S.CreatePostAsync(a.Id, new() { Content = "x", LfgCardId = Guid.NewGuid() }), 404, "kèo LFG"); }

    [Fact, UT("CreatePostAsync", 'A', "Kèo đã hủy", "LfgCardId = kèo đó", "400", "Chỉ chia sẻ được kèo đang mở, còn suất và chưa tới giờ chơi.")]
    public async Task CreatePostAsync_09()
    {
        var (_, _, c, _) = await Venue(); var h = await User(balance: 1_000_000); var sl = await Slot(c, Hour(72)); var lfg = Svc<ILfgService>();
        var card = (await lfg.CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SlotsNeeded = 2 })).Data!.Id; await lfg.CancelAsync(h.Id, card, null);
        Is(await S.CreatePostAsync(h.Id, new() { Content = "x", LfgCardId = card }), 400, "kèo đang mở");
    }

    [Fact, UT("CreatePostAsync", 'A', "", "TournamentId không tồn tại", "404", "Không tìm thấy giải đấu.")]
    public async Task CreatePostAsync_10() { var a = await User(); Is(await S.CreatePostAsync(a.Id, new() { Content = "x", TournamentId = Guid.NewGuid() }), 404, "giải đấu"); }

    // ---------------- GetFeedAsync / GetPostAsync
    [Fact, UT("GetFeedAsync", 'N', "Tác giả A có 1 bài", "AuthorId = A, SortBy = newest", "200 + 1 bài", "Success")]
    public async Task GetFeedAsync_01() { var (a, _) = await Post(); var r = await S.GetFeedAsync(new() { AuthorId = a.Id, SortBy = "newest" }, null); Is(r, 200); Assert.Single(r.Data!.Items); }

    [Fact, UT("GetFeedAsync", 'N', "Có bài chứa từ khóa", "Keyword, SortBy = hot", "200 + bài đó", "Success")]
    public async Task GetFeedAsync_02() { var kw = Uniq("kw"); await Post($"Bài {kw}"); var r = await S.GetFeedAsync(new() { Keyword = kw, SortBy = "hot" }, null); Assert.Single(r.Data!.Items); }

    [Fact, UT("GetFeedAsync", 'A', "", "SortBy = \"top\"", "400", "sortBy chỉ nhận: newest, hot.")]
    public async Task GetFeedAsync_03() => Is(await S.GetFeedAsync(new() { SortBy = "top" }, null), 400);

    [Fact, UT("GetFeedAsync", 'B', "", "Keyword không khớp", "200 + rỗng", "Chưa có bài viết nào")]
    public async Task GetFeedAsync_04() => Is(await S.GetFeedAsync(new() { Keyword = Uniq("zz") }, null), 200, "Chưa có bài viết");

    [Fact, UT("GetPostAsync", 'N', "Bài viết tồn tại", "postId", "200 + bài viết", "Success")]
    public async Task GetPostAsync_01() { var (a, p) = await Post(); Is(await S.GetPostAsync(p, a.Id), 200); }

    [Fact, UT("GetPostAsync", 'A', "Bài viết đã xóa", "postId", "404", "Không tìm thấy bài viết hoặc bài đã bị gỡ.")]
    public async Task GetPostAsync_02() { var (a, p) = await Post(); await S.DeletePostAsync(a.Id, p); Is(await S.GetPostAsync(p, null), 404); }

    // ---------------- UpdatePostAsync / DeletePostAsync
    [Fact, UT("UpdatePostAsync", 'N', "Bài của chính mình", "Content mới", "200", "Cập nhật bài viết thành công.")]
    public async Task UpdatePostAsync_01() { var (a, p) = await Post(); Is(await S.UpdatePostAsync(a.Id, p, new() { Content = "Nội dung mới" }), 200, "Cập nhật"); }

    [Fact, UT("UpdatePostAsync", 'N', "Bài có môn thể thao", "ClearSportCategory = true", "200", "Cập nhật bài viết thành công.")]
    public async Task UpdatePostAsync_02() { var (a, p) = await Post(); Is(await S.UpdatePostAsync(a.Id, p, new() { ClearSportCategory = true }), 200); }

    [Fact, UT("UpdatePostAsync", 'A', "Bài của người khác", "Content mới", "403", "Bạn chỉ có thể sửa bài viết của chính mình.")]
    public async Task UpdatePostAsync_03() { var (_, p) = await Post(); Is(await S.UpdatePostAsync((await User()).Id, p, new() { Content = "x" }), 403); }

    [Fact, UT("UpdatePostAsync", 'A', "Bài của chính mình", "Không truyền trường nào", "400", "Vui lòng nhập thông tin cần sửa.")]
    public async Task UpdatePostAsync_04() { var (a, p) = await Post(); Is(await S.UpdatePostAsync(a.Id, p, new()), 400, "thông tin cần sửa"); }

    [Fact, UT("UpdatePostAsync", 'A', "Bài của chính mình", "Content = \"  \"", "400", "Nội dung bài viết không được để trống.")]
    public async Task UpdatePostAsync_05() { var (a, p) = await Post(); Is(await S.UpdatePostAsync(a.Id, p, new() { Content = "  " }), 400, "để trống"); }

    [Fact, UT("UpdatePostAsync", 'A', "Bài của chính mình", "MediaUrls = [\"abc\"]", "400", "Link ảnh không hợp lệ (phải là http/https).")]
    public async Task UpdatePostAsync_06() { var (a, p) = await Post(); Is(await S.UpdatePostAsync(a.Id, p, new() { MediaUrls = new() { "abc" } }), 400, "Link ảnh"); }

    [Fact, UT("UpdatePostAsync", 'A', "Bài của chính mình", "SportCategoryId không tồn tại", "404", "Không tìm thấy môn thể thao.")]
    public async Task UpdatePostAsync_07() { var (a, p) = await Post(); Is(await S.UpdatePostAsync(a.Id, p, new() { SportCategoryId = Guid.NewGuid() }), 404); }

    [Fact, UT("UpdatePostAsync", 'A', "", "postId không tồn tại", "404", "Không tìm thấy bài viết hoặc bài đã bị gỡ.")]
    public async Task UpdatePostAsync_08() => Is(await S.UpdatePostAsync((await User()).Id, Guid.NewGuid(), new() { Content = "x" }), 404);

    [Fact, UT("DeletePostAsync", 'N', "Bài của chính mình", "postId", "200", "Đã xóa bài viết.")]
    public async Task DeletePostAsync_01() { var (a, p) = await Post(); Is(await S.DeletePostAsync(a.Id, p), 200, "Đã xóa"); }

    [Fact, UT("DeletePostAsync", 'A', "Bài của người khác", "postId", "403", "Bạn chỉ có thể xóa bài viết của chính mình.")]
    public async Task DeletePostAsync_02() { var (_, p) = await Post(); Is(await S.DeletePostAsync((await User()).Id, p), 403); }

    [Fact, UT("DeletePostAsync", 'A', "", "postId không tồn tại", "404", "Không tìm thấy bài viết.")]
    public async Task DeletePostAsync_03() => Is(await S.DeletePostAsync((await User()).Id, Guid.NewGuid()), 404);

    // ---------------- UploadImageAsync
    static Stream Img() => new MemoryStream(new byte[] { 1, 2, 3 });

    [Fact, UT("UploadImageAsync", 'N', "", "a.jpg 3 byte, image/jpeg", "201 + Url ảnh", "Tải ảnh lên thành công.")]
    public async Task UploadImageAsync_01() { var r = await S.UploadImageAsync((await User()).Id, Img(), "a.jpg", "image/jpeg", 3); Is(r, 201); Assert.False(string.IsNullOrEmpty(r.Data!.Url)); }

    [Fact, UT("UploadImageAsync", 'B', "", "length = 0", "400", "Vui lòng chọn ảnh để tải lên.")]
    public async Task UploadImageAsync_02() => Is(await S.UploadImageAsync((await User()).Id, Img(), "a.jpg", "image/jpeg", 0), 400);

    [Fact, UT("UploadImageAsync", 'B', "", "length = 5MB + 1", "400", "Ảnh không được vượt quá 5MB.")]
    public async Task UploadImageAsync_03() => Is(await S.UploadImageAsync((await User()).Id, Img(), "a.jpg", "image/jpeg", 5 * 1024 * 1024 + 1), 400, "5MB");

    [Fact, UT("UploadImageAsync", 'A', "", "contentType = image/gif", "400", "Chỉ hỗ trợ ảnh định dạng JPG, PNG hoặc WEBP.")]
    public async Task UploadImageAsync_04() => Is(await S.UploadImageAsync((await User()).Id, Img(), "a.gif", "image/gif", 3), 400, "JPG");

    [Fact, UT("UploadImageAsync", 'A', "Dịch vụ lưu ảnh lỗi", "a.jpg hợp lệ", "500", "Tải ảnh lên thất bại, vui lòng thử lại sau.")]
    public async Task UploadImageAsync_05() { Fakes.Storage.Fail = true; try { Is(await S.UploadImageAsync((await User()).Id, Img(), "a.jpg", "image/jpeg", 3), 500); } finally { Fakes.Storage.Fail = false; } }

    // ---------------- LikeAsync / UnlikeAsync
    [Fact, UT("LikeAsync", 'N', "Bài của người khác", "Thích", "200; likeCount = 1, thông báo tác giả", "Đã thích bài viết.")]
    public async Task LikeAsync_01() { var (_, p) = await Post(); Is(await S.LikeAsync((await User()).Id, p), 200, "Đã thích"); }

    [Fact, UT("LikeAsync", 'A', "Đã thích bài", "Thích lần 2", "409", "Bạn đã thích bài viết này.")]
    public async Task LikeAsync_02() { var (_, p) = await Post(); var u = await User(); await S.LikeAsync(u.Id, p); Is(await S.LikeAsync(u.Id, p), 409); }

    [Fact, UT("LikeAsync", 'N', "Đã thích rồi bỏ thích", "Thích lại", "200", "Đã thích bài viết.")]
    public async Task LikeAsync_03() { var (_, p) = await Post(); var u = await User(); await S.LikeAsync(u.Id, p); await S.UnlikeAsync(u.Id, p); Is(await S.LikeAsync(u.Id, p), 200); }

    [Fact, UT("LikeAsync", 'A', "", "postId không tồn tại", "404", "Không tìm thấy bài viết hoặc bài đã bị gỡ.")]
    public async Task LikeAsync_04() => Is(await S.LikeAsync((await User()).Id, Guid.NewGuid()), 404);

    [Fact, UT("UnlikeAsync", 'N', "Đã thích bài", "Bỏ thích", "200; likeCount = 0", "Đã bỏ thích bài viết.")]
    public async Task UnlikeAsync_01() { var (_, p) = await Post(); var u = await User(); await S.LikeAsync(u.Id, p); Is(await S.UnlikeAsync(u.Id, p), 200, "bỏ thích"); }

    [Fact, UT("UnlikeAsync", 'A', "Chưa thích bài", "Bỏ thích", "404", "Bạn chưa thích bài viết này.")]
    public async Task UnlikeAsync_02() { var (_, p) = await Post(); Is(await S.UnlikeAsync((await User()).Id, p), 404, "chưa thích"); }

    // ---------------- Comments
    [Fact, UT("CreateCommentAsync", 'N', "Bài của người khác", "Content = \"Hay quá\"", "201; thông báo tác giả", "Đã bình luận.")]
    public async Task CreateCommentAsync_01() { var (_, p) = await Post(); Is(await S.CreateCommentAsync((await User()).Id, p, new() { Content = "Hay quá" }), 201, "Đã bình luận"); }

    [Fact, UT("CreateCommentAsync", 'N', "Có bình luận C", "ParentCommentId = C (trả lời)", "201", "Đã bình luận.")]
    public async Task CreateCommentAsync_02() { var (_, p) = await Post(); var c = await S.CreateCommentAsync((await User()).Id, p, new() { Content = "A" }); Is(await S.CreateCommentAsync((await User()).Id, p, new() { Content = "B", ParentCommentId = c.Data!.Id }), 201); }

    [Fact, UT("CreateCommentAsync", 'A', "", "Content rỗng", "400", "Nội dung bình luận không được để trống.")]
    public async Task CreateCommentAsync_03() { var (_, p) = await Post(); Is(await S.CreateCommentAsync((await User()).Id, p, new() { Content = "" }), 400); }

    [Fact, UT("CreateCommentAsync", 'B', "", "Content 1001 ký tự", "400", "Bình luận tối đa 1000 ký tự.")]
    public async Task CreateCommentAsync_04() { var (_, p) = await Post(); Is(await S.CreateCommentAsync((await User()).Id, p, new() { Content = new string('c', 1001) }), 400, "1000"); }

    [Fact, UT("CreateCommentAsync", 'A', "", "ParentCommentId không tồn tại", "404", "Không tìm thấy bình luận cần trả lời.")]
    public async Task CreateCommentAsync_05() { var (_, p) = await Post(); Is(await S.CreateCommentAsync((await User()).Id, p, new() { Content = "x", ParentCommentId = Guid.NewGuid() }), 404, "cần trả lời"); }

    [Fact, UT("CreateCommentAsync", 'A', "", "postId không tồn tại", "404", "Không tìm thấy bài viết hoặc bài đã bị gỡ.")]
    public async Task CreateCommentAsync_06() => Is(await S.CreateCommentAsync((await User()).Id, Guid.NewGuid(), new() { Content = "x" }), 404);

    [Fact, UT("GetCommentsAsync", 'N', "Bài có 1 bình luận", "page 1", "200 + 1 bình luận", "Success")]
    public async Task GetCommentsAsync_01() { var (_, p) = await Post(); await S.CreateCommentAsync((await User()).Id, p, new() { Content = "x" }); Is(await S.GetCommentsAsync(p, null, 1, 20), 200, "Success"); }

    [Fact, UT("GetCommentsAsync", 'B', "Bài chưa có bình luận", "page 1", "200 + rỗng", "Chưa có bình luận nào")]
    public async Task GetCommentsAsync_02() { var (_, p) = await Post(); Is(await S.GetCommentsAsync(p, null, 1, 20), 200, "Chưa có bình luận"); }

    [Fact, UT("GetCommentsAsync", 'A', "", "postId không tồn tại", "404", "Không tìm thấy bài viết hoặc bài đã bị gỡ.")]
    public async Task GetCommentsAsync_03() => Is(await S.GetCommentsAsync(Guid.NewGuid(), null, 1, 20), 404);

    async Task<(Account author, Guid post, Account commenter, Guid comment)> Comment()
    {
        var (a, p) = await Post(); var u = await User(); var c = await S.CreateCommentAsync(u.Id, p, new() { Content = "Bình luận" });
        return (a, p, u, c.Data!.Id);
    }

    [Fact, UT("UpdateCommentAsync", 'N', "Bình luận của chính mình", "Content mới", "200", "Đã sửa bình luận.")]
    public async Task UpdateCommentAsync_01() { var (_, _, u, c) = await Comment(); Is(await S.UpdateCommentAsync(u.Id, c, new() { Content = "Sửa" }), 200, "Đã sửa"); }

    [Fact, UT("UpdateCommentAsync", 'N', "Bình luận của mình, vừa đăng", "Sửa nội dung", "200; IsEdited = true, lịch sử có nội dung cũ", "Đã sửa bình luận.")]
    public async Task UpdateCommentAsync_history()
    {
        var (_, p, u, c) = await Comment();
        var r = await S.UpdateCommentAsync(u.Id, c, new() { Content = "Đã sửa" }); Is(r, 200); Assert.True(r.Data!.IsEdited); Assert.True(r.Data.CanEdit);
        var h = await S.GetEditHistoryAsync("COMMENT", c, null); Is(h, 200); Assert.Equal("Bình luận", Assert.Single(h.Data!).OldContent);
        var list = await S.GetCommentsAsync(p, null, 1, 10); Assert.True(list.Data!.Items.Single(x => x.Id == c).IsEdited);
    }

    [Fact, UT("UpdateCommentAsync", 'A', "Bình luận đăng 16 phút trước", "Sửa nội dung", "400", "Chỉ sửa được bình luận trong 15 phút sau khi đăng.")]
    public async Task UpdateCommentAsync_after15Minutes()
    {
        var (_, _, u, c) = await Comment();
        await using (var db = Db()) { (await db.PostComments.FindAsync(c))!.CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-16); await db.SaveChangesAsync(); }
        Is(await S.UpdateCommentAsync(u.Id, c, new() { Content = "Sửa muộn" }), 400, "15 phút");
    }

    [Fact, UT("UpdatePostAsync", 'N', "Bài viết của mình", "Sửa nội dung 2 lần", "200; IsEdited = true, lịch sử 2 bản cũ (mới nhất trước)")]
    public async Task UpdatePostAsync_history()
    {
        var (a, p) = await Post("Bản 1");
        Is(await S.UpdatePostAsync(a.Id, p, new() { Content = "Bản 2" }), 200);
        var r = await S.UpdatePostAsync(a.Id, p, new() { Content = "Bản 3" }); Is(r, 200); Assert.True(r.Data!.IsEdited);
        var h = (await S.GetEditHistoryAsync("POST", p, null)).Data!;
        Assert.Equal(new[] { "Bản 2", "Bản 1" }, h.Select(x => x.OldContent).ToArray());
    }

    [Fact, UT("GetFeedAsync", 'N', "Tôi có 1 bài đang hiện, 1 bài đã xóa", "Bài viết của tôi, IncludeRemoved = true", "200; 2 bài, bài đã xóa Status = DELETED; không IncludeRemoved: 1 bài")]
    public async Task GetFeedAsync_myRemoved()
    {
        var (a, p1) = await Post(); var p2 = (await S.CreatePostAsync(a.Id, new() { Content = "Sẽ xóa" })).Data!.Id;
        Is(await S.DeletePostAsync(a.Id, p2), 200);
        var all = (await S.GetFeedAsync(new() { AuthorId = a.Id, IncludeRemoved = true }, a.Id)).Data!.Items;
        Assert.Equal(2, all.Count); Assert.Equal("DELETED", all.Single(x => x.Id == p2).Status); Assert.Equal("ACTIVE", all.Single(x => x.Id == p1).Status);
        Assert.Single((await S.GetFeedAsync(new() { AuthorId = a.Id }, a.Id)).Data!.Items);
        Assert.Single((await S.GetFeedAsync(new() { AuthorId = a.Id, IncludeRemoved = true }, (await User()).Id)).Data!.Items);
        Is(await S.GetEditHistoryAsync("POST", p2, a.Id), 200); Is(await S.GetEditHistoryAsync("POST", p2, null), 404);
    }

    [Fact, UT("UpdateCommentAsync", 'A', "Bình luận của người khác", "Content mới", "403", "Bạn chỉ có thể sửa bình luận của chính mình.")]
    public async Task UpdateCommentAsync_02() { var (a, _, _, c) = await Comment(); Is(await S.UpdateCommentAsync(a.Id, c, new() { Content = "Sửa" }), 403); }

    [Fact, UT("UpdateCommentAsync", 'B', "Bình luận của chính mình", "Content 1001 ký tự", "400", "Bình luận tối đa 1000 ký tự.")]
    public async Task UpdateCommentAsync_03() { var (_, _, u, c) = await Comment(); Is(await S.UpdateCommentAsync(u.Id, c, new() { Content = new string('c', 1001) }), 400); }

    [Fact, UT("UpdateCommentAsync", 'A', "", "commentId không tồn tại", "404", "Không tìm thấy bình luận.")]
    public async Task UpdateCommentAsync_04() => Is(await S.UpdateCommentAsync((await User()).Id, Guid.NewGuid(), new() { Content = "x" }), 404);

    [Fact, UT("DeleteCommentAsync", 'N', "Bình luận của chính mình", "commentId", "200", "Đã xóa bình luận.")]
    public async Task DeleteCommentAsync_01() { var (_, _, u, c) = await Comment(); Is(await S.DeleteCommentAsync(u.Id, c), 200, "Đã xóa bình luận"); }

    [Fact, UT("DeleteCommentAsync", 'N', "Bình luận có 1 câu trả lời, trong bài của tác giả A", "A xóa bình luận", "200; xóa cả câu trả lời", "Đã xóa bình luận và 1 câu trả lời.")]
    public async Task DeleteCommentAsync_02() { var (a, p, _, c) = await Comment(); await S.CreateCommentAsync((await User()).Id, p, new() { Content = "rep", ParentCommentId = c }); Is(await S.DeleteCommentAsync(a.Id, c), 200, "1 câu trả lời"); }

    [Fact, UT("DeleteCommentAsync", 'A', "Bình luận của người khác trong bài của người khác", "Người thứ ba xóa", "403", "Bạn chỉ có thể xóa bình luận của mình hoặc bình luận trong bài viết của mình.")]
    public async Task DeleteCommentAsync_03() { var (_, _, _, c) = await Comment(); Is(await S.DeleteCommentAsync((await User()).Id, c), 403); }

    [Fact, UT("DeleteCommentAsync", 'A', "", "commentId không tồn tại", "404", "Không tìm thấy bình luận.")]
    public async Task DeleteCommentAsync_04() => Is(await S.DeleteCommentAsync((await User()).Id, Guid.NewGuid()), 404);
}

public class NotificationServiceTests(DbFixture fx) : TestBase(fx)
{
    INotificationService S => Svc<INotificationService>();

    async Task<Guid> Notify(Guid user, string type = NotificationTypes.Lfg)
    {
        await S.SendAndLogNotificationAsync(user, "Tiêu đề", "Nội dung", type);
        await using var db = Db(); return await db.NotificationLogs.Where(n => n.UserId == user).OrderByDescending(n => n.CreatedAt).Select(n => n.Id).FirstAsync();
    }

    [Fact, UT("SendAndLogNotificationAsync", 'N', "Người chơi chưa tắt nhóm LFG", "type = LFG", "Lưu 1 thông báo, đẩy realtime")]
    public async Task SendAndLogNotificationAsync_01() { var u = await User(); await S.SendAndLogNotificationAsync(u.Id, "T", "B", NotificationTypes.Lfg); await using var db = Db(); Assert.Equal(1, await db.NotificationLogs.CountAsync(n => n.UserId == u.Id)); }

    [Fact, UT("SendAndLogNotificationAsync", 'N', "Người chơi đã tắt nhóm LFG", "type = LFG", "Không lưu thông báo")]
    public async Task SendAndLogNotificationAsync_02() { var u = await User(); await S.UpdateSettingsAsync(u.Id, new() { DisabledTypes = new() { "LFG" } }); await S.SendAndLogNotificationAsync(u.Id, "T", "B", NotificationTypes.Lfg); await using var db = Db(); Assert.Equal(0, await db.NotificationLogs.CountAsync(n => n.UserId == u.Id)); }

    [Fact, UT("SendAndLogNotificationAsync", 'B', "Người chơi tắt nhóm LFG", "type = WALLET (bắt buộc)", "Vẫn lưu thông báo")]
    public async Task SendAndLogNotificationAsync_03() { var u = await User(); await S.UpdateSettingsAsync(u.Id, new() { DisabledTypes = new() { "LFG" } }); await S.SendAndLogNotificationAsync(u.Id, "T", "B", NotificationTypes.Wallet); await using var db = Db(); Assert.Equal(1, await db.NotificationLogs.CountAsync(n => n.UserId == u.Id)); }

    [Fact, UT("GetMyNotificationsAsync", 'N', "Có 2 thông báo (1 LFG, 1 TEAM)", "Type = LFG", "200 + 1 thông báo", "Success")]
    public async Task GetMyNotificationsAsync_01() { var u = await User(); await Notify(u.Id); await Notify(u.Id, NotificationTypes.Team); var r = await S.GetMyNotificationsAsync(u.Id, new() { Type = "LFG" }); Is(r, 200); Assert.Single(r.Data!.Items); }

    [Fact, UT("GetMyNotificationsAsync", 'N', "Có 1 thông báo đã đọc", "UnreadOnly = true", "200 + rỗng")]
    public async Task GetMyNotificationsAsync_02() { var u = await User(); var n = await Notify(u.Id); await S.MarkAsReadAsync(u.Id, n); Assert.Empty((await S.GetMyNotificationsAsync(u.Id, new() { UnreadOnly = true })).Data!.Items); }

    [Fact, UT("GetMyNotificationsAsync", 'A', "", "Type = \"ABC\"", "400", "type chỉ nhận: ...")]
    public async Task GetMyNotificationsAsync_03() { var u = await User(); Is(await S.GetMyNotificationsAsync(u.Id, new() { Type = "ABC" }), 400); }

    [Fact, UT("GetMyNotificationsAsync", 'B', "Chưa có thông báo", "", "200 + rỗng", "Bạn chưa có thông báo nào")]
    public async Task GetMyNotificationsAsync_04() { var u = await User(); Is(await S.GetMyNotificationsAsync(u.Id, new()), 200, "chưa có thông báo"); }

    [Fact, UT("GetUnreadCountAsync", 'N', "Có 2 thông báo chưa đọc", "userId", "200, UnreadCount = 2", "Success")]
    public async Task GetUnreadCountAsync_01() { var u = await User(); await Notify(u.Id); await Notify(u.Id); Assert.Equal(2, (await S.GetUnreadCountAsync(u.Id)).Data!.Total); }

    [Fact, UT("MarkAsReadAsync", 'N', "Thông báo chưa đọc", "notificationId", "200", "Đã đánh dấu đã đọc.")]
    public async Task MarkAsReadAsync_01() { var u = await User(); Is(await S.MarkAsReadAsync(u.Id, await Notify(u.Id)), 200, "đã đọc"); }

    [Fact, UT("MarkAsReadAsync", 'A', "Thông báo của người khác", "notificationId", "404", "Không tìm thấy thông báo.")]
    public async Task MarkAsReadAsync_02() { var u = await User(); var n = await Notify(u.Id); Is(await S.MarkAsReadAsync((await User()).Id, n), 404); }

    [Fact, UT("MarkAllAsReadAsync", 'N', "Có 2 thông báo chưa đọc", "type = null", "200", "Đã đánh dấu 2 thông báo là đã đọc.")]
    public async Task MarkAllAsReadAsync_01() { var u = await User(); await Notify(u.Id); await Notify(u.Id); Is(await S.MarkAllAsReadAsync(u.Id, null), 200, "2 thông báo"); }

    [Fact, UT("MarkAllAsReadAsync", 'B', "Không có thông báo chưa đọc", "type = null", "200", "Không có thông báo chưa đọc.")]
    public async Task MarkAllAsReadAsync_02() { var u = await User(); Is(await S.MarkAllAsReadAsync(u.Id, null), 200, "Không có"); }

    [Fact, UT("MarkAllAsReadAsync", 'A', "", "type = \"X\"", "400", "type chỉ nhận: ...")]
    public async Task MarkAllAsReadAsync_03() { var u = await User(); Is(await S.MarkAllAsReadAsync(u.Id, "X"), 400); }

    [Fact, UT("DeleteAsync", 'N', "Thông báo của mình", "notificationId", "200", "Đã xóa thông báo.")]
    public async Task DeleteAsync_01() { var u = await User(); Is(await S.DeleteAsync(u.Id, await Notify(u.Id)), 200, "Đã xóa"); }

    [Fact, UT("DeleteAsync", 'A', "", "notificationId không tồn tại", "404", "Không tìm thấy thông báo.")]
    public async Task DeleteAsync_02() => Is(await S.DeleteAsync((await User()).Id, Guid.NewGuid()), 404);

    [Fact, UT("DeleteAllReadAsync", 'N', "Có 1 thông báo đã đọc", "userId", "200", "Đã xóa 1 thông báo đã đọc.")]
    public async Task DeleteAllReadAsync_01() { var u = await User(); var n = await Notify(u.Id); await S.MarkAsReadAsync(u.Id, n); Is(await S.DeleteAllReadAsync(u.Id), 200, "1 thông báo"); }

    [Fact, UT("DeleteAllReadAsync", 'B', "Không có thông báo đã đọc", "userId", "200", "Không có thông báo đã đọc để xóa.")]
    public async Task DeleteAllReadAsync_02() { var u = await User(); Is(await S.DeleteAllReadAsync(u.Id), 200, "Không có"); }

    [Fact, UT("GetSettingsAsync", 'N', "Tài khoản tồn tại", "userId", "200 + trạng thái bật / tắt từng nhóm", "Success")]
    public async Task GetSettingsAsync_01() { var u = await User(); Is(await S.GetSettingsAsync(u.Id), 200); }

    [Fact, UT("GetSettingsAsync", 'A', "", "userId không tồn tại", "404", "Không tìm thấy tài khoản.")]
    public async Task GetSettingsAsync_02() => Is(await S.GetSettingsAsync(Guid.NewGuid()), 404);

    [Fact, UT("UpdateSettingsAsync", 'N', "", "DisabledTypes = [LFG, COMMUNITY]", "200", "Đã cập nhật cài đặt thông báo.")]
    public async Task UpdateSettingsAsync_01() { var u = await User(); Is(await S.UpdateSettingsAsync(u.Id, new() { DisabledTypes = new() { "LFG", "COMMUNITY" } }), 200, "Đã cập nhật"); }

    [Fact, UT("UpdateSettingsAsync", 'A', "", "DisabledTypes = [ABC]", "400", "Nhóm thông báo không hợp lệ: ABC. Hợp lệ: ...")]
    public async Task UpdateSettingsAsync_02() { var u = await User(); Is(await S.UpdateSettingsAsync(u.Id, new() { DisabledTypes = new() { "ABC" } }), 400, "không hợp lệ"); }

    [Fact, UT("UpdateSettingsAsync", 'A', "", "DisabledTypes = [WALLET] (bắt buộc)", "400", "Không thể tắt nhóm thông báo bắt buộc: WALLET.")]
    public async Task UpdateSettingsAsync_03() { var u = await User(); Is(await S.UpdateSettingsAsync(u.Id, new() { DisabledTypes = new() { "WALLET" } }), 400, "bắt buộc"); }

    [Fact, UT("UpdateSettingsAsync", 'A', "", "userId không tồn tại", "404", "Không tìm thấy tài khoản.")]
    public async Task UpdateSettingsAsync_04() => Is(await S.UpdateSettingsAsync(Guid.NewGuid(), new() { DisabledTypes = new() { "LFG" } }), 404);
}

public class AdminNotificationServiceTests(DbFixture fx) : TestBase(fx)
{
    IAdminNotificationService S => Svc<IAdminNotificationService>();

    [Fact, UT("CreateBroadcastAsync", 'N', "Có 2 người chơi", "Target = USERS, UserIds = [2 người]", "201; gửi ngay cho 2 người")]
    public async Task CreateBroadcastAsync_01() { var a = await User("Admin"); var u1 = await User(); var u2 = await User(); var r = await S.CreateBroadcastAsync(a.Id, new() { Title = "Bảo trì", Body = "Hệ thống bảo trì", Target = "USERS", UserIds = new() { u1.Id, u2.Id } }); Is(r, 201); await using var db = Db(); Assert.Equal(1, await db.NotificationLogs.CountAsync(n => n.UserId == u1.Id)); }

    [Fact, UT("CreateBroadcastAsync", 'N', "", "Target = OWNER, ScheduledAt = +1 giờ", "201; trạng thái SCHEDULED")]
    public async Task CreateBroadcastAsync_02() { var a = await User("Admin"); var r = await S.CreateBroadcastAsync(a.Id, new() { Title = "T", Body = "B", Target = "OWNER", ScheduledAt = Now.AddHours(1) }); Is(r, 201); Assert.Equal("SCHEDULED", r.Data!.Status); }

    [Fact, UT("CreateBroadcastAsync", 'A', "", "Title rỗng", "400", "Vui lòng nhập tiêu đề và nội dung.")]
    public async Task CreateBroadcastAsync_03() { var a = await User("Admin"); Is(await S.CreateBroadcastAsync(a.Id, new() { Title = "", Body = "B" }), 400, "tiêu đề"); }

    [Fact, UT("CreateBroadcastAsync", 'A', "", "Target = \"GUEST\"", "400", "target chỉ nhận: ALL, EVERYONE, PLAYER, OWNER, USERS.")]
    public async Task CreateBroadcastAsync_04() { var a = await User("Admin"); Is(await S.CreateBroadcastAsync(a.Id, new() { Title = "T", Body = "B", Target = "GUEST" }), 400, "target"); }

    [Fact, UT("CreateBroadcastAsync", 'B', "", "Target = USERS, UserIds rỗng", "400", "Vui lòng chọn ít nhất 1 người nhận (userIds).")]
    public async Task CreateBroadcastAsync_05() { var a = await User("Admin"); Is(await S.CreateBroadcastAsync(a.Id, new() { Title = "T", Body = "B", Target = "USERS", UserIds = new() }), 400, "ít nhất 1"); }

    [Fact, UT("CreateBroadcastAsync", 'A', "", "Target = USERS, UserIds chứa Id không tồn tại", "400", "Một hoặc nhiều người nhận không tồn tại hoặc đã bị khóa.")]
    public async Task CreateBroadcastAsync_06() { var a = await User("Admin"); Is(await S.CreateBroadcastAsync(a.Id, new() { Title = "T", Body = "B", Target = "USERS", UserIds = new() { Guid.NewGuid() } }), 400, "không tồn tại"); }

    [Fact, UT("CreateBroadcastAsync", 'A', "", "ReferenceType = \"X\", ReferenceId", "400", "referenceType chỉ nhận: ...")]
    public async Task CreateBroadcastAsync_07() { var a = await User("Admin"); Is(await S.CreateBroadcastAsync(a.Id, new() { Title = "T", Body = "B", ReferenceType = "X", ReferenceId = Guid.NewGuid() }), 400, "referenceType"); }

    [Fact, UT("CreateBroadcastAsync", 'A', "", "ReferenceType = FACILITY, không có ReferenceId", "400", "referenceType và referenceId phải đi cùng nhau.")]
    public async Task CreateBroadcastAsync_08() { var a = await User("Admin"); Is(await S.CreateBroadcastAsync(a.Id, new() { Title = "T", Body = "B", ReferenceType = "FACILITY" }), 400, "đi cùng nhau"); }

    [Fact, UT("CreateBroadcastAsync", 'B', "", "ScheduledAt = +30 giây", "400", "Thời gian hẹn gửi phải sau thời điểm hiện tại ít nhất 1 phút.")]
    public async Task CreateBroadcastAsync_09() { var a = await User("Admin"); Is(await S.CreateBroadcastAsync(a.Id, new() { Title = "T", Body = "B", ScheduledAt = Now.AddSeconds(30) }), 400, "1 phút"); }

    [Fact, UT("CreateBroadcastAsync", 'B', "", "ScheduledAt = +31 ngày", "400", "Chỉ hẹn gửi trong vòng 30 ngày.")]
    public async Task CreateBroadcastAsync_10() { var a = await User("Admin"); Is(await S.CreateBroadcastAsync(a.Id, new() { Title = "T", Body = "B", ScheduledAt = Now.AddDays(31) }), 400, "30 ngày"); }

    async Task<Guid> Scheduled() { var a = await User("Admin"); return (await S.CreateBroadcastAsync(a.Id, new() { Title = "T", Body = "B", Target = "USERS", UserIds = new() { (await User()).Id }, ScheduledAt = Now.AddMinutes(5) })).Data!.Id; }

    [Fact, UT("GetBroadcastsAsync", 'N', "Có đợt SCHEDULED", "Status = SCHEDULED", "200", "Success")]
    public async Task GetBroadcastsAsync_01() { await Scheduled(); Is(await S.GetBroadcastsAsync(new() { Status = "SCHEDULED" }), 200, "Success"); }

    [Fact, UT("GetBroadcastsAsync", 'A', "", "Status = \"DRAFT\"", "400", "status chỉ nhận: SCHEDULED, SENT, CANCELLED, RECALLED.")]
    public async Task GetBroadcastsAsync_02() => Is(await S.GetBroadcastsAsync(new() { Status = "DRAFT" }), 400);

    [Fact, UT("GetBroadcastAsync", 'N', "Đợt thông báo tồn tại", "broadcastId", "200", "Success")]
    public async Task GetBroadcastAsync_01() => Is(await S.GetBroadcastAsync(await Scheduled()), 200);

    [Fact, UT("GetBroadcastAsync", 'A', "", "broadcastId không tồn tại", "404", "Không tìm thấy đợt thông báo.")]
    public async Task GetBroadcastAsync_02() => Is(await S.GetBroadcastAsync(Guid.NewGuid()), 404);

    [Fact, UT("CancelOrRecallAsync", 'N', "Đợt SCHEDULED", "broadcastId", "200; CANCELLED", "Đã hủy đợt thông báo hẹn giờ.")]
    public async Task CancelOrRecallAsync_01() => Is(await S.CancelOrRecallAsync(await Scheduled()), 200, "hẹn giờ");

    [Fact, UT("CancelOrRecallAsync", 'N', "Đợt đã gửi cho 1 người", "broadcastId", "200; thu hồi khỏi hộp thư", "Đã thu hồi thông báo khỏi hộp thư của 1 người.")]
    public async Task CancelOrRecallAsync_02() { var a = await User("Admin"); var id = (await S.CreateBroadcastAsync(a.Id, new() { Title = "T", Body = "B", Target = "USERS", UserIds = new() { (await User()).Id } })).Data!.Id; Is(await S.CancelOrRecallAsync(id), 200, "1 người"); }

    [Fact, UT("CancelOrRecallAsync", 'A', "Đợt đã hủy", "Hủy lần 2", "400", "Đợt thông báo này đã bị hủy hoặc thu hồi trước đó.")]
    public async Task CancelOrRecallAsync_03() { var id = await Scheduled(); await S.CancelOrRecallAsync(id); Is(await S.CancelOrRecallAsync(id), 400); }

    [Fact, UT("CancelOrRecallAsync", 'A', "", "broadcastId không tồn tại", "404", "Không tìm thấy đợt thông báo.")]
    public async Task CancelOrRecallAsync_04() => Is(await S.CancelOrRecallAsync(Guid.NewGuid()), 404);

    [Fact, UT("GetStatisticsAsync", 'N', "", "days = 7", "200", "Success")]
    public async Task GetStatisticsAsync_01() => Is(await S.GetStatisticsAsync(7), 200);

    [Fact, UT("GetStatisticsAsync", 'B', "", "days = 0", "400", "days phải từ 1 đến 90.")]
    public async Task GetStatisticsAsync_02() => Is(await S.GetStatisticsAsync(0), 400);

    [Fact, UT("GetStatisticsAsync", 'B', "", "days = 91", "400", "days phải từ 1 đến 90.")]
    public async Task GetStatisticsAsync_03() => Is(await S.GetStatisticsAsync(91), 400);

    [Fact, UT("DispatchDueBroadcastsAsync", 'N', "Có đợt hẹn giờ sau 5 phút", "now = +10 phút", "Gửi >= 1 đợt, trạng thái SENT")]
    public async Task DispatchDueBroadcastsAsync_01() { var id = await Scheduled(); Assert.True(await S.DispatchDueBroadcastsAsync(Now.AddMinutes(10)) >= 1); Assert.Equal("SENT", (await S.GetBroadcastAsync(id)).Data!.Status); }

    [Fact, UT("DispatchDueBroadcastsAsync", 'B', "Đợt hẹn giờ chưa tới hạn", "now", "Đợt vẫn SCHEDULED")]
    public async Task DispatchDueBroadcastsAsync_02() { var id = await Scheduled(); await S.DispatchDueBroadcastsAsync(Now); Assert.Equal("SCHEDULED", (await S.GetBroadcastAsync(id)).Data!.Status); }
}

public class AiAssistantServiceTests(DbFixture fx) : TestBase(fx)
{
    IAiAssistantService S => Svc<IAiAssistantService>();

    /// <summary>Tin trả lời của AI (lưu sẵn) gợi ý 1 ca sân; trả về (người dùng, id tin, ca được gợi ý)</summary>
    async Task<(Account user, Guid message, Guid slot)> Suggested()
    {
        var u = await User(balance: 500_000); var (_, _, c, _) = await Venue(); var sl = await Slot(c, Hour(30));
        var session = new SEP490_SPORTNEXUS_BE.Repositories.Entities.AiAssistant.AiChatSession { Id = Guid.NewGuid(), UserId = u.Id, SessionTitle = "Tìm sân" };
        var msg = new SEP490_SPORTNEXUS_BE.Repositories.Entities.AiAssistant.AiPromptLog
        {
            Id = Guid.NewGuid(), SessionId = session.Id, Sender = "BOT", Message = "Gợi ý",
            IntentExtracted = "{\"facilities\":[{\"slots\":[{\"courtSlotId\":\"" + sl.Id + "\"}]}]}"
        };
        await using var db = Db(); db.Add(session); db.Add(msg); await db.SaveChangesAsync();
        return (u, msg.Id, sl.Id);
    }

    [Fact, UT("ConfirmBookingAsync", 'N', "AI vừa gợi ý ca S trong cuộc trò chuyện của người dùng, ví 500.000đ", "Xác nhận đặt ca S", "201; đặt sân qua luồng chuẩn, giữ 100.000đ")]
    public async Task ConfirmBookingAsync_01() { var (u, m, sl) = await Suggested(); Is(await S.ConfirmBookingAsync(u.Id, m, new() { CourtSlotId = sl }), 201); Assert.Equal(new[] { 400_000m, 100_000m }, await WalletOf(u.Id)); }

    [Fact, UT("ConfirmBookingAsync", 'A', "AI đã gợi ý ca S", "Xác nhận đặt 1 ca khác không có trong gợi ý", "400", "Ca sân này không có trong danh sách trợ lý AI đã gợi ý")]
    public async Task ConfirmBookingAsync_02() { var (u, m, _) = await Suggested(); Is(await S.ConfirmBookingAsync(u.Id, m, new() { CourtSlotId = Guid.NewGuid() }), 400, "không có trong danh sách"); }

    [Fact, UT("ConfirmBookingAsync", 'A', "Gợi ý thuộc cuộc trò chuyện của người khác", "Người dùng khác xác nhận", "404", "Không tìm thấy gợi ý của trợ lý AI")]
    public async Task ConfirmBookingAsync_03() { var (_, m, sl) = await Suggested(); Is(await S.ConfirmBookingAsync((await User()).Id, m, new() { CourtSlotId = sl }), 404); }

    /// <summary>AI vừa gợi ý ca 3 ngày tới để mở kèo (ý định CREATE_LFG, số người cần tìm = slotsNeeded)</summary>
    async Task<(Account user, Guid message, Guid slot)> SuggestedLfg(int? slotsNeeded)
    {
        var u = await User(balance: 1_000_000); var (_, _, c, _) = await Venue(); var sl = await Slot(c, Hour(72), price: 150_000);
        var session = new SEP490_SPORTNEXUS_BE.Repositories.Entities.AiAssistant.AiChatSession { Id = Guid.NewGuid(), UserId = u.Id, SessionTitle = "Tạo kèo" };
        var msg = new SEP490_SPORTNEXUS_BE.Repositories.Entities.AiAssistant.AiPromptLog
        {
            Id = Guid.NewGuid(), SessionId = session.Id, Sender = "BOT", Message = "Gợi ý",
            IntentExtracted = "{\"intent\":{\"intent\":\"CREATE_LFG\"" + (slotsNeeded.HasValue ? ",\"slotsNeeded\":" + slotsNeeded : "") + "},\"facilities\":[{\"slots\":[{\"courtSlotId\":\"" + sl.Id + "\"}]}]}"
        };
        await using var db = Db(); db.Add(session); db.Add(msg); await db.SaveChangesAsync();
        return (u, msg.Id, sl.Id);
    }

    [Fact, UT("ConfirmLfgAsync", 'N', "AI gợi ý ca S để mở kèo, người dùng hỏi \"cần thêm 2 người\"", "Xác nhận mở kèo ở ca S", "201; kèo mới cần 2 người, chủ kèo đặt sân ca S")]
    public async Task ConfirmLfgAsync_01()
    {
        var (u, m, sl) = await SuggestedLfg(2);
        Is(await S.ConfirmLfgAsync(u.Id, m, new() { CourtSlotId = sl }), 201);
        await using var db = Db(); var card = await db.LfgCards.Include(c => c.Booking).FirstAsync(c => c.HostId == u.Id);
        Assert.Equal(2, card.SlotsNeeded); Assert.Equal(sl, card.Booking.CourtSlotId);
    }

    [Fact, UT("ConfirmLfgAsync", 'A', "AI gợi ý ca S, người dùng không nói số người cần tìm", "Xác nhận không gửi slotsNeeded", "400", "Vui lòng chọn số người cần tìm thêm cho kèo (slotsNeeded).")]
    public async Task ConfirmLfgAsync_noSlots() { var (u, m, sl) = await SuggestedLfg(null); Is(await S.ConfirmLfgAsync(u.Id, m, new() { CourtSlotId = sl }), 400, "số người"); }

    [Fact, UT("ConfirmLfgAsync", 'A', "AI đã gợi ý ca S", "Mở kèo ở ca khác", "400", "Ca sân này không có trong danh sách trợ lý AI đã gợi ý")]
    public async Task ConfirmLfgAsync_otherSlot() { var (u, m, _) = await SuggestedLfg(2); Is(await S.ConfirmLfgAsync(u.Id, m, new() { CourtSlotId = Guid.NewGuid(), SlotsNeeded = 2 }), 400, "không có trong danh sách"); }

    [Fact, UT("ChatAsync", 'N', "Có 1 giải đang mở đăng ký đã duyệt", "AI hiểu ý định SEARCH_TOURNAMENT", "200; câu trả lời liệt kê giải đang mở")]
    public async Task ChatAsync_tournament()
    {
        var o = await Owner(); var f = await Facility(o); var sp = await Sport(); var name = Uniq("Giải ");
        await CreateApproved(new() { FacilityId = f.Id, CategoryId = sp.Id, Name = name, StartDate = Now.AddDays(7),
            CategoryType = TournamentCategoryType.SINGLES, MaxParticipants = 4 }, o.Id);
        Fakes.Gemini.Reply = () => "{\"intent\":\"SEARCH_TOURNAMENT\",\"sport\":\"" + sp.Name + "\",\"reply\":\"Các giải đang mở\"}";
        try
        {
            var r = await S.ChatAsync((await User()).Id, null, new() { Message = "có giải nào không" }); Is(r, 200);
            Assert.Contains(r.Data!.Reply.Tournaments, t => t.Name == name);
        }
        finally { Fakes.Gemini.Reply = null; }
    }

    [Fact, UT("CreateSessionAsync", 'N', "Người chơi đăng nhập", "userId", "201 / 200 + phiên mới \"Cuộc trò chuyện mới\"")]
    public async Task CreateSessionAsync_01() { var r = await S.CreateSessionAsync((await User()).Id); Assert.True(r.StatusCode is 200 or 201); Assert.Equal("Cuộc trò chuyện mới", r.Data!.Title); }

    [Fact, UT("GetSessionsAsync", 'N', "Có 2 phiên đã chat", "userId", "200 + 2 phiên")]
    public async Task GetSessionsAsync_01() { var u = await User(); await S.ChatAsync(u.Id, null, new() { Message = "hi" }); await S.ChatAsync(u.Id, null, new() { Message = "hello" }); Assert.Equal(2, (await S.GetSessionsAsync(u.Id)).Data!.Count); }

    [Fact, UT("CreateSessionAsync", 'B', "Đã có 1 phiên trống (chưa có tin nhắn)", "Tạo phiên lần nữa", "200 + trả lại đúng phiên trống đó, không tạo thêm")]
    public async Task CreateSessionAsync_reuseEmpty()
    {
        var u = await User(); var a = await S.CreateSessionAsync(u.Id); var b = await S.CreateSessionAsync(u.Id);
        Is(a, 201); Is(b, 200); Assert.Equal(a.Data!.Id, b.Data!.Id); Assert.Single((await S.GetSessionsAsync(u.Id)).Data!);
    }

    [Fact, UT("GetSessionsAsync", 'B', "Chưa có phiên", "userId", "200 + rỗng")]
    public async Task GetSessionsAsync_02() => Assert.Empty((await S.GetSessionsAsync((await User()).Id)).Data!);

    [Fact, UT("ChatAsync", 'N', "AI đã cấu hình, chưa có phiên", "Message = \"Xin chào\"", "200; tạo phiên mới, lưu câu hỏi và câu trả lời")]
    public async Task ChatAsync_01() { var u = await User(); var r = await S.ChatAsync(u.Id, null, new() { Message = "Xin chào" }); Is(r, 200); Assert.Single((await S.GetSessionsAsync(u.Id)).Data!); }

    [Fact, UT("ChatAsync", 'A', "", "Message = \"  \"", "400", "Vui lòng nhập câu hỏi")]
    public async Task ChatAsync_02() => Is(await S.ChatAsync((await User()).Id, null, new() { Message = "  " }), 400, "câu hỏi");

    [Fact, UT("ChatAsync", 'B', "", "Message 1001 ký tự", "400", "Câu hỏi tối đa 1000 ký tự")]
    public async Task ChatAsync_03() => Is(await S.ChatAsync((await User()).Id, null, new() { Message = new string('a', 1001) }), 400, "1000");

    [Fact, UT("ChatAsync", 'A', "AI chưa cấu hình API key", "Message hợp lệ", "503", "Trợ lý AI chưa được cấu hình, vui lòng thử lại sau")]
    public async Task ChatAsync_04() { Fakes.Gemini.IsConfigured = false; try { Is(await S.ChatAsync((await User()).Id, null, new() { Message = "hi" }), 503, "chưa được cấu hình"); } finally { Fakes.Gemini.IsConfigured = true; } }

    [Fact, UT("ChatAsync", 'A', "", "sessionId của người khác", "404", "Không tìm thấy cuộc trò chuyện")]
    public async Task ChatAsync_05() { var s = (await S.CreateSessionAsync((await User()).Id)).Data!.Id; Is(await S.ChatAsync((await User()).Id, s, new() { Message = "hi" }), 404); }

    [Fact, UT("ChatAsync", 'B', "Đã gửi 5 câu trong 1 phút", "Câu thứ 6", "429 + errorCode AI_RATE_LIMITED", "Bạn gửi câu hỏi quá nhanh, vui lòng đợi khoảng N giây rồi thử lại")]
    public async Task ChatAsync_06() { var u = await User(); for (int i = 0; i < 5; i++) await S.ChatAsync(u.Id, null, new() { Message = "hi" }); Is(await S.ChatAsync(u.Id, null, new() { Message = "hi" }), 429); }

    [Fact, UT("ChatAsync", 'A', "Gemini trả lỗi 429 (hết lượt)", "Message hợp lệ", "503", "Trợ lý AI đang quá tải, vui lòng thử lại sau ít phút")]
    public async Task ChatAsync_07() { Fakes.Gemini.Error = new GeminiException(429, "quota"); try { Is(await S.ChatAsync((await User()).Id, null, new() { Message = "hi" }), 503, "quá tải"); } finally { Fakes.Gemini.Error = null; } }

    [Fact, UT("ChatAsync", 'A', "Gemini trả lỗi 500", "Message hợp lệ", "502", "Trợ lý AI tạm thời không phản hồi, vui lòng thử lại sau")]
    public async Task ChatAsync_08() { Fakes.Gemini.Error = new GeminiException(500, "err"); try { Is(await S.ChatAsync((await User()).Id, null, new() { Message = "hi" }), 502); } finally { Fakes.Gemini.Error = null; } }

    [Fact, UT("ChatAsync", 'A', "Gemini trả về JSON hỏng", "Message hợp lệ", "502", "Trợ lý AI tạm thời không phản hồi, vui lòng thử lại sau")]
    public async Task ChatAsync_09() { Fakes.Gemini.Reply = () => "không phải json"; try { Is(await S.ChatAsync((await User()).Id, null, new() { Message = "hi" }), 502); } finally { Fakes.Gemini.Reply = null; } }

    [Fact, UT("ChatAsync", 'N', "Có sân trống môn tương ứng", "Gemini trả intent SEARCH_COURT, Lat/Lng", "200 + danh sách cơ sở gợi ý")]
    public async Task ChatAsync_10()
    {
        Fakes.Gemini.Reply = () => "{\"intent\":\"SEARCH_COURT\",\"reply\":\"Đây là các sân phù hợp\"}";
        try { Is(await S.ChatAsync((await User()).Id, null, new() { Message = "Tìm sân gần tôi", Lat = 21.03, Lng = 105.85 }), 200); } finally { Fakes.Gemini.Reply = null; }
    }

    [Fact, UT("GetMessagesAsync", 'N', "Phiên có 1 lượt hỏi đáp", "sessionId", "200 + 2 tin nhắn (USER, BOT)")]
    public async Task GetMessagesAsync_01() { var u = await User(); var r = await S.ChatAsync(u.Id, null, new() { Message = "hi" }); var sid = (await S.GetSessionsAsync(u.Id)).Data![0].Id; Assert.Equal(2, (await S.GetMessagesAsync(u.Id, sid)).Data!.Count); }

    [Fact, UT("GetMessagesAsync", 'A', "Phiên của người khác", "sessionId", "404", "Không tìm thấy cuộc trò chuyện")]
    public async Task GetMessagesAsync_02() { var s = (await S.CreateSessionAsync((await User()).Id)).Data!.Id; Is(await S.GetMessagesAsync((await User()).Id, s), 404); }

    [Fact, UT("DeleteSessionAsync", 'N', "Phiên của mình", "sessionId", "200")]
    public async Task DeleteSessionAsync_01() { var u = await User(); var s = (await S.CreateSessionAsync(u.Id)).Data!.Id; Is(await S.DeleteSessionAsync(u.Id, s), 200); Assert.Empty((await S.GetSessionsAsync(u.Id)).Data!); }

    [Fact, UT("DeleteSessionAsync", 'A', "", "sessionId không tồn tại", "404", "Không tìm thấy cuộc trò chuyện")]
    public async Task DeleteSessionAsync_02() => Is(await S.DeleteSessionAsync((await User()).Id, Guid.NewGuid()), 404);
}

public class AdminCommunityServiceTests(DbFixture fx) : TestBase(fx)
{
    IAdminCommunityService S => Svc<IAdminCommunityService>();
    ICommunityService C => Svc<ICommunityService>();

    [Fact, UT("SetPostHiddenAsync", 'N', "Bài viết đang hiện", "Ẩn kèm lý do, rồi bỏ ẩn", "200; ẩn: người khác không thấy (404), tác giả thấy HIDDEN + lý do; bỏ ẩn: hiện lại", "Đã ẩn bài viết. / Đã bỏ ẩn bài viết.")]
    public async Task SetPostHiddenAsync_01()
    {
        var admin = await User("Admin"); var a = await User(); var post = (await C.CreatePostAsync(a.Id, new() { Content = "Vi phạm" })).Data!.Id;
        Is(await S.SetPostHiddenAsync(admin.Id, post, true, "Ngôn từ thô tục"), 200, "Đã ẩn");
        Is(await C.GetPostAsync(post, null), 404);
        Assert.Equal("Ngôn từ thô tục", (await C.GetFeedAsync(new() { AuthorId = a.Id, IncludeRemoved = true }, a.Id)).Data!.Items.Single().HiddenReason);
        Is(await S.SetPostHiddenAsync(admin.Id, post, true, "x"), 409, "trước đó");
        Is(await S.SetPostHiddenAsync(admin.Id, post, false, null), 200, "bỏ ẩn");
        Is(await C.GetPostAsync(post, null), 200);
        await using var db = Db(); Assert.Equal(2, await db.NotificationLogs.CountAsync(n => n.UserId == a.Id && n.ReferenceId == post));
    }

    [Fact, UT("SetPostHiddenAsync", 'A', "Bài viết đang hiện", "Ẩn không có lý do; bỏ ẩn bài đang hiện; bài không tồn tại", "400 / 409 / 404", "Vui lòng nhập lý do ẩn.")]
    public async Task SetPostHiddenAsync_invalid()
    {
        var admin = await User("Admin"); var a = await User(); var post = (await C.CreatePostAsync(a.Id, new() { Content = "x" })).Data!.Id;
        Is(await S.SetPostHiddenAsync(admin.Id, post, true, " "), 400, "lý do");
        Is(await S.SetPostHiddenAsync(admin.Id, post, false, null), 409, "không cần bỏ ẩn");
        Is(await S.SetPostHiddenAsync(admin.Id, Guid.NewGuid(), true, "x"), 404);
    }

    [Fact, UT("SetCommentHiddenAsync", 'N', "Bình luận đang hiện", "Ẩn kèm lý do, rồi bỏ ẩn", "200; ẩn: không còn trong danh sách bình luận, có trong danh sách nội dung bị ẩn; bỏ ẩn: hiện lại")]
    public async Task SetCommentHiddenAsync_01()
    {
        var admin = await User("Admin"); var a = await User(); var post = (await C.CreatePostAsync(a.Id, new() { Content = "Bài" })).Data!.Id;
        var u = await User(); var comment = (await C.CreateCommentAsync(u.Id, post, new() { Content = "Xúc phạm" })).Data!.Id;
        Is(await S.SetCommentHiddenAsync(admin.Id, comment, true, "Xúc phạm người khác"), 200);
        Assert.DoesNotContain((await C.GetCommentsAsync(post, null, 1, 10)).Data!.Items, x => x.Id == comment);
        Is(await S.GetHiddenContentAsync(), 200);
        Is(await S.SetCommentHiddenAsync(admin.Id, comment, false, null), 200);
        Assert.Contains((await C.GetCommentsAsync(post, null, 1, 10)).Data!.Items, x => x.Id == comment);
    }
}
