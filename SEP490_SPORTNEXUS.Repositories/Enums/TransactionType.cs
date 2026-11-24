namespace SEP490_SPORTNEXUS_BE.Repositories.Enums
{
    public enum TransactionType
    {
        DEPOSIT = 0,
        FREEZE = 1,
        PAYOUT = 2,
        REFUND = 3,
        /// <summary>Tiền tạm giữ (FrozenBalance) được chuyển đi cho người nhận</summary>
        RELEASE = 4,
        /// <summary>Hệ thống trợ giá voucher: Ví Nền Tảng bù cho chủ sân phần khách được giảm (Status cho biết chiều tiền)</summary>
        SYSTEM_SUBSIDY = 5
    }
}