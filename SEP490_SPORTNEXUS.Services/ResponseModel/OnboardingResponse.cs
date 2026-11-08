using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    public class OnboardingResponse
    {
        public bool IsCompleted { get; set; }
        public DateTimeOffset? CompletedAt { get; set; }
        public string? Gender { get; set; }
        public List<OnboardingSportResponse> Sports { get; set; } = new();
        public List<AvailabilityItem> Availability { get; set; } = new();
        public double? Latitude { get; set; }
        public double? Longitude { get; set; }
        public int? RadiusKm { get; set; }
        public decimal? MaxPricePerHour { get; set; }
        public string? Goal { get; set; }
        public string? Frequency { get; set; }
    }

    public class OnboardingSportResponse
    {
        public Guid SportCategoryId { get; set; }
        public string SportName { get; set; } = null!;
        public string SkillLevel { get; set; } = null!;
        public List<string> PreferredFormats { get; set; } = new();
    }
}
