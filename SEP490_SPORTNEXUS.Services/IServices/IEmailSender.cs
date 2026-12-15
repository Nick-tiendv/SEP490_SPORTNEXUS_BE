using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface IEmailSender
    {
        /// <summary>Đã cấu hình SMTP (Email:SmtpHost, Email:FromAddress) hay chưa</summary>
        bool IsConfigured { get; }

        /// <summary>Hiển thị được ảnh nhúng cid: trong nội dung; false: ảnh chỉ đi kèm thành tệp đính kèm</summary>
        bool SupportsInlineImages => true;

        /// <summary>
        /// Gửi email dạng HTML; lỗi kết nối / xác thực SMTP sẽ ném exception.
        /// inlineImages: ảnh nhúng, tham chiếu trong HTML bằng &lt;img src="cid:{ContentId}"&gt;
        /// </summary>
        Task SendAsync(string toAddress, string subject, string htmlBody, IReadOnlyList<EmailInlineImage>? inlineImages = null);
    }

    /// <summary>Ảnh PNG nhúng trong email (Gmail chặn ảnh data: base64 nên phải nhúng theo cid)</summary>
    public record EmailInlineImage(string ContentId, byte[] Png);
}
