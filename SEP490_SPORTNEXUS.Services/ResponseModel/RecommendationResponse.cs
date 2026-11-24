using System;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    /// <summary>Cơ sở có ca trống sớm nhất trong khung giờ rảnh của người chơi</summary>
    public class CourtSuggestionResponse
    {
        public Guid FacilityId { get; set; }
        public string FacilityName { get; set; } = null!;
        public string? Address { get; set; }
        public string? SportName { get; set; }
        public double? DistanceKm { get; set; }
        public Guid CourtSlotId { get; set; }
        public Guid CourtId { get; set; }
        public string CourtName { get; set; } = null!;
        public DateTimeOffset StartTime { get; set; }
        public DateTimeOffset EndTime { get; set; }
        public decimal Price { get; set; }
    }

    public class TournamentSuggestionResponse
    {
        public Guid TournamentId { get; set; }
        public string Name { get; set; } = null!;
        public string? SportName { get; set; }
        public string? FacilityName { get; set; }
        public string Tier { get; set; } = null!;
        public string Purpose { get; set; } = null!;
        public DateTimeOffset? StartDate { get; set; }
        public DateTimeOffset? RegistrationDeadline { get; set; }
        public string Reason { get; set; } = null!;
    }
}
