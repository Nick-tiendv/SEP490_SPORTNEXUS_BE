using System;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    /// <summary>
    /// Báo realtime trong lúc giải diễn ra (gửi nền, lỗi gửi không ảnh hưởng nghiệp vụ). Sự kiện: xem TournamentLiveEvents
    /// </summary>
    public interface ITournamentLiveNotifier
    {
        void Publish(Guid tournamentId, string eventName, object payload);
    }

    public static class TournamentLiveEvents
    {
        /// <summary>Trận vừa được gọi ra sân</summary>
        public const string MatchCalled = "matchCalled";
        /// <summary>Auto-Run chế độ gợi ý: đề xuất trận kế tiếp cho sân trống</summary>
        public const string MatchSuggested = "matchSuggested";
        public const string MatchStarted = "matchStarted";
        /// <summary>Sân vừa trống vì trận trên sân đã có kết quả</summary>
        public const string CourtFreed = "courtFreed";
        /// <summary>Tỉ số trực tiếp của 1 trận thay đổi</summary>
        public const string LiveScore = "liveScore";
        /// <summary>Có sự cố mới / sự cố vừa hết</summary>
        public const string IncidentsChanged = "incidentsChanged";
    }
}
