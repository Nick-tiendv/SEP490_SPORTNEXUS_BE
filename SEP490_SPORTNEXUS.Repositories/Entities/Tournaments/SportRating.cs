using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.MasterData;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments
{
    /// <summary>
    /// Điểm Elo theo môn, chỉ thay đổi qua trận giải đấu. Môn cá nhân: Elo Đơn (SINGLES) và Elo Đôi (DOUBLES) gắn với người;
    /// môn đồng đội: 1 Elo cho mỗi đội (TEAM)
    /// </summary>
    public class SportRating : Entity<Guid>
    {
        /// <summary>USER | TEAM</summary>
        [Required, MaxLength(10)]
        public string OwnerType { get; set; } = null!;
        /// <summary>Id người dùng hoặc Id đội</summary>
        public Guid OwnerId { get; set; }

        public Guid SportCategoryId { get; set; }
        [ForeignKey(nameof(SportCategoryId))]
        public SportCategory SportCategory { get; set; } = null!;

        /// <summary>SINGLES | DOUBLES | TEAM</summary>
        [Required, MaxLength(10)]
        public string RatingType { get; set; } = null!;

        public int Rating { get; set; }
        /// <summary>Số trận giải đã tính Elo (dưới 10 trận là Elo tạm tính, hệ số K lớn hơn)</summary>
        public int RatedMatches { get; set; }
        public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    }

    /// <summary>Lịch sử thay đổi Elo theo từng trận; dùng để hoàn lại khi sửa / hủy kết quả trận</summary>
    public class SportRatingHistory : Entity<Guid>
    {
        public Guid SportRatingId { get; set; }
        [ForeignKey(nameof(SportRatingId))]
        public SportRating SportRating { get; set; } = null!;

        public Guid BracketMatchId { get; set; }
        [ForeignKey(nameof(BracketMatchId))]
        public BracketMatch BracketMatch { get; set; } = null!;

        public int RatingBefore { get; set; }
        public int RatingAfter { get; set; }
        public int Delta { get; set; }
        public int K { get; set; }
        /// <summary>Đã hoàn lại (kết quả trận bị sửa)</summary>
        public bool IsReverted { get; set; }
        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    }
}
