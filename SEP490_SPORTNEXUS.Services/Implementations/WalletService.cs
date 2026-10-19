using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Repositories.Repository;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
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
        private const int MaxRangeDays = 366;

        private readonly ApplicationDbContext _context;
        private readonly IWalletRepository _walletRepo;
        private readonly IConfiguration _configuration;
        private readonly INotificationService _notificationService;
        private readonly IBookingSettlementService _settlementService;
        private readonly ILogger<WalletService> _logger;
        private readonly IPayOsClient _payOs;

        public WalletService(ApplicationDbContext context, IWalletRepository walletRepo, IConfiguration configuration, INotificationService notificationService,
            IBookingSettlementService settlementService, ILogger<WalletService> logger, IPayOsClient payOs)
        {
            _payOs = payOs;
            _notificationService = notificationService;
            _context = context;
            _walletRepo = walletRepo;
            _configuration = configuration;
            _settlementService = settlementService;
            _logger = logger;
        }

        internal static WalletResponse Map(Wallet w) => new()
        {
            WalletId = w.Id,
            Balance = w.Balance,
            FrozenBalance = w.FrozenBalance,
            AvailableBalance = w.Balance,
            TotalBalance = w.Balance + w.FrozenBalance
        };

        public async Task<ApiResponse<WalletResponse?>> GetMyWalletAsync(Guid userId)
        {
            var wallet = await _walletRepo.GetOrCreateWalletAsync(userId);
            return new ApiResponse<WalletResponse?> { StatusCode = 200, Message = "Success", Data = Map(wallet) };
        }

        /// <summary>
        /// Nạp tiền. Có cấu hình PayOS: tạo giao dịch "chờ thanh toán" và trả link / mã VietQR, tiền vào ví khi PayOS gọi webhook.
        /// Nạp giả lập (cộng tiền ngay) chỉ chạy khi bật rõ ràng Wallet:AllowMockDeposit = true (mặc định TẮT để production
        /// không bị tạo tiền ảo) và FE gửi useMock = true hoặc chưa cấu hình PayOS. Tắt nạp giả lập thì useMock bị bỏ qua.
        /// </summary>
        public async Task<ApiResponse<object?>> DepositAsync(Guid userId, DepositRequest request)
        {
            if (request == null || request.Amount < MinDeposit || request.Amount > MaxDeposit || request.Amount != Math.Floor(request.Amount))
                return new ApiResponse<object?> { StatusCode = 400, Message = $"Số tiền nạp phải là số nguyên từ {MinDeposit:N0}đ đến {MaxDeposit:N0}đ", Data = null };

            bool allowMock = string.Equals(_configuration["Wallet:AllowMockDeposit"], "true", StringComparison.OrdinalIgnoreCase);
            if (allowMock && (request.UseMock || !_payOs.IsConfigured))
                return await MockDepositAsync(userId, request.Amount);
            // Server thật: luôn đi PayOS, FE gửi nhầm useMock = true cũng không bị chặn
            if (!_payOs.IsConfigured)
                return new ApiResponse<object?> { StatusCode = 503, Message = "Chức năng nạp tiền tạm thời chưa sẵn sàng", Data = null };

            var wallet = await _walletRepo.GetOrCreateWalletAsync(userId);
            // orderCode của PayOS là số nguyên dương, duy nhất
            long orderCode = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() * 10 + Random.Shared.Next(10);
            var tx = new Transaction
            {
                Id = Guid.NewGuid(),
                WalletId = wallet.Id,
                Type = TransactionType.DEPOSIT,
                Amount = request.Amount,
                Status = PaymentService.PendingStatus,
                ExternalRef = orderCode.ToString()
            };
            _context.Transactions.Add(tx);
            await _context.SaveChangesAsync();

            try
            {
                var link = await _payOs.CreatePaymentLinkAsync(orderCode, (int)request.Amount, $"NAP VI {orderCode % 1_000_000:D6}");
                return new ApiResponse<object?>
                {
                    StatusCode = 201,
                    Message = "Đã tạo yêu cầu nạp tiền, vui lòng chuyển khoản theo mã QR",
                    Data = new { orderCode, amount = request.Amount, status = tx.Status, checkoutUrl = link.CheckoutUrl, qrCode = link.QrCode }
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Create PayOS link failed for user {UserId}", userId);
                tx.Status = "FAILED";
                await _context.SaveChangesAsync();
                return new ApiResponse<object?> { StatusCode = 502, Message = "Không tạo được link thanh toán, vui lòng thử lại sau", Data = null };
            }
        }

        /// <summary>Xem trạng thái 1 lần nạp tiền qua PayOS (PENDING_PAYMENT | SUCCESS | CANCELLED | FAILED)</summary>
        public async Task<ApiResponse<object?>> GetDepositAsync(Guid userId, string orderCode)
        {
            var tx = await _context.Transactions.AsNoTracking()
                .FirstOrDefaultAsync(t => t.ExternalRef == orderCode && t.Type == TransactionType.DEPOSIT && t.Wallet.UserId == userId);
            if (tx == null) return new ApiResponse<object?> { StatusCode = 404, Message = "Không tìm thấy yêu cầu nạp tiền", Data = null };
            return new ApiResponse<object?> { StatusCode = 200, Message = "Success", Data = new { orderCode, amount = tx.Amount, status = tx.Status, createdAt = tx.CreatedAt } };
        }

        /// <summary>Hủy yêu cầu nạp tiền chưa thanh toán</summary>
        public async Task<ApiResponse<object?>> CancelDepositAsync(Guid userId, string orderCode)
        {
            int updated = await _context.Transactions
                .Where(t => t.ExternalRef == orderCode && t.Type == TransactionType.DEPOSIT && t.Wallet.UserId == userId && t.Status == PaymentService.PendingStatus)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.Status, "CANCELLED"));
            return updated == 0
                ? new ApiResponse<object?> { StatusCode = 400, Message = "Không có yêu cầu nạp tiền đang chờ thanh toán", Data = null }
                : new ApiResponse<object?> { StatusCode = 200, Message = "Đã hủy yêu cầu nạp tiền", Data = null };
        }

        private async Task<ApiResponse<object?>> MockDepositAsync(Guid userId, decimal amount)
        {
            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var wallet = await _walletRepo.GetOrCreateWalletForUpdateAsync(userId);
                wallet.Balance += amount;
                _context.Transactions.Add(new Transaction
                {
                    Id = Guid.NewGuid(),
                    WalletId = wallet.Id,
                    Type = TransactionType.DEPOSIT,
                    Amount = amount,
                    Status = "SUCCESS",
                    Note = "Nạp giả lập (môi trường test)"
                });
                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                try
                {
                    await _notificationService.SendAndLogNotificationAsync(userId, "Nạp tiền thành công",
                        $"Bạn đã nạp {amount:N0}đ vào ví. Số dư hiện tại: {wallet.Balance:N0}đ.",
                        NotificationTypes.Wallet, NotificationReferenceTypes.Wallet, wallet.Id);
                }
                catch
                {
                    // Thông báo là phụ: tiền đã vào ví
                }
                return new ApiResponse<object?> { StatusCode = 200, Message = $"Nạp thành công {amount:N0}đ", Data = Map(wallet) };
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _logger.LogError(ex, "Deposit failed for user {UserId}", userId);
                return new ApiResponse<object?> { StatusCode = 500, Message = "Nạp tiền thất bại, vui lòng thử lại sau", Data = null };
            }
        }

        public async Task<ApiResponse<WalletTransactionPageResponse?>> GetMyTransactionsAsync(Guid userId, WalletTransactionFilterRequest filter)
        {
            filter ??= new WalletTransactionFilterRequest();
            var wallet = await _walletRepo.GetOrCreateWalletAsync(userId);
            var (query, error) = ApplyFilter(_context.Transactions.AsNoTracking().Where(t => t.WalletId == wallet.Id), filter);
            if (error != null) return new ApiResponse<WalletTransactionPageResponse?> { StatusCode = 400, Message = error, Data = null };

            int page = filter.Page < 1 ? 1 : filter.Page;
            int pageSize = filter.PageSize < 1 ? 20 : Math.Min(filter.PageSize, 100);
            int total = await query!.CountAsync();
            var rows = await query!
                .OrderByDescending(t => t.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            return new ApiResponse<WalletTransactionPageResponse?>
            {
                StatusCode = 200,
                Message = total == 0 ? "Chưa có giao dịch nào" : "Success",
                Data = new WalletTransactionPageResponse { Page = page, PageSize = pageSize, TotalItems = total, Items = rows.Select(MapTransaction).ToList() }
            };
        }

        internal static WalletTransactionResponse MapTransaction(Transaction t) => new()
        {
            Id = t.Id,
            Type = t.Type.ToString(),
            Amount = t.Amount,
            Status = t.Status,
            Description = WalletTransactionDisplay.Describe(t.Type.ToString(), t.Status),
            BalanceChange = WalletTransactionDisplay.BalanceChange(t.Type, t.Status, t.Amount),
            Note = t.Note,
            ReferenceId = t.ReferenceId,
            CreatedAt = t.CreatedAt
        };

        /// <summary>Lọc giao dịch theo loại / trạng thái / khoảng ngày (giờ Việt Nam)</summary>
        internal static (IQueryable<Transaction>? Query, string? Error) ApplyFilter(IQueryable<Transaction> query, WalletTransactionFilterRequest filter)
        {
            if (!string.IsNullOrWhiteSpace(filter.Type))
            {
                if (!Enum.TryParse<TransactionType>(filter.Type.Trim(), true, out var type) || !Enum.IsDefined(type))
                    return (null, $"type chỉ nhận: {string.Join(", ", Enum.GetNames<TransactionType>())}");
                query = query.Where(t => t.Type == type);
            }
            if (!string.IsNullOrWhiteSpace(filter.Status))
            {
                var status = filter.Status.Trim().ToUpperInvariant();
                query = query.Where(t => t.Status == status);
            }
            if (filter.From.HasValue && filter.To.HasValue && filter.From.Value.Date > filter.To.Value.Date)
                return (null, "Ngày bắt đầu không được sau ngày kết thúc");
            if (filter.From.HasValue)
            {
                var from = VietnamTime.StartOfDayUtc(filter.From.Value);
                query = query.Where(t => t.CreatedAt >= from);
            }
            if (filter.To.HasValue)
            {
                var to = VietnamTime.StartOfDayUtc(filter.To.Value.Date.AddDays(1));
                query = query.Where(t => t.CreatedAt < to);
            }
            return (query, null);
        }

        public async Task<ApiResponse<OwnerEarningsResponse?>> GetOwnerEarningsAsync(Guid ownerId, DateTime? fromDate, DateTime? toDate)
        {
            var to = (toDate ?? VietnamTime.Today).Date;
            var from = (fromDate ?? to.AddDays(-29)).Date;
            if (from > to) return new ApiResponse<OwnerEarningsResponse?> { StatusCode = 400, Message = "Ngày bắt đầu không được sau ngày kết thúc", Data = null };
            if ((to - from).TotalDays + 1 > MaxRangeDays) return new ApiResponse<OwnerEarningsResponse?> { StatusCode = 400, Message = $"Chỉ xem được tối đa {MaxRangeDays} ngày mỗi lần", Data = null };

            var fromUtc = VietnamTime.StartOfDayUtc(from);
            var toUtc = VietnamTime.StartOfDayUtc(to.AddDays(1));
            var wallet = await _walletRepo.GetOrCreateWalletAsync(ownerId);

            var ownerBookings = _context.Bookings.AsNoTracking().Where(b => !b.IsDeleted && b.CourtSlot.Court.Facility.OwnerId == ownerId);

            // Đơn đang giữ tiền: đã xác nhận (đủ tiền), chưa tới giờ chuyển cho chủ sân
            var pending = await ownerBookings
                .Where(b => b.SettledAt == null && (b.Status == BookingStatus.PAID || b.Status == BookingStatus.CHECKED_IN)
                    && (b.DynamicQRCode == null || !b.DynamicQRCode.StartsWith("WALKIN|")))
                .Select(b => new { b.TotalAmount, FacilityId = b.CourtSlot.Court.FacilityId })
                .ToListAsync();

            // Đơn chơi xong đã chuyển tiền trong kỳ
            var settled = await ownerBookings
                .Where(b => b.SettledAt >= fromUtc && b.SettledAt < toUtc && b.Status != BookingStatus.CANCELLED)
                .Select(b => new { b.OwnerEarning, b.PlatformFee, FacilityId = b.CourtSlot.Court.FacilityId })
                .ToListAsync();

            // Đơn bị hủy trong kỳ: chủ sân nhận phí hủy
            var cancelled = await ownerBookings
                .Where(b => b.Status == BookingStatus.CANCELLED
                    && _context.BookingCancellations.Any(c => c.BookingId == b.Id && c.CreatedAt >= fromUtc && c.CreatedAt < toUtc))
                .Select(b => new { b.OwnerEarning, b.PlatformFee, FacilityId = b.CourtSlot.Court.FacilityId })
                .ToListAsync();

            decimal walkIn = await ownerBookings
                .Where(b => b.DynamicQRCode != null && b.DynamicQRCode.StartsWith("WALKIN|")
                    && (b.Status == BookingStatus.PAID || b.Status == BookingStatus.CHECKED_IN)
                    && b.CourtSlot.StartTime >= fromUtc && b.CourtSlot.StartTime < toUtc)
                .SumAsync(b => (decimal?)b.TotalAmount) ?? 0;

            var walletTx = _context.Transactions.AsNoTracking().Where(t => t.WalletId == wallet.Id && t.CreatedAt >= fromUtc && t.CreatedAt < toUtc);
            decimal tournamentFees = await walletTx.Where(t => t.Type == TransactionType.DEPOSIT && t.Status == "TOURNAMENT_FEE").SumAsync(t => (decimal?)t.Amount) ?? 0;
            decimal promotionSpending = await walletTx.Where(t => t.Type == TransactionType.PAYOUT && t.Status == PromotionService.PaymentStatus).SumAsync(t => (decimal?)t.Amount) ?? 0;
            decimal withdrawn = await walletTx.Where(t => t.Type == TransactionType.RELEASE && t.Status == "WITHDRAWN").SumAsync(t => (decimal?)t.Amount) ?? 0;
            decimal prizesPaid = await walletTx.Where(t => t.Type == TransactionType.RELEASE && t.Status == "PRIZE_PAYOUT").SumAsync(t => (decimal?)t.Amount) ?? 0;
            decimal prizeFundsHeld = await _context.Tournaments.AsNoTracking()
                .Where(t => !t.IsDeleted && t.SettledAt == null && t.Facility.OwnerId == ownerId)
                .SumAsync(t => (decimal?)(t.PrizeFundAmount - t.PrizePaidAmount)) ?? 0;

            var facilities = await _context.Facilities.AsNoTracking().Where(f => f.OwnerId == ownerId)
                .Select(f => new { f.Id, f.Name, f.IsDeleted }).ToListAsync();

            decimal bookingEarnings = settled.Sum(b => b.OwnerEarning);
            decimal cancelFees = cancelled.Sum(b => b.OwnerEarning);
            var data = new OwnerEarningsResponse
            {
                From = from,
                To = to,
                Balance = wallet.Balance,
                FrozenBalance = wallet.FrozenBalance,
                PendingBookingAmount = pending.Sum(b => b.TotalAmount),
                PendingBookings = pending.Count,
                SettlementHoldHours = _settlementService.HoldTime.TotalHours,
                BookingEarnings = bookingEarnings,
                CancellationFeeEarnings = cancelFees,
                PlatformFees = settled.Sum(b => b.PlatformFee) + cancelled.Sum(b => b.PlatformFee),
                TournamentFeeEarnings = tournamentFees,
                PrizesPaid = prizesPaid,
                PrizeFundsHeld = prizeFundsHeld,
                WalkInCashRevenue = walkIn,
                PromotionSpending = promotionSpending,
                Withdrawn = withdrawn,
                NetIncome = bookingEarnings + cancelFees + tournamentFees - prizesPaid - promotionSpending,
                ByFacility = facilities
                    .Select(f => new OwnerEarningFacilityItem
                    {
                        FacilityId = f.Id,
                        FacilityName = f.Name,
                        BookingEarnings = settled.Where(b => b.FacilityId == f.Id).Sum(b => b.OwnerEarning),
                        CancellationFeeEarnings = cancelled.Where(b => b.FacilityId == f.Id).Sum(b => b.OwnerEarning),
                        PendingBookingAmount = pending.Where(b => b.FacilityId == f.Id).Sum(b => b.TotalAmount)
                    })
                    .Where(x => !facilities.First(f => f.Id == x.FacilityId).IsDeleted || x.BookingEarnings != 0 || x.CancellationFeeEarnings != 0 || x.PendingBookingAmount != 0)
                    .OrderByDescending(x => x.BookingEarnings + x.CancellationFeeEarnings)
                    .ToList()
            };
            return new ApiResponse<OwnerEarningsResponse?> { StatusCode = 200, Message = "Success", Data = data };
        }
    }
}
