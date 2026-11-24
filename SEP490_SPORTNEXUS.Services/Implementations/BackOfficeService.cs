using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Repositories.Repository;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    public class PaymentService : IPaymentService
    {
        public const string Gateway = "PAYOS";
        public const string PendingStatus = "PENDING_PAYMENT";
        /// <summary>Lệnh nạp quá hạn chưa thanh toán (job DepositExpiryWorker)</summary>
        public const string ExpiredStatus = "EXPIRED";

        private readonly ApplicationDbContext _context;
        private readonly IWalletRepository _walletRepo;
        private readonly IPayOsClient _payOs;
        private readonly INotificationService _notificationService;
        private readonly ILogger<PaymentService> _logger;

        public PaymentService(ApplicationDbContext context, IWalletRepository walletRepo, IPayOsClient payOs, INotificationService notificationService, ILogger<PaymentService> logger)
        {
            _context = context;
            _walletRepo = walletRepo;
            _payOs = payOs;
            _notificationService = notificationService;
            _logger = logger;
        }

        public async Task<ApiResponse<object?>> ProcessPayOsWebhookAsync(string rawBody)
        {
            JsonElement root;
            try { root = JsonDocument.Parse(rawBody).RootElement.Clone(); }
            catch (JsonException) { return Fail(400, "Dữ liệu webhook không hợp lệ"); }

            if (!root.TryGetProperty("data", out var data) || !_payOs.VerifyWebhook(data, root.TryGetProperty("signature", out var sig) ? sig.GetString() : null))
                return Fail(400, "Sai chữ ký webhook");

            var orderCode = data.TryGetProperty("orderCode", out var oc) ? oc.ToString() : null;
            bool paid = data.TryGetProperty("code", out var code) && code.GetString() == "00";
            var tx = orderCode == null ? null : await _context.Transactions.AsNoTracking()
                .FirstOrDefaultAsync(t => t.ExternalRef == orderCode && t.Type == TransactionType.DEPOSIT);

            // PayOS gửi webhook thử khi đăng ký URL (orderCode không có trong hệ thống): vẫn trả 200
            if (tx == null) return new ApiResponse<object?> { StatusCode = 200, Message = "Không có giao dịch tương ứng, bỏ qua", Data = null };

            _context.PaymentGatewayLogs.Add(new PaymentGatewayLog { Id = Guid.NewGuid(), TransactionId = tx.Id, Gateway = Gateway, RawPayload = rawBody });
            await _context.SaveChangesAsync();

            if (!paid) return new ApiResponse<object?> { StatusCode = 200, Message = "Giao dịch chưa thành công", Data = null };

            decimal amount = data.TryGetProperty("amount", out var am) && am.TryGetDecimal(out var a) ? a : 0;
            if (amount != tx.Amount)
            {
                _logger.LogError("PayOS amount mismatch for order {OrderCode}: expected {Expected}, got {Actual}", orderCode, tx.Amount, amount);
                return Fail(400, "Số tiền không khớp với giao dịch nạp");
            }

            decimal newBalance;
            using (var dbTx = await _context.Database.BeginTransactionAsync())
            {
                // Chỉ cộng tiền 1 lần: chuyển trạng thái có điều kiện sang SUCCESS. Lệnh đã hủy / hết hạn ở phía hệ thống
                // nhưng ngân hàng vẫn báo đã nhận tiền thì vẫn phải cộng tiền cho người dùng
                int claimed = await _context.Transactions
                    .Where(t => t.Id == tx.Id && (t.Status == PendingStatus || t.Status == "CANCELLED" || t.Status == ExpiredStatus))
                    .ExecuteUpdateAsync(s => s.SetProperty(t => t.Status, "SUCCESS").SetProperty(t => t.CreatedAt, DateTimeOffset.UtcNow));
                if (claimed == 0)
                {
                    await dbTx.RollbackAsync();
                    return new ApiResponse<object?> { StatusCode = 200, Message = "Giao dịch đã được xử lý trước đó", Data = null };
                }

                var userId = await _context.Wallets.Where(w => w.Id == tx.WalletId).Select(w => w.UserId).FirstAsync();
                var wallet = await _walletRepo.GetOrCreateWalletForUpdateAsync(userId);
                wallet.Balance += tx.Amount;
                newBalance = wallet.Balance;
                await _context.SaveChangesAsync();
                await dbTx.CommitAsync();

                try
                {
                    await _notificationService.SendAndLogNotificationAsync(userId, "Nạp Điểm thành công",
                        $"Bạn đã nạp thành công {tx.Amount:N0} Điểm vào ví qua chuyển khoản. Số dư hiện tại: {newBalance:N0} Điểm.",
                        NotificationTypes.Wallet, NotificationReferenceTypes.Wallet, wallet.Id);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Notify deposit {OrderCode} failed", orderCode);
                }
            }
            return new ApiResponse<object?> { StatusCode = 200, Message = "Đã cộng tiền vào ví", Data = new { orderCode, amount = tx.Amount } };
        }

        private static ApiResponse<object?> Fail(int status, string message) => new() { StatusCode = status, Message = message, Data = null };
    }
}
