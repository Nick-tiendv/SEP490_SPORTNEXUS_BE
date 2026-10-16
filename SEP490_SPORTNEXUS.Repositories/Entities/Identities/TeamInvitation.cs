using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities
{
    /// <summary>
    /// Lời mời tham gia đội: đội trưởng gửi, người được mời chấp nhận / từ chối
    /// </summary>
    public class TeamInvitation : Entity<Guid>
    {
        [Required]
        public Guid TeamId { get; set; }

        [ForeignKey(nameof(TeamId))]
        public Team Team { get; set; } = null!;

        [Required]
        public Guid InviteeId { get; set; }

        [ForeignKey(nameof(InviteeId))]
        public Account Invitee { get; set; } = null!;

        [Required]
        public Guid InvitedById { get; set; }

        [ForeignKey(nameof(InvitedById))]
        public Account InvitedBy { get; set; } = null!;

        [MaxLength(500)]
        public string? Message { get; set; }

        public TeamInvitationStatus Status { get; set; } = TeamInvitationStatus.PENDING;

        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

        public DateTimeOffset ExpiresAt { get; set; }

        public DateTimeOffset? RespondedAt { get; set; }
    }
}
