using System;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    /// <summary>Một lần check-in của người chơi (vé đặt sân, vé kèo LFG hoặc vé giải đấu)</summary>
    public class CheckInHistoryItemResponse
    {
        public Guid Id { get; set; }

        /// <summary>BOOKING, LFG hoặc TOURNAMENT</summary>
        public string Type { get; set; } = null!;

        /// <summary>Id đơn đặt sân / kèo LFG / bảng đấu tương ứng với Type</summary>
        public Guid? ReferenceId { get; set; }

        public Guid FacilityId { get; set; }
        public string FacilityName { get; set; } = null!;
        public string? CourtName { get; set; }
        public string? SportName { get; set; }

        /// <summary>Tên bảng đấu (chỉ với Type = TOURNAMENT)</summary>
        public string? TournamentName { get; set; }

        /// <summary>Giờ chơi của ca sân (giờ Việt Nam); vé giải đấu không có</summary>
        public DateTimeOffset? StartTime { get; set; }
        public DateTimeOffset? EndTime { get; set; }

        /// <summary>Thời điểm check-in (giờ Việt Nam)</summary>
        public DateTimeOffset CheckedInAt { get; set; }

        /// <summary>Check-in sau giờ bắt đầu quá 15 phút</summary>
        public bool IsLate { get; set; }

        /// <summary>Thời điểm check-out (giờ Việt Nam); null = đang trên sân</summary>
        public DateTimeOffset? CheckedOutAt { get; set; }

        /// <summary>AUTO (hết giờ ca), OWNER (chủ sân kết thúc sớm), MATCH_END (vé giải: bị loại / giải kết thúc)</summary>
        public string? CheckOutType { get; set; }

        /// <summary>Số phút từ check-in tới check-out</summary>
        public int? DurationMinutes { get; set; }
    }
}
