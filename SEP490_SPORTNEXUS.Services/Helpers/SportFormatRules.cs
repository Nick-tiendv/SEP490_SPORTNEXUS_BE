using SEP490_SPORTNEXUS_BE.Repositories.Entities.MasterData;
using System;
using System.Collections.Generic;
using System.Text.Json;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>Bản chụp thể thức lưu cùng giải (Tournament.SportFormatJson) và trả cho FE (hiển thị luật, ô nhập điểm, điểm danh)</summary>
    public class SportFormatSnapshot
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = null!;
        public string? Description { get; set; }
        public string SportName { get; set; } = null!;
        /// <summary>Luật tính điểm của môn: BADMINTON | TENNIS | PICKLEBALL | FOOTBALL | BASKETBALL | ...</summary>
        public string ScoringRule { get; set; } = null!;
        /// <summary>SETS | TOTAL_SCORE</summary>
        public string ScoringMode { get; set; } = null!;
        /// <summary>Tên gọi một hiệp / ván / set</summary>
        public string PeriodLabel { get; set; } = null!;
        public int? PlayersPerSide { get; set; }

        public int? SetsToWin { get; set; }
        public int? PointsToWin { get; set; }
        public int? DecidingSetPoints { get; set; }
        public bool WinByTwo { get; set; }
        public int? PointCap { get; set; }

        public int? RegularPeriods { get; set; }
        public int ExtraTimePeriods { get; set; }
        public int? ExtraTimeMinutes { get; set; }
        public bool PenaltyShootout { get; set; }
        public bool AllowDrawInGroupStage { get; set; }
        public int? MaxPointsPerPeriod { get; set; }
        public int WinPoints { get; set; }
        public int DrawPoints { get; set; }

        public int? PeriodMinutes { get; set; }
        public int BreakBetweenPeriodsMinutes { get; set; }
        public int MaxStoppageMinutes { get; set; }

        public int? MinPlayersPresent { get; set; }
        public int? CheckInOpenBeforeMinutes { get; set; }
        public int? NoShowWaitMinutes { get; set; }

        /// <summary>Thời lượng trận tối đa ước tính (phút), dùng mặc định khi xếp lịch; null = chưa đặt thời lượng hiệp</summary>
        public int? EstimatedMatchMinutes { get; set; }
        /// <summary>Tóm tắt luật dạng chữ để hiển thị, vd "Thắng 2 trong 3 ván, mỗi ván 21 điểm (cách 2, tối đa 30)"</summary>
        public string Summary { get; set; } = "";
    }

    /// <summary>Kiểm tra, chụp, áp dụng thể thức thi đấu của môn (SportFormat)</summary>
    public static class SportFormatRules
    {
        private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

        public static bool IsSets(SportScoringRules.Profile legacy) => legacy.Mode == SportScoringRules.ScoringMode.Sets;

        /// <summary>Lỗi cấu hình thể thức (theo kiểu tính điểm của môn), null = hợp lệ</summary>
        public static string? Validate(SportFormat f, SportScoringRules.Profile legacy)
        {
            if (string.IsNullOrWhiteSpace(f.Name)) return "Vui lòng nhập tên thể thức";
            if (f.Name.Trim().Length > 100) return "Tên thể thức tối đa 100 ký tự";
            if (f.Description?.Length > 1000) return "Mô tả thể thức tối đa 1000 ký tự";
            if (f.PlayersPerSide is < 1 or > 15) return "Số người thi đấu mỗi bên phải từ 1 đến 15";
            if (f.MinPlayersPresent is < 1 or > 15) return "Số người tối thiểu có mặt phải từ 1 đến 15";
            if (f.MinPlayersPresent.HasValue && f.PlayersPerSide.HasValue && f.MinPlayersPresent > f.PlayersPerSide)
                return "Số người tối thiểu có mặt không được lớn hơn số người thi đấu mỗi bên";
            if (f.CheckInOpenBeforeMinutes is < 0 or > 1440) return "Mở điểm danh trước trận phải từ 0 đến 1440 phút";
            if (f.NoShowWaitMinutes is < 1 or > 1440) return "Thời gian chờ trước khi xử thua phải từ 1 đến 1440 phút";
            if (f.PeriodMinutes is < 1 or > 240) return $"Thời lượng mỗi {legacy.PeriodLabel.ToLowerInvariant()} phải từ 1 đến 240 phút";
            if (f.BreakBetweenPeriodsMinutes is < 0 or > 120) return "Nghỉ giữa hai hiệp phải từ 0 đến 120 phút";
            if (f.MaxStoppageMinutes is < 0 or > 30) return "Bù giờ tối đa mỗi hiệp phải từ 0 đến 30 phút";

            if (IsSets(legacy))
            {
                if (f.SetsToWin is not (>= 1 and <= 4)) return "Số ván cần thắng phải từ 1 đến 4 (1 = đánh 1 ván, 2 = thắng 2 trong 3, 3 = thắng 3 trong 5)";
                if (f.PointsToWin is not (>= 1 and <= 99)) return "Điểm thắng một ván phải từ 1 đến 99";
                if (f.DecidingSetPoints is < 1 or > 99) return "Điểm ván quyết định phải từ 1 đến 99";
                if (f.DecidingSetPoints.HasValue && f.SetsToWin == 1) return "Đánh 1 ván thì không có ván quyết định riêng";
                int maxTarget = Math.Max(f.PointsToWin!.Value, f.DecidingSetPoints ?? 0);
                if (f.PointCap.HasValue && (f.PointCap <= maxTarget || f.PointCap > 99)) return $"Điểm trần phải lớn hơn điểm thắng ván ({maxTarget}) và không quá 99";
                if (f.PointCap.HasValue && !f.WinByTwo) return "Điểm trần chỉ dùng khi phải thắng cách 2 điểm";
                return null;
            }

            if (f.RegularPeriods is not (>= 1 and <= 8)) return "Số hiệp chính phải từ 1 đến 8";
            if (f.ExtraTimePeriods is < 0 or > 8) return "Số hiệp phụ tối đa phải từ 0 đến 8";
            if (f.ExtraTimePeriods > 0 && f.ExtraTimeMinutes is not (>= 1 and <= 60)) return "Có hiệp phụ thì thời lượng mỗi hiệp phụ phải từ 1 đến 60 phút";
            if (f.ExtraTimePeriods == 0 && f.ExtraTimeMinutes.HasValue) return "Không có hiệp phụ thì bỏ trống thời lượng hiệp phụ";
            if (f.MaxPointsPerPeriod is not (>= 1 and <= 999)) return "Điểm / bàn tối đa mỗi hiệp phải từ 1 đến 999";
            if (f.WinPoints is < 1 or > 10) return "Điểm xếp hạng khi thắng phải từ 1 đến 10";
            if (f.DrawPoints < 0 || f.DrawPoints >= f.WinPoints) return "Điểm xếp hạng khi hòa phải từ 0 và nhỏ hơn điểm thắng";
            if (f.ExtraTimePeriods == 0 && !f.PenaltyShootout)
                return "Trận loại trực tiếp phải có bên thắng: cần hiệp phụ hoặc luân lưu";
            return null;
        }

        public static SportFormatSnapshot Snapshot(SportFormat f, string sportName, string rule, SportScoringRules.Profile legacy)
        {
            bool sets = IsSets(legacy);
            var s = new SportFormatSnapshot
            {
                Id = f.Id, Name = f.Name.Trim(), Description = f.Description, SportName = sportName, ScoringRule = rule,
                ScoringMode = SportScoringRules.ModeName(legacy), PeriodLabel = legacy.PeriodLabel, PlayersPerSide = f.PlayersPerSide,
                SetsToWin = sets ? f.SetsToWin : null, PointsToWin = sets ? f.PointsToWin : null, DecidingSetPoints = sets ? f.DecidingSetPoints : null,
                WinByTwo = sets && f.WinByTwo, PointCap = sets ? f.PointCap : null,
                RegularPeriods = sets ? null : f.RegularPeriods, ExtraTimePeriods = sets ? 0 : f.ExtraTimePeriods,
                ExtraTimeMinutes = sets ? null : f.ExtraTimeMinutes, PenaltyShootout = !sets && f.PenaltyShootout,
                AllowDrawInGroupStage = !sets && f.AllowDrawInGroupStage, MaxPointsPerPeriod = sets ? null : f.MaxPointsPerPeriod,
                WinPoints = sets ? 1 : f.WinPoints, DrawPoints = sets ? 0 : f.DrawPoints,
                PeriodMinutes = f.PeriodMinutes, BreakBetweenPeriodsMinutes = f.BreakBetweenPeriodsMinutes,
                MaxStoppageMinutes = sets ? 0 : f.MaxStoppageMinutes,
                MinPlayersPresent = f.MinPlayersPresent, CheckInOpenBeforeMinutes = f.CheckInOpenBeforeMinutes, NoShowWaitMinutes = f.NoShowWaitMinutes
            };
            // Thể thức không còn hợp luật môn (Admin đổi luật tính điểm của môn sau khi tạo thể thức) thì không tính được thời lượng / tóm tắt
            if (Validate(f, legacy) == null)
            {
                s.EstimatedMatchMinutes = EstimateMinutes(s);
                s.Summary = Describe(s);
            }
            return s;
        }

        public static string Serialize(SportFormatSnapshot s) => JsonSerializer.Serialize(s, Json);

        public static SportFormatSnapshot? Parse(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try { return JsonSerializer.Deserialize<SportFormatSnapshot>(json, Json); }
            catch (JsonException) { return null; }
        }

        /// <summary>Số ván / hiệp tối đa một trận</summary>
        public static int MaxPeriods(SportFormatSnapshot s) =>
            s.ScoringMode == "SETS" ? 2 * s.SetsToWin!.Value - 1 : s.RegularPeriods!.Value + s.ExtraTimePeriods;

        /// <summary>Thời lượng tối đa: môn ván = số ván tối đa x phút mỗi ván + nghỉ; môn hiệp = hiệp chính (kèm bù giờ) + nghỉ + hiệp phụ</summary>
        public static int? EstimateMinutes(SportFormatSnapshot s)
        {
            if (!s.PeriodMinutes.HasValue) return null;
            if (s.ScoringMode == "SETS")
            {
                int n = MaxPeriods(s);
                return n * s.PeriodMinutes.Value + (n - 1) * s.BreakBetweenPeriodsMinutes;
            }
            int r = s.RegularPeriods!.Value;
            int total = r * (s.PeriodMinutes.Value + s.MaxStoppageMinutes) + (r - 1) * s.BreakBetweenPeriodsMinutes;
            if (s.ExtraTimePeriods > 0) total += s.BreakBetweenPeriodsMinutes + s.ExtraTimePeriods * s.ExtraTimeMinutes!.Value;
            return total;
        }

        public static string Describe(SportFormatSnapshot s)
        {
            var label = s.PeriodLabel.ToLowerInvariant();
            if (s.ScoringMode == "SETS")
            {
                var best = s.SetsToWin == 1 ? $"Đánh 1 {label}" : $"Thắng {s.SetsToWin} trong {MaxPeriods(s)} {label}";
                var unit = s.ScoringRule == "TENNIS" ? "game" : "điểm";
                var win = s.WinByTwo ? $" (cách 2{(s.PointCap.HasValue ? $", tối đa {s.PointCap}" : "")})" : "";
                var deciding = s.DecidingSetPoints.HasValue ? $", {label} quyết định {s.DecidingSetPoints} {unit}" : "";
                return $"{best}, mỗi {label} {s.PointsToWin} {unit}{win}{deciding}";
            }
            var text = $"{s.RegularPeriods} {label}" + (s.PeriodMinutes.HasValue ? $" x {s.PeriodMinutes} phút" : "");
            if (s.MaxStoppageMinutes > 0) text += $", bù giờ tối đa {s.MaxStoppageMinutes} phút mỗi {label}";
            if (s.ExtraTimePeriods > 0) text += $"; hòa ở trận loại trực tiếp đá tối đa {s.ExtraTimePeriods} {label} phụ x {s.ExtraTimeMinutes} phút";
            if (s.PenaltyShootout) text += s.ExtraTimePeriods > 0 ? ", vẫn hòa thì đá luân lưu" : "; hòa ở trận loại trực tiếp thì đá luân lưu";
            text += s.AllowDrawInGroupStage ? $"; vòng bảng được hòa (thắng {s.WinPoints}, hòa {s.DrawPoints} điểm)" : $"; thắng {s.WinPoints} điểm xếp hạng";
            return text;
        }

        /// <summary>Số người tối thiểu của một đội phải điểm danh trận mới tính là có mặt (giải không có thể thức: 1)</summary>
        public static int MinPresent(string? formatJson) => Parse(formatJson)?.MinPlayersPresent ?? 1;

        /// <summary>Mở điểm danh trận trước giờ trận (phút): theo thể thức, không đặt thì theo cấu hình chung</summary>
        public static int CheckInOpenBeforeMinutes(string? formatJson) =>
            Parse(formatJson)?.CheckInOpenBeforeMinutes ?? TournamentRules.CheckInOpenBeforeMinutes;

        /// <summary>Chờ bao lâu sau giờ trận mới xử thua bên vắng: theo thể thức, không đặt thì theo cấu hình chung</summary>
        public static TimeSpan NoShowWait(string? formatJson) =>
            Parse(formatJson)?.NoShowWaitMinutes is int m ? TimeSpan.FromMinutes(m) : TournamentRules.MatchNoShowWait;

        /// <summary>Luật tính điểm của một giải: theo thể thức đã chụp, giải cũ không có thể thức thì theo luật mặc định của môn</summary>
        public static SportScoringRules.Profile ForTournament(string? formatJson, string? scoringRule, string? sportName)
        {
            var legacy = SportScoringRules.Resolve(scoringRule, sportName);
            var snapshot = Parse(formatJson);
            return snapshot == null ? legacy : ToProfile(snapshot, legacy);
        }

        /// <summary>Luật tính điểm của giải theo thể thức đã chụp (dựa trên luật mặc định của môn cho tên gọi / giới hạn còn lại)</summary>
        public static SportScoringRules.Profile ToProfile(SportFormatSnapshot s, SportScoringRules.Profile legacy)
        {
            if (s.ScoringMode == "SETS")
            {
                int sets = s.SetsToWin!.Value, target = s.PointsToWin!.Value;
                int decidingIndex = 2 * sets - 1;
                int cap = s.PointCap ?? 99;
                return new SportScoringRules.Profile
                {
                    Key = legacy.Key, SportLabel = legacy.SportLabel, Mode = SportScoringRules.ScoringMode.Sets, PeriodLabel = legacy.PeriodLabel,
                    MaxPeriods = decidingIndex, MaxPointsPerPeriod = cap, TargetPoints = target,
                    DecidingPeriodTargetPoints = sets > 1 ? s.DecidingSetPoints : null, SetsToWin = sets, WinByTwo = s.WinByTwo,
                    WinPoints = 1,
                    ValidatePeriod = (n, a, b) => Game(n, a, b, legacy.SportLabel, legacy.PeriodLabel,
                        n == decidingIndex && sets > 1 && s.DecidingSetPoints.HasValue ? s.DecidingSetPoints.Value : target, s.PointCap, s.WinByTwo)
                };
            }
            int max = s.MaxPointsPerPeriod!.Value;
            return new SportScoringRules.Profile
            {
                Key = legacy.Key, SportLabel = legacy.SportLabel, Mode = SportScoringRules.ScoringMode.TotalScore, PeriodLabel = legacy.PeriodLabel,
                MaxPeriods = MaxPeriods(s), MaxPointsPerPeriod = max, AllowsPenaltyShootout = s.PenaltyShootout,
                RegularPeriods = s.RegularPeriods, ExtraTimePeriods = s.ExtraTimePeriods,
                AllowDrawInGroupStage = s.AllowDrawInGroupStage, WinPoints = s.WinPoints, DrawPoints = s.DrawPoints,
                ValidatePeriod = (n, a, b) => a > max || b > max
                    ? $"{legacy.PeriodLabel} {n}: môn {legacy.SportLabel} điểm / bàn một {legacy.PeriodLabel.ToLowerInvariant()} không vượt quá {max} ({a} - {b})."
                    : null
            };
        }

        /// <summary>Một ván: bên thắng đạt target; thắng cách 2 thì sau target - 1 đều phải hơn đúng 2, chạm trần thì hơn 1 cũng được</summary>
        internal static string? Game(int n, int a, int b, string sport, string label, int target, int? cap, bool winByTwo)
        {
            var l = label.ToLowerInvariant();
            if (a == b) return $"{label} {n}: điểm hai bên không thể bằng nhau ({a} - {b}), mỗi {l} phải có bên thắng.";
            int hi = Math.Max(a, b), lo = Math.Min(a, b);
            if (hi < target) return $"{label} {n}: môn {sport} bên thắng phải đạt {target} ({a} - {b}).";
            if (!winByTwo)
                return hi == target ? null : $"{label} {n}: môn {sport} {l} kết thúc khi bên thắng đạt đúng {target} ({a} - {b}).";
            if (cap.HasValue && hi > cap) return $"{label} {n}: môn {sport} tối đa {cap} một {l} ({a} - {b}).";
            if (hi == target) return lo <= target - 2 ? null : $"{label} {n}: môn {sport} khi hòa {target - 1} - {target - 1} phải cách biệt 2 mới thắng ({a} - {b}).";
            if (cap.HasValue && hi == cap) return hi - lo <= 2 ? null : $"{label} {n}: môn {sport} chỉ kết thúc ở {cap} khi tỉ số sát nút ({a} - {b}).";
            return hi - lo == 2 ? null : $"{label} {n}: môn {sport} sau {target - 1} - {target - 1}, bên thắng phải hơn đúng 2 ({a} - {b}).";
        }

        /// <summary>
        /// Thể thức mẫu tạo sẵn cho môn (theo luật tính điểm). Môn dùng luật chung (GENERIC_SETS / GENERIC_TOTAL) có 1 thể thức khởi đầu
        /// để có thời lượng trận khi xếp lịch, Admin sửa lại cho đúng môn
        /// </summary>
        public static List<SportFormat> Defaults(Guid sportId, string rule)
        {
            SportFormat Racket(string name, int order, bool isDefault, int? players, int setsToWin, int points, int? cap, int minutes, int? deciding = null) => new()
            {
                Id = Guid.NewGuid(), SportCategoryId = sportId, Name = name, DisplayOrder = order, IsDefault = isDefault, PlayersPerSide = players,
                MinPlayersPresent = players, SetsToWin = setsToWin, PointsToWin = points, DecidingSetPoints = deciding, WinByTwo = true, PointCap = cap,
                PeriodMinutes = minutes, BreakBetweenPeriodsMinutes = 2
            };
            // Môn chung tính theo hiệp thắng: chỉ ghi bên nào thắng hiệp (1 - 0), không có mốc điểm
            SportFormat WonGames(string name) => new()
            {
                Id = Guid.NewGuid(), SportCategoryId = sportId, Name = name, DisplayOrder = 1, IsDefault = true, SetsToWin = 2, PointsToWin = 1, WinByTwo = false,
                PeriodMinutes = 20, BreakBetweenPeriodsMinutes = 2
            };
            SportFormat Field(string name, int order, bool isDefault, int? players, int? minPresent, int periods, int minutes, int breakMinutes, int stoppage,
                int extra, int? extraMinutes, bool penalty, bool draw, int maxPoints, int win, int drawPoints) => new()
            {
                Id = Guid.NewGuid(), SportCategoryId = sportId, Name = name, DisplayOrder = order, IsDefault = isDefault, PlayersPerSide = players,
                MinPlayersPresent = minPresent, RegularPeriods = periods, PeriodMinutes = minutes, BreakBetweenPeriodsMinutes = breakMinutes,
                MaxStoppageMinutes = stoppage, ExtraTimePeriods = extra, ExtraTimeMinutes = extraMinutes, PenaltyShootout = penalty,
                AllowDrawInGroupStage = draw, MaxPointsPerPeriod = maxPoints, WinPoints = win, DrawPoints = drawPoints
            };

            return rule switch
            {
                "BADMINTON" => new()
                {
                    Racket("Đơn - 3 ván 21 điểm", 1, true, 1, 2, 21, 30, 20),
                    Racket("Đôi - 3 ván 21 điểm", 2, false, 2, 2, 21, 30, 20),
                    Racket("1 ván 21 điểm", 3, false, null, 1, 21, 30, 20)
                },
                "PICKLEBALL" => new()
                {
                    Racket("Đôi - 3 ván 11 điểm", 1, true, 2, 2, 11, null, 15),
                    Racket("Đơn - 3 ván 11 điểm", 2, false, 1, 2, 11, null, 15),
                    Racket("1 ván 15 điểm", 3, false, null, 1, 15, null, 20)
                },
                "TENNIS" => new()
                {
                    Racket("Đơn - 3 set (tie-break 7-6)", 1, true, 1, 2, 6, 7, 45),
                    Racket("Đôi - 3 set (tie-break 7-6)", 2, false, 2, 2, 6, 7, 45),
                    Racket("Đơn - 5 set (tie-break 7-6)", 3, false, 1, 3, 6, 7, 45)
                },
                "FOOTBALL" => new()
                {
                    Field("Sân 5 - 2 hiệp x 20 phút", 1, false, 5, 4, 2, 20, 5, 2, 0, null, true, true, 30, 3, 1),
                    Field("Sân 7 - 2 hiệp x 25 phút", 2, true, 7, 5, 2, 25, 10, 3, 0, null, true, true, 30, 3, 1),
                    Field("Sân 11 - 2 hiệp x 45 phút, hiệp phụ 2 x 15 phút", 3, false, 11, 7, 2, 45, 15, 5, 2, 15, true, true, 30, 3, 1)
                },
                "BASKETBALL" => new()
                {
                    Field("5x5 - 4 hiệp x 10 phút, hiệp phụ 5 phút", 1, true, 5, 5, 4, 10, 2, 0, 4, 5, false, false, 100, 2, 0),
                    Field("3x3 - 1 hiệp 10 phút, hiệp phụ 3 phút", 2, false, 3, 3, 1, 10, 0, 0, 2, 3, false, false, 100, 2, 0)
                },
                "VOLLEYBALL" => new()
                {
                    Racket("6x6 - 5 set 25 điểm (set 5: 15 điểm)", 1, true, 6, 3, 25, null, 25, 15),
                    Racket("6x6 - 3 set 25 điểm (set 3: 15 điểm)", 2, false, 6, 2, 25, null, 25, 15),
                    Racket("Bãi biển 2x2 - 3 set 21 điểm (set 3: 15 điểm)", 3, false, 2, 2, 21, null, 20, 15)
                },
                "TABLE_TENNIS" => new()
                {
                    Racket("Đơn - 5 ván 11 điểm", 1, true, 1, 3, 11, null, 8),
                    Racket("Đôi - 5 ván 11 điểm", 2, false, 2, 3, 11, null, 8),
                    Racket("Đơn - 7 ván 11 điểm", 3, false, 1, 4, 11, null, 8)
                },
                SportScoringRules.GenericSets => new() { WonGames("Thắng 2 trong 3 hiệp (mỗi hiệp ghi 1 - 0)") },
                SportScoringRules.GenericTotal => new() { Field("2 hiệp x 20 phút, hiệp phụ 2 x 5 phút", 1, true, null, null, 2, 20, 5, 0, 2, 5, true, true, 999, 3, 1) },
                _ => new()
            };
        }
    }
}
