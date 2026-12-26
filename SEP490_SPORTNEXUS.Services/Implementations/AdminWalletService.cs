using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Repositories.Repository;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>Admin quản lý ví: xem mọi ví / giao dịch, điều chỉnh số dư có ghi lý do, thống kê dòng tiền</summary>
    public class AdminWalletService : IAdminWalletService
    {
        private const int MaxRangeDays = 366;
        private const decimal MaxAdjust = 100_000_000m;

        /// <summary>
        /// Wallet:AllowAdminCredit: cho Admin CỘNG tiền (tiền ảo để test) vào ví. Đang bật trong appsettings.json cho cả server deploy;
        /// khi lên hệ thống thật thì tắt (env Wallet__AllowAdminCredit=false) vì tiền cộng tay không có nguồn thật. Trừ tiền luôn được phép.
        /// </summary>
        private bool AllowAdminCredit => string.Equals(_configuration["Wallet:AllowAdminCredit"], "true", StringComparison.OrdinalIgnoreCase);

        private readonly ApplicationDbContext _context;
        private readonly IWalletRepository _walletRepo;
        private readonly IBookingSettlementService _settlementService;
        private readonly IBookingService _bookingService;
        private readonly Microsoft.Extensions.Configuration.IConfiguration _configuration;
        private readonly INotificationService _notificationService;
        private readonly ILogger<AdminWalletService> _logger;

        public AdminWalletService(ApplicationDbContext context, IWalletRepository walletRepo, IBookingSettlementService settlementService,
            INotificationService notificationService, ILogger<AdminWalletService> logger, IBookingService bookingService,
            Microsoft.Extensions.Configuration.IConfiguration configuration)
        {
            _configuration = configuration;
            _bookingService = bookingService;
            _context = context;
            _walletRepo = walletRepo;
            _settlementService = settlementService;
            _notificationService = notificationService;
            _logger = logger;
        }

        private IQueryable<AdminWalletListItemResponse> WalletQuery() =>
            _context.Wallets.AsNoTracking().Select(w => new AdminWalletListItemResponse
            {
                WalletId = w.Id,
                UserId = w.UserId,
                FullName = w.User.FullName,
                Email = w.User.Email,
                Phone = w.User.Phone,
                RoleName = w.User.Role.Name,
                IsActive = w.User.IsActive,
                Balance = w.Balance,
                FrozenBalance = w.FrozenBalance,
                TransactionCount = _context.Transactions.Count(t => t.WalletId == w.Id),
                LastTransactionAt = _context.Transactions.Where(t => t.WalletId == w.Id).Max(t => (DateTimeOffset?)t.CreatedAt),
                IsSystem = w.UserId == SystemAccount.Id
            });

        /// <summary>
        /// Trạng thái REFUND không phải hoàn tiền đặt sân: trả lại rút tiền, hoàn gói đẩy tin, hoàn thuê sân giải,
        /// lệ phí giải (SUCCESS), quỹ thưởng trả lại, hoàn suất kèo LFG (đã tính trong luồng kèo)
        /// </summary>
        private static readonly string[] NonBookingRefundStatuses =
        {
            "SUCCESS", "PRIZE_FUND_RETURN", LfgEscrowHelper.RefundStatus, WithdrawalReturnRejected, WithdrawalReturnCancelled,
            PromotionService.RefundStatus, TournamentRentalHelper.RefundStatus
        };
        private const string WithdrawalReturnRejected = "WITHDRAW_REJECTED";
        private const string WithdrawalReturnCancelled = "WITHDRAW_CANCELLED";

        public async Task<ApiResponse<PagedResponse<AdminWalletListItemResponse>?>> GetWalletsAsync(AdminWalletFilterRequest filter)
        {
            filter ??= new AdminWalletFilterRequest();
            int page = filter.Page < 1 ? 1 : filter.Page;
            int pageSize = filter.PageSize < 1 ? 20 : Math.Min(filter.PageSize, 100);

            var query = WalletQuery();
            if (!string.IsNullOrWhiteSpace(filter.Keyword))
            {
                var keyword = filter.Keyword.Trim();
                var pattern = $"%{keyword}%";
                query = query.Where(w => EF.Functions.ILike(w.FullName, pattern) || (w.Email != null && EF.Functions.ILike(w.Email, pattern))
                    || (w.Phone != null && w.Phone.Contains(keyword)));
            }
            if (!string.IsNullOrWhiteSpace(filter.Role))
            {
                var role = filter.Role.Trim().ToLower();
                query = query.Where(w => w.RoleName.ToLower() == role);
            }
            if (filter.Negative == true) query = query.Where(w => w.Balance < 0 && !w.IsSystem);

            var sortBy = (filter.SortBy ?? "balance_desc").Trim().ToLowerInvariant();
            if (sortBy is not ("balance_desc" or "balance_asc" or "frozen_desc" or "recent"))
                return Fail<PagedResponse<AdminWalletListItemResponse>?>(400, "sortBy chỉ nhận: balance_desc, balance_asc, frozen_desc, recent");
            query = sortBy switch
            {
                "balance_asc" => query.OrderBy(w => w.Balance),
                "frozen_desc" => query.OrderByDescending(w => w.FrozenBalance),
                "recent" => query.OrderByDescending(w => w.LastTransactionAt),
                _ => query.OrderByDescending(w => w.Balance)
            };

            int total = await query.CountAsync();
            var items = await query.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
            return new ApiResponse<PagedResponse<AdminWalletListItemResponse>?>
            {
                StatusCode = 200,
                Message = total == 0 ? "Không có ví nào phù hợp" : "Success",
                Data = new PagedResponse<AdminWalletListItemResponse> { Page = page, PageSize = pageSize, TotalItems = total, Items = items }
            };
        }

        public async Task<ApiResponse<AdminWalletDetailResponse?>> GetWalletDetailAsync(Guid userId)
        {
            if (!await _context.Accounts.AnyAsync(a => a.Id == userId))
                return Fail<AdminWalletDetailResponse?>(404, "Không tìm thấy tài khoản");
            await _walletRepo.GetOrCreateWalletAsync(userId);

            var basic = await WalletQuery().FirstAsync(w => w.UserId == userId);
            // Gom theo (loại, trạng thái) trên DB thay vì tải mọi giao dịch: BalanceChange tuyến tính theo số tiền
            var groups = await _context.Transactions.AsNoTracking().Where(t => t.WalletId == basic.WalletId)
                .GroupBy(t => new { t.Type, t.Status, IsTopUp = t.ReferenceId == null })
                .Select(g => new { g.Key.Type, g.Key.Status, g.Key.IsTopUp, Amount = g.Sum(t => t.Amount) })
                .ToListAsync();
            var changes = groups.Select(g => WalletTransactionDisplay.BalanceChange(g.Type, g.Status, g.Amount)).ToList();
            var recent = await _context.Transactions.AsNoTracking().Where(t => t.WalletId == basic.WalletId)
                .OrderByDescending(t => t.CreatedAt).Take(20).ToListAsync();

            var data = new AdminWalletDetailResponse
            {
                WalletId = basic.WalletId,
                UserId = basic.UserId,
                FullName = basic.FullName,
                Email = basic.Email,
                Phone = basic.Phone,
                RoleName = basic.RoleName,
                IsActive = basic.IsActive,
                Balance = basic.Balance,
                FrozenBalance = basic.FrozenBalance,
                TransactionCount = basic.TransactionCount,
                LastTransactionAt = basic.LastTransactionAt,
                IsSystem = basic.IsSystem,
                TotalDeposited = groups.Where(g => g.Type == TransactionType.DEPOSIT && g.Status == "SUCCESS" && g.IsTopUp).Sum(g => g.Amount),
                TotalIn = changes.Where(c => c > 0).Sum(),
                TotalOut = -changes.Where(c => c < 0).Sum(),
                RecentTransactions = recent
                    .Select(t => ToAdminTx(t, basic.UserId, basic.FullName, basic.RoleName)).ToList()
            };
            return new ApiResponse<AdminWalletDetailResponse?> { StatusCode = 200, Message = "Success", Data = data };
        }

        public async Task<ApiResponse<PagedResponse<AdminWalletTransactionResponse>?>> GetTransactionsAsync(AdminWalletTransactionFilterRequest filter)
        {
            filter ??= new AdminWalletTransactionFilterRequest();
            var baseQuery = _context.Transactions.AsNoTracking().AsQueryable();
            if (filter.UserId.HasValue) baseQuery = baseQuery.Where(t => t.Wallet.UserId == filter.UserId.Value);
            if (filter.ReferenceId.HasValue) baseQuery = baseQuery.Where(t => t.ReferenceId == filter.ReferenceId.Value);
            if (filter.MinAmount.HasValue) baseQuery = baseQuery.Where(t => t.Amount >= filter.MinAmount.Value);

            var (query, error) = WalletService.ApplyFilter(baseQuery, filter);
            if (error != null) return Fail<PagedResponse<AdminWalletTransactionResponse>?>(400, error);

            int page = filter.Page < 1 ? 1 : filter.Page;
            int pageSize = filter.PageSize < 1 ? 20 : Math.Min(filter.PageSize, 100);
            int total = await query!.CountAsync();
            var rows = await query!
                .OrderByDescending(t => t.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(t => new { Tx = t, t.Wallet.UserId, t.Wallet.User.FullName, RoleName = t.Wallet.User.Role.Name })
                .ToListAsync();

            return new ApiResponse<PagedResponse<AdminWalletTransactionResponse>?>
            {
                StatusCode = 200,
                Message = total == 0 ? "Không có giao dịch nào phù hợp" : "Success",
                Data = new PagedResponse<AdminWalletTransactionResponse>
                {
                    Page = page, PageSize = pageSize, TotalItems = total,
                    Items = rows.Select(r => ToAdminTx(r.Tx, r.UserId, r.FullName, r.RoleName)).ToList()
                }
            };
        }

        public async Task<ApiResponse<WalletResponse?>> AdjustBalanceAsync(Guid adminId, Guid userId, AdjustWalletRequest request)
        {
            var reason = request?.Reason?.Trim();
            if (string.IsNullOrWhiteSpace(reason)) return Fail<WalletResponse?>(400, "Vui lòng nhập lý do điều chỉnh");
            if (request!.Amount == 0 || Math.Abs(request.Amount) > MaxAdjust)
                return Fail<WalletResponse?>(400, $"Số tiền điều chỉnh phải khác 0 và không vượt quá {MaxAdjust:N0} Điểm");
            if (request.Amount > 0 && !AllowAdminCredit)
                return Fail<WalletResponse?>(403, "Không được cộng tiền tay vào ví trên hệ thống thật. Hoàn tiền cho người dùng qua hủy đơn hoặc xử lý khiếu nại.");
            if (!await _context.Accounts.AnyAsync(a => a.Id == userId))
                return Fail<WalletResponse?>(404, "Không tìm thấy tài khoản");

            using var tx = await _context.Database.BeginTransactionAsync();
            var wallet = await _walletRepo.GetOrCreateWalletForUpdateAsync(userId);
            if (request.Amount < 0 && wallet.Balance + request.Amount < 0)
            {
                await tx.RollbackAsync();
                return Fail<WalletResponse?>(400, $"Số dư hiện tại ({wallet.Balance:N0} Điểm) không đủ để trừ {-request.Amount:N0} Điểm");
            }

            wallet.Balance += request.Amount;
            _context.Transactions.Add(new Transaction
            {
                Id = Guid.NewGuid(),
                WalletId = wallet.Id,
                Type = request.Amount > 0 ? TransactionType.DEPOSIT : TransactionType.PAYOUT,
                Amount = Math.Abs(request.Amount),
                Status = WalletTransactionDisplay.AdminAdjustStatus,
                ReferenceId = adminId,
                Note = reason
            });
            await _context.SaveChangesAsync();
            await tx.CommitAsync();

            try
            {
                await _notificationService.SendAndLogNotificationAsync(userId, "Số dư ví được điều chỉnh",
                    $"Quản trị viên đã {(request.Amount > 0 ? "cộng" : "trừ")} {Math.Abs(request.Amount):N0} Điểm vào ví của bạn. Lý do: {reason}. Số dư hiện tại: {wallet.Balance:N0} Điểm.",
                    NotificationTypes.Wallet, NotificationReferenceTypes.Wallet, wallet.Id);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Notify wallet adjustment failed for user {UserId}", userId);
            }

            return new ApiResponse<WalletResponse?> { StatusCode = 200, Message = "Đã điều chỉnh số dư", Data = WalletService.Map(wallet) };
        }

        public async Task<ApiResponse<CommissionSettingResponse?>> GetCommissionAsync()
        {
            var updatedAt = await _context.SystemSettings.AsNoTracking().Where(s => s.Key == PlatformSettings.BookingFeePercentKey)
                .Select(s => (DateTimeOffset?)s.UpdatedAt).FirstOrDefaultAsync();
            return new ApiResponse<CommissionSettingResponse?>
            {
                StatusCode = 200, Message = "Success",
                Data = new CommissionSettingResponse { BookingFeePercent = await PlatformSettings.GetBookingFeePercentAsync(_context, _configuration), UpdatedAt = updatedAt }
            };
        }

        public async Task<ApiResponse<CommissionSettingResponse?>> UpdateCommissionAsync(Guid adminId, CommissionSettingRequest request)
        {
            var pct = request?.BookingFeePercent ?? -1;
            if (pct < 0 || pct > 50) return Fail<CommissionSettingResponse?>(400, "% hoa hồng phải từ 0 đến 50");
            var old = await PlatformSettings.GetBookingFeePercentAsync(_context, _configuration);
            _context.AuditLogs.Add(new Repositories.Entities.System.AuditLog
            {
                Id = Guid.NewGuid(), UserId = adminId, Action = "UPDATE_BOOKING_FEE_PERCENT", TableName = "SystemSettings",
                OldValues = System.Text.Json.JsonSerializer.Serialize(new { BookingFeePercent = old }),
                NewValues = System.Text.Json.JsonSerializer.Serialize(new { BookingFeePercent = pct })
            });
            PolicyNotice.AddSettings(_context, adminId, (PlatformSettings.BookingFeePercentKey, old, pct));
            // SetAsync lưu luôn AuditLog và thông báo vừa thêm
            await PlatformSettings.SetAsync(_context, PlatformSettings.BookingFeePercentKey, pct.ToString(System.Globalization.CultureInfo.InvariantCulture), adminId);
            var res = await GetCommissionAsync();
            res.Message = $"Đã đặt hoa hồng {pct}% (áp dụng cho các đơn chuyển tiền cho chủ sân từ bây giờ; đơn đã chuyển tiền giữ % cũ)";
            return res;
        }

        public async Task<ApiResponse<object?>> RunSettlementAsync(Guid? adminId = null)
        {
            var now = DateTimeOffset.UtcNow;
            int expiredSplit = await _bookingService.ExpireUnpaidSplitBookingsAsync(now);
            int expiredLfg = await _settlementService.ExpireUnfilledLfgAsync(now);
            int settled = await _settlementService.SettleDueAsync(now);
            Helpers.AuditTrail.Add(_context, adminId, Helpers.AuditTrail.RunSettlement, "Bookings", null,
                new { SettledBookings = settled, ExpiredSplitBookings = expiredSplit, ExpiredLfgCards = expiredLfg });
            await _context.SaveChangesAsync();
            return new ApiResponse<object?>
            {
                StatusCode = 200,
                Message = settled == 0 ? "Không có đơn nào đến hạn chuyển tiền" : $"Đã chuyển tiền cho chủ sân của {settled} đơn",
                Data = new { SettledBookings = settled, ExpiredSplitBookings = expiredSplit, ExpiredLfgCards = expiredLfg, HoldHours = _settlementService.HoldTime.TotalHours }
            };
        }

        public async Task<ApiResponse<AdminCashFlowStatisticsResponse?>> GetStatisticsAsync(DateTime? fromDate, DateTime? toDate)
        {
            var to = (toDate ?? VietnamTime.Today).Date;
            var from = (fromDate ?? to.AddDays(-29)).Date;
            if (from > to) return Fail<AdminCashFlowStatisticsResponse?>(400, "Ngày bắt đầu không được sau ngày kết thúc");
            if ((to - from).TotalDays + 1 > MaxRangeDays) return Fail<AdminCashFlowStatisticsResponse?>(400, $"Chỉ xem được tối đa {MaxRangeDays} ngày mỗi lần");
            var fromUtc = VietnamTime.StartOfDayUtc(from);
            var toUtc = VietnamTime.StartOfDayUtc(to.AddDays(1));

            // Ví Nền Tảng trả tiền bù voucher nên luôn âm: không tính vào số dư / ví âm của người dùng
            var wallets = _context.Wallets.AsNoTracking().Where(w => w.UserId != SystemAccount.Id);
            var onlineBookings = _context.Bookings.AsNoTracking()
                .Where(b => !b.IsDeleted && (b.DynamicQRCode == null || !b.DynamicQRCode.StartsWith("WALKIN|")));

            // Giao dịch trong kỳ: gom theo loại + trạng thái (gọn dữ liệu trước khi tính trên bộ nhớ)
            var grouped = await _context.Transactions.AsNoTracking()
                .Where(t => t.CreatedAt >= fromUtc && t.CreatedAt < toUtc)
                .GroupBy(t => new { t.Type, t.Status, IsTopUp = t.ReferenceId == null })
                .Select(g => new { g.Key.Type, g.Key.Status, g.Key.IsTopUp, Count = g.Count(), Amount = g.Sum(t => t.Amount) })
                .ToListAsync();
            decimal Sum(TransactionType type, string? status = null) =>
                grouped.Where(g => g.Type == type && (status == null || g.Status == status)).Sum(g => g.Amount);

            // Chuỗi theo ngày
            var dayTx = await _context.Transactions.AsNoTracking()
                .Where(t => t.CreatedAt >= fromUtc && t.CreatedAt < toUtc
                    && ((t.Type == TransactionType.DEPOSIT && t.Status == "SUCCESS" && t.ReferenceId == null)
                        || (t.Type == TransactionType.REFUND && !NonBookingRefundStatuses.Contains(t.Status))
                        || (t.Type == TransactionType.DEPOSIT && t.Status == BookingPayoutHelper.EarningStatus)
                        || (t.Type == TransactionType.PAYOUT && t.Status == BookingPayoutHelper.ClawbackStatus)
                        || (t.Type == TransactionType.SYSTEM_SUBSIDY && (t.Status == BookingPayoutHelper.SubsidyInStatus || t.Status == BookingPayoutHelper.SubsidyClawbackStatus))))
                .Select(t => new { t.Type, t.Status, t.Amount, t.CreatedAt })
                .ToListAsync();
            var dayBookings = await onlineBookings.Where(b => b.CreatedAt >= fromUtc && b.CreatedAt < toUtc)
                .Select(b => new { b.TotalAmount, b.CreatedAt }).ToListAsync();

            // Doanh thu nền tảng: dùng chung định nghĩa với thống kê doanh thu theo kỳ (RevenueStats) để 2 nơi luôn khớp nhau
            var revenueEvents = await RevenueStats.LoadAsync(_context, fromUtc, toUtc);
            decimal platformRevenue = revenueEvents
                .Where(e => e.Source is RevenueStats.SourceSingle or RevenueStats.SourceRecurring or RevenueStats.SourceLfg).Sum(e => e.PlatformFee);
            decimal tournamentCommission = revenueEvents.Where(e => e.Source == RevenueStats.SourceTournament).Sum(e => e.Revenue);

            var data = new AdminCashFlowStatisticsResponse
            {
                From = from,
                To = to,
                WalletCount = await wallets.CountAsync(),
                TotalBalance = await wallets.SumAsync(w => (decimal?)w.Balance) ?? 0,
                TotalFrozenBalance = await wallets.SumAsync(w => (decimal?)w.FrozenBalance) ?? 0,
                NegativeWallets = await wallets.CountAsync(w => w.Balance < 0),
                NegativeAmount = -(await wallets.Where(w => w.Balance < 0).SumAsync(w => (decimal?)w.Balance) ?? 0),
                BookingEscrowHeld = await _context.BookingParticipants.AsNoTracking()
                    .Where(p => !p.IsDeleted && p.PaymentStatus == PaymentStatus.HELD)
                    .SumAsync(p => (decimal?)p.AmountContributed) ?? 0,
                PrizeFundsHeld = await _context.Tournaments.AsNoTracking().Where(t => !t.IsDeleted && t.SettledAt == null)
                    .SumAsync(t => (decimal?)(t.PrizeFundAmount - t.PrizePaidAmount)) ?? 0,

                TotalDeposits = grouped.Where(g => g.Type == TransactionType.DEPOSIT && g.Status == "SUCCESS" && g.IsTopUp).Sum(g => g.Amount),
                BookingGrossValue = dayBookings.Sum(b => b.TotalAmount),
                BookingRefunds = grouped.Where(g => g.Type == TransactionType.REFUND && !NonBookingRefundStatuses.Contains(g.Status)).Sum(g => g.Amount),
                WithdrawalReturns = grouped.Where(g => g.Type == TransactionType.REFUND && g.Status is WithdrawalReturnRejected or WithdrawalReturnCancelled).Sum(g => g.Amount),
                PromotionRefunds = Sum(TransactionType.REFUND, PromotionService.RefundStatus),
                TournamentRentalRefunds = Sum(TransactionType.REFUND, TournamentRentalHelper.RefundStatus),
                AllowAdminCredit = AllowAdminCredit,
                OwnerBookingEarnings = Sum(TransactionType.DEPOSIT, BookingPayoutHelper.EarningStatus) - Sum(TransactionType.PAYOUT, BookingPayoutHelper.ClawbackStatus),
                PlatformRevenue = revenueEvents.Sum(e => e.Revenue),
                BookingCommissionRevenue = platformRevenue,
                TournamentCommissionRevenue = tournamentCommission,
                PromotionRevenue = Sum(TransactionType.PAYOUT, PromotionService.PaymentStatus),
                OwnerCancelPenaltyRevenue = Sum(TransactionType.PAYOUT, WalletTransactionDisplay.OwnerCancelPenaltyStatus),
                WithdrawalFeeRevenue = Sum(TransactionType.RELEASE, WithdrawalService.FeeStatus),
                WithdrawalsCompleted = Sum(TransactionType.RELEASE, "WITHDRAWN"),
                WithdrawalsPending = await _context.WithdrawalRequests.AsNoTracking().Where(w => !w.IsDeleted && (w.Status == WithdrawalService.Pending || w.Status == WithdrawalService.Processing)).SumAsync(w => (decimal?)w.Amount) ?? 0,
                PendingDeposits = await _context.Transactions.AsNoTracking().Where(t => t.Type == TransactionType.DEPOSIT && t.Status == PaymentService.PendingStatus).SumAsync(t => (decimal?)t.Amount) ?? 0,
                CurrentBookingFeePercent = await PlatformSettings.GetBookingFeePercentAsync(_context, _configuration),
                TournamentFeesToOwners = Sum(TransactionType.DEPOSIT, "TOURNAMENT_FEE"),
                PrizesPaid = Sum(TransactionType.RELEASE, "PRIZE_PAYOUT"),
                AdminAdjustments = Sum(TransactionType.DEPOSIT, WalletTransactionDisplay.AdminAdjustStatus) - Sum(TransactionType.PAYOUT, WalletTransactionDisplay.AdminAdjustStatus),

                ByDay = Enumerable.Range(0, (int)(to - from).TotalDays + 1).Select(i => from.AddDays(i)).Select(day => new CashFlowDayItem
                {
                    Date = day,
                    Deposits = dayTx.Where(t => t.Type == TransactionType.DEPOSIT && t.Status == "SUCCESS" && VietnamTime.ToVietnam(t.CreatedAt).Date == day).Sum(t => t.Amount),
                    BookingGrossValue = dayBookings.Where(b => VietnamTime.ToVietnam(b.CreatedAt).Date == day).Sum(b => b.TotalAmount),
                    Refunds = dayTx.Where(t => t.Type == TransactionType.REFUND && VietnamTime.ToVietnam(t.CreatedAt).Date == day).Sum(t => t.Amount),
                    OwnerEarnings = dayTx.Where(t => VietnamTime.ToVietnam(t.CreatedAt).Date == day)
                        .Sum(t => t.Status is BookingPayoutHelper.EarningStatus or BookingPayoutHelper.SubsidyInStatus ? t.Amount
                            : t.Status is BookingPayoutHelper.ClawbackStatus or BookingPayoutHelper.SubsidyClawbackStatus ? -t.Amount : 0)
                }).ToList(),

                ByTransactionType = grouped
                    .GroupBy(g => new { g.Type, g.Status })
                    .Select(g => new CashFlowTypeItem
                    {
                        Type = g.Key.Type.ToString(),
                        Status = g.Key.Status,
                        Description = WalletTransactionDisplay.Describe(g.Key.Type.ToString(), g.Key.Status),
                        Count = g.Sum(x => x.Count),
                        Amount = g.Sum(x => x.Amount)
                    })
                    .OrderByDescending(x => x.Amount)
                    .ToList()
            };
            return new ApiResponse<AdminCashFlowStatisticsResponse?> { StatusCode = 200, Message = "Success", Data = data };
        }

        private static AdminWalletTransactionResponse ToAdminTx(Transaction t, Guid userId, string fullName, string roleName)
        {
            var b = WalletService.MapTransaction(t);
            return new AdminWalletTransactionResponse
            {
                Id = b.Id, Type = b.Type, Amount = b.Amount, Status = b.Status, Description = b.Description, BalanceChange = b.BalanceChange,
                Note = b.Note, ReferenceId = b.ReferenceId, CreatedAt = b.CreatedAt,
                WalletId = t.WalletId, UserId = userId, FullName = fullName, RoleName = roleName
            };
        }

        private static ApiResponse<T> Fail<T>(int statusCode, string message) => new() { StatusCode = statusCode, Message = message, Data = default };
    }
}
