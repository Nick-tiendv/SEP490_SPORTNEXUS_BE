namespace SEP490_SPORTNEXUS_BE.Repositories.Enums
{
    public enum TournamentStatus
    {
        OPEN = 0,
        IN_PROGRESS = 1,
        FINISHED = 2,
        /// <summary>Chủ sân / Admin hủy giải: đã hoàn lệ phí, trả quỹ thưởng, trả ca sân</summary>
        CANCELLED = 3
    }
}