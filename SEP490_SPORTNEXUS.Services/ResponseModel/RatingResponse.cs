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
        /// <summary>Thứ hạng trên bảng xếp hạng của môn (cùng loại PERSONAL / TEAM), bằng Elo và số trận thì cùng hạng; null = chưa đủ số trận tính Elo tối thiểu (mặc định 1) nên chưa lên bảng</summary>
        public int? Position { get; set; }
        /// <summary>Tổng số người / đội trên bảng xếp hạng của môn (chỉ có ở /ratings/me và /ratings/users/{userId})</summary>
        public int? TotalRanked { get; set; }
    }

    /// <summary>Hồ sơ vận động viên đa môn: Elo cá nhân ở từng môn, môn Elo cao trước</summary>
    public class UserSportProfileResponse
    {
        public Guid UserId { get; set; }
        public string FullName { get; set; } = null!;
        public string? AvatarUrl { get; set; }
        public List<RatingResponse> Sports { get; set; } = new();
    }

    /// <summary>Hồ sơ Elo trên màn quản lý của Admin</summary>
    public class AdminRatingResponse : RatingResponse
    {
        /// <summary>Id dùng cho các API /admin/ratings/{ratingId}/...</summary>
        public Guid RatingId { get; set; }
        /// <summary>Email người chơi (đội: null)</summary>
        public string? OwnerEmail { get; set; }
        public bool IsFlagged { get; set; }
        public string? FlagReason { get; set; }
        /// <summary>Đã bị phạt khai gian, khảo sát môn này bị khóa</summary>
        public bool IsAssessmentLocked { get; set; }
        public DateTimeOffset UpdatedAt { get; set; }
    }

    /// <summary>1 lần đổi Elo</summary>
    public class RatingHistoryResponse
    {
        public Guid Id { get; set; }
        /// <summary>MATCH (trận giải) | FEEDBACK (người chơi khác nhận xét trình độ) | ADMIN | ASSESSMENT (làm lại khảo sát)</summary>
        public string Source { get; set; } = null!;
        public string? Reason { get; set; }
        public Guid? BracketMatchId { get; set; }
        public Guid? TournamentId { get; set; }
        public string? TournamentName { get; set; }
        public int RatingBefore { get; set; }
        public int RatingAfter { get; set; }
        public int Delta { get; set; }
        /// <summary>Hệ số K của trận (đổi ngoài trận: 0)</summary>
        public int K { get; set; }
        /// <summary>true = đã hoàn lại vì kết quả trận bị sửa</summary>
        public bool IsReverted { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
    }
}
