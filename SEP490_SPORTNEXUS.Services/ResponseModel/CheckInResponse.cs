using System;
using System.Collections.Generic;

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

        /// <summary>Trận được điểm danh (Type = TOURNAMENT, điểm danh theo trận); null với lượt điểm danh cả giải cũ</summary>
        public Guid? MatchId { get; set; }
        public string? RoundName { get; set; }

        /// <summary>Giờ chơi của ca sân (giờ Việt Nam); vé giải: giờ của trận (lượt điểm danh cả giải cũ không có)</summary>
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

    /// <summary>Một vé QR của người chơi (đặt sân, kèo LFG hoặc giải đấu)</summary>
    public class MyTicketResponse
    {
        /// <summary>BOOKING, LFG hoặc TOURNAMENT</summary>
        public string TicketType { get; set; } = null!;

        /// <summary>Id đơn đặt sân / kèo LFG / giải đấu tương ứng với TicketType</summary>
        public Guid RefId { get; set; }

        /// <summary>Tên giải (TOURNAMENT); null với vé đặt sân / kèo</summary>
        public string? Title { get; set; }
        public string? FacilityName { get; set; }
        public string? CourtName { get; set; }

        /// <summary>Giờ Việt Nam. Vé giải: ngày bắt đầu / kết thúc giải</summary>
        public DateTimeOffset? StartTime { get; set; }
        public DateTimeOffset? EndTime { get; set; }

        /// <summary>Mã tĩnh để vẽ QR; null khi Status = PENDING_PAYMENT</summary>
        public string? QrCode { get; set; }
        /// <summary>Vé giải: đã điểm danh trận hiện tại (trận chưa xong sớm nhất đã xếp ca)</summary>
        public bool IsCheckedIn { get; set; }

        /// <summary>ACTIVE (dùng được) | PENDING_PAYMENT (đơn chia tiền chưa góp đủ) | CHECKED_IN | EXPIRED (đã hết giờ, chưa check-in) | CANCELLED</summary>
        public string Status { get; set; } = null!;

        /// <summary>Vé giải: các trận của đấu thủ / đội (đã có đủ 2 bên), mỗi trận 1 mã QR riêng để điểm danh; rỗng với vé đặt sân / kèo</summary>
        public List<MyTicketMatchResponse> Matches { get; set; } = new();
    }

    public class MyTicketMatchResponse
    {
        public Guid MatchId { get; set; }
        public string RoundName { get; set; } = null!;
        public string? GroupName { get; set; }
        public string? OpponentName { get; set; }
        public string? CourtName { get; set; }
        /// <summary>Cơ sở của sân được xếp (giải có thể đá ở nhiều cơ sở)</summary>
        public string? FacilityName { get; set; }
        /// <summary>Giờ Việt Nam; null khi trận chưa xếp ca</summary>
        public DateTimeOffset? StartTime { get; set; }
        public DateTimeOffset? EndTime { get; set; }
        /// <summary>Mã QR của trận (TM-...), vẫn trả khi đã điểm danh để FE làm mờ; null khi trận đã xong / giải bị hủy / vé không còn dùng được</summary>
        public string? QrCode { get; set; }
        public bool IsCheckedIn { get; set; }
        /// <summary>ACTIVE (chờ điểm danh) | CHECKED_IN | FINISHED (trận đã xong) | CANCELLED</summary>
        public string Status { get; set; } = null!;
    }
}
