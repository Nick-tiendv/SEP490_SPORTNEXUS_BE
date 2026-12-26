using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.System;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Admin quản lý văn bản chính sách (điều khoản, bảo mật, quy định khác), mỗi thay đổi báo mọi tài khoản</summary>
public class PolicyDocumentTests(DbFixture fx) : TestBase(fx)
{
    IPolicyDocumentService S => Svc<IPolicyDocumentService>();
    static string Pdf(string name) => $"https://res.cloudinary.com/ut/raw/upload/v1/sportnexus/tournament-docs/{name}.pdf";
    static PolicyDocumentRequest Req(string title, string file, string? type = null, string? note = null) => new() { Type = type, Title = title, FileUrl = Pdf(file), ChangeNote = note };
    async Task<List<NotificationBroadcast>> Notices(Guid admin) { await using var db = Db(); return await db.NotificationBroadcasts.Where(b => b.CreatedById == admin).OrderBy(b => b.CreatedAt).ToListAsync(); }

    [Fact, UT("CreateAsync / UpdateAsync / GetAllAsync", 'N', "Chưa có văn bản nào",
        "Thêm quy định khác rồi thêm điều khoản; thêm điều khoản lần 2; thay file kèm tóm tắt; lưu y nguyên; đổi tên; đổi loại; xóa điều khoản",
        "Danh sách để điều khoản lên đầu; 409; 200; 200 không báo; 200; 400; 400. Mỗi thay đổi thật có 1 thông báo gắn POLICY + id văn bản, ghi AuditLog")]
    public async Task Terms_lifecycle()
    {
        var admin = await User("Admin"); var player = await User(); var other = await User("Admin");
        Is(await S.CreateAsync(admin.Id, Req("Quy định sân bãi", "san")), 201);
        var created = await S.CreateAsync(admin.Id, Req(" Điều khoản dịch vụ ", "dk1", "terms")); Is(created, 201); var id = created.Data!.Id;
        Assert.Equal(("TERMS", "Điều khoản dịch vụ", Pdf("dk1")), (created.Data.Type, created.Data.Title, created.Data.FileUrl));
        Assert.Equal(new[] { "TERMS", "OTHER" }, (await S.GetAllAsync()).Data!.Select(d => d.Type));
        Is(await S.CreateAsync(admin.Id, Req("Điều khoản khác", "dk9", "TERMS")), 409, "Đã có \"Điều khoản dịch vụ\"");

        Is(await S.UpdateAsync(admin.Id, id, Req("Điều khoản dịch vụ", "dk2", note: "Hoàn tiền trong 3 ngày")), 200);
        Is(await S.UpdateAsync(admin.Id, id, Req("Điều khoản dịch vụ", "dk2", "TERMS")), 200, "Không có gì thay đổi");
        Is(await S.UpdateAsync(admin.Id, id, Req("Điều khoản sử dụng", "dk2")), 200);
        Is(await S.UpdateAsync(admin.Id, id, Req("Điều khoản sử dụng", "dk3", "PRIVACY")), 400, "loại văn bản");
        Is(await S.DeleteAsync(admin.Id, id), 400, "không xóa được");

        var notices = await Notices(admin.Id);
        Assert.Equal(new[]
        {
            "Hệ thống vừa ban hành \"Quy định sân bãi\".", "Hệ thống vừa ban hành \"Điều khoản dịch vụ\".",
            "\"Điều khoản dịch vụ\" vừa có bản mới. Nội dung thay đổi: Hoàn tiền trong 3 ngày", "\"Điều khoản sử dụng\" (tên trước đây: \"Điều khoản dịch vụ\") vừa đổi tên."
        }, notices.Select(n => n.Body));
        Assert.All(notices.Skip(1), n => Assert.Equal((PolicyNotice.Title, "EVERYONE", "POLICY", (Guid?)id), (n.Title, n.Target, n.ReferenceType, n.ReferenceId)));

        await Svc<IAdminNotificationService>().DispatchDueBroadcastsAsync(DateTimeOffset.UtcNow);
        await using var db = Db();
        foreach (var u in new[] { player, other }) Assert.Equal(3, await db.NotificationLogs.CountAsync(n => n.UserId == u.Id && n.ReferenceType == "POLICY" && n.ReferenceId == id));
        Assert.Equal(0, await db.NotificationLogs.CountAsync(n => n.UserId == admin.Id));
        var log = await db.AuditLogs.Where(a => a.UserId == admin.Id && a.Action == AuditTrail.UpdatePolicyDocument).OrderBy(a => a.CreatedAt).FirstAsync();
        Assert.Contains("dk1.pdf", log.OldValues); Assert.Contains("dk2.pdf", log.NewValues);
    }

    [Fact, UT("CreateAsync", 'B', "Chưa có chính sách bảo mật", "2 yêu cầu thêm PRIVACY cùng lúc", "1 cái 201, 1 cái 409; chỉ có 1 văn bản và 1 thông báo")]
    public async Task Same_type_created_twice_at_once()
    {
        var admin = await User("Admin"); await using var db1 = Db(); await using var db2 = Db();
        var codes = (await Task.WhenAll(new[] { db1, db2 }.Select(db => new SEP490_SPORTNEXUS_BE.Services.Implementations.PolicyDocumentService(db).CreateAsync(admin.Id, Req("Chính sách bảo mật", "bm", "PRIVACY"))))).Select(r => r.StatusCode).Order();
        Assert.Equal(new[] { 201, 409 }, codes);
        Assert.Single((await S.GetAllAsync()).Data!, d => d.Type == "PRIVACY"); Assert.Single(await Notices(admin.Id));
    }

    [Fact, UT("DeleteAsync", 'N', "Có 1 quy định loại OTHER", "Xóa; xóa lần 2; sửa văn bản đã xóa", "200 và báo \"không còn áp dụng\"; 404; 404; không còn trong danh sách")]
    public async Task Other_deleted()
    {
        var admin = await User("Admin"); var id = (await S.CreateAsync(admin.Id, Req("Quy định giải đấu", "giai"))).Data!.Id;
        Is(await S.DeleteAsync(admin.Id, id), 200); Is(await S.DeleteAsync(admin.Id, id), 404); Is(await S.UpdateAsync(admin.Id, id, Req("X", "x")), 404);
        var last = (await Notices(admin.Id))[^1]; Assert.Equal(("\"Quy định giải đấu\" không còn áp dụng.", (Guid?)null), (last.Body, last.ReferenceId));
        Assert.DoesNotContain((await S.GetAllAsync()).Data!, d => d.Id == id);
    }

    [Theory, UT("CreateAsync", 'A', "", "Thiếu tên / thiếu file / link http / không phải PDF / loại lạ / tóm tắt 501 ký tự", "400, không gửi thông báo")]
    [InlineData("", "https://a.vn/a.pdf", null, 0, "nhập tên")]
    [InlineData("A", null, null, 0, "file PDF")]
    [InlineData("A", "http://a.vn/a.pdf", null, 0, "file PDF")]
    [InlineData("A", "https://a.vn/a.docx", null, 0, "file PDF")]
    [InlineData("A", "https://a.vn/a.pdf", "RULES", 0, "type chỉ nhận")]
    [InlineData("A", "https://a.vn/a.pdf", null, 501, "500 ký tự")]
    public async Task Create_invalid(string title, string? url, string? type, int noteLength, string message)
    {
        var admin = await User("Admin");
        Is(await S.CreateAsync(admin.Id, new() { Title = title, FileUrl = url, Type = type, ChangeNote = new string('x', noteLength) }), 400, message);
        Assert.Empty(await Notices(admin.Id));
    }
}
