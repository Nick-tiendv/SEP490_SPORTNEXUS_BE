using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using SEP490_SPORTNEXUS_BE.API.Controllers;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>POST /api/v1/uploads/documents (file điều lệ giải) với storage giả: nhiều file 1 lần, giới hạn số lượng / loại / file rỗng</summary>
public class UploadControllerTests
{
    readonly FakeStorage _storage = new();

    UploadController Ctl()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()) }, "test"));
        return new UploadController(_storage, NullLogger<UploadController>.Instance) { ControllerContext = new() { HttpContext = new DefaultHttpContext { User = user } } };
    }

    static IFormFile F(string name, string type, int bytes = 100)
    {
        var data = Encoding.UTF8.GetBytes(new string('x', bytes));
        return new FormFile(new MemoryStream(data), 0, data.Length, "files", name) { Headers = new HeaderDictionary(), ContentType = type };
    }

    static (int code, ApiResponse<UploadImageResponse?> body) R(IActionResult r)
    {
        var o = Assert.IsAssignableFrom<ObjectResult>(r);
        return (o.StatusCode ?? 200, Assert.IsType<ApiResponse<UploadImageResponse?>>(o.Value));
    }

    [Fact, UT("UploadController.UploadDocument", 'N', "Đã đăng nhập", "files = 2 PDF + 1 PNG", "201; urls có 3 link theo thứ tự gửi, url = link đầu")]
    public async Task Documents_multiple_returnsAllUrls()
    {
        var (code, body) = R(await Ctl().UploadDocument(null, new() { F("dieu-le.pdf", "application/pdf"), F("nhan-su.pdf", "application/pdf"), F("so-do.png", "image/png") }));
        Assert.Equal(201, code);
        Assert.Equal(3, body.Data!.Urls!.Count);
        Assert.Equal(body.Data.Urls[0], body.Data.Url);
        Assert.EndsWith(".pdf", body.Data.Urls[0]); Assert.EndsWith(".jpg", body.Data.Urls[2]);
        Assert.Equal(3, _storage.Uploads);
    }

    [Fact, UT("UploadController.UploadDocument", 'N', "Đã đăng nhập", "file = 1 PDF (field cũ)", "201; url và urls (1 link) đều có")]
    public async Task Documents_single_returnsUrlAndUrls()
    {
        var (code, body) = R(await Ctl().UploadDocument(F("dieu-le.pdf", "application/pdf"), null));
        Assert.Equal(201, code);
        Assert.Equal(new[] { body.Data!.Url }, body.Data.Urls);
    }

    [Fact, UT("UploadController.UploadDocument", 'N', "Đã đăng nhập", "file = 1 PDF (field cũ) + files = 1 PDF", "201; urls có 2 link, file ở field \"file\" đứng đầu")]
    public async Task Documents_singleAndList_combined()
    {
        var (code, body) = R(await Ctl().UploadDocument(F("a.pdf", "application/pdf"), new() { F("b.pdf", "application/pdf") }));
        Assert.Equal(201, code); Assert.Equal(2, body.Data!.Urls!.Count);
    }

    [Fact, UT("UploadController.UploadDocument", 'A', "Đã đăng nhập", "files = 11 PDF", "400; không file nào được tải lên", "Mỗi lần tải tối đa 10 file.")]
    public async Task Documents_tooMany_rejected()
    {
        var (code, body) = R(await Ctl().UploadDocument(null, Enumerable.Range(1, 11).Select(i => F($"f{i}.pdf", "application/pdf")).ToList()));
        Assert.Equal(400, code); Assert.Contains("tối đa 10 file", body.Message);
        Assert.Equal(0, _storage.Uploads);
    }

    [Fact, UT("UploadController.UploadDocument", 'A', "Đã đăng nhập", "files = 1 PDF + 1 file .docx", "400; không file nào được tải lên", "Chỉ hỗ trợ file PDF, JPG hoặc PNG.")]
    public async Task Documents_wrongType_rejected()
    {
        var (code, body) = R(await Ctl().UploadDocument(null, new() { F("a.pdf", "application/pdf"), F("b.docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document") }));
        Assert.Equal(400, code); Assert.Contains("PDF, JPG hoặc PNG", body.Message);
        Assert.Equal(0, _storage.Uploads);
    }

    [Fact, UT("UploadController.UploadDocument", 'A', "Đã đăng nhập", "files = 1 PDF + 1 PDF rỗng (0 byte)", "400", "File \"rong.pdf\" bị rỗng.")]
    public async Task Documents_emptyFile_rejected()
    {
        var (code, body) = R(await Ctl().UploadDocument(null, new() { F("a.pdf", "application/pdf"), F("rong.pdf", "application/pdf", 0) }));
        Assert.Equal(400, code); Assert.Contains("rong.pdf", body.Message); Assert.Contains("rỗng", body.Message);
    }

    [Fact, UT("UploadController.UploadDocument", 'A', "Đã đăng nhập", "Không gửi file nào", "400", "Vui lòng chọn file để tải lên.")]
    public async Task Documents_none_rejected()
    {
        var (code, _) = R(await Ctl().UploadDocument(null, null));
        Assert.Equal(400, code);
    }

    [Fact, UT("UploadController.UploadDocument", 'A', "Đã đăng nhập; Cloudinary lỗi", "files = 2 PDF", "500", "Tải file lên thất bại, vui lòng thử lại sau.")]
    public async Task Documents_storageFails_500()
    {
        _storage.Fail = true;
        var (code, body) = R(await Ctl().UploadDocument(null, new() { F("a.pdf", "application/pdf"), F("b.pdf", "application/pdf") }));
        Assert.Equal(500, code); Assert.Null(body.Data);
    }
}
