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
        /// <summary>Thứ hạng trên bảng xếp hạng của môn (cùng loại PERSONAL / TEAM), bằng Elo và số trận thì cùng hạng; null = chưa đấu trận tính Elo nào nên chưa lên bảng</summary>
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
}
