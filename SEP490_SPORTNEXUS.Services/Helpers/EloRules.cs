using System;
using System.Collections.Generic;
using System.Linq;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>
    /// Công thức Elo cho trận giải đấu (chỉ trận giải mới cộng / trừ Elo):
    /// E_A = 1 / (1 + 10^((R_B - R_A) / 400)), Δ = K × (S_A - E_A), bên thắng cộng Δ, bên thua trừ Δ.
    /// Mọi con số dưới đây là mặc định, Admin chỉnh trong cấu hình hệ thống (nhóm ELO), dùng chung cho mọi môn.
    /// K: vòng bảng 30, loại trực tiếp 35, chung kết 40; Elo tạm tính: 5 trận đầu × 2, trận 6 - 10 × 1.5.
    /// Trận theo đội: Elo đội tính đủ K, Elo cá nhân của từng thành viên tính một nửa K.
    /// Elo khởi đầu lấy từ khảo sát toàn diện (1000 - 1600; dữ liệu cũ theo trình độ tự khai: chia đều trong khoảng đó)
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

        /// <summary>Elo cao nhất Admin đặt tay được</summary>
        public const int MaxRating = 3000;
        /// <summary>Elo khởi đầu thấp nhất (khảo sát 0 điểm, đội chưa có thành viên)</summary>
        public static int MinRating => RuntimeSettings.Int(SettingKeys.EloStartMin);
        /// <summary>Elo khởi đầu cao nhất (khảo sát 100 điểm, đã duyệt bằng chứng)</summary>
        public static int MaxStartingRating => RuntimeSettings.Int(SettingKeys.EloStartMax);
        /// <summary>Elo không bị trừ xuống dưới mức này</summary>
        public static int Floor => RuntimeSettings.Int(SettingKeys.EloFloor);
        /// <summary>Elo khởi đầu tối đa khi chưa có bằng chứng thành tích được duyệt</summary>
        public static int UnverifiedCap => RuntimeSettings.Int(SettingKeys.EloUnverifiedCap);

        public static int ProvisionalMatches => RuntimeSettings.Int(SettingKeys.EloProvisionalMatches);
        public static int EarlyMatches => RuntimeSettings.Int(SettingKeys.EloEarlyMatches);
        public static int FinalK => RuntimeSettings.Int(SettingKeys.EloKFinal);
        public static int MatchK => RuntimeSettings.Int(SettingKeys.EloKMatch);
        public static int GroupK => RuntimeSettings.Int(SettingKeys.EloKGroup);

        /// <summary>Bên còn Elo tạm tính thắng đối thủ cao hơn từ mức này: tăng K × UpsetMultiplier và gắn cờ</summary>
        public static int UpsetGap => RuntimeSettings.Int(SettingKeys.EloUpsetGap);
        public static double UpsetMultiplier => (double)RuntimeSettings.Get(SettingKeys.EloUpsetMultiplier);
        /// <summary>Trận theo đội: phần hệ số K dùng cho Elo cá nhân của từng thành viên</summary>
        public static double TeamMemberScale => (double)RuntimeSettings.Get(SettingKeys.EloTeamMemberPercent) / 100;
        /// <summary>Trận có bên không ra sân: phần hệ số K áp cho bên được xử thắng / bên bị xử thua (0 = không đổi Elo)</summary>
        public static double WalkoverWinnerScale => (double)RuntimeSettings.Get(SettingKeys.EloWalkoverWinnerPercent) / 100;
        public static double WalkoverLoserScale => (double)RuntimeSettings.Get(SettingKeys.EloWalkoverLoserPercent) / 100;
        /// <summary>Số trận giải tối thiểu để có tên trên bảng xếp hạng</summary>
        public static int LeaderboardMinMatches => RuntimeSettings.Int(SettingKeys.EloLeaderboardMinMatches);

        /// <summary>Chênh Elo tối đa giữa người nhận kèo LFG và chủ kèo (kèo đội: Elo đội nhận và Elo đội chủ kèo)</summary>
        public static int LfgMaxGap => RuntimeSettings.Int(SettingKeys.LfgMaxEloGap);

        private static readonly string[] Levels = { "BEGINNER", "INTERMEDIATE", "ADVANCED", "PROFESSIONAL" };
        /// <summary>Tên hạng từ thấp tới cao; hạng thứ i (từ 1) bắt đầu ở mốc RankKeys[i - 1]</summary>
        public static readonly IReadOnlyList<string> RankNames = new[] { "Đồng", "Bạc", "Vàng", "Bạch kim", "Kim cương" };
        public static readonly IReadOnlyList<string> RankKeys = new[] { SettingKeys.EloRankSilver, SettingKeys.EloRankGold, SettingKeys.EloRankPlatinum, SettingKeys.EloRankDiamond };

        /// <summary>Chưa có Elo: lấy theo trình độ tự khai, chia đều trong khoảng Elo khởi đầu (mặc định 1000 / 1200 / 1400 / 1600)</summary>
        public static int StartingRating(string? skillLevel)
        {
            int level = Math.Max(0, Array.IndexOf(Levels, (skillLevel ?? "").Trim().ToUpperInvariant()));
            return MinRating + (MaxStartingRating - MinRating) * level / (Levels.Length - 1);
        }

        /// <summary>Trình độ hiển thị theo Elo, cùng mốc với hạng: dưới Bạc BEGINNER, Bạc INTERMEDIATE, Vàng ADVANCED, từ Bạch kim PROFESSIONAL</summary>
        public static string LevelOf(int rating) => Levels[Math.Min(RankIndex(rating), Levels.Length - 1)];

        /// <summary>Xác suất thắng kỳ vọng của bên có Elo ratingA. scale: Admin xem thử giá trị chưa lưu, bỏ trống = giá trị đang áp dụng</summary>
        public static double Expected(double ratingA, double ratingB, decimal? scale = null) =>
            1 / (1 + Math.Pow(10, (ratingB - ratingA) / (double)(scale ?? RuntimeSettings.Get(SettingKeys.EloScale))));

        public static int KFactor(bool isFinal, int ratedMatches, bool isGroup = false)
        {
            double k = isGroup ? GroupK : isFinal ? FinalK : MatchK;
            double multiplier = ratedMatches < EarlyMatches ? (double)RuntimeSettings.Get(SettingKeys.EloEarlyMultiplier)
                : ratedMatches < ProvisionalMatches ? (double)RuntimeSettings.Get(SettingKeys.EloProvisionalMultiplier) : 1;
            return (int)Math.Round(k * multiplier);
        }

        /// <summary>Số điểm bên thắng được cộng (bên thua bị trừ cùng số, mỗi bên dùng hệ số K của mình)</summary>
        public static int Delta(int k, double winnerExpected) => (int)Math.Round(k * (1 - winnerExpected));

        /// <summary>Hạng hiển thị theo Elo</summary>
        public static string Rank(int rating) => RankNames[RankIndex(rating)];

        /// <summary>Vị trí hạng trong RankNames. get: Admin xem thử mốc chưa lưu, bỏ trống = mốc đang áp dụng</summary>
        public static int RankIndex(int rating, Func<string, decimal>? get = null) => RankKeys.Count(k => rating >= (get ?? RuntimeSettings.Get)(k));
    }
}
