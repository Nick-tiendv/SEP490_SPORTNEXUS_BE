using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>Loại môn: quyết định hình thức thi đấu của giải và số người mỗi đội</summary>
    public static class SportTypes
    {
        /// <summary>Môn đồng đội: giải chỉ thi đấu theo đội</summary>
        public const string Team = "TEAM";
        /// <summary>Môn vợt: thi đấu đơn (cá nhân) hoặc đôi (đội 2 người)</summary>
        public const string Racket = "RACKET";
        /// <summary>Môn cá nhân: giải cá nhân hoặc theo đội đều được, không quy định số người theo thể thức</summary>
        public const string Individual = "INDIVIDUAL";

        public static readonly IReadOnlyList<string> All = new[] { Team, Racket, Individual };

        /// <summary>Chuẩn hóa mã loại môn; null nếu không hợp lệ</summary>
        public static string? Normalize(string? type)
        {
            var t = type?.Trim().ToUpperInvariant();
            return t != null && All.Contains(t) ? t : null;
        }

        /// <summary>Loại môn đang áp dụng: loại Admin đã chọn, chưa chọn thì suy theo luật tính điểm</summary>
        public static string Effective(string? sportType, string? scoringRule, string? sportName) =>
            Normalize(sportType) ?? SportScoringRules.EffectiveRule(scoringRule, sportName) switch
            {
                "FOOTBALL" or "BASKETBALL" or "VOLLEYBALL" => Team,
                "BADMINTON" or "TENNIS" or "PICKLEBALL" or "TABLE_TENNIS" => Racket,
                _ => Individual
            };
    }

    /// <summary>
    /// Số người mỗi đội được phép theo môn (dùng cho loại sân, giải đấu và kèo đối kháng Team vs Team):
    /// môn vợt đơn (1) / đôi (2); môn đồng đội = số người có sẵn (bóng đá 5 / 7 / 11, bóng rổ 3 / 5) cộng số người của các thể thức Admin đang bật;
    /// còn lại null = không giới hạn theo thể thức
    /// </summary>
    public static class SportTeamFormats
    {
        public const int MaxTeamSize = 15;

        private static readonly IReadOnlyList<int> Football = new[] { 5, 7, 11 };
        private static readonly IReadOnlyList<int> Basketball = new[] { 3, 5 };
        private static readonly IReadOnlyList<int> Racket = new[] { 1, 2 };

        /// <param name="formatSizes">Số người mỗi bên của các thể thức đang bật của môn (FormatSizesAsync)</param>
        public static IReadOnlyList<int>? AllowedTeamSizes(string? scoringRule, string? sportName, string? sportType = null, IEnumerable<int>? formatSizes = null)
        {
            var type = SportTypes.Effective(sportType, scoringRule, sportName);
            if (type == SportTypes.Racket) return Racket;
            if (type != SportTypes.Team) return null;
            IReadOnlyList<int> builtIn = SportScoringRules.EffectiveRule(scoringRule, sportName) switch
            {
                "FOOTBALL" => Football,
                "BASKETBALL" => Basketball,
                _ => Array.Empty<int>()
            };
            var sizes = builtIn.Concat(formatSizes ?? Array.Empty<int>()).Distinct().OrderBy(n => n).ToList();
            return sizes.Count == 0 ? null : sizes;
        }

        /// <summary>Số người mỗi bên của các thể thức đang bật, theo từng môn (môn không có thì không có trong kết quả)</summary>
        public static async Task<Dictionary<Guid, List<int>>> FormatSizesAsync(ApplicationDbContext context, params Guid[] sportIds) =>
            (await context.SportFormats.AsNoTracking()
                .Where(f => sportIds.Contains(f.SportCategoryId) && !f.IsDeleted && f.IsActive && f.PlayersPerSide != null)
                .Select(f => new { f.SportCategoryId, Players = f.PlayersPerSide!.Value }).Distinct().ToListAsync())
            .GroupBy(f => f.SportCategoryId).ToDictionary(g => g.Key, g => g.Select(f => f.Players).ToList());

        /// <summary>Môn đồng đội: đội đăng ký giải có tối thiểu = số người thi đấu chính, tối đa theo MaxSquadSize (tính cả dự bị)</summary>
        public static bool IsTeamSport(string? scoringRule, string? sportName, string? sportType = null) =>
            SportTypes.Effective(sportType, scoringRule, sportName) == SportTypes.Team;

        /// <summary>Số người tối đa của đội đăng ký giải: Admin đặt cho môn (sportMax), không đặt thì gấp đôi số đá chính, không quá MaxTeamSize</summary>
        public static int MaxSquadSize(int starters, int? sportMax = null) =>
            sportMax.HasValue ? Math.Max(sportMax.Value, starters) : Math.Min(2 * starters, MaxTeamSize);

        /// <summary>Số thành viên tối đa của đội (Team) khi môn không có thể thức số người và Admin không đặt</summary>
        public const int DefaultMaxTeamMembers = 20;

        /// <summary>
        /// Số thành viên tối đa của 1 đội (tính cả đội trưởng) theo môn: môn vợt 2 (đôi); môn khác theo Admin đặt (sportMax),
        /// không đặt thì môn đồng đội = gấp đôi số đá chính lớn nhất (bóng đá 15, bóng rổ 10), còn lại DefaultMaxTeamMembers
        /// </summary>
        public static int MaxTeamMembers(string? scoringRule, string? sportName, string? sportType = null, IEnumerable<int>? formatSizes = null, int? sportMax = null)
        {
            var allowed = AllowedTeamSizes(scoringRule, sportName, sportType, formatSizes);
            if (SportTypes.Effective(sportType, scoringRule, sportName) == SportTypes.Racket) return allowed!.Max();
            return allowed == null ? sportMax ?? DefaultMaxTeamMembers : MaxSquadSize(allowed.Max(), sportMax);
        }

        /// <summary>
        /// Giới hạn số thành viên mỗi đội của giải: giải đặt thì theo giải, không thì theo cấu hình môn;
        /// môn đồng đội vẫn trống (giải cũ) thì tối thiểu = số đá chính nhỏ nhất của môn, tối đa = gấp đôi
        /// </summary>
        public static (int? Min, int? Max) TournamentLimits(int? tourMin, int? tourMax, int? sportMin, int? sportMax, string? scoringRule, string? sportName, string? sportType = null)
        {
            int? min = tourMin ?? sportMin;
            int? max = tourMax ?? sportMax;
            if (IsTeamSport(scoringRule, sportName, sportType))
            {
                min ??= AllowedTeamSizes(scoringRule, sportName, sportType)?.Min();
                if (min.HasValue) max ??= MaxSquadSize(min.Value);
            }
            return (min, max);
        }

        /// <summary>Lỗi nếu số người mỗi đội không hợp lệ với môn, null = hợp lệ</summary>
        public static string? Validate(int teamSize, string? scoringRule, string? sportName, string? sportType = null, IEnumerable<int>? formatSizes = null)
        {
            var allowed = AllowedTeamSizes(scoringRule, sportName, sportType, formatSizes);
            if (allowed != null)
                return allowed.Contains(teamSize) ? null : $"{sportName} chỉ nhận số người mỗi đội: {string.Join(", ", allowed)}.";
            return teamSize < 1 || teamSize > MaxTeamSize ? $"Số người mỗi đội phải từ 1 đến {MaxTeamSize}." : null;
        }
    }
}
