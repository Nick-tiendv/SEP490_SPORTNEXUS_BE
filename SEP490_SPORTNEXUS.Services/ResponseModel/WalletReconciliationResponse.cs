using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    /// <summary>Kết quả đối soát ví (chỉ đọc, không sửa dữ liệu)</summary>
    public class WalletReconciliationResponse
    {
        public DateTimeOffset CheckedAt { get; set; }
        public int TotalWallets { get; set; }
        /// <summary>Số ví có ít nhất 1 lỗi (ERROR)</summary>
        public int MismatchedWallets { get; set; }
        /// <summary>Số ví chỉ có cảnh báo (WARNING), vd chủ sân âm ví do hoàn tiền</summary>
        public int WarningWallets { get; set; }
        /// <summary>Tổng chênh lệch Balance (thực tế - theo sổ giao dịch) của mọi ví</summary>
        public decimal TotalBalanceDifference { get; set; }
        /// <summary>Tổng chênh lệch FrozenBalance (thực tế - tiền đang giữ thật) của mọi ví</summary>
        public decimal TotalFrozenDifference { get; set; }
        public List<WalletReconciliationItem> Wallets { get; set; } = new();
    }

    public class WalletReconciliationItem
    {
        /// <summary>Ví Nền Tảng (Hệ thống SportNexus)</summary>
        public bool IsSystem { get; set; }
        public Guid WalletId { get; set; }
        public Guid UserId { get; set; }
        public string? FullName { get; set; }
        public string? Email { get; set; }
        public string? RoleName { get; set; }

        public decimal Balance { get; set; }
        /// <summary>Balance tính lại từ bảng Transactions</summary>
        public decimal LedgerBalance { get; set; }
        public decimal BalanceDifference { get; set; }

        public decimal FrozenBalance { get; set; }
        /// <summary>Tổng tiền đang giữ thật theo dữ liệu nghiệp vụ (xem Holdings)</summary>
        public decimal ExpectedFrozenBalance { get; set; }
        public decimal FrozenDifference { get; set; }
        public WalletHoldingsBreakdown Holdings { get; set; } = new();

        public int TransactionCount { get; set; }
        public List<WalletReconciliationIssue> Issues { get; set; } = new();
    }

    /// <summary>Các khoản đang thực sự tạm giữ trong FrozenBalance của ví</summary>
    public class WalletHoldingsBreakdown
    {
        /// <summary>Phần góp đơn đặt sân HELD, đơn chưa chốt tiền (SettledAt null)</summary>
        public decimal BookingHeld { get; set; }
        /// <summary>Suất kèo LFG đang HELD</summary>
        public decimal LfgHeld { get; set; }
        /// <summary>Lệ phí giải đã giữ - đã hoàn, bảng đấu chưa quyết toán</summary>
        public decimal TournamentFeesHeld { get; set; }
        /// <summary>Quỹ thưởng đã giữ còn lại, bảng đấu chưa quyết toán (ví chủ sân)</summary>
        public decimal PrizeFundHeld { get; set; }
        /// <summary>Yêu cầu rút tiền PENDING</summary>
        public decimal PendingWithdrawals { get; set; }
    }

    public class WalletReconciliationIssue
    {
        /// <summary>BALANCE_LEDGER_MISMATCH | FROZEN_HOLDINGS_MISMATCH | NEGATIVE_BALANCE | NEGATIVE_BALANCE_ALLOWED | NEGATIVE_FROZEN | STUCK_HOLD</summary>
        public string Code { get; set; } = null!;
        /// <summary>ERROR | WARNING</summary>
        public string Severity { get; set; } = null!;
        public string Message { get; set; } = null!;
        public decimal? Expected { get; set; }
        public decimal? Actual { get; set; }
        public decimal? Difference { get; set; }
    }
}
