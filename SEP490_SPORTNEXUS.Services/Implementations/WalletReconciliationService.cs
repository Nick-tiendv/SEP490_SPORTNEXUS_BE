using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Đối soát ví, chỉ đọc. Các bất biến kiểm tra:
    /// 1. Balance = tổng ảnh hưởng tới số dư của mọi giao dịch (WalletTransactionDisplay.BalanceChange), trừ phần tiền thưởng
    ///    giải trả thẳng từ Balance chủ sân khi quỹ thưởng đã giữ không đủ (RELEASE PRIZE_PAYOUT vượt FREEZE PRIZE_FUND).
    /// 2. FrozenBalance = tiền đang giữ thật: phần góp đặt sân HELD của đơn chưa chốt + suất kèo HELD
    ///    + lệ phí giải (FREEZE - REFUND trạng thái SUCCESS) của bảng chưa quyết toán + quỹ thưởng còn lại của bảng chưa quyết toán
    ///    + yêu cầu rút tiền PENDING / PROCESSING.
    /// 3. Không ví nào âm; Balance âm chỉ được phép (cảnh báo) với ví từng bị trừ lại tiền do hoàn tiền
    ///    (PAYOUT BOOKING_CLAWBACK / PAYOUT LFG_REFUND). FrozenBalance âm luôn là lỗi.
    /// </summary>
    public class WalletReconciliationService : IWalletReconciliationService
    {
        private const string PrizeFundStatus = "PRIZE_FUND";
        private const string PrizePayoutStatus = "PRIZE_PAYOUT";
        private const string TournamentFeeHoldStatus = "SUCCESS";

        private readonly ApplicationDbContext _context;

        public WalletReconciliationService(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<ApiResponse<WalletReconciliationResponse?>> ReconcileAsync(Guid? userId, bool includeAll)
        {
            var walletQuery = _context.Wallets.AsNoTracking();
            if (userId.HasValue) walletQuery = walletQuery.Where(w => w.UserId == userId.Value);
            var wallets = await walletQuery
                .Select(w => new { w.Id, w.UserId, w.Balance, w.FrozenBalance, w.User.FullName, w.User.Email, RoleName = w.User.Role.Name })
                .ToListAsync();
            var walletIds = wallets.Select(w => w.Id).ToList();
            var userIds = wallets.Select(w => w.UserId).ToList();

            // 1. Sổ giao dịch theo (ví, loại, trạng thái)
            var txGroups = await _context.Transactions.AsNoTracking()
                .Where(t => walletIds.Contains(t.WalletId))
                .GroupBy(t => new { t.WalletId, t.Type, t.Status })
                .Select(g => new { g.Key.WalletId, g.Key.Type, g.Key.Status, Amount = g.Sum(t => t.Amount), Count = g.Count() })
                .ToListAsync();

            // Quỹ thưởng: đã giữ / đã trả theo (ví chủ sân, bảng đấu)
            var prizeRows = await _context.Transactions.AsNoTracking()
                .Where(t => walletIds.Contains(t.WalletId) && t.ReferenceId != null
                    && ((t.Type == TransactionType.FREEZE && t.Status == PrizeFundStatus) || (t.Type == TransactionType.RELEASE && t.Status == PrizePayoutStatus)))
                .GroupBy(t => new { t.WalletId, TournamentId = t.ReferenceId!.Value })
                .Select(g => new
                {
                    g.Key.WalletId, g.Key.TournamentId,
                    Fund = g.Where(t => t.Type == TransactionType.FREEZE).Sum(t => t.Amount),
                    Paid = g.Where(t => t.Type == TransactionType.RELEASE).Sum(t => t.Amount)
                })
                .ToListAsync();

            var unsettledTournamentIds = (await _context.Tournaments.AsNoTracking()
                .Where(t => t.SettledAt == null).Select(t => t.Id).ToListAsync()).ToHashSet();

            // 2. Các khoản đang giữ thật
            var tournamentFees = await _context.Transactions.AsNoTracking()
                .Where(t => walletIds.Contains(t.WalletId) && t.ReferenceId != null && t.Status == TournamentFeeHoldStatus
                    && (t.Type == TransactionType.FREEZE || t.Type == TransactionType.REFUND)
                    && _context.Tournaments.Any(x => x.Id == t.ReferenceId && x.SettledAt == null))
                .GroupBy(t => new { t.WalletId, t.ReferenceId })
                .Select(g => new { g.Key.WalletId, Amount = g.Sum(t => t.Type == TransactionType.FREEZE ? t.Amount : -t.Amount) })
                .ToListAsync();

            var bookingHolds = await _context.BookingParticipants.AsNoTracking()
                .Where(p => userIds.Contains(p.UserId) && p.PaymentStatus == PaymentStatus.HELD && p.AmountContributed > 0 && p.Booking.SettledAt == null)
                .GroupBy(p => new { p.UserId, p.IsDeleted })
                .Select(g => new { g.Key.UserId, g.Key.IsDeleted, Amount = g.Sum(p => p.AmountContributed), Count = g.Count() })
                .ToListAsync();

            var lfgHolds = await _context.LfgParticipants.AsNoTracking()
                .Where(p => p.UserId != null && userIds.Contains(p.UserId.Value) && p.PaymentStatus == PaymentStatus.HELD && p.AmountPaid > 0)
                .GroupBy(p => new { UserId = p.UserId!.Value, p.IsDeleted })
                .Select(g => new { g.Key.UserId, g.Key.IsDeleted, Amount = g.Sum(p => p.AmountPaid), Count = g.Count() })
                .ToListAsync();

            var pendingWithdrawals = await _context.WithdrawalRequests.AsNoTracking()
                .Where(w => userIds.Contains(w.UserId) && (w.Status == WithdrawalService.Pending || w.Status == WithdrawalService.Processing))
                .GroupBy(w => w.UserId)
                .Select(g => new { UserId = g.Key, Amount = g.Sum(w => w.Amount) })
                .ToDictionaryAsync(x => x.UserId, x => x.Amount);

            var result = new WalletReconciliationResponse { CheckedAt = DateTimeOffset.UtcNow, TotalWallets = wallets.Count };
            var txByWallet = txGroups.ToLookup(t => t.WalletId);
            var prizeByWallet = prizeRows.ToLookup(p => p.WalletId);
            var feesByWallet = tournamentFees.ToLookup(f => f.WalletId);
            var bookingByUser = bookingHolds.ToLookup(b => b.UserId);
            var lfgByUser = lfgHolds.ToLookup(l => l.UserId);

            foreach (var w in wallets)
            {
                var txs = txByWallet[w.Id].ToList();
                var prizes = prizeByWallet[w.Id].ToList();

                // Tiền thưởng vượt quỹ đã giữ bị trừ thẳng vào Balance (giải tạo trước khi có quỹ thưởng)
                decimal prizeFromBalance = prizes.Sum(p => Math.Max(0, p.Paid - p.Fund));
                decimal ledgerBalance = txs.Sum(t => WalletTransactionDisplay.BalanceChange(t.Type, t.Status, t.Amount)) - prizeFromBalance;

                var holdings = new WalletHoldingsBreakdown
                {
                    BookingHeld = bookingByUser[w.UserId].Sum(b => b.Amount),
                    LfgHeld = lfgByUser[w.UserId].Sum(l => l.Amount),
                    TournamentFeesHeld = feesByWallet[w.Id].Sum(f => Math.Max(0, f.Amount)),
                    PrizeFundHeld = prizes.Where(p => unsettledTournamentIds.Contains(p.TournamentId)).Sum(p => Math.Max(0, p.Fund - p.Paid)),
                    PendingWithdrawals = pendingWithdrawals.GetValueOrDefault(w.UserId)
                };
                decimal expectedFrozen = holdings.BookingHeld + holdings.LfgHeld + holdings.TournamentFeesHeld + holdings.PrizeFundHeld + holdings.PendingWithdrawals;

                var item = new WalletReconciliationItem
                {
                    IsSystem = w.UserId == SystemAccount.Id,
                    WalletId = w.Id, UserId = w.UserId, FullName = w.FullName, Email = w.Email, RoleName = w.RoleName,
                    Balance = w.Balance, LedgerBalance = ledgerBalance, BalanceDifference = w.Balance - ledgerBalance,
                    FrozenBalance = w.FrozenBalance, ExpectedFrozenBalance = expectedFrozen, FrozenDifference = w.FrozenBalance - expectedFrozen,
                    Holdings = holdings, TransactionCount = txs.Sum(t => t.Count)
                };

                if (item.BalanceDifference != 0)
                    item.Issues.Add(Error("BALANCE_LEDGER_MISMATCH",
                        item.TransactionCount == 0
                            ? "Ví có số dư nhưng không có giao dịch nào (số dư được ghi thẳng vào DB, vd dữ liệu seed)"
                            : "Số dư khác tổng giao dịch: có thay đổi Balance không ghi Transaction hoặc ngược lại",
                        ledgerBalance, w.Balance));

                if (item.FrozenDifference != 0)
                    item.Issues.Add(Error("FROZEN_HOLDINGS_MISMATCH",
                        item.FrozenDifference > 0
                            ? "Tiền tạm giữ lớn hơn các khoản đang giữ thật: có tiền bị kẹt trong FrozenBalance"
                            : "Tiền tạm giữ nhỏ hơn các khoản đang giữ thật: khi chốt / hoàn sẽ bị Math.Max(0, ...) nuốt mất phần thiếu",
                        expectedFrozen, w.FrozenBalance));

                if (w.FrozenBalance < 0)
                    item.Issues.Add(Error("NEGATIVE_FROZEN", "FrozenBalance âm", 0, w.FrozenBalance));

                if (w.Balance < 0 && w.UserId == SystemAccount.Id)
                {
                    // Ví Nền Tảng trả tiền bù voucher cho chủ sân nên âm dần là đúng thiết kế
                    item.IsSystem = true;
                    item.Issues.Add(Warning("SYSTEM_WALLET_SUBSIDY", "Ví Nền Tảng âm do đã trả tiền bù voucher cho chủ sân (đúng thiết kế, không cần xử lý)", 0, w.Balance));
                }
                else if (w.Balance < 0)
                {
                    bool clawedBack = txs.Any(t => t.Type == TransactionType.PAYOUT
                        && (t.Status == BookingPayoutHelper.ClawbackStatus || t.Status == LfgEscrowHelper.RefundStatus));
                    item.Issues.Add(clawedBack
                        ? Warning("NEGATIVE_BALANCE_ALLOWED", "Ví âm do bị trừ lại tiền khi hoàn cho khách (được phép, cần theo dõi thu hồi)", 0, w.Balance)
                        : Error("NEGATIVE_BALANCE", "Ví âm nhưng không có giao dịch trừ lại do hoàn tiền", 0, w.Balance));
                }

                var stuck = bookingByUser[w.UserId].Where(b => b.IsDeleted).Concat(lfgByUser[w.UserId].Where(l => l.IsDeleted)).ToList();
                if (stuck.Count > 0)
                    item.Issues.Add(Warning("STUCK_HOLD",
                        $"{stuck.Sum(s => s.Count)} suất HELD đã bị xóa mềm nên luồng chốt / hoàn sẽ bỏ qua, tiền nằm lại trong FrozenBalance",
                        null, stuck.Sum(s => s.Amount)));

                bool hasError = item.Issues.Any(i => i.Severity == "ERROR");
                if (hasError) result.MismatchedWallets++;
                else if (item.Issues.Count > 0) result.WarningWallets++;
                result.TotalBalanceDifference += item.BalanceDifference;
                result.TotalFrozenDifference += item.FrozenDifference;
                if (includeAll || item.Issues.Count > 0) result.Wallets.Add(item);
            }

            result.Wallets = result.Wallets
                .OrderByDescending(i => i.Issues.Any(x => x.Severity == "ERROR"))
                .ThenByDescending(i => Math.Abs(i.BalanceDifference) + Math.Abs(i.FrozenDifference))
                .ToList();

            return new ApiResponse<WalletReconciliationResponse?>
            {
                StatusCode = 200,
                Message = result.MismatchedWallets == 0 ? "Không phát hiện ví lệch" : $"Phát hiện {result.MismatchedWallets} ví lệch",
                Data = result
            };
        }

        private static WalletReconciliationIssue Error(string code, string message, decimal? expected, decimal? actual) =>
            Issue(code, "ERROR", message, expected, actual);

        private static WalletReconciliationIssue Warning(string code, string message, decimal? expected, decimal? actual) =>
            Issue(code, "WARNING", message, expected, actual);

        private static WalletReconciliationIssue Issue(string code, string severity, string message, decimal? expected, decimal? actual) => new()
        {
            Code = code, Severity = severity, Message = message, Expected = expected, Actual = actual,
            Difference = expected.HasValue && actual.HasValue ? actual - expected : null
        };
    }
}
