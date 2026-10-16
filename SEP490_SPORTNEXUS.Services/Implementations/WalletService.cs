using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Repositories.Repository;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    public class WalletService : IWalletService
    {
        private const decimal MinDeposit = 10_000m;
        private const decimal MaxDeposit = 50_000_000m;

        private readonly ApplicationDbContext _context;
        private readonly IWalletRepository _walletRepo;
        private readonly IConfiguration _configuration;
        private readonly INotificationService _notificationService;

        public WalletService(ApplicationDbContext context, IWalletRepository walletRepo, IConfiguration configuration, INotificationService notificationService)
        {
            _notificationService = notificationService;
            _context = context;
            _walletRepo = walletRepo;
            _configuration = configuration;
        }

        private static WalletResponse Map(Wallet w) => new()
        {
            WalletId = w.Id,
            Balance = w.Balance,
            FrozenBalance = w.FrozenBalance,
            AvailableBalance = w.Balance,
            TotalBalance = w.Balance + w.FrozenBalance
        };

        private static string Describe(string type, string status) => (type, status) switch
        {
            (nameof(TransactionType.FREEZE), LfgEscrowHelper.HoldStatus) => "Tạm giữ tiền tham gia kèo",
            (nameof(TransactionType.RELEASE), LfgEscrowHelper.ReleaseStatus) => "Chuyển tiền tạm giữ cho chủ kèo",
            (nameof(TransactionType.DEPOSIT), LfgEscrowHelper.ReleaseStatus) => "Nhận tiền từ người tham gia kèo",
            (nameof(TransactionType.REFUND), LfgEscrowHelper.RefundStatus) => "Hoàn tiền kèo",
            (nameof(TransactionType.PAYOUT), LfgEscrowHelper.RefundStatus) => "Hoàn tiền cho người tham gia kèo",
            (nameof(TransactionType.DEPOSIT), "LFG_JOIN") => "Nhận tiền từ người tham gia kèo",
            (nameof(TransactionType.PAYOUT), "LFG_JOIN") => "Thanh toán tham gia kèo",
            (nameof(TransactionType.DEPOSIT), _) => "Nạp tiền / nhận tiền",
            (nameof(TransactionType.FREEZE), _) => "Tạm giữ tiền",
            (nameof(TransactionType.RELEASE), _) => "Chuyển tiền tạm giữ",
            (nameof(TransactionType.PAYOUT), _) => "Thanh toán",
            (nameof(TransactionType.REFUND), _) => "Hoàn tiền",
            _ => type
        };

        public async Task<ApiResponse<WalletResponse?>> GetMyWalletAsync(Guid userId)
        {
            var wallet = await _walletRepo.GetOrCreateWalletAsync(userId);
            return new ApiResponse<WalletResponse?> { StatusCode = 200, Message = "Success", Data = Map(wallet) };
        }

        public async Task<ApiResponse<WalletResponse?>> DepositAsync(Guid userId, DepositRequest request)
        {
            // Nạp tiền giả lập (chưa nối cổng thanh toán thật). Có thể tắt bằng cấu hình Wallet:AllowMockDeposit = false.
            var allowMock = !string.Equals(_configuration["Wallet:AllowMockDeposit"], "false", StringComparison.OrdinalIgnoreCase);
            if (!allowMock)
                return new ApiResponse<WalletResponse?> { StatusCode = 403, Message = "Chức năng nạp tiền giả lập đã bị tắt", Data = null };

            if (request == null || request.Amount < MinDeposit || request.Amount > MaxDeposit)
                return new ApiResponse<WalletResponse?>
                {
                    StatusCode = 400,
                    Message = $"Số tiền nạp phải từ {MinDeposit:N0}đ đến {MaxDeposit:N0}đ",
                    Data = null
                };

            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var wallet = await _walletRepo.GetOrCreateWalletAsync(userId);
                wallet.Balance += request.Amount;
                _context.Wallets.Update(wallet);

                _context.Transactions.Add(new Transaction
                {
                    Id = Guid.NewGuid(),
                    WalletId = wallet.Id,
                    Type = TransactionType.DEPOSIT,
                    Amount = request.Amount,
                    Status = "SUCCESS"
                });

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                try
                {
                    await _notificationService.SendAndLogNotificationAsync(userId, "Nạp tiền thành công",
                        $"Bạn đã nạp {request.Amount:N0}đ vào ví. Số dư hiện tại: {wallet.Balance:N0}đ.",
                        NotificationTypes.Wallet, NotificationReferenceTypes.Wallet, wallet.Id);
                }
                catch
                {
                    // Thông báo là phụ: tiền đã vào ví, không báo lỗi cho người dùng
                }

                return new ApiResponse<WalletResponse?>
                {
                    StatusCode = 200,
                    Message = $"Nạp thành công {request.Amount:N0}đ",
                    Data = Map(wallet)
                };
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                return new ApiResponse<WalletResponse?> { StatusCode = 500, Message = "Lỗi hệ thống: " + ex.Message, Data = null };
            }
        }

        public async Task<ApiResponse<WalletTransactionPageResponse?>> GetMyTransactionsAsync(Guid userId, int page, int pageSize)
        {
            page = page < 1 ? 1 : page;
            pageSize = pageSize < 1 ? 20 : Math.Min(pageSize, 100);

            var wallet = await _walletRepo.GetOrCreateWalletAsync(userId);
            var query = _context.Transactions.AsNoTracking().Where(t => t.WalletId == wallet.Id);

            int total = await query.CountAsync();
            var items = await query
                .OrderByDescending(t => t.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(t => new WalletTransactionResponse
                {
                    Id = t.Id,
                    Type = t.Type.ToString(),
                    Amount = t.Amount,
                    Status = t.Status,
                    ReferenceId = t.ReferenceId,
                    CreatedAt = t.CreatedAt
                })
                .ToListAsync();
            foreach (var i in items) i.Description = Describe(i.Type, i.Status);

            return new ApiResponse<WalletTransactionPageResponse?>
            {
                StatusCode = 200,
                Message = total == 0 ? "Chưa có giao dịch nào" : "Success",
                Data = new WalletTransactionPageResponse { Page = page, PageSize = pageSize, TotalItems = total, Items = items }
            };
        }
    }
}
