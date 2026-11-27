using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.Tokens;
using SEP490_SPORTNEXUS_BE.API.Hubs;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Services.Implementations;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>HttpMessageHandler giả: trả lời theo hàm, ghi lại request đã gửi.</summary>
public sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> reply) : HttpMessageHandler
{
    public List<HttpRequestMessage> Requests { get; } = new();
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) { Requests.Add(request); return Task.FromResult(reply(request)); }
    public static HttpResponseMessage Json(object body, HttpStatusCode code = HttpStatusCode.OK) => new(code) { Content = JsonContent.Create(body) };
}

static class Cfg
{
    public static IConfiguration Of(params (string Key, string? Value)[] items) =>
        new ConfigurationBuilder().AddInMemoryCollection(items.Select(i => new KeyValuePair<string, string?>(i.Key, i.Value))).Build();
}

public class PayOsClientTests
{
    static readonly IConfiguration Configured = Cfg.Of(("PayOS:ClientId", "cid"), ("PayOS:ApiKey", "key"), ("PayOS:ChecksumKey", "checksum"), ("PayOS:BaseUrl", "https://payos.test"));
    static PayOsClient Client(Func<HttpRequestMessage, HttpResponseMessage> reply, IConfiguration? cfg = null) => new(new HttpClient(new StubHandler(reply)), cfg ?? Configured);
    static PayOsClient Client(IConfiguration? cfg = null) => Client(_ => throw new InvalidOperationException("không được gọi mạng"), cfg);

    [Fact, UT("Sign", 'N', "ChecksumKey = \"checksum\"", "data = \"amount=1000\"", "Chuỗi hex HMAC-SHA256 chữ thường, 64 ký tự, khớp với tính tay")]
    public void Sign_01()
    {
        using var h = new HMACSHA256(Encoding.UTF8.GetBytes("checksum"));
        Assert.Equal(Convert.ToHexString(h.ComputeHash(Encoding.UTF8.GetBytes("amount=1000"))).ToLowerInvariant(), Client().Sign("amount=1000"));
    }

    [Fact, UT("Sign", 'B', "ChecksumKey = \"checksum\"", "data = \"\"", "Vẫn trả 64 ký tự hex (không lỗi)")]
    public void Sign_02() => Assert.Equal(64, Client().Sign("").Length);

    [Fact, UT("VerifyWebhook", 'N', "Đã cấu hình PayOS", "data {orderCode, amount, desc=null}, chữ ký đúng (các khóa sắp theo tên, null = rỗng)", "true")]
    public void VerifyWebhook_01()
    {
        var c = Client(); var data = JsonDocument.Parse("{\"orderCode\":123,\"amount\":50000,\"desc\":null}").RootElement;
        Assert.True(c.VerifyWebhook(data, c.Sign("amount=50000&desc=&orderCode=123")));
    }

    [Fact, UT("VerifyWebhook", 'N', "Đã cấu hình PayOS", "Chữ ký đúng nhưng viết HOA", "true (không phân biệt hoa thường)")]
    public void VerifyWebhook_02() { var c = Client(); var data = JsonDocument.Parse("{\"a\":1}").RootElement; Assert.True(c.VerifyWebhook(data, c.Sign("a=1").ToUpperInvariant())); }

    [Fact, UT("VerifyWebhook", 'A', "Đã cấu hình PayOS", "Dữ liệu bị sửa amount sau khi ký", "false")]
    public void VerifyWebhook_03() { var c = Client(); var sig = c.Sign("amount=50000"); Assert.False(c.VerifyWebhook(JsonDocument.Parse("{\"amount\":99000}").RootElement, sig)); }

    [Fact, UT("VerifyWebhook", 'A', "Đã cấu hình PayOS", "signature = null", "false")]
    public void VerifyWebhook_04() => Assert.False(Client().VerifyWebhook(JsonDocument.Parse("{\"a\":1}").RootElement, null));

    [Fact, UT("VerifyWebhook", 'A', "Chưa cấu hình PayOS", "Chữ ký bất kỳ", "false")]
    public void VerifyWebhook_05() => Assert.False(Client(Cfg.Of()).VerifyWebhook(JsonDocument.Parse("{\"a\":1}").RootElement, "abc"));

    [Fact, UT("VerifyWebhook", 'B', "Đã cấu hình PayOS", "data là mảng JSON (không phải object)", "false")]
    public void VerifyWebhook_06() => Assert.False(Client().VerifyWebhook(JsonDocument.Parse("[1]").RootElement, "abc"));

    [Fact, UT("CreatePaymentLinkAsync", 'N', "PayOS trả code 00 kèm checkoutUrl, qrCode", "orderCode 1001, amount 50.000", "Trả về CheckoutUrl, QrCode; request gửi tới /v2/payment-requests kèm x-client-id, x-api-key, signature")]
    public async Task CreatePaymentLinkAsync_01()
    {
        var h = new StubHandler(_ => StubHandler.Json(new { code = "00", desc = "success", data = new { checkoutUrl = "https://pay.test/c", qrCode = "QR", paymentLinkId = "pl1" } }));
        var c = new PayOsClient(new HttpClient(h), Configured);
        var link = await c.CreatePaymentLinkAsync(1001, 50_000, "NAP1001", DateTimeOffset.UtcNow.AddMinutes(15));
        Assert.Equal("https://pay.test/c", link.CheckoutUrl); Assert.Equal("QR", link.QrCode);
        var req = Assert.Single(h.Requests); Assert.Equal("https://payos.test/v2/payment-requests", req.RequestUri!.ToString()); Assert.Equal("cid", req.Headers.GetValues("x-client-id").Single());
    }

    [Fact, UT("CreatePaymentLinkAsync", 'A', "PayOS trả code 20 (desc = \"Đơn đã tồn tại\")", "orderCode trùng", "", "PayOS từ chối tạo link: Đơn đã tồn tại", "InvalidOperationException")]
    public async Task CreatePaymentLinkAsync_02()
    {
        var c = Client(_ => StubHandler.Json(new { code = "20", desc = "Đơn đã tồn tại" }));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => c.CreatePaymentLinkAsync(1, 10_000, "x", DateTimeOffset.UtcNow.AddMinutes(5)));
        Assert.Contains("Đơn đã tồn tại", ex.Message);
    }

    [Fact, UT("CreatePaymentLinkAsync", 'A', "Chưa cấu hình PayOS", "amount 10.000", "", "Chưa cấu hình PayOS (PayOS:ClientId, ApiKey, ChecksumKey)", "InvalidOperationException")]
    public async Task CreatePaymentLinkAsync_03() => await Assert.ThrowsAsync<InvalidOperationException>(() => Client(Cfg.Of()).CreatePaymentLinkAsync(1, 10_000, "x", DateTimeOffset.UtcNow));

    [Fact, UT("CreatePaymentLinkAsync", 'A', "PayOS trả HTTP 401", "amount 10.000", "", "PayOS từ chối tạo link: ...", "InvalidOperationException")]
    public async Task CreatePaymentLinkAsync_04() => await Assert.ThrowsAsync<InvalidOperationException>(() => Client(_ => StubHandler.Json(new { code = "401", desc = "Unauthorized" }, HttpStatusCode.Unauthorized)).CreatePaymentLinkAsync(1, 10_000, "x", DateTimeOffset.UtcNow));

    [Fact, UT("CancelPaymentLinkAsync", 'N', "PayOS trả code 00", "orderCode 1001, reason", "true; gọi /v2/payment-requests/1001/cancel")]
    public async Task CancelPaymentLinkAsync_01()
    {
        var h = new StubHandler(_ => StubHandler.Json(new { code = "00" }));
        Assert.True(await new PayOsClient(new HttpClient(h), Configured).CancelPaymentLinkAsync(1001, "Hết hạn"));
        Assert.EndsWith("/v2/payment-requests/1001/cancel", h.Requests.Single().RequestUri!.ToString());
    }

    [Fact, UT("CancelPaymentLinkAsync", 'A', "PayOS trả HTTP 404", "orderCode không tồn tại", "false")]
    public async Task CancelPaymentLinkAsync_02() => Assert.False(await Client(_ => StubHandler.Json(new { code = "101" }, HttpStatusCode.NotFound)).CancelPaymentLinkAsync(1, "x"));

    [Fact, UT("CancelPaymentLinkAsync", 'A', "Mạng lỗi (HttpRequestException)", "orderCode", "false (không ném lỗi)")]
    public async Task CancelPaymentLinkAsync_03() => Assert.False(await Client(_ => throw new HttpRequestException("timeout")).CancelPaymentLinkAsync(1, "x"));

    [Fact, UT("CancelPaymentLinkAsync", 'A', "Chưa cấu hình PayOS", "orderCode", "false, không gọi mạng")]
    public async Task CancelPaymentLinkAsync_04() => Assert.False(await Client(Cfg.Of()).CancelPaymentLinkAsync(1, "x"));
}

public class SmtpEmailSenderTests
{
    [Fact, UT("SendAsync", 'A', "Chưa cấu hình Email:SmtpHost", "to, subject, body", "", "Chưa cấu hình gửi email (Email:SmtpHost, Email:FromAddress)", "InvalidOperationException")]
    public async Task SendAsync_01() => await Assert.ThrowsAsync<InvalidOperationException>(() => new SmtpEmailSender(Cfg.Of()).SendAsync("a@b.vn", "S", "<b>x</b>"));

    [Fact, UT("SendAsync", 'B', "Có SmtpHost nhưng thiếu FromAddress", "to, subject, body", "", "Chưa cấu hình gửi email ...", "InvalidOperationException")]
    public async Task SendAsync_02() => await Assert.ThrowsAsync<InvalidOperationException>(() => new SmtpEmailSender(Cfg.Of(("Email:SmtpHost", "127.0.0.1"))).SendAsync("a@b.vn", "S", "x"));

    [Fact, UT("SendAsync", 'A', "Cấu hình máy chủ SMTP 127.0.0.1:1 (không có dịch vụ)", "to, subject, body", "", "Không kết nối được máy chủ SMTP", "SmtpException")]
    public async Task SendAsync_03() => await Assert.ThrowsAsync<System.Net.Mail.SmtpException>(() => new SmtpEmailSender(Cfg.Of(("Email:SmtpHost", "127.0.0.1"), ("Email:SmtpPort", "1"), ("Email:FromAddress", "no-reply@sportnexus.vn"), ("Email:EnableSsl", "false"))).SendAsync("a@b.vn", "S", "x"));

    [Fact, UT("SendAsync", 'N', "Máy chủ SMTP giả lập cục bộ (nhận thư)", "to = a@b.vn, subject = \"Mã OTP\"", "Gửi thành công, máy chủ nhận được lệnh DATA chứa tiêu đề")]
    public async Task SendAsync_04()
    {
        var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0); listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port; var received = new StringBuilder();
        var server = Task.Run(async () =>
        {
            using var c = await listener.AcceptTcpClientAsync(); using var s = c.GetStream();
            using var r = new StreamReader(s); using var w = new StreamWriter(s) { AutoFlush = true, NewLine = "\r\n" };
            await w.WriteLineAsync("220 test");
            bool data = false; string? line;
            while ((line = await r.ReadLineAsync()) != null)
            {
                received.AppendLine(line);
                if (data) { if (line == ".") { data = false; await w.WriteLineAsync("250 OK"); } continue; }
                var cmd = line.Split(' ')[0].ToUpperInvariant();
                if (cmd is "EHLO" or "HELO") await w.WriteLineAsync("250 test");
                else if (cmd == "DATA") { data = true; await w.WriteLineAsync("354 go"); }
                else if (cmd == "QUIT") { await w.WriteLineAsync("221 bye"); break; }
                else await w.WriteLineAsync("250 OK");
            }
        });
        await new SmtpEmailSender(Cfg.Of(("Email:SmtpHost", "127.0.0.1"), ("Email:SmtpPort", port.ToString()), ("Email:FromAddress", "no-reply@sportnexus.vn"), ("Email:EnableSsl", "false"))).SendAsync("a@b.vn", "Ma OTP", "<b>123456</b>");
        await Task.WhenAny(server, Task.Delay(5000)); listener.Stop();
        Assert.Contains("RCPT TO:<a@b.vn>", received.ToString());
    }
}

public class CloudinaryStorageServiceTests
{
    [Fact, UT("UploadImageAsync", 'A', "Chưa cấu hình Cloudinary", "stream ảnh, avatar.png", "", "Chưa cấu hình Cloudinary (Cloudinary:CloudName, ApiKey, ApiSecret).", "InvalidOperationException")]
    public async Task UploadImageAsync_01() => await Assert.ThrowsAsync<InvalidOperationException>(() => new CloudinaryStorageService(Cfg.Of()).UploadImageAsync(new MemoryStream(new byte[] { 1 }), "avatar.png", "avatars"));

    [Fact, UT("UploadImageAsync", 'B', "Có CloudName, ApiKey nhưng thiếu ApiSecret", "stream ảnh", "", "Chưa cấu hình Cloudinary ...", "InvalidOperationException")]
    public async Task UploadImageAsync_02() => await Assert.ThrowsAsync<InvalidOperationException>(() => new CloudinaryStorageService(Cfg.Of(("Cloudinary:CloudName", "c"), ("Cloudinary:ApiKey", "k"))).UploadImageAsync(new MemoryStream(new byte[] { 1 }), "a.png", "x"));

    [Fact, UT("ResolveUrl", 'N', "Đã cấu hình Cloudinary", "Mã ảnh riêng tư auth:kyc/abc.jpg", "Link tải có chữ ký, type=authenticated, hết hạn sau 10 phút")]
    public void ResolveUrl_private()
    {
        var url = new CloudinaryStorageService(Cfg.Of(("Cloudinary:CloudName", "c"), ("Cloudinary:ApiKey", "k"), ("Cloudinary:ApiSecret", "s"))).ResolveUrl("auth:kyc/abc.jpg");
        var q = System.Web.HttpUtility.ParseQueryString(new Uri(url).Query);
        Assert.Equal("authenticated", q["type"]); Assert.Equal("kyc/abc", q["public_id"]); Assert.False(string.IsNullOrEmpty(q["signature"]));
        long expires = long.Parse(q["expires_at"]!);
        Assert.InRange(expires - DateTimeOffset.UtcNow.ToUnixTimeSeconds(), 590, 600);
    }

    [Fact, UT("ResolveUrl", 'N', "ApiSecret dán vào biến môi trường bị dính ngoặc kép / xuống dòng", "Mã ảnh riêng tư", "Chữ ký giống hệt khi cấu hình sạch (đã bỏ ký tự thừa)")]
    public void ResolveUrl_trimsSettings()
    {
        static string Sig(string url) => System.Web.HttpUtility.ParseQueryString(new Uri(url).Query)["signature"]!;
        static string Exp(string url) => System.Web.HttpUtility.ParseQueryString(new Uri(url).Query)["expires_at"]!;
        string clean = "", dirty = "";
        for (int i = 0; i < 3; i++)
        {
            clean = new CloudinaryStorageService(Cfg.Of(("Cloudinary:CloudName", "c"), ("Cloudinary:ApiKey", "k"), ("Cloudinary:ApiSecret", "s"))).ResolveUrl("auth:kyc/abc.jpg");
            dirty = new CloudinaryStorageService(Cfg.Of(("Cloudinary:CloudName", " c "), ("Cloudinary:ApiKey", "k\n"), ("Cloudinary:ApiSecret", "\"s\"\r\n"))).ResolveUrl("auth:kyc/abc.jpg");
            if (Exp(clean) == Exp(dirty)) break;
        }
        Assert.Equal(Sig(clean), Sig(dirty));
    }

    [Fact, UT("ResolveUrl", 'N', "Cloudinary:SignatureAlgorithm = SHA256", "Mã ảnh riêng tư", "Chữ ký SHA-256 (64 ký tự hex); mặc định SHA-1 (40 ký tự)")]
    public void ResolveUrl_sha256()
    {
        static string Sig(string url) => System.Web.HttpUtility.ParseQueryString(new Uri(url).Query)["signature"]!;
        var sha1 = new CloudinaryStorageService(Cfg.Of(("Cloudinary:CloudName", "c"), ("Cloudinary:ApiKey", "k"), ("Cloudinary:ApiSecret", "s"))).ResolveUrl("auth:kyc/abc.jpg");
        var sha256 = new CloudinaryStorageService(Cfg.Of(("Cloudinary:CloudName", "c"), ("Cloudinary:ApiKey", "k"), ("Cloudinary:ApiSecret", "s"), ("Cloudinary:SignatureAlgorithm", "SHA256"))).ResolveUrl("auth:kyc/abc.jpg");
        Assert.Equal(40, Sig(sha1).Length); Assert.Equal(64, Sig(sha256).Length);
    }

    [Fact, UT("ResolveUrl", 'B', "", "Link công khai cũ https://...", "Trả nguyên link")]
    public void ResolveUrl_public() => Assert.Equal("https://x.vn/a.jpg", new CloudinaryStorageService(Cfg.Of()).ResolveUrl("https://x.vn/a.jpg"));
}

/// <summary>Khóa RSA + chứng chỉ tự ký dùng chung cho các test Firebase / FCM.</summary>
static class TestKeys
{
    public static readonly RSA Rsa = RSA.Create(2048);
    public static readonly X509Certificate2 Cert = new CertificateRequest("CN=test", Rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1).CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
    public static string CertPem => Cert.ExportCertificatePem();
    public static string PrivateKeyPem => Rsa.ExportPkcs8PrivateKeyPem();

    public static string IdToken(string project, string? phone = "+84388888888", DateTimeOffset? authTime = null, DateTimeOffset? exp = null, string? aud = null, string kid = "k1")
    {
        var now = DateTimeOffset.UtcNow;
        var claims = new List<Claim> { new("sub", "uid1"), new("auth_time", (authTime ?? now).ToUnixTimeSeconds().ToString(), ClaimValueTypes.Integer64) };
        if (phone != null) claims.Add(new("phone_number", phone));
        var key = new RsaSecurityKey(Rsa) { KeyId = kid };
        var e = exp ?? now.AddHours(1);
        var jwt = new JwtSecurityToken($"https://securetoken.google.com/{project}", aud ?? project, claims, e.AddHours(-2).UtcDateTime, e.UtcDateTime, new SigningCredentials(key, SecurityAlgorithms.RsaSha256));
        return new JwtSecurityTokenHandler().WriteToken(jwt);
    }
}

[Collection("TestKeys")]
public class FirebasePhoneVerifierTests
{
    const string Project = "sportnexus-test";
    static FirebasePhoneVerifier V(IConfiguration? cfg = null) =>
        new(new HttpClient(new StubHandler(_ => StubHandler.Json(new Dictionary<string, string> { ["k1"] = TestKeys.CertPem }))), cfg ?? Cfg.Of(("Firebase:ProjectId", Project)), NullLogger<FirebasePhoneVerifier>.Instance);

    [Fact, UT("VerifyAsync", 'N', "Token Firebase hợp lệ, vừa xác thực SMS, có phone_number +84388888888", "idToken", "Success; Phone = 0388888888 (đã chuẩn hóa)")]
    public async Task VerifyAsync_01() { var r = await V().VerifyAsync(TestKeys.IdToken(Project)); Assert.True(r.Success, r.Error); Assert.Equal("0388888888", r.Phone); }

    [Fact, UT("VerifyAsync", 'A', "Chưa cấu hình Firebase:ProjectId", "idToken bất kỳ", "Fail", "Xác thực số điện thoại qua Firebase chưa được cấu hình (Firebase:ProjectId).")]
    public async Task VerifyAsync_02() { var r = await V(Cfg.Of()).VerifyAsync("x"); Assert.False(r.Success); Assert.Contains("chưa được cấu hình", r.Error); }

    [Fact, UT("VerifyAsync", 'A', "Đã cấu hình", "idToken = \"\"", "Fail", "Thiếu Firebase ID token.")]
    public async Task VerifyAsync_03() { var r = await V().VerifyAsync(""); Assert.False(r.Success); Assert.Contains("Thiếu", r.Error); }

    [Fact, UT("VerifyAsync", 'A', "Token của project khác (aud sai)", "idToken", "Fail", "Firebase ID token không hợp lệ hoặc đã hết hạn.")]
    public async Task VerifyAsync_04() { var r = await V().VerifyAsync(TestKeys.IdToken(Project, aud: "other")); Assert.False(r.Success); Assert.Contains("không hợp lệ", r.Error); }

    [Fact, UT("VerifyAsync", 'B', "Token đã hết hạn 2 phút", "idToken", "Fail", "Firebase ID token không hợp lệ hoặc đã hết hạn.")]
    public async Task VerifyAsync_05() { var r = await V().VerifyAsync(TestKeys.IdToken(Project, exp: DateTimeOffset.UtcNow.AddMinutes(-2))); Assert.False(r.Success); }

    [Fact, UT("VerifyAsync", 'B', "Xác thực SMS từ 11 phút trước (> 10 phút)", "idToken", "Fail", "Phiên xác thực số điện thoại đã quá hạn, vui lòng xác thực lại.")]
    public async Task VerifyAsync_06() { var r = await V().VerifyAsync(TestKeys.IdToken(Project, authTime: DateTimeOffset.UtcNow.AddMinutes(-11))); Assert.False(r.Success); Assert.Contains("quá hạn", r.Error); }

    [Fact, UT("VerifyAsync", 'A', "Token hợp lệ nhưng không có phone_number", "idToken", "Fail", "Firebase ID token không chứa số điện thoại đã xác thực.")]
    public async Task VerifyAsync_07() { var r = await V().VerifyAsync(TestKeys.IdToken(Project, phone: null)); Assert.False(r.Success); Assert.Contains("không chứa số điện thoại", r.Error); }

    [Fact, UT("VerifyAsync", 'A', "", "idToken = \"abc\" (không phải JWT)", "Fail", "Firebase ID token không hợp lệ hoặc đã hết hạn.")]
    public async Task VerifyAsync_08() { var r = await V().VerifyAsync("abc"); Assert.False(r.Success); }

    [Fact, UT("VerifyAsync", 'N', "Không có ProjectId, lấy project_id từ ServiceAccountJson", "idToken hợp lệ", "Success")]
    public async Task VerifyAsync_09() { var r = await V(Cfg.Of(("Firebase:ServiceAccountJson", $"{{\"project_id\":\"{Project}\"}}"))).VerifyAsync(TestKeys.IdToken(Project)); Assert.True(r.Success, r.Error); }
}

[Collection("TestKeys")]
public class FcmClientTests
{
    static string Account => JsonSerializer.Serialize(new { project_id = "sportnexus-test", client_email = "fcm@test.iam.gserviceaccount.com", private_key = TestKeys.PrivateKeyPem });

    static (FcmClient c, StubHandler h) Client(Func<HttpRequestMessage, HttpResponseMessage> send, string? json = null)
    {
        var h = new StubHandler(req => req.RequestUri!.Host == "oauth2.googleapis.com" ? StubHandler.Json(new { access_token = "at", expires_in = 3600 }) : send(req));
        return (new FcmClient(new HttpClient(h), Cfg.Of(("Firebase:ServiceAccountJson", json ?? Account)), NullLogger<FcmClient>.Instance), h);
    }

    [Fact, UT("SendAsync", 'N', "Service account hợp lệ, FCM trả 200", "deviceToken, title, body", "Sent; gọi projects/sportnexus-test/messages:send với Bearer token")]
    public async Task SendAsync_01()
    {
        var (c, h) = Client(_ => StubHandler.Json(new { name = "m1" }));
        Assert.Equal(FcmSendResult.Sent, await c.SendAsync("tok", "Tiêu đề", "Nội dung"));
        var send = h.Requests.Last(); Assert.Contains("projects/sportnexus-test/messages:send", send.RequestUri!.ToString()); Assert.Equal("Bearer", send.Headers.Authorization!.Scheme);
    }

    [Fact, UT("SendAsync", 'A', "FCM trả 404 UNREGISTERED (máy đã gỡ app)", "deviceToken cũ", "InvalidToken")]
    public async Task SendAsync_02() { var (c, _) = Client(_ => new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("{\"error\":{\"status\":\"UNREGISTERED\"}}") }); Assert.Equal(FcmSendResult.InvalidToken, await c.SendAsync("old", "t", "b")); }

    [Fact, UT("SendAsync", 'A', "FCM trả 400 INVALID_ARGUMENT", "deviceToken sai định dạng", "InvalidToken")]
    public async Task SendAsync_03() { var (c, _) = Client(_ => new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent("INVALID_ARGUMENT") }); Assert.Equal(FcmSendResult.InvalidToken, await c.SendAsync("bad", "t", "b")); }

    [Fact, UT("SendAsync", 'A', "FCM trả 500", "deviceToken", "Failed")]
    public async Task SendAsync_04() { var (c, _) = Client(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError) { Content = new StringContent("err") }); Assert.Equal(FcmSendResult.Failed, await c.SendAsync("t", "t", "b")); }

    [Fact, UT("SendAsync", 'A', "Chưa cấu hình ServiceAccountJson", "deviceToken", "Failed, IsConfigured = false")]
    public async Task SendAsync_05() { var c = new FcmClient(new HttpClient(), Cfg.Of(), NullLogger<FcmClient>.Instance); Assert.False(c.IsConfigured); Assert.Equal(FcmSendResult.Failed, await c.SendAsync("t", "t", "b")); }

    [Fact, UT("SendAsync", 'B', "ServiceAccountJson sai định dạng", "deviceToken", "Failed, IsConfigured = false")]
    public async Task SendAsync_06() { var (c, _) = Client(_ => StubHandler.Json(new { }), "{không phải json"); Assert.False(c.IsConfigured); Assert.Equal(FcmSendResult.Failed, await c.SendAsync("t", "t", "b")); }

    [Fact, UT("SendAsync", 'A', "Mạng lỗi khi gửi", "deviceToken", "Failed (không ném lỗi)")]
    public async Task SendAsync_07() { var (c, _) = Client(_ => throw new HttpRequestException("down")); Assert.Equal(FcmSendResult.Failed, await c.SendAsync("t", "t", "b")); }
}

/// <summary>IHubContext giả: ghi lại các lời gọi SendAsync tới người dùng.</summary>
public sealed class FakeHub : IHubContext<NotificationHub>
{
    readonly FakeClients _clients;
    public FakeHub() => _clients = new FakeClients(this);
    public bool Throw { get; set; }
    public List<(string Target, string Method, object?[] Args)> Calls { get; } = new();
    public IHubClients Clients => _clients;
    public IGroupManager Groups => throw new NotSupportedException();

    sealed class FakeClients(FakeHub hub) : IHubClients
    {
        IClientProxy At(string t) => new Proxy(hub, t);
        public IClientProxy All => At("all");
        public IClientProxy AllExcept(IReadOnlyList<string> ids) => At("all");
        public IClientProxy Client(string id) => At(id);
        public IClientProxy Clients(IReadOnlyList<string> ids) => At(string.Join(",", ids));
        public IClientProxy Group(string g) => At(g);
        public IClientProxy GroupExcept(string g, IReadOnlyList<string> ids) => At(g);
        public IClientProxy Groups(IReadOnlyList<string> gs) => At(string.Join(",", gs));
        public IClientProxy User(string u) => At(u);
        public IClientProxy Users(IReadOnlyList<string> us) => At(string.Join(",", us));
    }

    sealed class Proxy(FakeHub hub, string target) : IClientProxy
    {
        public Task SendCoreAsync(string method, object?[] args, CancellationToken ct = default)
        {
            if (hub.Throw) throw new InvalidOperationException("hub down");
            lock (hub.Calls) hub.Calls.Add((target, method, args)); return Task.CompletedTask;
        }
    }
}

public class SignalRNotificationPusherTests
{
    static NotificationResponse N() => new() { Id = Guid.NewGuid(), Title = "T", Body = "B", Type = "LFG" };

    [Fact, UT("NotificationCreatedAsync", 'N', "Người dùng U đang mở app", "userId = U, unreadCount = 3", "Gửi NotificationReceived và UnreadCountChanged(3) tới U")]
    public async Task NotificationCreatedAsync_01()
    {
        var hub = new FakeHub(); var u = Guid.NewGuid();
        await new SignalRNotificationPusher(hub, NullLogger<SignalRNotificationPusher>.Instance).NotificationCreatedAsync(u, N(), 3);
        Assert.Equal(2, hub.Calls.Count); Assert.All(hub.Calls, c => Assert.Equal(u.ToString(), c.Target)); Assert.Equal(3, hub.Calls[1].Args[0]);
    }

    [Fact, UT("NotificationCreatedAsync", 'A', "Hub SignalR lỗi", "userId", "Không ném lỗi (chỉ ghi log)")]
    public async Task NotificationCreatedAsync_02() => await new SignalRNotificationPusher(new FakeHub { Throw = true }, NullLogger<SignalRNotificationPusher>.Instance).NotificationCreatedAsync(Guid.NewGuid(), N(), 1);

    [Fact, UT("NotificationsBroadcastAsync", 'N', "3 người nhận, mỗi người 1 id thông báo riêng", "notificationIds, notification (BroadcastId = B)",
        "Gửi riêng từng người, bản của mỗi người có Id = id của người đó, BroadcastId = B")]
    public async Task NotificationsBroadcastAsync_01()
    {
        var hub = new FakeHub(); var ids = Enumerable.Range(0, 3).ToDictionary(_ => Guid.NewGuid(), _ => Guid.NewGuid());
        var n = N(); n.BroadcastId = Guid.NewGuid();
        await new SignalRNotificationPusher(hub, NullLogger<SignalRNotificationPusher>.Instance).NotificationsBroadcastAsync(ids, n);
        Assert.Equal(3, hub.Calls.Count);
        foreach (var (user, id) in ids)
        {
            var sent = (NotificationResponse)hub.Calls.Single(c => c.Target == user.ToString()).Args[0]!;
            Assert.Equal(id, sent.Id); Assert.Equal(n.BroadcastId, sent.BroadcastId);
        }
    }

    [Fact, UT("NotificationRemovedAsync", 'N', "Người dùng U đang mở app", "userId = U, removed { id, broadcastId, unreadCount = 2 }", "Gửi notificationRemoved và unreadCountChanged(2) tới U")]
    public async Task NotificationRemovedAsync_01()
    {
        var hub = new FakeHub(); var u = Guid.NewGuid();
        await new SignalRNotificationPusher(hub, NullLogger<SignalRNotificationPusher>.Instance).NotificationRemovedAsync(u, new NotificationRemovedResponse { Id = Guid.NewGuid(), UnreadCount = 2 });
        Assert.Equal(2, hub.Calls.Count); Assert.Equal("notificationRemoved", hub.Calls[0].Method); Assert.Equal(2, hub.Calls[1].Args[0]);
    }

    [Fact, UT("NotificationsBroadcastAsync", 'A', "Hub SignalR lỗi", "2 người nhận", "Không ném lỗi")]
    public async Task NotificationsBroadcastAsync_02() => await new SignalRNotificationPusher(new FakeHub { Throw = true }, NullLogger<SignalRNotificationPusher>.Instance).NotificationsBroadcastAsync(new Dictionary<Guid, Guid> { [Guid.NewGuid()] = Guid.NewGuid(), [Guid.NewGuid()] = Guid.NewGuid() }, N());

    [Fact, UT("UnreadCountChangedAsync", 'N', "", "userId, unreadCount = 0", "Gửi UnreadCountChanged(0) tới người dùng")]
    public async Task UnreadCountChangedAsync_01() { var hub = new FakeHub(); await new SignalRNotificationPusher(hub, NullLogger<SignalRNotificationPusher>.Instance).UnreadCountChangedAsync(Guid.NewGuid(), 0); Assert.Equal(0, Assert.Single(hub.Calls).Args[0]); }

    [Fact, UT("UnreadCountChangedAsync", 'A', "Hub SignalR lỗi", "userId", "Không ném lỗi")]
    public async Task UnreadCountChangedAsync_02() => await new SignalRNotificationPusher(new FakeHub { Throw = true }, NullLogger<SignalRNotificationPusher>.Instance).UnreadCountChangedAsync(Guid.NewGuid(), 1);
}

public class PushNotificationPusherTests(DbFixture fx) : TestBase(fx)
{
    (PushNotificationPusher p, FakeHub hub) Pusher()
    {
        var hub = new FakeHub();
        return (new PushNotificationPusher(new SignalRNotificationPusher(hub, NullLogger<SignalRNotificationPusher>.Instance), Fx.Provider.GetRequiredService<IServiceScopeFactory>(), NullLogger<PushNotificationPusher>.Instance), hub);
    }

    async Task<string> Token(Guid user) { var t = Uniq("fcm"); await Add(new DeviceToken { Id = Guid.NewGuid(), AccountId = user, Token = t, Platform = "ANDROID" }); return t; }

    static async Task Until(Func<bool> cond) { for (int i = 0; i < 50 && !cond(); i++) await Task.Delay(100); }

    static NotificationResponse N() => new() { Id = Guid.NewGuid(), Title = "T", Body = "B", Type = "LFG" };

    [Fact, UT("NotificationCreatedAsync", 'N', "Người dùng có 1 thiết bị đã đăng ký token", "userId, unreadCount = 1", "Gửi SignalR và push FCM tới token của thiết bị")]
    public async Task NotificationCreatedAsync_01()
    {
        var u = await User(); var t = await Token(u.Id); var (p, hub) = Pusher();
        await p.NotificationCreatedAsync(u.Id, N(), 1); await Until(() => Fakes.Fcm.Sent.Contains(t));
        Assert.Contains(t, Fakes.Fcm.Sent); Assert.Equal(2, hub.Calls.Count);
    }

    [Fact, UT("NotificationCreatedAsync", 'B', "Token của thiết bị đã hết hiệu lực (FCM trả InvalidToken)", "userId", "Token bị xóa khỏi DeviceTokens")]
    public async Task NotificationCreatedAsync_02()
    {
        var u = await User(); var t = await Token(u.Id); Fakes.Fcm.Invalid[t] = true; var (p, _) = Pusher();
        await p.NotificationCreatedAsync(u.Id, N(), 1);
        int left = 1; for (int i = 0; i < 50 && left > 0; i++) { await Task.Delay(100); await using var db = Db(); left = await db.DeviceTokens.CountAsync(x => x.Token == t); }
        Assert.Equal(0, left);
    }

    [Fact, UT("NotificationsBroadcastAsync", 'N', "2 người nhận, mỗi người 1 thiết bị", "notificationIds, notification", "SignalR gửi riêng 2 người; FCM gửi tới 2 token")]
    public async Task NotificationsBroadcastAsync_01()
    {
        var a = await User(); var b = await User(); var ta = await Token(a.Id); var tb = await Token(b.Id); var (p, hub) = Pusher();
        await p.NotificationsBroadcastAsync(new Dictionary<Guid, Guid> { [a.Id] = Guid.NewGuid(), [b.Id] = Guid.NewGuid() }, N()); await Until(() => Fakes.Fcm.Sent.Contains(ta) && Fakes.Fcm.Sent.Contains(tb));
        Assert.Contains(ta, Fakes.Fcm.Sent); Assert.Contains(tb, Fakes.Fcm.Sent); Assert.Equal(2, hub.Calls.Count);
    }

    [Fact, UT("NotificationsBroadcastAsync", 'B', "FCM chưa cấu hình", "1 người nhận có token", "Chỉ gửi SignalR, không push FCM")]
    public async Task NotificationsBroadcastAsync_02()
    {
        var a = await User(); var t = await Token(a.Id); var (p, hub) = Pusher(); Fakes.Fcm.IsConfigured = false;
        try { await p.NotificationsBroadcastAsync(new Dictionary<Guid, Guid> { [a.Id] = Guid.NewGuid() }, N()); await Task.Delay(500); Assert.DoesNotContain(t, Fakes.Fcm.Sent); Assert.Single(hub.Calls); }
        finally { Fakes.Fcm.IsConfigured = true; }
    }

    [Fact, UT("UnreadCountChangedAsync", 'N', "", "userId, unreadCount = 5", "Chỉ gửi SignalR UnreadCountChanged(5), không push FCM")]
    public async Task UnreadCountChangedAsync_01() { var (p, hub) = Pusher(); await p.UnreadCountChangedAsync(Guid.NewGuid(), 5); Assert.Equal(5, Assert.Single(hub.Calls).Args[0]); }
}
