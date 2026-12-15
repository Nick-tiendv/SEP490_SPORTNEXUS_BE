using System.Net;
using Microsoft.Extensions.Logging;
using QRCoder;
using SEP490_SPORTNEXUS_BE.Services.IServices;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>
    /// Email vé (đặt sân / kèo LFG / giải đấu) kèm ảnh mã QR tĩnh của vé để check-in không cần mở ứng dụng.
    /// Ảnh nhúng theo cid (Gmail chặn ảnh data: base64); bên gửi không hỗ trợ cid (Brevo) thì ảnh là tệp đính kèm.
    /// Lỗi gửi chỉ ghi log, không làm hỏng nghiệp vụ
    /// </summary>
    public static class TicketEmail
    {
        public const string QrContentId = "ticket-qr";

        public static async Task SendAsync(IEmailSender sender, ILogger logger, string toAddress, string fullName, string subject,
            string intro, IEnumerable<(string Label, string Value)> details, string? qrCode)
        {
            try
            {
                string body = $"<p>Chào {WebUtility.HtmlEncode(fullName)},</p><p>{WebUtility.HtmlEncode(intro)}</p><ul>"
                    + string.Concat(details.Select(d => $"<li>{WebUtility.HtmlEncode(d.Label)}: {WebUtility.HtmlEncode(d.Value)}</li>")) + "</ul>";
                List<EmailInlineImage>? images = null;
                if (!string.IsNullOrEmpty(qrCode))
                {
                    images = new() { new EmailInlineImage(QrContentId, PngByteQRCodeHelper.GetQRCode(qrCode, QRCodeGenerator.ECCLevel.M, 8)) };
                    body += sender.SupportsInlineImages
                        ? "<p>Khi đến sân, đưa mã QR dưới đây (hoặc mã trên ứng dụng SportNexus) cho người điểm danh quét:</p>"
                            + $"<p><img src=\"cid:{QrContentId}\" alt=\"Mã QR vé\" width=\"240\" height=\"240\" /></p>"
                        : $"<p>Khi đến sân, mở ảnh mã QR trong tệp đính kèm <b>{QrContentId}.png</b> (hoặc mã trên ứng dụng SportNexus) cho người điểm danh quét.</p>";
                    body += $"<p>Mã vé: <b>{WebUtility.HtmlEncode(qrCode)}</b></p>"
                        + "<p>Không chia sẻ mã này cho người khác.</p>";
                }
                else body += "<p>Khi đến sân, mở ứng dụng SportNexus để hiện mã QR cho người điểm danh quét.</p>";
                await sender.SendAsync(toAddress, subject, body, images);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Send ticket email failed");
            }
        }
    }
}
