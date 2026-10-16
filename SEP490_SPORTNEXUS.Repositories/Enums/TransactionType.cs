namespace SEP490_SPORTNEXUS_BE.Repositories.Enums
{
    public enum TransactionType
    {
        DEPOSIT = 0,
        FREEZE = 1,
        PAYOUT = 2,
        REFUND = 3,
        /// <summary>Tiền tạm giữ (FrozenBalance) được chuyển đi cho người nhận</summary>
        RELEASE = 4
    }
}