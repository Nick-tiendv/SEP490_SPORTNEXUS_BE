using System.Collections.Generic;
using System.Linq;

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

        /// <summary>Môn đồng đội (bóng đá, bóng rổ): đội đăng ký giải có tối thiểu = số đá chính, tối đa = gấp đôi (tính cả dự bị), không quá MaxTeamSize</summary>
        public static bool IsTeamSport(string? scoringRule, string? sportName) =>
            SportScoringRules.EffectiveRule(scoringRule, sportName) is "FOOTBALL" or "BASKETBALL";

        public static int MaxSquadSize(int starters) => System.Math.Min(2 * starters, MaxTeamSize);

        /// <summary>Số thành viên tối đa của đội (Team) khi môn không có thể thức số người</summary>
        public const int DefaultMaxTeamMembers = 20;

        /// <summary>
        /// Số thành viên tối đa của 1 đội (tính cả đội trưởng) theo môn: môn vợt 2 (đôi); bóng đá / bóng rổ = gấp đôi số đá chính
        /// lớn nhất (bóng đá 15, bóng rổ 10); môn khác DefaultMaxTeamMembers
        /// </summary>
        public static int MaxTeamMembers(string? scoringRule, string? sportName)
        {
            var allowed = AllowedTeamSizes(scoringRule, sportName);
            if (allowed == null) return DefaultMaxTeamMembers;
            return IsTeamSport(scoringRule, sportName) ? MaxSquadSize(allowed.Max()) : allowed.Max();
        }

        /// <summary>
        /// Giới hạn số thành viên mỗi đội của giải: giải đặt thì theo giải, không thì theo cấu hình môn;
        /// môn đồng đội vẫn trống (giải cũ) thì tối thiểu = số đá chính nhỏ nhất của môn, tối đa = gấp đôi
        /// </summary>
        public static (int? Min, int? Max) TournamentLimits(int? tourMin, int? tourMax, int? sportMin, int? sportMax, string? scoringRule, string? sportName)
        {
            int? min = tourMin ?? sportMin;
            int? max = tourMax ?? sportMax;
            if (min == null && IsTeamSport(scoringRule, sportName)) min = AllowedTeamSizes(scoringRule, sportName)!.Min();
            if (max == null && min.HasValue && IsTeamSport(scoringRule, sportName)) max = MaxSquadSize(min.Value);
            return (min, max);
        }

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
