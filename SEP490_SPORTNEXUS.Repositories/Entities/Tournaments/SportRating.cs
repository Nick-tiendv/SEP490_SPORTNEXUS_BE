using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.MasterData;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments
{
    /// <summary>
    /// Điểm Elo theo môn. Mỗi người có 1 Elo cá nhân / môn (PERSONAL, khởi đầu từ khảo sát toàn diện);
    /// mỗi đội có 1 Elo đội (TEAM, khởi đầu = trung bình Elo cá nhân của thành viên). Dữ liệu cũ: SINGLES / DOUBLES của người (không dùng nữa)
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

        /// <summary>PERSONAL | TEAM (dữ liệu cũ: SINGLES | DOUBLES)</summary>
        [Required, MaxLength(10)]
        public string RatingType { get; set; } = null!;

        public int Rating { get; set; }
        /// <summary>Số trận giải đã tính Elo (dưới 10 trận là Elo tạm tính, hệ số K lớn hơn)</summary>
        public int RatedMatches { get; set; }
        public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

        /// <summary>Hệ thống gắn cờ nghi khai sai trình độ (thắng đậm khi còn Elo tạm tính, bị nhiều người đánh giá lệch...), chờ Admin xem</summary>
        public bool IsFlagged { get; set; }
        [MaxLength(500)]
        public string? FlagReason { get; set; }
        public DateTimeOffset? FlaggedAt { get; set; }

        /// <summary>Admin xác nhận khai gian: khóa khảo sát môn này (không làm lại được)</summary>
        public bool IsAssessmentLocked { get; set; }
    }

    /// <summary>Lịch sử thay đổi Elo: theo trận (hoàn lại được khi sửa kết quả), theo đánh giá trình độ hoặc Admin điều chỉnh</summary>
    public class SportRatingHistory : Entity<Guid>
    {
        public Guid SportRatingId { get; set; }
        [ForeignKey(nameof(SportRatingId))]
        public SportRating SportRating { get; set; } = null!;

        /// <summary>Trận giải gây ra thay đổi; null = thay đổi ngoài trận (đánh giá trình độ, Admin)</summary>
        public Guid? BracketMatchId { get; set; }
        [ForeignKey(nameof(BracketMatchId))]
        public BracketMatch? BracketMatch { get; set; }

        /// <summary>MATCH | FEEDBACK | ADMIN | ASSESSMENT</summary>
        [MaxLength(20)]
        public string Source { get; set; } = "MATCH";
        [MaxLength(500)]
        public string? Reason { get; set; }

        public int RatingBefore { get; set; }
        public int RatingAfter { get; set; }
        public int Delta { get; set; }
        public int K { get; set; }
        /// <summary>Đã hoàn lại (kết quả trận bị sửa)</summary>
        public bool IsReverted { get; set; }
        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    }
}
