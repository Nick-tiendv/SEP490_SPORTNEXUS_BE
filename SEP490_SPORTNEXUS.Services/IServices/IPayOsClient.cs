using System.Text.Json;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public record PayOsPaymentLink(string CheckoutUrl, string? QrCode, string? PaymentLinkId);

    /// <summary>Cổng thanh toán PayOS (chuyển khoản VietQR)</summary>
    public interface IPayOsClient
    {
        bool IsConfigured { get; }
        Task<PayOsPaymentLink> CreatePaymentLinkAsync(long orderCode, int amount, string description);
        bool VerifyWebhook(JsonElement data, string? signature);
        string Sign(string data);
    }
}
