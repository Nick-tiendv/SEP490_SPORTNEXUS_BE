namespace SEP490_SPORTNEXUS_BE.Repositories.Enums
{
    public enum CourtSlotStatus
    {
        Available = 0,
        Locking = 1,
        Booked = 2,
        Maintenance = 3,
        /// <summary>Ca được giữ cho trận đấu của giải (không cho khách đặt)</summary>
        Reserved = 4
    }
}
