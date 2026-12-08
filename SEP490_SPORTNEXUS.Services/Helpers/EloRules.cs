using System;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>
    /// Công thức Elo cho trận giải đấu (chỉ trận giải mới cộng / trừ Elo):
    /// E_A = 1 / (1 + 10^((R_B - R_A) / 400)), Δ = K × (S_A - E_A), bên thắng cộng Δ, bên thua trừ Δ.
    /// K: vòng bảng 30, loại trực tiếp 35, chung kết 40; Elo tạm tính: 5 trận đầu × 2, trận 6 - 10 × 1.5.
    /// Trận theo đội: Elo đội tính đủ K, Elo cá nhân của từng thành viên tính một nửa K.
    /// Elo khởi đầu lấy từ khảo sát toàn diện (1000 - 1600; dữ liệu cũ theo trình độ tự khai: 1000 / 1200 / 1400 / 1600)
    /// </summary>
    public static class EloRules
    {
        public const string Personal = "PERSONAL";
        public const string Team = "TEAM";
        /// <summary>Dữ liệu cũ (trước khi gộp thành Elo cá nhân)</summary>
        public const string Singles = "SINGLES";
        public const string Doubles = "DOUBLES";
        public const string OwnerUser = "USER";
        public const string OwnerTeam = "TEAM";

        public const string SourceMatch = "MATCH";
        public const string SourceFeedback = "FEEDBACK";
        public const string SourceAdmin = "ADMIN";
        public const string SourceAssessment = "ASSESSMENT";

        public const int MinRating = 1000;
        public const int MaxStartingRating = 1600;
        /// <summary>Elo khởi đầu tối đa khi chưa có bằng chứng thành tích được duyệt</summary>
        public const int UnverifiedCap = 1400;

        public const int ProvisionalMatches = 10;
        public const int EarlyMatches = 5;
        public const int FinalK = 40;
        public const int MatchK = 35;
        public const int GroupK = 30;

        /// <summary>Bên còn Elo tạm tính thắng đối thủ cao hơn từ mức này: tăng K × 1.5 và gắn cờ</summary>
        public const int UpsetGap = 300;

        /// <summary>Chênh Elo tối đa giữa người nhận kèo LFG và chủ kèo (kèo đội: Elo đội nhận và Elo đội chủ kèo)</summary>
        public const int LfgMaxGap = 300;

        public static int StartingRating(string? skillLevel) => (skillLevel ?? "").Trim().ToUpperInvariant() switch
        {
            "INTERMEDIATE" => 1200,
            "ADVANCED" => 1400,
            "PROFESSIONAL" => 1600,
            _ => 1000
        };

        /// <summary>Trình độ hiển thị theo Elo (dùng cho gợi ý kèo, hồ sơ môn)</summary>
        public static string LevelOf(int rating) => rating switch
        {
            < 1100 => "BEGINNER",
            < 1300 => "INTERMEDIATE",
            < 1500 => "ADVANCED",
            _ => "PROFESSIONAL"
        };

        /// <summary>Xác suất thắng kỳ vọng của bên có Elo ratingA</summary>
        public static double Expected(double ratingA, double ratingB) => 1 / (1 + Math.Pow(10, (ratingB - ratingA) / 400));

        public static int KFactor(bool isFinal, int ratedMatches, bool isGroup = false)
        {
            double k = isGroup ? GroupK : isFinal ? FinalK : MatchK;
            double multiplier = ratedMatches < EarlyMatches ? 2 : ratedMatches < ProvisionalMatches ? 1.5 : 1;
            return (int)Math.Round(k * multiplier);
        }

        /// <summary>Số điểm bên thắng được cộng (bên thua bị trừ cùng số, mỗi bên dùng hệ số K của mình)</summary>
        public static int Delta(int k, double winnerExpected) => (int)Math.Round(k * (1 - winnerExpected));

        /// <summary>Hạng hiển thị theo Elo</summary>
        public static string Rank(int rating) => rating switch
        {
            < 1100 => "Đồng",
            < 1300 => "Bạc",
            < 1500 => "Vàng",
            < 1700 => "Bạch kim",
            _ => "Kim cương"
        };
    }
}
