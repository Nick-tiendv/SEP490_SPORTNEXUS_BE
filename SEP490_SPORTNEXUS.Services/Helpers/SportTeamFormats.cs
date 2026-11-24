using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>
    /// Số người mỗi đội được phép theo môn (dùng cho loại sân và kèo đối kháng Team vs Team):
    /// bóng đá sân 5 / 7 / 11, bóng rổ 3x3 / 5x5, cầu lông / tennis / pickleball đơn (1) / đôi (2).
    /// Môn khác: null = không giới hạn theo thể thức
    /// </summary>
    public static class SportTeamFormats
    {
        public const int MaxTeamSize = 15;

        private static readonly IReadOnlyList<int> Football = new[] { 5, 7, 11 };
        private static readonly IReadOnlyList<int> Basketball = new[] { 3, 5 };
        private static readonly IReadOnlyList<int> Racket = new[] { 1, 2 };

        public static IReadOnlyList<int>? AllowedTeamSizes(string? scoringRule, string? sportName) =>
            SportScoringRules.EffectiveRule(scoringRule, sportName) switch
            {
                "FOOTBALL" => Football,
                "BASKETBALL" => Basketball,
                "BADMINTON" or "TENNIS" or "PICKLEBALL" => Racket,
                _ => null
            };

        /// <summary>Lỗi nếu số người mỗi đội không hợp lệ với môn, null = hợp lệ</summary>
        public static string? Validate(int teamSize, string? scoringRule, string? sportName)
        {
            var allowed = AllowedTeamSizes(scoringRule, sportName);
            if (allowed != null)
                return allowed.Contains(teamSize) ? null : $"{sportName} chỉ nhận số người mỗi đội: {string.Join(", ", allowed)}.";
            return teamSize < 1 || teamSize > MaxTeamSize ? $"Số người mỗi đội phải từ 1 đến {MaxTeamSize}." : null;
        }
    }
}
