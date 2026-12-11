using System;
using System.Net;
using System.Net.Mail;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using SEP490_SPORTNEXUS_BE.Services.IServices;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Gửi email qua SMTP (Gmail, SendGrid, Mailtrap...). Cấu hình:
    /// Email:SmtpHost, Email:SmtpPort (mặc định 587), Email:SmtpUser, Email:SmtpPassword,
    /// Email:FromAddress, Email:FromName (mặc định "Sport Nexus"), Email:EnableSsl (mặc định true)
    /// </summary>
    public class SmtpEmailSender : IEmailSender
    {
        private readonly IConfiguration _configuration;

        public SmtpEmailSender(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        public bool IsConfigured =>
            !string.IsNullOrWhiteSpace(_configuration["Email:SmtpHost"]) && !string.IsNullOrWhiteSpace(_configuration["Email:FromAddress"]);

        public async Task SendAsync(string toAddress, string subject, string htmlBody, IReadOnlyList<EmailInlineImage>? inlineImages = null)
        {
            if (!IsConfigured) throw new InvalidOperationException("Chưa cấu hình gửi email (Email:SmtpHost, Email:FromAddress)");

            int port = int.TryParse(_configuration["Email:SmtpPort"], out var p) && p > 0 ? p : 587;
            bool enableSsl = !string.Equals(_configuration["Email:EnableSsl"], "false", StringComparison.OrdinalIgnoreCase);

            using var client = new SmtpClient(_configuration["Email:SmtpHost"], port) { EnableSsl = enableSsl, Timeout = 15000 };
            var user = _configuration["Email:SmtpUser"];
            if (!string.IsNullOrWhiteSpace(user)) client.Credentials = new NetworkCredential(user, _configuration["Email:SmtpPassword"]);

            using var message = new MailMessage
            {
                From = new MailAddress(_configuration["Email:FromAddress"]!, _configuration["Email:FromName"] ?? "Sport Nexus"),
                Subject = subject,
                Body = htmlBody,
                IsBodyHtml = true
            };
            message.To.Add(toAddress);
            if (inlineImages is { Count: > 0 })
            {
                var view = AlternateView.CreateAlternateViewFromString(htmlBody, System.Text.Encoding.UTF8, "text/html");
                foreach (var img in inlineImages)
                    view.LinkedResources.Add(new LinkedResource(new MemoryStream(img.Png), "image/png") { ContentId = img.ContentId });
                message.AlternateViews.Add(view);
            }
            await client.SendMailAsync(message);
        }
    }
}
