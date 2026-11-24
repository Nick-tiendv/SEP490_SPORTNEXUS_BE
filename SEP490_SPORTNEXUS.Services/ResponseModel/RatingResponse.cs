using System;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    public class RatingResponse
    {
        /// <summary>USER | TEAM</summary>
        public string OwnerType { get; set; } = null!;
        public Guid OwnerId { get; set; }
        public string? OwnerName { get; set; }
        public Guid SportCategoryId { get; set; }
        public string? SportName { get; set; }
        /// <summary>SINGLES | DOUBLES | TEAM</summary>
        public string RatingType { get; set; } = null!;
        public int Rating { get; set; }
        /// <summary>Hạng: Đồng, Bạc, Vàng, Bạch kim, Kim cương</summary>
        public string Rank { get; set; } = null!;
        public int RatedMatches { get; set; }
        /// <summary>Dưới 10 trận giải: Elo tạm tính</summary>
        public bool IsProvisional { get; set; }
    }
}
