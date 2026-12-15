using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.Implementations;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using Xunit;

namespace SportNexus.ServiceTests;

public class BrevoEmailSenderTests
{
    sealed class Capture(HttpStatusCode status) : HttpMessageHandler
    {
        public HttpRequestMessage? Request; public string Body = "";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Request = request; Body = await request.Content!.ReadAsStringAsync(ct);
            return new HttpResponseMessage(status) { Content = new StringContent("{\"message\":\"x\"}") };
        }
    }

    static (BrevoEmailSender, Capture) Sender(HttpStatusCode status = HttpStatusCode.Created, string? apiKey = "brevo-test-key")
    {
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Email:BrevoApiKey"] = apiKey, ["Email:FromAddress"] = "no-reply@ut.vn", ["Email:FromName"] = "Sport Nexus"
        }).Build();
        var h = new Capture(status);
        return (new BrevoEmailSender(new HttpClient(h), cfg), h);
    }

    [Fact]
    public async Task TicketEmail_viaBrevo_sendsQrAsAttachment_noCid()
    {
        var (s, h) = Sender();
        await TicketEmail.SendAsync(s, NullLogger.Instance, "p@ut.vn", "Người Test", "Xác nhận đặt sân SportNexus", "Đơn đặt sân của bạn đã được xác nhận:",
            new[] { ("Sân", "A - 1") }, "BK-abc123");

        Assert.Equal("https://api.brevo.com/v3/smtp/email", h.Request!.RequestUri!.ToString());
        Assert.Equal("brevo-test-key", h.Request.Headers.GetValues("api-key").Single());
        using var json = JsonDocument.Parse(h.Body);
        var root = json.RootElement;
        Assert.Equal("p@ut.vn", root.GetProperty("to")[0].GetProperty("email").GetString());
        Assert.Equal("no-reply@ut.vn", root.GetProperty("sender").GetProperty("email").GetString());
        var html = root.GetProperty("htmlContent").GetString()!;
        Assert.DoesNotContain("cid:", html); Assert.Contains("ticket-qr.png", html); Assert.Contains("BK-abc123", html);
        var att = Assert.Single(root.GetProperty("attachment").EnumerateArray());
        Assert.Equal("ticket-qr.png", att.GetProperty("name").GetString());
        Assert.Equal(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G' }, Convert.FromBase64String(att.GetProperty("content").GetString()!)[..4]);
    }

    [Fact]
    public async Task SendAsync_brevoError_throws() =>
        await Assert.ThrowsAsync<HttpRequestException>(() => Sender(HttpStatusCode.Unauthorized).Item1.SendAsync("p@ut.vn", "s", "<p>x</p>"));

    [Fact]
    public void IsConfigured_requiresApiKey() => Assert.False(Sender(apiKey: null).Item1.IsConfigured);
}
