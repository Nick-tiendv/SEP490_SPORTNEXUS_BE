using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments
{
    /// <summary>
    /// Nhân sự giải do Ban tổ chức tự có (app không tìm / trả thù lao): trọng tài, người nhập điểm...
    /// Gắn với giải; người có tài khoản SportNexus được nhập tỉ số tới khi giải kết thúc
    /// </summary>
    public class TournamentStaff : Entity<Guid>
    {
        public Guid TournamentId { get; set; }
        [ForeignKey(nameof(TournamentId))]
        public Tournament Tournament { get; set; } = null!;

        [Required, MaxLength(100)]
        public string FullName { get; set; } = null!;
        [Required, MaxLength(20)]
        public string Phone { get; set; } = null!;
        /// <summary>REFEREE (trọng tài: nhập tỉ số, được phân công trận, gửi biên bản khiếu nại) | CHECKIN (quét mã QR điểm danh người thi đấu) | OTHER</summary>
        [Required, MaxLength(20)]
        public string Role { get; set; } = null!;

        /// <summary>Tài khoản SportNexus (không bắt buộc): có thì được nhập tỉ số trận của giải</summary>
        public Guid? AccountId { get; set; }
        [ForeignKey(nameof(AccountId))]
        public Account? Account { get; set; }

        [MaxLength(500)]
        public string? Note { get; set; }
        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    }

    /// <summary>Trọng tài được phân công cho 1 trận</summary>
    public class MatchOfficial : Entity<Guid>
    {
        public Guid BracketMatchId { get; set; }
        [ForeignKey(nameof(BracketMatchId))]
        public BracketMatch BracketMatch { get; set; } = null!;

        public Guid TournamentStaffId { get; set; }
        [ForeignKey(nameof(TournamentStaffId))]
        public TournamentStaff Staff { get; set; } = null!;
    }

    public static class TournamentStaffRoles
    {
        public const string Referee = "REFEREE";
        /// <summary>Nhân sự điểm danh: bắt buộc có tài khoản, tối đa số sân × 2 mỗi giải</summary>
        public const string CheckIn = "CHECKIN";
        public const string Other = "OTHER";
    }
}
