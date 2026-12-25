using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments
{
    /// <summary>Người thi đấu chấm trọng tài của trận (1 - 5 sao), mỗi người 1 phiếu / trọng tài / trận</summary>
    public class RefereeRating : Entity<Guid>
    {
        public Guid BracketMatchId { get; set; }
        [ForeignKey(nameof(BracketMatchId))]
        public BracketMatch BracketMatch { get; set; } = null!;

        public Guid TournamentStaffId { get; set; }
        [ForeignKey(nameof(TournamentStaffId))]
        public TournamentStaff Staff { get; set; } = null!;

        public Guid RaterId { get; set; }
        [Range(1, 5)]
        public int Score { get; set; }
        [MaxLength(500)]
        public string? Comment { get; set; }
        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

        /// <summary>Đã tính vào điểm Fair Play của trọng tài (job chạy khi hết hạn chấm)</summary>
        public DateTimeOffset? SettledAt { get; set; }
    }
}
