using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface IEmailSender
    {
        /// <summary>Đã cấu hình SMTP (Email:SmtpHost, Email:FromAddress) hay chưa</summary>
        bool IsConfigured { get; }

        /// <summary>Gửi email dạng HTML; lỗi kết nối / xác thực SMTP sẽ ném exception</summary>
        Task SendAsync(string toAddress, string subject, string htmlBody);
    }
}
