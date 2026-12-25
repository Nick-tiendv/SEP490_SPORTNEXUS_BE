using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    public class TournamentCourtBlockResultResponse
    {
        /// <summary>Số ca nằm trong khung giờ đã chọn (chưa tới giờ)</summary>
        public int MatchedSlots { get; set; }
        /// <summary>Giữ sân: số ca vừa giữ cho giải. Bỏ giữ: số ca đã trả cho khách đặt</summary>
        public int BlockedSlots { get; set; }
        /// <summary>Giữ sân: số ca đã giữ cho giải từ trước. Bỏ giữ: số ca vẫn giữ vì đã xếp trận đấu</summary>
        public int AlreadyBlockedSlots { get; set; }
        /// <summary>Ca không giữ được (đã có khách đặt / giải khác giữ)</summary>
        public List<TournamentCourtConflictItem> Conflicts { get; set; } = new();
    }

    public class TournamentCourtConflictItem
    {
        public Guid SlotId { get; set; }
        public Guid CourtId { get; set; }
        public string CourtName { get; set; } = null!;
        public DateTimeOffset StartTime { get; set; }
        public DateTimeOffset EndTime { get; set; }
        public string Reason { get; set; } = null!;
        /// <summary>Đơn của khách đang chiếm ca (để chủ sân hủy / hoàn tiền nếu muốn)</summary>
        public Guid? BookingId { get; set; }
    }

    /// <summary>Lịch sân của giải: các khung giờ đã giữ và các trận đã xếp sân</summary>
    public class TournamentCourtScheduleResponse
    {
        public Guid TournamentId { get; set; }
        public string TournamentName { get; set; } = null!;
        public List<TournamentCourtBlockItem> Blocks { get; set; } = new();
        public List<TournamentMatchCourtItem> Matches { get; set; } = new();
    }

    public class TournamentCourtBlockItem
    {
        public Guid CourtId { get; set; }
        public string CourtName { get; set; } = null!;
        public string FacilityName { get; set; } = null!;
        public DateTimeOffset StartTime { get; set; }
        public DateTimeOffset EndTime { get; set; }
        public int SlotCount { get; set; }
    }

    public class TournamentMatchCourtItem
    {
        public Guid MatchId { get; set; }
        public string RoundName { get; set; } = null!;
        public string Status { get; set; } = null!;
        public Guid CourtId { get; set; }
        public string CourtName { get; set; } = null!;
        public string FacilityName { get; set; } = null!;
        public DateTimeOffset StartTime { get; set; }
        public DateTimeOffset EndTime { get; set; }
        /// <summary>Trọng tài được phân công trận</summary>
        public List<MatchOfficialResponse> Officials { get; set; } = new();
    }
}
