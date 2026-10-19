using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    public class TournamentListResponse
    {
        /// <summary>Giải đang được đẩy tin (hiển thị nhãn "Nổi bật")</summary>
        public bool IsPromoted { get; set; }
        public Guid Id { get; set; }
        public string Name { get; set; } = null!;
        public string Status { get; set; } = null!;
        public string Format { get; set; } = "Knockout";
        public Guid FacilityId { get; set; }
        public string? FacilityName { get; set; }
        public string? FacilityAddress { get; set; }
        public Guid CategoryId { get; set; }
        public string? CategoryName { get; set; }
        public int TotalSubTournaments { get; set; }
    }

    public class TournamentPrizeResponse
    {
        public Guid Id { get; set; }
        public string Position { get; set; } = null!;
        public decimal RewardAmount { get; set; }
    }

    public class TournamentChildResponse
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = null!;
        public string CategoryType { get; set; } = null!;
        public string CategoryTypeName { get; set; } = null!;
        public string RegistrationGuide { get; set; } = null!;
        public string Format { get; set; } = "Knockout";
        public int MaxParticipants { get; set; }
        /// <summary>Bảng đấu đội: số thành viên tối thiểu / tối đa mỗi đội (đã tính cả cấu hình môn), null = không giới hạn</summary>
        public int? MinTeamSize { get; set; }
        public int? MaxTeamSize { get; set; }
        public int CurrentParticipants { get; set; }
        public int AvailableSlots => Math.Max(0, MaxParticipants - CurrentParticipants);
        public decimal EntryFee { get; set; }
        public string Status { get; set; } = null!;
        public List<TournamentPrizeResponse> Prizes { get; set; } = new();
    }

    public class TournamentDetailResponse
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = null!;
        public string Status { get; set; } = null!;
        public string Format { get; set; } = "Knockout";
        public Guid FacilityId { get; set; }
        public string? FacilityName { get; set; }
        public string? FacilityAddress { get; set; }
        public Guid CategoryId { get; set; }
        public string? CategoryName { get; set; }
        public string? SportRulesDescription { get; set; }
        public Guid? ParentTournamentId { get; set; }
        public string? ParentTournamentName { get; set; }
        public string CategoryType { get; set; } = null!;
        public string? CategoryTypeName { get; set; }
        public string? RegistrationGuide { get; set; }
        public int MaxParticipants { get; set; }
        /// <summary>Bảng đấu đội: số thành viên tối thiểu / tối đa mỗi đội (đã tính cả cấu hình môn), null = không giới hạn</summary>
        public int? MinTeamSize { get; set; }
        public int? MaxTeamSize { get; set; }
        public int CurrentParticipants { get; set; }
        public int AvailableSlots => Math.Max(0, MaxParticipants - CurrentParticipants);
        public decimal EntryFee { get; set; }
        public List<TournamentPrizeResponse> Prizes { get; set; } = new();
        public List<TournamentChildResponse> Children { get; set; } = new();
    }

    public class TournamentParticipantResponse
    {
        public Guid ParticipantId { get; set; }
        public Guid TournamentId { get; set; }
        public Guid? UserId { get; set; }
        public string? FullName { get; set; }
        public string? Username { get; set; }
        public string? Phone { get; set; }
        public string? AvatarUrl { get; set; }
        public Guid? TeamId { get; set; }
        public string? TeamName { get; set; }
        public string PaymentStatus { get; set; } = null!;
        public string QrCode { get; set; } = null!;
        public bool IsCheckedIn { get; set; }
        public List<TeamMemberResponse> TeamMembers { get; set; } = new();
    }

    public class TournamentQrTicketResponse
    {
        public Guid TournamentId { get; set; }
        public string TournamentName { get; set; } = null!;
        public string CategoryType { get; set; } = null!;
        public Guid FacilityId { get; set; }
        public string FacilityName { get; set; } = null!;
        public string? FacilityAddress { get; set; }
        public Guid ParticipantId { get; set; }
        public Guid UserId { get; set; }
        public string FullName { get; set; } = null!;
        public string? TeamName { get; set; }
        public string QrCode { get; set; } = null!;
        public string PaymentStatus { get; set; } = null!;
        public string TournamentStatus { get; set; } = null!;
    }

    public class MyTournamentRegistrationResponse
    {
        public Guid ParticipantId { get; set; }
        public Guid TournamentId { get; set; }
        public string TournamentName { get; set; } = null!;
        public Guid? ParentTournamentId { get; set; }
        public string? ParentTournamentName { get; set; }
        public string CategoryType { get; set; } = null!;
        public Guid FacilityId { get; set; }
        public string FacilityName { get; set; } = null!;
        public decimal EntryFee { get; set; }
        public string PaymentStatus { get; set; } = null!;
        public string TournamentStatus { get; set; } = null!;
        public string QrCode { get; set; } = null!;
        public Guid? TeamId { get; set; }
        public string? TeamName { get; set; }
    }

    public class MyTournamentOwnerResponse
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = null!;
        public string Status { get; set; } = null!;
        public Guid FacilityId { get; set; }
        public string FacilityName { get; set; } = null!;
        public Guid CategoryId { get; set; }
        public string? CategoryName { get; set; }
        public int TotalChildren { get; set; }
        public int TotalParticipants { get; set; }
        public List<TournamentChildResponse> Children { get; set; } = new();
    }

    public class MatchDetailResponse
    {
        public Guid Id { get; set; }
        public Guid TournamentId { get; set; }
        public string TournamentName { get; set; } = null!;
        public string? SportName { get; set; }
        public int MatchIndex { get; set; }
        public string RoundName { get; set; } = null!;
        public string Status { get; set; } = null!;
        public Guid? CourtSlotId { get; set; }

        public Guid? Participant1Id { get; set; }
        public string? Participant1Name { get; set; }
        public string? Participant1Avatar { get; set; }
        public string? Participant1Phone { get; set; }

        public Guid? Participant2Id { get; set; }
        public string? Participant2Name { get; set; }
        public string? Participant2Avatar { get; set; }
        public string? Participant2Phone { get; set; }

        public Guid? WinnerId { get; set; }
        public string? WinnerName { get; set; }

        public List<MatchSetScoreResponse> Scores { get; set; } = new();
    }

    public class MatchSetScoreResponse
    {
        public int SetNumber { get; set; }
        public int ScoreP1 { get; set; }
        public int ScoreP2 { get; set; }
        /// <summary>true = dòng kết quả loạt sút luân lưu (SetNumber = 99), không phải một hiệp</summary>
        public bool IsTiebreak { get; set; }
    }
}

