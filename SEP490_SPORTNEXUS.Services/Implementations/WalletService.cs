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
        /// Nạp tiền thật qua PayOS: tạo giao dịch "chờ thanh toán" và trả link / mã VietQR, tiền vào ví khi PayOS gọi webhook.
        /// Không có nạp giả lập; chưa cấu hình PayOS thì trả 503.
        /// </summary>
        public async Task<ApiResponse<object?>> DepositAsync(Guid userId, DepositRequest request)
        {
            if (request == null || request.Amount < MinDeposit || request.Amount > MaxDeposit || request.Amount != Math.Floor(request.Amount))
                return new ApiResponse<object?> { StatusCode = 400, Message = $"Số tiền nạp phải là số nguyên từ {MinDeposit:N0}đ đến {MaxDeposit:N0}đ", Data = null };

            if (!_payOs.IsConfigured)
                return new ApiResponse<object?> { StatusCode = 503, Message = "Chức năng nạp tiền tạm thời chưa sẵn sàng", Data = null };
            var urlError = ValidateRedirectUrl(request.ReturnUrl, "returnUrl") ?? ValidateRedirectUrl(request.CancelUrl, "cancelUrl");
            if (urlError != null) return new ApiResponse<object?> { StatusCode = 400, Message = urlError, Data = null };
            var platform = NullIfEmpty(request.Platform)?.ToLowerInvariant() ?? "web";
            if (platform != "web" && platform != "mobile")
                return new ApiResponse<object?> { StatusCode = 400, Message = "platform không hợp lệ, chỉ nhận \"web\" hoặc \"mobile\".", Data = null };
            // Mobile: lấy deep link từ cấu hình (thiếu thì null = dùng link web mặc định của PayOsClient)
            var returnUrl = NullIfEmpty(request.ReturnUrl) ?? (platform == "mobile" ? NullIfEmpty(_configuration["PayOS:MobileReturnUrl"]) : null);
            var cancelUrl = NullIfEmpty(request.CancelUrl) ?? (platform == "mobile" ? NullIfEmpty(_configuration["PayOS:MobileCancelUrl"]) : null);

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
                var expiresAt = DateTimeOffset.UtcNow.Add(DepositLifetime(_configuration));
                var link = await _payOs.CreatePaymentLinkAsync(orderCode, (int)request.Amount, $"NAP VI {orderCode % 1_000_000:D6}", expiresAt,
                    returnUrl, cancelUrl);
                return new ApiResponse<object?>
                {
                    StatusCode = 201,
                    Message = $"Đã tạo yêu cầu nạp tiền, vui lòng chuyển khoản theo mã QR trước {VietnamTime.Format(expiresAt)}",
                    Data = new { orderCode, amount = request.Amount, status = tx.Status, checkoutUrl = link.CheckoutUrl, qrCode = link.QrCode, expiresAt }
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

        /// <summary>Thời gian giữ link nạp tiền PayOS: PayOS:DepositExpireMinutes (mặc định 15 phút)</summary>
        internal static TimeSpan DepositLifetime(IConfiguration configuration) =>
            TimeSpan.FromMinutes(int.TryParse(configuration["PayOS:DepositExpireMinutes"], out var m) && m >= 1 && m <= 1440 ? m : 15);

        /// <summary>Chờ thêm sau khi link hết hạn rồi mới đánh dấu EXPIRED (phòng webhook đến trễ)</summary>
        private static readonly TimeSpan ExpireGrace = TimeSpan.FromMinutes(10);

        private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

        /// <summary>Link quay về sau thanh toán chỉ được trỏ tới web / app của hệ thống (chống lợi dụng làm link chuyển hướng lừa đảo)</summary>
        private string? ValidateRedirectUrl(string? url, string field)
        {
            url = NullIfEmpty(url);
            if (url == null) return null;
            if (url.Length > 500 || !Uri.TryCreate(url, UriKind.Absolute, out _)) return $"{field} không hợp lệ.";
            var prefixes = (_configuration["PayOS:AllowedReturnUrlPrefixes"] ?? "sportnexus://")
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Append(_configuration["PayOS:ReturnUrl"]).Append(_configuration["PayOS:CancelUrl"])
                .Where(p => !string.IsNullOrEmpty(p));
            return prefixes.Any(p => url.StartsWith(p!, StringComparison.OrdinalIgnoreCase))
                ? null
                : $"{field} không nằm trong danh sách link được phép (PayOS:AllowedReturnUrlPrefixes).";
        }

        /// <summary>Xem trạng thái 1 lần nạp tiền qua PayOS (PENDING_PAYMENT | SUCCESS | CANCELLED | EXPIRED | FAILED)</summary>
        public async Task<ApiResponse<object?>> GetDepositAsync(Guid userId, string orderCode)
        {
            var tx = await _context.Transactions.AsNoTracking()
                .FirstOrDefaultAsync(t => t.ExternalRef == orderCode && t.Type == TransactionType.DEPOSIT && t.Wallet.UserId == userId);
            if (tx == null) return new ApiResponse<object?> { StatusCode = 404, Message = "Không tìm thấy yêu cầu nạp tiền", Data = null };
            DateTimeOffset? expiresAt = tx.Status == PaymentService.PendingStatus ? tx.CreatedAt.Add(DepositLifetime(_configuration)) : null;
            return new ApiResponse<object?> { StatusCode = 200, Message = "Success", Data = new { orderCode, amount = tx.Amount, status = tx.Status, createdAt = tx.CreatedAt, expiresAt } };
        }

        /// <summary>Hủy yêu cầu nạp tiền chưa thanh toán (hủy cả link trên PayOS)</summary>
        public async Task<ApiResponse<object?>> CancelDepositAsync(Guid userId, string orderCode)
        {
            int updated = await _context.Transactions
                .Where(t => t.ExternalRef == orderCode && t.Type == TransactionType.DEPOSIT && t.Wallet.UserId == userId && t.Status == PaymentService.PendingStatus)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.Status, "CANCELLED"));
            if (updated == 0)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Không có yêu cầu nạp tiền đang chờ thanh toán", Data = null };
            if (long.TryParse(orderCode, out var code)) await _payOs.CancelPaymentLinkAsync(code, "Người dùng hủy");
            return new ApiResponse<object?> { StatusCode = 200, Message = "Đã hủy yêu cầu nạp tiền", Data = null };
        }

        /// <summary>Đánh dấu EXPIRED các lệnh nạp quá hạn chưa thanh toán và báo cho người dùng; trả về số lệnh đã xử lý</summary>
        public async Task<int> ExpirePendingDepositsAsync(DateTimeOffset now, System.Threading.CancellationToken ct = default)
        {
            var cutoff = now - DepositLifetime(_configuration) - ExpireGrace;
            var expired = await _context.Transactions.AsNoTracking()
                .Where(t => t.Type == TransactionType.DEPOSIT && t.Status == PaymentService.PendingStatus && t.CreatedAt < cutoff)
                .Select(t => new { t.Id, t.Amount, t.ExternalRef, t.Wallet.UserId, WalletId = t.WalletId })
                .Take(200).ToListAsync(ct);
            int count = 0;
            foreach (var t in expired)
            {
                // Đổi trạng thái có điều kiện: webhook có thể vừa cộng tiền
                int updated = await _context.Transactions.Where(x => x.Id == t.Id && x.Status == PaymentService.PendingStatus)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, PaymentService.ExpiredStatus), ct);
                if (updated == 0) continue;
                count++;
                try
                {
                    await _notificationService.SendAndLogNotificationAsync(t.UserId, "Nạp tiền không thành công",
                        $"Yêu cầu nạp {t.Amount:N0}đ (mã {t.ExternalRef}) đã hết hạn do chưa thanh toán. Nếu bạn đã chuyển khoản, tiền vẫn sẽ được cộng vào ví khi ngân hàng xác nhận.",
                        NotificationTypes.Wallet, NotificationReferenceTypes.Wallet, t.WalletId);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Notify expired deposit {OrderCode} failed", t.ExternalRef);
                }
            }
            return count;
        }

        /// <summary>Chi tiết 1 giao dịch trong ví của tôi</summary>
        public async Task<ApiResponse<System.Collections.Generic.List<VoucherResponse>?>> GetMyVouchersAsync(Guid userId, string? status)
        {
            string? filter = null;
            if (!string.IsNullOrWhiteSpace(status))
            {
                filter = VoucherStatuses.Normalize(status);
                if (filter == null)
                    return new ApiResponse<System.Collections.Generic.List<VoucherResponse>?> { StatusCode = 400, Message = $"status chỉ nhận: {string.Join(", ", VoucherStatuses.All)}", Data = null };
            }

            var now = DateTimeOffset.UtcNow;
            var query = _context.Vouchers.AsNoTracking().Where(v => v.UserId == userId && !v.IsDeleted);
            // Mã ACTIVE đã quá hạn được coi là EXPIRED
            if (filter == VoucherStatuses.Active) query = query.Where(v => v.Status == VoucherStatuses.Active && v.ExpiredDate > now);
            else if (filter == VoucherStatuses.Expired) query = query.Where(v => v.Status == VoucherStatuses.Expired || (v.Status == VoucherStatuses.Active && v.ExpiredDate <= now));
            else if (filter != null) query = query.Where(v => v.Status == filter);

            var data = await query.OrderByDescending(v => v.CreatedAt)
                .Select(v => new VoucherResponse
                {
                    Id = v.Id, DiscountPercent = v.DiscountPercent,
                    Status = v.Status == VoucherStatuses.Active && v.ExpiredDate <= now ? VoucherStatuses.Expired : v.Status,
                    ExpiredDate = v.ExpiredDate, SourceBookingId = v.SourceBookingId, CreatedAt = v.CreatedAt
                }).ToListAsync();
            return new ApiResponse<System.Collections.Generic.List<VoucherResponse>?>
            {
                StatusCode = 200, Message = data.Count == 0 ? "Bạn chưa có mã giảm giá nào" : "Success", Data = data
            };
        }

        public async Task<ApiResponse<WalletTransactionResponse?>> GetMyTransactionAsync(Guid userId, Guid transactionId)
        {
            var tx = await _context.Transactions.AsNoTracking()
                .FirstOrDefaultAsync(t => t.Id == transactionId && t.Wallet.UserId == userId);
            if (tx == null) return new ApiResponse<WalletTransactionResponse?> { StatusCode = 404, Message = "Không tìm thấy giao dịch", Data = null };
            return new ApiResponse<WalletTransactionResponse?> { StatusCode = 200, Message = "Success", Data = MapTransaction(tx) };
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
            OrderCode = t.Type == TransactionType.DEPOSIT ? t.ExternalRef : null,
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
