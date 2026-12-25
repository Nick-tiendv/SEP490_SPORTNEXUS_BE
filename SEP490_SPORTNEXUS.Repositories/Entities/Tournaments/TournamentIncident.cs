using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments
{
    /// <summary>Sự cố trong ngày thi đấu do hệ thống phát hiện. Hết điều kiện (đã xử lý) thì tự đóng (ResolvedAt)</summary>
    public class TournamentIncident : Entity<Guid>
    {
        public Guid TournamentId { get; set; }
        [ForeignKey(nameof(TournamentId))]
        public Tournament Tournament { get; set; } = null!;

        /// <summary>Xem TournamentIncidentTypes</summary>
        [Required, MaxLength(20)]
        public string Type { get; set; } = null!;

        public Guid? BracketMatchId { get; set; }
        [ForeignKey(nameof(BracketMatchId))]
        public BracketMatch? BracketMatch { get; set; }
        public Guid? CourtId { get; set; }

        [Required, MaxLength(500)]
        public string Message { get; set; } = null!;

        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
        public DateTimeOffset? ResolvedAt { get; set; }
    }

    public static class TournamentIncidentTypes
    {
        /// <summary>Quá giờ trận mà có bên chưa điểm danh</summary>
        public const string LateCheckIn = "LATE_CHECKIN";
        /// <summary>Sân của trận bị ngưng / bảo trì / ca không còn giữ cho giải</summary>
        public const string CourtLost = "COURT_LOST";
        /// <summary>Trận kéo dài hơn dự kiến nhiều</summary>
        public const string Overrun = "OVERRUN";
        /// <summary>2 bên không khớp tỉ số, chờ Ban tổ chức</summary>
        public const string ScoreDispute = "SCORE_DISPUTE";
        /// <summary>Khiếu nại kết quả đang mở</summary>
        public const string Complaint = "COMPLAINT";
    }
}
