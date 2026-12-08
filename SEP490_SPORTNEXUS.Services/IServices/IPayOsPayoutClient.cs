using System;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public enum PayOsPayoutState { Processing, Succeeded, Failed }

    /// <param name="BankReference">Mã giao dịch ngân hàng (có khi đã chuyển xong)</param>
    /// <param name="Error">Lý do lỗi PayOS trả về khi chuyển thất bại</param>
    public record PayOsPayoutResult(string PayoutId, PayOsPayoutState State, string? BankReference, string? Error);

    /// <summary>PayOS trả lời rõ là không tạo lệnh chi (sai thông tin, số dư kênh chi không đủ...): chắc chắn chưa chuyển tiền</summary>
    public class PayOsPayoutRejectedException : Exception
    {
        public PayOsPayoutRejectedException(string message) : base(message) { }
    }

    /// <summary>Chi hộ PayOS (kênh chuyển tiền): chuyển tiền rút về tài khoản ngân hàng người dùng</summary>
    public interface IPayOsPayoutClient
    {
        bool IsConfigured { get; }
        /// <summary>Tạo lệnh chi. referenceId dùng làm idempotency key nên gọi lại cùng referenceId không chuyển 2 lần.
        /// Ném PayOsPayoutRejectedException khi PayOS từ chối; lỗi mạng / hết giờ ném exception khác (chưa rõ đã tạo hay chưa)</summary>
        Task<PayOsPayoutResult> CreatePayoutAsync(string referenceId, int amount, string description, string toBin, string toAccountNumber);
        /// <summary>Tìm lệnh chi theo referenceId; null = PayOS không có lệnh nào</summary>
        Task<PayOsPayoutResult?> GetByReferenceAsync(string referenceId);
    }
}
