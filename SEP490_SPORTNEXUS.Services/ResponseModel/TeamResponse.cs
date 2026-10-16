using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    public class TeamResponse
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = null!;
        public string? Description { get; set; }
        public string? LogoUrl { get; set; }
        public Guid CreatedById { get; set; }
        public string? CreatedByName { get; set; }
        public DateTimeOffset CreateAt { get; set; }
        public int TotalMembers => Members.Count;
        public List<TeamMemberResponse> Members { get; set; } = new();
    }

    public class TeamSummaryResponse
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = null!;
        public string? Description { get; set; }
        public string? LogoUrl { get; set; }
        public Guid CaptainId { get; set; }
        public string? CaptainName { get; set; }
        public int TotalMembers { get; set; }
        public DateTimeOffset CreateAt { get; set; }
    }

    public class TeamInvitationResponse
    {
        public Guid Id { get; set; }
        public Guid TeamId { get; set; }
        public string TeamName { get; set; } = null!;
        public string? TeamLogoUrl { get; set; }
        public Guid InviteeId { get; set; }
        public string InviteeName { get; set; } = null!;
        public string? InviteeAvatarUrl { get; set; }
        public Guid InvitedById { get; set; }
        public string InvitedByName { get; set; } = null!;
        public string? Message { get; set; }
        /// <summary>PENDING | ACCEPTED | DECLINED | CANCELLED | EXPIRED</summary>
        public string Status { get; set; } = null!;
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset ExpiresAt { get; set; }
        public DateTimeOffset? RespondedAt { get; set; }
    }

    public class TeamTournamentHistoryResponse
    {
        public Guid ParticipantId { get; set; }
        public Guid TournamentId { get; set; }
        public string TournamentName { get; set; } = null!;
        public Guid? ParentTournamentId { get; set; }
        public string? ParentTournamentName { get; set; }
        public Guid FacilityId { get; set; }
        public string FacilityName { get; set; } = null!;
        public string TournamentStatus { get; set; } = null!;
        public string PaymentStatus { get; set; } = null!;
        public bool IsCheckedIn { get; set; }
        public decimal EntryFee { get; set; }
    }

    public class TeamMemberResponse
    {
        public Guid AccountId { get; set; }
        public string FullName { get; set; } = null!;
        public string? Phone { get; set; }
        public string? AvatarUrl { get; set; }
        public DateTimeOffset JoinedAt { get; set; }
    }
}

