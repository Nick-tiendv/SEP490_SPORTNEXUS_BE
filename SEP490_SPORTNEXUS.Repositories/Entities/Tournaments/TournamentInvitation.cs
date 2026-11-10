using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments
{
    /// <summary>
    /// Lời mời vào bảng đấu của giải nội bộ (Purpose = INTERNAL): Ban tổ chức mời, người được mời chấp nhận thì được đăng ký
    /// (qua đủ bước kiểm tra và trả lệ phí như tự đăng ký). Bảng đấu theo đội: mời đội, đội trưởng là người nhận lời mời.
    /// </summary>
    public class TournamentInvitation : Entity<Guid>
    {
        /// <summary>Bảng đấu (giải con)</summary>
        public Guid TournamentId { get; set; }
        [ForeignKey(nameof(TournamentId))]
        public Tournament Tournament { get; set; } = null!;

        /// <summary>Người nhận lời mời (bảng đội: đội trưởng)</summary>
        public Guid InviteeId { get; set; }
        [ForeignKey(nameof(InviteeId))]
        public Account Invitee { get; set; } = null!;

        /// <summary>Đội được mời (chỉ bảng đấu theo đội)</summary>
        public Guid? TeamId { get; set; }
        [ForeignKey(nameof(TeamId))]
        public Team? Team { get; set; }

        public Guid InvitedById { get; set; }
        [ForeignKey(nameof(InvitedById))]
        public Account InvitedBy { get; set; } = null!;

        [MaxLength(500)]
        public string? Message { get; set; }

        /// <summary>PENDING | ACCEPTED | DECLINED | CANCELLED (xem TournamentInvitationStatuses)</summary>
        [MaxLength(20)]
        public string Status { get; set; } = TournamentInvitationStatuses.Pending;

        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
        public DateTimeOffset? RespondedAt { get; set; }
    }

    public static class TournamentInvitationStatuses
    {
        public const string Pending = "PENDING";
        public const string Accepted = "ACCEPTED";
        public const string Declined = "DECLINED";
        public const string Cancelled = "CANCELLED";
    }
}
