using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Primitives;
using SEP490_SPORTNEXUS_BE.API;
using SEP490_SPORTNEXUS_BE.API.Controllers;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Đọc file multipart: gom mọi file dưới "file" / "files", chuẩn hóa content-type (image/jpg, octet-stream)</summary>
public class UploadFilesTests
{
    readonly FakeStorage _storage = new();

    static IFormFile F(string field, string name, string? type, int bytes = 10) =>
        new FormFile(new MemoryStream(new byte[bytes]), 0, bytes, field, name) { Headers = new HeaderDictionary(), ContentType = type! };

    static HttpRequest Req(params IFormFile[] files)
    {
        var ctx = new DefaultHttpContext();
        ctx.Request.ContentType = "multipart/form-data; boundary=x";
        var coll = new FormFileCollection(); coll.AddRange(files);
        ctx.Request.Form = new FormCollection(new Dictionary<string, StringValues>(), coll);
        return ctx.Request;
    }

    UploadController Ctl(params IFormFile[] files)
    {
        var ctx = Req(files).HttpContext;
        ctx.User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()) }, "test"));
        return new UploadController(_storage, NullLogger<UploadController>.Instance) { ControllerContext = new() { HttpContext = ctx } };
    }

    static (int code, ApiResponse<UploadImageResponse?> body) R(IActionResult r)
    {
        var o = Assert.IsAssignableFrom<ObjectResult>(r);
        return (o.StatusCode ?? 200, Assert.IsType<ApiResponse<UploadImageResponse?>>(o.Value));
    }

    [Theory, UT("UploadFiles.NormalizeContentType", 'N', "", "content-type + tên file", "content-type chuẩn")]
    [InlineData("image/jpg", "a.jpg", "image/jpeg")]
    [InlineData("image/pjpeg", "a.jpg", "image/jpeg")]
    [InlineData("IMAGE/PNG", "a.png", "image/png")]
    [InlineData("application/octet-stream", "a.JPEG", "image/jpeg")]
    [InlineData("application/octet-stream", "a.webp", "image/webp")]
    [InlineData("application/octet-stream", "dieu-le.pdf", "application/pdf")]
    [InlineData("", "a.png", "image/png")]
    [InlineData(null, "a.png", "image/png")]
    [InlineData("application/octet-stream", "a.exe", "application/octet-stream")]
    [InlineData("image/gif", "a.png", "image/gif")]
    public void NormalizeContentType_cases(string? type, string name, string expected) =>
        Assert.Equal(expected, UploadFiles.NormalizeContentType(type, name));

    [Fact, UT("UploadFiles.Collect", 'N', "Form multipart", "3 file cùng field \"file\" + 1 file \"files\" + 1 file field khác + 1 ô file để trống", "Lấy đủ 4 file dưới file / files theo thứ tự, bỏ field khác và ô trống")]
    public void Collect_allFilesUnderFileAndFiles()
    {
        var all = UploadFiles.Collect(Req(F("file", "1.jpg", "image/jpeg"), F("file", "2.jpg", "image/jpeg"), F("other", "x.jpg", "image/jpeg"),
            F("file", "3.jpg", "image/jpeg"), F("files", "4.jpg", "image/jpeg"), F("files", "", "application/octet-stream", 0)));
        Assert.Equal(new[] { "1.jpg", "2.jpg", "3.jpg", "4.jpg" }, all.Select(f => f.FileName));
    }

    [Fact, UT("UploadController.UploadImage", 'N', "Đã đăng nhập", "3 ảnh cùng field \"file\" (trước đây chỉ lưu ảnh đầu)", "201; urls có 3 link")]
    public async Task Images_severalUnderFileField_allSaved()
    {
        var c = Ctl(F("file", "1.jpg", "image/jpeg"), F("file", "2.jpg", "image/jpeg"), F("file", "3.jpg", "image/jpeg"));
        var (code, body) = R(await c.UploadImage(F("file", "1.jpg", "image/jpeg"), null));
        Assert.Equal(201, code); Assert.Equal(3, body.Data!.Urls!.Count); Assert.Equal(3, _storage.Uploads);
    }

    [Fact, UT("UploadController.UploadImage", 'N', "Đã đăng nhập", "ảnh .jpg gửi image/jpg + ảnh .png gửi application/octet-stream", "201; nhận cả 2 ảnh")]
    public async Task Images_jpgAndOctetStream_accepted()
    {
        var c = Ctl(F("files", "a.jpg", "image/jpg"), F("files", "b.png", "application/octet-stream"));
        var (code, body) = R(await c.UploadImage(null, null));
        Assert.Equal(201, code); Assert.Equal(2, body.Data!.Urls!.Count);
    }

    [Fact, UT("UploadController.UploadImage", 'A', "Đã đăng nhập", "file .exe gửi application/octet-stream", "400", "Chỉ hỗ trợ ảnh định dạng JPG, PNG hoặc WEBP.")]
    public async Task Images_octetStreamBadExtension_rejected()
    {
        var (code, _) = R(await Ctl(F("file", "a.exe", "application/octet-stream")).UploadImage(null, null));
        Assert.Equal(400, code); Assert.Equal(0, _storage.Uploads);
    }

    [Fact, UT("UploadController.UploadDocument", 'N', "Đã đăng nhập", "dieu-le.pdf gửi application/octet-stream", "201")]
    public async Task Documents_pdfOctetStream_accepted()
    {
        var (code, body) = R(await Ctl(F("files", "dieu-le.pdf", "application/octet-stream")).UploadDocument(null, null));
        Assert.Equal(201, code); Assert.EndsWith(".pdf", body.Data!.Url);
    }
}
