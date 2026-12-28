using System;
using System.Collections.Generic;
using System.Linq;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>
    /// Luật tính điểm trận đấu theo môn.
    /// - Môn tính theo ván / set (cầu lông, pickleball, bóng bàn, tennis, bóng chuyền): mỗi ván phải có bên thắng,
    ///   bên thắng trận là bên thắng nhiều ván hơn.
    /// - Môn tính tổng điểm (bóng đá, futsal, bóng rổ): từng hiệp được hòa, bên thắng là bên có tổng điểm cao hơn;
    ///   bóng đá hòa thì phân thắng thua bằng loạt sút luân lưu, bóng rổ hòa thì đá thêm hiệp phụ
    /// </summary>
    public static class SportScoringRules
    {
        /// <summary>SetNumber dùng để lưu kết quả loạt sút luân lưu trong MatchScoreDetails</summary>
        public const int TiebreakSetNumber = 99;

        public const string GenericSets = "GENERIC_SETS";
        public const string GenericTotal = "GENERIC_TOTAL";

        public enum ScoringMode { Sets, TotalScore }

        public sealed class Profile
        {
            public string Key { get; init; } = "OTHER";
            public string SportLabel { get; init; } = "Môn này";
            public ScoringMode Mode { get; init; }
            /// <summary>Tên gọi một hiệp / ván / set trong thông báo</summary>
            public string PeriodLabel { get; init; } = "Hiệp";
            public int MaxPeriods { get; init; }
            /// <summary>Bóng đá: cho phép loạt sút luân lưu khi tổng tỉ số hòa</summary>
            public bool AllowsPenaltyShootout { get; init; }
            /// <summary>Kiểm tra điểm một hiệp: (số thứ tự hiệp, điểm bên 1, điểm bên 2) → lỗi hoặc null</summary>
            public Func<int, int, int, string?> ValidatePeriod { get; init; } = (_, _, _) => null;
            /// <summary>Điểm (game với tennis, bàn với bóng đá) tối đa của một bên trong một hiệp: FE đặt max cho ô nhập điểm</summary>
            public int MaxPointsPerPeriod { get; init; }
            /// <summary>Môn tính theo ván: điểm bên thắng phải đạt (null = không có mốc)</summary>
            public int? TargetPoints { get; init; }
            /// <summary>Mốc điểm của ván / set quyết định (bóng chuyền set 5 tới 15), null = như các ván khác</summary>
            public int? DecidingPeriodTargetPoints { get; init; }

            // ---- Theo thể thức của giải (null / mặc định = luật cũ của môn, không kiểm tra thêm)
            /// <summary>Môn ván: số ván cần thắng; trận dừng ngay khi 1 bên đạt số ván này</summary>
            public int? SetsToWin { get; init; }
            /// <summary>Môn ván: phải thắng cách 2 (null = suy theo luật cũ)</summary>
            public bool? WinByTwo { get; init; }
            /// <summary>Môn hiệp: số hiệp chính phải nhập đủ; hiệp phụ chỉ nhập khi hòa sau hiệp chính</summary>
            public int? RegularPeriods { get; init; }
            public int ExtraTimePeriods { get; init; }
            /// <summary>Vòng bảng được hòa</summary>
            public bool AllowDrawInGroupStage { get; init; }
            /// <summary>Điểm xếp hạng vòng bảng khi thắng / hòa</summary>
            public int WinPoints { get; init; } = 1;
            public int DrawPoints { get; init; }
        }

        public sealed class Result
        {
            public string? Error { get; init; }
            /// <summary>1 = đấu thủ 1 thắng, 2 = đấu thủ 2 thắng</summary>
            public int WinnerSide { get; init; }
            public int ScoreP1 { get; init; }
            public int ScoreP2 { get; init; }
            /// <summary>Tỉ số hiển thị, vd "2 - 1 (ván)", "3 - 3 (pen 5 - 4)"</summary>
            public string Summary { get; init; } = "";
        }

        /// <summary>Các luật tính điểm Admin chọn được cho một môn</summary>
        public static readonly IReadOnlyList<string> RuleKeys = new[]
            { "BADMINTON", "PICKLEBALL", "TABLE_TENNIS", "TENNIS", "VOLLEYBALL", "FOOTBALL", "BASKETBALL", "GENERIC_SETS", "GENERIC_TOTAL" };

        private static readonly Dictionary<string, string> SampleName = new()
        {
            ["BADMINTON"] = "cầu lông", ["PICKLEBALL"] = "pickleball", ["TABLE_TENNIS"] = "bóng bàn", ["TENNIS"] = "tennis",
            ["VOLLEYBALL"] = "bóng chuyền", ["FOOTBALL"] = "bóng đá", ["BASKETBALL"] = "bóng rổ"
        };

        /// <summary>Chuẩn hóa mã luật; null nếu không hợp lệ</summary>
        public static string? NormalizeRule(string? rule)
        {
            var r = rule?.Trim().ToUpperInvariant();
            return r != null && RuleKeys.Contains(r) ? r : null;
        }

        /// <summary>Luật đang áp dụng: luật Admin đã chọn, chưa chọn thì tự nhận theo tên môn</summary>
        public static string EffectiveRule(string? rule, string? sportName) => NormalizeRule(rule) ?? ResolveByName(sportName).Key;

        /// <summary>Hệ thống nhận ra cách tính điểm từ tên môn (cầu lông, bóng đá...); false = môn lạ, Admin phải tự chọn cách tính điểm</summary>
        public static bool IsRecognized(string? sportName) => ResolveByName(sportName).Key != GenericSets;

        public static Profile Resolve(string? rule, string? sportName)
        {
            var key = NormalizeRule(rule);
            if (key == null) return ResolveByName(sportName);
            if (key == "GENERIC_TOTAL")
                return new Profile
                {
                    Key = key, SportLabel = string.IsNullOrWhiteSpace(sportName) ? "Môn này" : sportName!, Mode = ScoringMode.TotalScore,
                    PeriodLabel = "Hiệp", MaxPeriods = 9, MaxPointsPerPeriod = 999, ValidatePeriod = (n, a, b) => Cap(n, a, b, "này", "Hiệp", 999, "điểm")
                };
            if (key == "GENERIC_SETS") return Generic(sportName);
            return ResolveByName(SampleName[key]);
        }

        public static string ModeName(Profile p) => p.Mode == ScoringMode.Sets ? "SETS" : "TOTAL_SCORE";

        /// <summary>Giới hạn nhập điểm của môn (cùng giá trị BE dùng để kiểm tra khi lưu tỉ số)</summary>
        public static ResponseModel.SportScoringLimits Limits(Profile p) => new()
        {
            ScoringRule = p.Key, ScoringMode = ModeName(p), PeriodLabel = p.PeriodLabel, MaxPeriods = p.MaxPeriods,
            MaxPointsPerPeriod = p.MaxPointsPerPeriod, TargetPoints = p.TargetPoints, DecidingPeriodTargetPoints = p.DecidingPeriodTargetPoints,
            WinByTwo = p.WinByTwo ?? (p.Mode == ScoringMode.Sets && p.Key != "TENNIS" && p.TargetPoints.HasValue),
            SetsToWin = p.SetsToWin, RegularPeriods = p.RegularPeriods, ExtraTimePeriods = p.ExtraTimePeriods,
            AllowDrawInGroupStage = p.AllowDrawInGroupStage,
            AllowsPenaltyShootout = p.AllowsPenaltyShootout, MaxPenaltyShootoutGoals = p.AllowsPenaltyShootout ? 30 : null
        };

        private static Profile ResolveByName(string? sportName)
        {
            var s = (sportName ?? "").ToLowerInvariant().Trim();
            bool Has(params string[] keys) => keys.Any(k => s.Contains(k));

            if (Has("cầu lông", "badminton"))
                return new Profile
                {
                    Key = "BADMINTON", SportLabel = "Cầu lông", Mode = ScoringMode.Sets, PeriodLabel = "Ván", MaxPeriods = 3, MaxPointsPerPeriod = 30, TargetPoints = 21,
                    ValidatePeriod = (n, a, b) => RallyGame(n, a, b, "Cầu lông", "Ván", target: 21, cap: 30)
                };
            if (Has("pickleball"))
                return new Profile
                {
                    Key = "PICKLEBALL", SportLabel = "Pickleball", Mode = ScoringMode.Sets, PeriodLabel = "Ván", MaxPeriods = 3, MaxPointsPerPeriod = 30, TargetPoints = 11,
                    ValidatePeriod = (n, a, b) => RallyGame(n, a, b, "Pickleball", "Ván", target: 11, cap: 30)
                };
            if (Has("bóng bàn", "table tennis", "ping pong"))
                return new Profile
                {
                    Key = "TABLE_TENNIS", SportLabel = "Bóng bàn", Mode = ScoringMode.Sets, PeriodLabel = "Ván", MaxPeriods = 7, MaxPointsPerPeriod = 30, TargetPoints = 11,
                    ValidatePeriod = (n, a, b) => RallyGame(n, a, b, "Bóng bàn", "Ván", target: 11, cap: 30)
                };
            if (Has("tennis", "quần vợt"))
                return new Profile
                {
                    Key = "TENNIS", SportLabel = "Tennis", Mode = ScoringMode.Sets, PeriodLabel = "Set", MaxPeriods = 5, MaxPointsPerPeriod = 7, TargetPoints = 6,
                    ValidatePeriod = TennisSet
                };
            if (Has("bóng chuyền", "volleyball"))
                return new Profile
                {
                    Key = "VOLLEYBALL", SportLabel = "Bóng chuyền", Mode = ScoringMode.Sets, PeriodLabel = "Set", MaxPeriods = 5, MaxPointsPerPeriod = 60, TargetPoints = 25, DecidingPeriodTargetPoints = 15,
                    // Set 1-4 tới 25 điểm, set 5 (quyết thắng) tới 15 điểm, cách biệt 2
                    ValidatePeriod = (n, a, b) => RallyGame(n, a, b, "Bóng chuyền", "Set", target: n == 5 ? 15 : 25, cap: 60)
                };
            if (Has("bóng đá", "football", "futsal", "soccer"))
                return new Profile
                {
                    Key = "FOOTBALL", SportLabel = "Bóng đá", Mode = ScoringMode.TotalScore, PeriodLabel = "Hiệp", MaxPeriods = 4, MaxPointsPerPeriod = 30,
                    AllowsPenaltyShootout = true, AllowDrawInGroupStage = true, WinPoints = 3, DrawPoints = 1,
                    ValidatePeriod = (n, a, b) => Cap(n, a, b, "Bóng đá", "Hiệp", 30, "số bàn thắng")
                };
            if (Has("bóng rổ", "basketball"))
                return new Profile
                {
                    Key = "BASKETBALL", SportLabel = "Bóng rổ", Mode = ScoringMode.TotalScore, PeriodLabel = "Hiệp", MaxPeriods = 8, MaxPointsPerPeriod = 100, WinPoints = 2,
                    ValidatePeriod = (n, a, b) => Cap(n, a, b, "Bóng rổ", "Hiệp", 100, "điểm")
                };
            return Generic(sportName);
        }

        private static Profile Generic(string? sportName)
        {
            return new Profile
            {
                Key = "GENERIC_SETS", SportLabel = string.IsNullOrWhiteSpace(sportName) ? "Môn này" : sportName!, Mode = ScoringMode.Sets, PeriodLabel = "Hiệp", MaxPeriods = 9, MaxPointsPerPeriod = 99,
                ValidatePeriod = (n, a, b) =>
                {
                    if (a == b) return $"Hiệp {n}: điểm hai bên không thể bằng nhau ({a} - {b}), mỗi hiệp phải có bên thắng.";
                    return Cap(n, a, b, "Môn này", "Hiệp", 99, "điểm");
                }
            };
        }

        /// <summary>
        /// Kiểm tra toàn bộ tỉ số trận và xác định bên thắng.
        /// groupDraw = true: trận vòng bảng hòa được (môn hiệp), tổng điểm hòa thì trả WinnerSide = 0
        /// </summary>
        public static Result Evaluate(Profile p, IReadOnlyList<(int P1, int P2)> periods, int? tiebreakP1, int? tiebreakP2, bool groupDraw = false)
        {
            if (periods.Count == 0) return Fail("Vui lòng nhập điểm số các hiệp đấu.");
            if (periods.Count > p.MaxPeriods)
                return Fail($"Môn {p.SportLabel} tối đa {p.MaxPeriods} {p.PeriodLabel.ToLowerInvariant()} mỗi trận (bạn nhập {periods.Count}).");
            for (int i = 0; i < periods.Count; i++)
            {
                var (a, b) = periods[i];
                if (a < 0 || b < 0) return Fail($"{p.PeriodLabel} {i + 1}: điểm số không được là số âm ({a} - {b}).");
                var err = p.ValidatePeriod(i + 1, a, b);
                if (err != null) return Fail(err);
            }
            bool hasTiebreak = tiebreakP1.HasValue || tiebreakP2.HasValue;

            if (p.Mode == ScoringMode.Sets)
            {
                if (hasTiebreak) return Fail($"Môn {p.SportLabel} không dùng loạt sút luân lưu; kết quả tính theo số {p.PeriodLabel.ToLowerInvariant()} thắng.");
                int w1 = periods.Count(x => x.P1 > x.P2), w2 = periods.Count(x => x.P2 > x.P1);
                if (p.SetsToWin is int need)
                {
                    var label = p.PeriodLabel.ToLowerInvariant();
                    int c1 = 0, c2 = 0;
                    for (int i = 0; i < periods.Count; i++)
                    {
                        if (c1 == need || c2 == need)
                            return Fail($"Trận đã kết thúc sau {label} {i} ({c1} - {c2}), không nhập thêm {label} {i + 1}.");
                        if (periods[i].P1 > periods[i].P2) c1++; else c2++;
                    }
                    if (c1 < need && c2 < need)
                        return Fail($"Thể thức thắng {need} {label}: chưa bên nào thắng đủ {need} {label} ({c1} - {c2}), vui lòng nhập đủ các {label}.");
                }
                if (w1 == w2)
                    return Fail($"Số {p.PeriodLabel.ToLowerInvariant()} thắng của hai bên đang bằng nhau ({w1} - {w2}). Đấu loại trực tiếp phải có bên thắng, vui lòng nhập thêm {p.PeriodLabel.ToLowerInvariant()} quyết định.");
                return new Result { WinnerSide = w1 > w2 ? 1 : 2, ScoreP1 = w1, ScoreP2 = w2, Summary = $"{w1} - {w2} ({p.PeriodLabel.ToLowerInvariant()})" };
            }

            int t1 = periods.Sum(x => x.P1), t2 = periods.Sum(x => x.P2);
            if (groupDraw && t1 == t2)
            {
                if (hasTiebreak) return Fail("Trận vòng bảng hòa không đá luân lưu.");
                if (p.RegularPeriods is int reg && periods.Count != reg)
                    return Fail($"Trận vòng bảng chỉ nhập {reg} {p.PeriodLabel.ToLowerInvariant()} chính, không đá {p.PeriodLabel.ToLowerInvariant()} phụ.");
                return new Result { WinnerSide = 0, ScoreP1 = t1, ScoreP2 = t2, Summary = $"{t1} - {t2} (hòa)" };
            }
            if (p.RegularPeriods is int regular)
            {
                var label = p.PeriodLabel.ToLowerInvariant();
                if (periods.Count < regular)
                    return Fail($"Vui lòng nhập đủ {regular} {label} chính (bạn nhập {periods.Count}).");
                int r1 = periods.Take(regular).Sum(x => x.P1), r2 = periods.Take(regular).Sum(x => x.P2);
                if (periods.Count > regular && r1 != r2)
                    return Fail($"Chỉ đá {label} phụ khi hòa sau {regular} {label} chính (đang {r1} - {r2}).");
                if (t1 == t2 && periods.Count == regular && p.ExtraTimePeriods > 0 && !hasTiebreak)
                    return Fail($"Hòa sau {regular} {label} chính ({t1} - {t2}). Vui lòng nhập kết quả {label} phụ (tối đa {p.ExtraTimePeriods} {label} phụ).");
                if (t1 == t2 && periods.Count == regular && p.ExtraTimePeriods > 0 && hasTiebreak)
                    return Fail($"Thể thức này đá {label} phụ trước khi đá luân lưu, vui lòng nhập kết quả {label} phụ.");
                if (t1 == t2 && periods.Count > regular && periods.Count < p.MaxPeriods && p.AllowsPenaltyShootout)
                    return Fail($"Vẫn hòa ({t1} - {t2}): vui lòng nhập đủ {p.ExtraTimePeriods} {label} phụ trước khi đá luân lưu.");
                if (t1 == t2 && !p.AllowsPenaltyShootout)
                    return Fail(periods.Count < p.MaxPeriods
                        ? $"Tổng điểm đang hòa ({t1} - {t2}). Vui lòng nhập thêm {label} phụ."
                        : $"Tổng điểm vẫn hòa ({t1} - {t2}) sau tối đa {p.ExtraTimePeriods} {label} phụ, vui lòng kiểm tra lại tỉ số.");
            }
            if (t1 != t2)
            {
                if (hasTiebreak) return Fail($"Tổng tỉ số không hòa ({t1} - {t2}) nên không cần loạt sút luân lưu.");
                return new Result { WinnerSide = t1 > t2 ? 1 : 2, ScoreP1 = t1, ScoreP2 = t2, Summary = $"{t1} - {t2}" };
            }
            if (!p.AllowsPenaltyShootout)
                return Fail($"Tổng điểm đang hòa ({t1} - {t2}). Môn {p.SportLabel} phải đấu thêm hiệp phụ, vui lòng nhập thêm hiệp phụ vào danh sách hiệp.");
            if (!tiebreakP1.HasValue || !tiebreakP2.HasValue)
                return Fail($"Tổng tỉ số đang hòa ({t1} - {t2}). Vui lòng nhập kết quả loạt sút luân lưu (tiebreakP1, tiebreakP2).");
            if (tiebreakP1 < 0 || tiebreakP2 < 0 || tiebreakP1 > 30 || tiebreakP2 > 30)
                return Fail($"Kết quả loạt sút luân lưu không hợp lệ ({tiebreakP1} - {tiebreakP2}).");
            if (tiebreakP1 == tiebreakP2)
                return Fail($"Loạt sút luân lưu phải có bên thắng ({tiebreakP1} - {tiebreakP2}).");
            return new Result
            {
                WinnerSide = tiebreakP1 > tiebreakP2 ? 1 : 2, ScoreP1 = t1, ScoreP2 = t2,
                Summary = $"{t1} - {t2} (luân lưu {tiebreakP1} - {tiebreakP2})"
            };
        }

        private static Result Fail(string msg) => new() { Error = msg };

        /// <summary>Môn tính điểm từng pha (rally): bên thắng đạt tối thiểu target và hơn 2 điểm; điểm trần cap thì thắng cách 1</summary>
        private static string? RallyGame(int n, int a, int b, string sport, string label, int target, int cap)
        {
            if (a == b) return $"{label} {n}: điểm hai bên không thể bằng nhau ({a} - {b}), mỗi {label.ToLowerInvariant()} phải có bên thắng.";
            int hi = Math.Max(a, b), lo = Math.Min(a, b);
            if (hi > cap) return $"{label} {n}: môn {sport} điểm tối đa một {label.ToLowerInvariant()} là {cap} ({a} - {b}).";
            if (hi < target) return $"{label} {n}: môn {sport} bên thắng phải đạt tối thiểu {target} điểm ({a} - {b}).";
            if (hi == target && hi - lo < 2) return $"{label} {n}: môn {sport} khi hòa {target - 1} - {target - 1} phải cách biệt 2 điểm mới thắng ({a} - {b}).";
            if (hi > target && hi < cap && hi - lo != 2) return $"{label} {n}: môn {sport} sau {target - 1} - {target - 1}, bên thắng phải hơn đúng 2 điểm ({a} - {b}).";
            if (hi == cap && hi - lo > 2) return $"{label} {n}: môn {sport} chỉ kết thúc ở {cap} điểm khi tỉ số sát nút ({cap} - {cap - 2} hoặc {cap} - {cap - 1}) ({a} - {b}).";
            return null;
        }

        /// <summary>Tennis: set thắng 6 game (đối thủ tối đa 4), hoặc 7-5, 7-6 (tie-break)</summary>
        private static string? TennisSet(int n, int a, int b)
        {
            if (a == b) return $"Set {n}: số game hai bên không thể bằng nhau ({a} - {b}).";
            int hi = Math.Max(a, b), lo = Math.Min(a, b);
            bool ok = (hi == 6 && lo <= 4) || (hi == 7 && (lo == 5 || lo == 6));
            return ok ? null : $"Set {n}: tỉ số game tennis không hợp lệ ({a} - {b}). Hợp lệ: 6-0 đến 6-4, 7-5 hoặc 7-6.";
        }

        private static string? Cap(int n, int a, int b, string sport, string label, int max, string unit)
            => a > max || b > max ? $"{label} {n}: môn {sport} {unit} một {label.ToLowerInvariant()} không vượt quá {max} ({a} - {b})." : null;
    }
}
