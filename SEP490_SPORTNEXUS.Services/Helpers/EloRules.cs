using System;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>
    /// Công thức Elo cho trận giải đấu (chỉ trận giải mới cộng / trừ Elo):
    /// E_A = 1 / (1 + 10^((R_B - R_A) / 400)), Δ = K × (S_A - E_A), bên thắng cộng Δ, bên thua trừ Δ.
    /// K: vòng bảng 30, loại trực tiếp 35, chung kết 40; người / đội còn Elo tạm tính (dưới 10 trận) nhân 1.5.
    /// Elo khởi đầu theo trình độ tự khai: BEGINNER 1000, INTERMEDIATE 1200, ADVANCED 1400, PROFESSIONAL 1600
    /// </summary>
    public static class EloRules
    {
        public const string Singles = "SINGLES";
        public const string Doubles = "DOUBLES";
        public const string Team = "TEAM";
        public const string OwnerUser = "USER";
        public const string OwnerTeam = "TEAM";

        public const int ProvisionalMatches = 10;
        public const int FinalK = 40;
        public const int MatchK = 35;
        public const int GroupK = 30;

        public static int StartingRating(string? skillLevel) => (skillLevel ?? "").Trim().ToUpperInvariant() switch
        {
            "INTERMEDIATE" => 1200,
            "ADVANCED" => 1400,
            "PROFESSIONAL" => 1600,
            _ => 1000
        };

        /// <summary>Xác suất thắng kỳ vọng của bên có Elo ratingA</summary>
        public static double Expected(double ratingA, double ratingB) => 1 / (1 + Math.Pow(10, (ratingB - ratingA) / 400));

        public static int KFactor(bool isFinal, int ratedMatches, bool isGroup = false) =>
            (int)Math.Round((isGroup ? GroupK : isFinal ? FinalK : MatchK) * (ratedMatches < ProvisionalMatches ? 1.5 : 1));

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
