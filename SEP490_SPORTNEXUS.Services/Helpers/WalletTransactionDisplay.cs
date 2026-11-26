using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using System;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>Mô tả dễ đọc và ảnh hưởng tới số dư khả dụng (Balance) của từng loại giao dịch ví</summary>
    public static class WalletTransactionDisplay
    {
        public const string AdminAdjustStatus = "ADMIN_ADJUST";
        /// <summary>Chủ sân bị phạt khi hủy đơn của khách (tiền vào doanh thu hệ thống)</summary>
        public const string OwnerCancelPenaltyStatus = "OWNER_CANCEL_PENALTY";
        /// <summary>Chủ kèo hủy kèo đã chốt: 50% tiền sân chia cho người tham gia</summary>
        public const string LfgHostCancelCompensationStatus = "LFG_HOST_CANCEL_COMP";

        public static string Describe(string type, string status) => (type, status) switch
        {
            ("FREEZE", Implementations.LfgEscrowHelper.HoldStatus) => "Tạm giữ tiền tham gia kèo",
            ("RELEASE", Implementations.LfgEscrowHelper.ReleaseStatus) => "Chuyển tiền tạm giữ cho chủ kèo",
            ("DEPOSIT", Implementations.LfgEscrowHelper.ReleaseStatus) => "Nhận tiền từ người tham gia kèo",
            ("REFUND", Implementations.LfgEscrowHelper.RefundStatus) => "Hoàn tiền kèo",
            ("PAYOUT", Implementations.LfgEscrowHelper.RefundStatus) => "Hoàn tiền cho người tham gia kèo",
            ("REFUND", Implementations.LfgEscrowHelper.ShareRefundStatus) => "Hoàn phần tiền sân người tham gia kèo đã góp",
            ("FREEZE", Implementations.LfgEscrowHelper.ShareReholdStatus) => "Giữ lại phần tiền sân (người tham gia kèo được hoàn)",
            ("RELEASE", Implementations.LfgEscrowHelper.ForfeitStatus) => "Hủy suất kèo đã chốt: tiền giữ chỗ chuyển cho chủ kèo",
            ("DEPOSIT", Implementations.LfgEscrowHelper.ForfeitStatus) => "Nhận tiền đền bù: người chơi hủy suất kèo đã chốt",
            ("DEPOSIT", "LFG_JOIN") => "Nhận tiền từ người tham gia kèo",
            ("PAYOUT", "LFG_JOIN") => "Thanh toán tham gia kèo",
            ("FREEZE", Implementations.BookingPayoutHelper.HoldStatus) => "Tạm giữ tiền đặt sân",
            ("RELEASE", Implementations.BookingPayoutHelper.ReleaseStatus) => "Tiền đặt sân đã chuyển cho chủ sân",
            ("REFUND", "SPLIT_EXPIRED") => "Hoàn tiền: đơn chia tiền hết hạn chưa đủ người trả",
            ("REFUND", "SPLIT_RESHARE") => "Hoàn chênh lệch khi chia lại tiền",
            ("REFUND", "LFG_EXPIRED") => "Hoàn tiền: kèo chưa đủ người, đơn sân tự hủy",
            ("DEPOSIT", Implementations.BookingPayoutHelper.EarningStatus) => "Nhận tiền đặt sân",
            ("PAYOUT", Implementations.BookingPayoutHelper.ClawbackStatus) => "Trừ lại tiền đặt sân (khách được hoàn tiền)",
            ("SYSTEM_SUBSIDY", Implementations.BookingPayoutHelper.SubsidyInStatus) => "Hệ thống bù tiền voucher của khách",
            ("SYSTEM_SUBSIDY", Implementations.BookingPayoutHelper.SubsidyOutStatus) => "Trợ giá voucher cho chủ sân",
            ("SYSTEM_SUBSIDY", Implementations.BookingPayoutHelper.SubsidyClawbackStatus) => "Trừ lại tiền bù voucher (khách được hoàn voucher)",
            ("SYSTEM_SUBSIDY", Implementations.BookingPayoutHelper.SubsidyReturnStatus) => "Thu hồi trợ giá voucher",
            ("FREEZE", "SUCCESS") => "Tạm giữ phí tham gia giải đấu",
            ("RELEASE", "TOURNAMENT_FEE") => "Phí tham gia giải đã chuyển cho chủ sân",
            ("DEPOSIT", "TOURNAMENT_FEE") => "Nhận phí tham gia giải đấu",
            ("FREEZE", "PRIZE_FUND") => "Giữ quỹ giải thưởng",
            ("RELEASE", "PRIZE_PAYOUT") => "Trả tiền thưởng giải đấu",
            ("REFUND", "PRIZE_FUND_RETURN") => "Hoàn phần quỹ thưởng chưa dùng",
            ("DEPOSIT", "PENDING_PAYMENT") => "Nạp tiền qua chuyển khoản (chờ thanh toán)",
            ("DEPOSIT", "CANCELLED") => "Nạp tiền qua chuyển khoản (đã hủy)",
            ("DEPOSIT", "FAILED") => "Nạp tiền qua chuyển khoản (lỗi tạo link)",
            ("FREEZE", "WITHDRAW_HOLD") => "Tạm giữ tiền yêu cầu rút",
            ("RELEASE", "WITHDRAWN") => "Đã rút tiền về ngân hàng",
            ("RELEASE", Implementations.WithdrawalService.FeeStatus) => "Phí rút tiền",
            ("REFUND", "WITHDRAW_REJECTED") => "Yêu cầu rút tiền bị từ chối, hoàn lại ví",
            ("REFUND", "WITHDRAW_CANCELLED") => "Hủy yêu cầu rút tiền, hoàn lại ví",
            ("PAYOUT", "PROMOTION") => "Mua gói đẩy tin",
            ("REFUND", Implementations.PromotionService.RefundStatus) => "Hoàn tiền gói đẩy tin (phần ngày chưa dùng)",
            ("FREEZE", Implementations.TournamentRentalHelper.HoldStatus) => "Tạm giữ tiền thuê sân giải đấu",
            ("RELEASE", Implementations.TournamentRentalHelper.HoldStatus) => "Tiền thuê sân giải đã chuyển cho chủ sân",
            ("REFUND", Implementations.TournamentRentalHelper.RefundStatus) => "Hoàn tiền thuê sân giải đấu",
            ("DEPOSIT", Implementations.TournamentRentalHelper.EarningStatus) => "Nhận tiền thuê sân giải đấu",
            ("PAYOUT", OwnerCancelPenaltyStatus) => "Phạt chủ sân hủy đơn của khách",
            ("PAYOUT", LfgHostCancelCompensationStatus) => "Bồi thường người tham gia: hủy kèo đã chốt",
            ("DEPOSIT", LfgHostCancelCompensationStatus) => "Nhận bồi thường: chủ kèo hủy kèo đã chốt",
            ("DEPOSIT", AdminAdjustStatus) => "Quản trị viên cộng tiền",
            ("PAYOUT", AdminAdjustStatus) => "Quản trị viên trừ tiền",
            ("PAYOUT", var s) when s.StartsWith("PRIZE_") => "Nhận tiền thưởng giải đấu",
            ("DEPOSIT", _) => "Nạp tiền / nhận tiền",
            ("FREEZE", _) => "Tạm giữ tiền",
            ("RELEASE", _) => "Chuyển tiền tạm giữ",
            ("PAYOUT", _) => "Thanh toán",
            ("REFUND", _) => "Hoàn tiền",
            _ => type
        };

        /// <summary>
        /// Số dư khả dụng thay đổi bao nhiêu (+ tiền vào, - tiền ra, 0 nếu chỉ dịch chuyển tiền đang tạm giữ).
        /// Lưu ý: tiền thưởng giải trả cho người thắng dùng loại PAYOUT nhưng là tiền vào
        /// </summary>
        public static decimal BalanceChange(TransactionType type, string status, decimal amount) => type switch
        {
            TransactionType.DEPOSIT when status is "PENDING_PAYMENT" or "CANCELLED" or "FAILED" or "EXPIRED" => 0,
            TransactionType.DEPOSIT => amount,
            TransactionType.REFUND => amount,
            TransactionType.PAYOUT when status.StartsWith("PRIZE_", StringComparison.Ordinal) => amount,
            TransactionType.PAYOUT => -amount,
            TransactionType.FREEZE => -amount,
            TransactionType.SYSTEM_SUBSIDY when status is Implementations.BookingPayoutHelper.SubsidyInStatus or Implementations.BookingPayoutHelper.SubsidyReturnStatus => amount,
            TransactionType.SYSTEM_SUBSIDY => -amount,
            _ => 0
        };
    }
}
