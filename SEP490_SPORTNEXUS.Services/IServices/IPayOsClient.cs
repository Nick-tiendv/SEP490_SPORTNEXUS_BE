using System;
using System.Text.Json;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public record PayOsPaymentLink(string CheckoutUrl, string? QrCode, string? PaymentLinkId);

    /// <summary>Cổng thanh toán PayOS (chuyển khoản VietQR)</summary>
    public interface IPayOsClient
    {
        bool IsConfigured { get; }
        /// <param name="expiredAt">Hết thời điểm này PayOS không nhận thanh toán cho link nữa</param>
        /// <param name="returnUrl">Link mở lại sau khi thanh toán (null = PayOS:ReturnUrl). WalletService chọn theo platform; app dùng deep link, vd sportnexus://wallet/deposit-success</param>
        Task<PayOsPaymentLink> CreatePaymentLinkAsync(long orderCode, int amount, string description, DateTimeOffset expiredAt, string? returnUrl = null, string? cancelUrl = null);
        /// <summary>Hủy link thanh toán chưa trả trên PayOS (không ném lỗi, trả về false nếu PayOS từ chối)</summary>
        Task<bool> CancelPaymentLinkAsync(long orderCode, string reason);
        bool VerifyWebhook(JsonElement data, string? signature);
        string Sign(string data);
    }
}
