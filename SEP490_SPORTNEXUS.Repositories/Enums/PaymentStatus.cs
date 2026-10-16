namespace SEP490_SPORTNEXUS_BE.Repositories.Enums
{
    public enum PaymentStatus
    {
        PENDING = 0,
        PAID = 1,
        REFUNDED = 2,
        CHECKED_IN = 3,
        /// <summary>LFG: tiền đang tạm giữ (FrozenBalance) trong ví người chơi, chưa chuyển cho chủ kèo</summary>
        HELD = 4,
        /// <summary>LFG: tiền tạm giữ đã được chuyển cho chủ kèo</summary>
        RELEASED = 5
    }
}