using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    /// <summary>Thu nhập của chủ sân trong kỳ (giờ Việt Nam)</summary>
    public class OwnerEarningsResponse
    {
        public DateTime From { get; set; }
        public DateTime To { get; set; }
        public decimal Balance { get; set; }
        public decimal FrozenBalance { get; set; }

        /// <summary>Tiền đặt sân nền tảng đang giữ, sẽ chuyển cho chủ sân sau giờ chơi + thời gian giữ</summary>
        public decimal PendingBookingAmount { get; set; }
        public int PendingBookings { get; set; }
        /// <summary>Thời gian giữ tiền sau khi ca kết thúc (giờ)</summary>
        public double SettlementHoldHours { get; set; }

        /// <summary>Tiền đặt sân đã nhận trong kỳ (đơn chơi xong, đã trừ phí nền tảng và phần hoàn cho khách)</summary>
        public decimal BookingEarnings { get; set; }
        /// <summary>Phí hủy đơn đã nhận trong kỳ</summary>
        public decimal CancellationFeeEarnings { get; set; }
        public decimal PlatformFees { get; set; }
        public decimal TournamentFeeEarnings { get; set; }
        public decimal PrizesPaid { get; set; }
        /// <summary>Quỹ giải thưởng đang giữ cho các giải chưa kết thúc</summary>
        public decimal PrizeFundsHeld { get; set; }
        /// <summary>Doanh thu đơn khách vãng lai (thu tiền mặt tại quầy, không qua ví)</summary>
        public decimal WalkInCashRevenue { get; set; }
        /// <summary>Tiền mua gói đẩy tin trong kỳ</summary>
        public decimal PromotionSpending { get; set; }
        /// <summary>Tiền đã rút về ngân hàng trong kỳ</summary>
        public decimal Withdrawn { get; set; }
        /// <summary>Thực nhận vào ví trong kỳ = tiền đặt sân + phí hủy + phí giải - tiền thưởng - mua gói đẩy tin</summary>
        public decimal NetIncome { get; set; }

        public List<OwnerEarningFacilityItem> ByFacility { get; set; } = new();
    }

    public class OwnerEarningFacilityItem
    {
        public Guid FacilityId { get; set; }
        public string FacilityName { get; set; } = null!;
        public decimal BookingEarnings { get; set; }
        public decimal CancellationFeeEarnings { get; set; }
        public decimal PendingBookingAmount { get; set; }
    }

    public class AdminWalletListItemResponse
    {
        public Guid WalletId { get; set; }
        public Guid UserId { get; set; }
        public string FullName { get; set; } = null!;
        public string? Email { get; set; }
        public string? Phone { get; set; }
        public string RoleName { get; set; } = null!;
        public bool IsActive { get; set; }
        public decimal Balance { get; set; }
        public decimal FrozenBalance { get; set; }
        public int TransactionCount { get; set; }
        public DateTimeOffset? LastTransactionAt { get; set; }
        /// <summary>Ví Nền Tảng (Hệ thống SportNexus): trả tiền bù voucher nên số dư âm là bình thường, không điều chỉnh tay</summary>
        public bool IsSystem { get; set; }
    }

    public class AdminWalletDetailResponse : AdminWalletListItemResponse
    {
        public decimal TotalDeposited { get; set; }
        /// <summary>Tổng tiền vào ví (mọi loại)</summary>
        public decimal TotalIn { get; set; }
        /// <summary>Tổng tiền ra khỏi số dư (mọi loại)</summary>
        public decimal TotalOut { get; set; }
        public List<AdminWalletTransactionResponse> RecentTransactions { get; set; } = new();
    }

    public class AdminWalletTransactionResponse : WalletTransactionResponse
    {
        public Guid WalletId { get; set; }
        public Guid UserId { get; set; }
        public string FullName { get; set; } = null!;
        public string RoleName { get; set; } = null!;
    }

    /// <summary>Thống kê dòng tiền toàn hệ thống</summary>
    public class AdminCashFlowStatisticsResponse
    {
        public DateTime From { get; set; }
        public DateTime To { get; set; }

        // Hiện tại
        public int WalletCount { get; set; }
        public decimal TotalBalance { get; set; }
        public decimal TotalFrozenBalance { get; set; }
        /// <summary>Số ví đang âm (chủ sân nợ do hoàn tiền sau khi đã nhận tiền)</summary>
        public int NegativeWallets { get; set; }
        public decimal NegativeAmount { get; set; }
        /// <summary>Tiền đặt sân nền tảng đang giữ, chưa chuyển cho chủ sân</summary>
        public decimal BookingEscrowHeld { get; set; }
        public decimal PrizeFundsHeld { get; set; }

        // Trong kỳ
        public decimal TotalDeposits { get; set; }
        /// <summary>Tổng giá trị đơn đặt sân qua ví (GMV, không tính đơn tại quầy)</summary>
        public decimal BookingGrossValue { get; set; }
        /// <summary>Hoàn tiền đơn đặt sân (hủy đơn, khiếu nại, kèo LFG), không gồm các loại trả lại bên dưới</summary>
        public decimal BookingRefunds { get; set; }
        /// <summary>Tiền trả lại ví khi yêu cầu rút bị từ chối / người rút tự hủy</summary>
        public decimal WithdrawalReturns { get; set; }
        /// <summary>Hoàn phần ngày chưa dùng của gói đẩy tin</summary>
        public decimal PromotionRefunds { get; set; }
        /// <summary>Hoàn tiền thuê sân cho giải đấu (giải hủy / trả ca)</summary>
        public decimal TournamentRentalRefunds { get; set; }
        /// <summary>Wallet:AllowAdminCredit: Admin có được CỘNG tiền tay vào ví không (false trên hệ thống thật)</summary>
        public bool AllowAdminCredit { get; set; }
        public decimal OwnerBookingEarnings { get; set; }
        /// <summary>Doanh thu nền tảng = hoa hồng đơn đặt sân + hoa hồng lệ phí giải + tiền bán gói đẩy tin + tiền phạt chủ sân hủy đơn + phí rút tiền (định nghĩa chung RevenueStats)</summary>
        public decimal PlatformRevenue { get; set; }
        public decimal BookingCommissionRevenue { get; set; }
        /// <summary>Phí nền tảng trên lệ phí giải đấu đã quyết toán trong kỳ</summary>
        public decimal TournamentCommissionRevenue { get; set; }
        public decimal PromotionRevenue { get; set; }
        /// <summary>Tiền phạt chủ sân hủy đơn của khách (10% giá trị đơn, dưới 48 giờ trước giờ chơi 20%)</summary>
        public decimal OwnerCancelPenaltyRevenue { get; set; }
        /// <summary>Phí rút tiền người chơi (5.000 Điểm / giao dịch) của các yêu cầu Admin đã xác nhận trong kỳ</summary>
        public decimal WithdrawalFeeRevenue { get; set; }
        public decimal CurrentBookingFeePercent { get; set; }
        /// <summary>Tiền đã chuyển khoản cho người rút trong kỳ</summary>
        public decimal WithdrawalsCompleted { get; set; }
        /// <summary>Tổng tiền các yêu cầu rút đang chờ Admin xử lý</summary>
        public decimal WithdrawalsPending { get; set; }
        /// <summary>Tổng tiền các lần nạp qua PayOS đang chờ chuyển khoản</summary>
        public decimal PendingDeposits { get; set; }
        public decimal TournamentFeesToOwners { get; set; }
        public decimal PrizesPaid { get; set; }
        public decimal AdminAdjustments { get; set; }

        public List<CashFlowDayItem> ByDay { get; set; } = new();
        public List<CashFlowTypeItem> ByTransactionType { get; set; } = new();
    }

    public class CashFlowDayItem
    {
        public DateTime Date { get; set; }
        public decimal Deposits { get; set; }
        public decimal BookingGrossValue { get; set; }
        /// <summary>Hoàn tiền đơn đặt sân trong ngày (cùng định nghĩa BookingRefunds)</summary>
        public decimal Refunds { get; set; }
        public decimal OwnerEarnings { get; set; }
    }

    public class CashFlowTypeItem
    {
        public string Type { get; set; } = null!;
        public string Status { get; set; } = null!;
        public string Description { get; set; } = null!;
        public int Count { get; set; }
        public decimal Amount { get; set; }
    }
}
