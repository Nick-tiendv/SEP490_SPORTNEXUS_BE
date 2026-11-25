using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Tải nhiều ảnh bài viết cộng đồng 1 lần (POST /api/v1/community/posts/images)</summary>
public class CommunityUploadImagesTests(DbFixture fx) : TestBase(fx)
{
    ICommunityService S => Svc<ICommunityService>();
    static UploadFileRequest F(string name, string type = "image/jpeg", long len = 3) => new(new MemoryStream(new byte[] { 1, 2, 3 }), name, type, len);

    [Fact, UT("CommunityService.UploadImagesAsync", 'N', "Đã đăng nhập", "3 ảnh JPG / PNG / WEBP", "201; urls có 3 link theo thứ tự, url = link đầu", "Tải ảnh lên thành công.")]
    public async Task UploadImagesAsync_01()
    {
        var r = await S.UploadImagesAsync((await User()).Id, new() { F("a.jpg"), F("b.png", "image/png"), F("c.webp", "image/webp") });
        Is(r, 201);
        Assert.Equal(3, r.Data!.Urls!.Count); Assert.Equal(r.Data.Urls[0], r.Data.Url);
    }

    [Fact, UT("CommunityService.UploadImagesAsync", 'A', "Đã đăng nhập", "11 ảnh", "400; không ảnh nào được tải", "Mỗi lần tải tối đa 10 ảnh.")]
    public async Task UploadImagesAsync_02()
    {
        var u = await User(); int before = Fakes.Storage.Uploads;
        Is(await S.UploadImagesAsync(u.Id, Enumerable.Range(1, 11).Select(i => F($"{i}.jpg")).ToList()), 400, "tối đa 10 ảnh");
        Assert.Equal(before, Fakes.Storage.Uploads);
    }

    [Fact, UT("CommunityService.UploadImagesAsync", 'A', "Đã đăng nhập", "1 ảnh JPG + 1 ảnh GIF", "400", "Chỉ hỗ trợ ảnh định dạng JPG, PNG hoặc WEBP.")]
    public async Task UploadImagesAsync_03() =>
        Is(await S.UploadImagesAsync((await User()).Id, new() { F("a.jpg"), F("b.gif", "image/gif") }), 400, "JPG, PNG hoặc WEBP");

    [Fact, UT("CommunityService.UploadImagesAsync", 'A', "Đã đăng nhập", "1 ảnh JPG + 1 ảnh rỗng (0 byte)", "400", "Ảnh \"rong.jpg\" bị rỗng.")]
    public async Task UploadImagesAsync_04() =>
        Is(await S.UploadImagesAsync((await User()).Id, new() { F("a.jpg"), F("rong.jpg", len: 0) }), 400, "rong.jpg");

    [Fact, UT("CommunityService.UploadImagesAsync", 'A', "Đã đăng nhập", "Danh sách rỗng", "400", "Vui lòng chọn ảnh để tải lên.")]
    public async Task UploadImagesAsync_05() => Is(await S.UploadImagesAsync((await User()).Id, new()), 400, "Vui lòng chọn ảnh");
}
