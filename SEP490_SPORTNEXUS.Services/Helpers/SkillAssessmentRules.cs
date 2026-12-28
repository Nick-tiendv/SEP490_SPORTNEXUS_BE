using System;
using System.Collections.Generic;
using System.Linq;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>
    /// Khảo sát toàn diện quy ra Elo khởi đầu. 9 câu chung (kinh nghiệm, tần suất, thời lượng, môi trường chơi, học bài bản,
    /// cấp giải cao nhất, thành tích, số giải 12 tháng, tự đánh giá) + 5 kỹ thuật riêng của môn (tự chấm 1 - 5).
    /// Tổng 100 điểm, quy đều ra khoảng Elo khởi đầu (mặc định 1000 - 1600, Admin chỉnh được). Câu trả lời mâu thuẫn bị trừ điểm và gắn cờ.
    /// Elo khởi đầu tối đa 1400 (mặc định) nếu chưa có bằng chứng thành tích được Admin duyệt
    /// </summary>
    public static class SkillAssessmentRules
    {
        public static int RetakeDays => RuntimeSettings.Int(SettingKeys.SkillRetakeDays);
        public const int MaxEvidence = 5;

        public sealed record Option(string Value, string Label, int Points);
        public sealed record Question(string Code, string Text, IReadOnlyList<Option> Options);

        public static readonly IReadOnlyList<Question> Common = new List<Question>
        {
            new("YEARS", "Bạn đã chơi môn này bao lâu?", new List<Option>
            {
                new("UNDER_6M", "Dưới 6 tháng", 0), new("6M_1Y", "6 tháng - 1 năm", 3), new("1_3Y", "1 - 3 năm", 7),
                new("3_5Y", "3 - 5 năm", 11), new("OVER_5Y", "Trên 5 năm", 15)
            }),
            new("FREQUENCY", "Hiện tại mỗi tuần bạn chơi mấy buổi?", new List<Option>
            {
                new("RARELY", "Dưới 1 buổi", 0), new("ONE", "1 buổi", 3), new("TWO_THREE", "2 - 3 buổi", 6), new("FOUR_PLUS", "Từ 4 buổi", 8)
            }),
            new("SESSION", "Mỗi buổi bạn thường chơi bao lâu?", new List<Option>
            {
                new("UNDER_1H", "Dưới 1 giờ", 0), new("1_2H", "1 - 2 giờ", 2), new("OVER_2H", "Trên 2 giờ", 3)
            }),
            new("CONTEXT", "Bạn thường chơi trong môi trường nào?", new List<Option>
            {
                new("FRIENDS", "Chơi vui với bạn bè", 0), new("CLUB", "Câu lạc bộ / nhóm chơi thường xuyên", 3), new("TEAM_TRAINING", "Đội tuyển / tập luyện có giáo án", 5)
            }),
            new("COACHING", "Bạn đã từng học bài bản với huấn luyện viên chưa?", new List<Option>
            {
                new("NONE", "Chưa từng", 0), new("SHORT", "Có, dưới 6 tháng", 2), new("LONG", "Có, từ 6 tháng trở lên", 4)
            }),
            new("TOURNAMENT_LEVEL", "Cấp giải cao nhất bạn đã thi đấu?", new List<Option>
            {
                new("NONE", "Chưa từng đánh giải", 0), new("LOCAL", "Giải phong trào / ao làng", 5), new("DISTRICT", "Cấp quận / huyện, giải mở rộng", 10),
                new("PROVINCE", "Cấp tỉnh / thành phố", 15), new("NATIONAL", "Cấp quốc gia trở lên", 20)
            }),
            new("BEST_RESULT", "Thành tích tốt nhất của bạn ở cấp giải đó?", new List<Option>
            {
                new("NONE", "Chưa đánh giải", 0), new("PARTICIPATED", "Tham gia", 1), new("TOP8", "Vào tứ kết / top 8", 2),
                new("TOP4", "Vào bán kết / top 4", 3), new("RUNNER_UP", "Á quân", 4), new("CHAMPION", "Vô địch", 5)
            }),
            new("RECENT_TOURNAMENTS", "12 tháng qua bạn đánh bao nhiêu giải?", new List<Option>
            {
                new("ZERO", "Không giải nào", 0), new("ONE_TWO", "1 - 2 giải", 2), new("THREE_FIVE", "3 - 5 giải", 3), new("SIX_PLUS", "Từ 6 giải", 5)
            }),
            new("SELF_LEVEL", "Bạn tự đánh giá trình độ của mình?", new List<Option>
            {
                new("BEGINNER", "Mới chơi", 0), new("INTERMEDIATE", "Trung bình", 3), new("ADVANCED", "Khá", 6), new("PROFESSIONAL", "Giỏi / bán chuyên trở lên", 10)
            })
        };

        public const int TechniquePoints = 25;

        private static readonly Dictionary<string, string[]> Techniques = new()
        {
            ["BADMINTON"] = new[] { "Giao cầu", "Đập cầu (smash)", "Bỏ nhỏ / đánh lưới", "Di chuyển bộ chân", "Phối hợp đánh đôi" },
            ["TENNIS"] = new[] { "Giao bóng", "Thuận tay (forehand)", "Trái tay (backhand)", "Vô-lê lên lưới", "Di chuyển và chọn vị trí" },
            ["PICKLEBALL"] = new[] { "Giao bóng và trả giao", "Dink (bỏ nhỏ khu bếp)", "Third shot drop", "Vô-lê", "Phối hợp đánh đôi" },
            ["TABLE_TENNIS"] = new[] { "Giao bóng xoáy", "Giật bóng (topspin)", "Chặn / gò bóng", "Đỡ giao bóng", "Di chuyển" },
            ["VOLLEYBALL"] = new[] { "Phát bóng", "Đệm bóng", "Chuyền bóng", "Đập bóng", "Chắn bóng" },
            ["FOOTBALL"] = new[] { "Kiểm soát bóng", "Chuyền bóng", "Dứt điểm", "Phòng ngự / tranh chấp", "Thể lực và chọn vị trí" },
            ["BASKETBALL"] = new[] { "Dẫn bóng", "Ném rổ", "Chuyền bóng", "Phòng ngự", "Tranh bóng bật bảng" },
        };
        private static readonly string[] GenericTechniques = { "Kỹ thuật cơ bản", "Kỹ thuật nâng cao", "Chiến thuật", "Thể lực", "Thi đấu đồng đội" };

        /// <summary>5 kỹ thuật của môn (mã TECH_1 .. TECH_5)</summary>
        public static IReadOnlyList<(string Code, string Text)> TechniquesOf(string ruleKey)
        {
            var list = Techniques.TryGetValue(ruleKey, out var t) ? t : GenericTechniques;
            return list.Select((name, i) => ($"TECH_{i + 1}", name)).ToList();
        }

        public sealed class Result
        {
            public int Score { get; set; }
            public int ComputedRating { get; set; }
            public List<string> Flags { get; } = new();
        }

        /// <summary>1 câu của bộ câu hỏi đang dùng (đọc từ DB hoặc bộ mặc định)</summary>
        public sealed record FormQuestion(string Code, string Text, string Type, int MaxPoints, IReadOnlyList<Option> Options)
        {
            public bool IsScale => Type == ScaleType;
            /// <summary>Điểm tối đa của câu: SINGLE_CHOICE = đáp án điểm cao nhất; SCALE_1_5 = MaxPoints</summary>
            public int Max => IsScale ? MaxPoints : Options.Count == 0 ? 0 : Options.Max(o => o.Points);
        }

        public const string SingleChoiceType = "SINGLE_CHOICE";
        public const string ScaleType = "SCALE_1_5";
        /// <summary>Điểm tối đa mỗi câu tự chấm kỹ thuật trong bộ mặc định (5 câu x 5 = 25)</summary>
        public const int DefaultTechniqueMaxPoints = TechniquePoints / 5;
        /// <summary>Phạm vi bộ kỹ thuật dùng cho môn chưa có bộ riêng</summary>
        public const string GenericRule = "GENERIC";

        /// <summary>Luật môn có bộ kỹ thuật riêng trong bộ mặc định</summary>
        public static IReadOnlyCollection<string> TechniqueRules => Techniques.Keys;
        public static IReadOnlyList<string> GenericTechniqueNames => GenericTechniques;

        /// <summary>Bộ câu hỏi mặc định (9 câu chung + 5 kỹ thuật của môn), dùng làm dữ liệu khởi tạo và khi DB chưa có câu hỏi</summary>
        public static List<FormQuestion> DefaultForm(string ruleKey) =>
            Common.Select(q => new FormQuestion(q.Code, q.Text, SingleChoiceType, 0, q.Options))
                .Concat(TechniquesOf(ruleKey).Select(t => new FormQuestion(t.Code, t.Text, ScaleType, DefaultTechniqueMaxPoints, Array.Empty<Option>())))
                .ToList();

        public static string? Validate(IDictionary<string, string>? answers, IDictionary<string, int>? techniques, string ruleKey) =>
            Validate(answers, techniques, DefaultForm(ruleKey));

        public static Result Score(IDictionary<string, string> answers, IDictionary<string, int> techniques, string ruleKey) =>
            Score(answers, techniques, DefaultForm(ruleKey));

        /// <summary>Kiểm tra câu trả lời theo bộ câu hỏi; trả về thông báo lỗi hoặc null</summary>
        public static string? Validate(IDictionary<string, string>? answers, IDictionary<string, int>? techniques, IReadOnlyList<FormQuestion> form)
        {
            if (answers == null || techniques == null) return "Vui lòng trả lời đầy đủ khảo sát.";
            if (form.Count == 0 || form.Sum(q => q.Max) <= 0) return "Khảo sát của môn này chưa có câu hỏi, vui lòng thử lại sau.";
            foreach (var q in form)
            {
                if (q.IsScale)
                {
                    if (!techniques.TryGetValue(q.Code, out var s) || s < 1 || s > 5)
                        return $"Vui lòng tự chấm kỹ thuật \"{q.Text}\" ({q.Code}) từ 1 đến 5.";
                }
                else if (!answers.TryGetValue(q.Code, out var v) || q.Options.All(o => o.Value != v?.Trim().ToUpperInvariant()))
                    return $"Câu \"{q.Text}\" chỉ nhận: {string.Join(", ", q.Options.Select(o => o.Value))}.";
            }
            // Ràng buộc giữa các câu (chỉ khi bộ câu hỏi còn các câu này)
            string? Get(string c) => form.Any(q => q.Code == c && !q.IsScale) ? answers[c].Trim().ToUpperInvariant() : null;
            if (Get("TOURNAMENT_LEVEL") == "NONE" && ((Get("BEST_RESULT") ?? "NONE") != "NONE" || (Get("RECENT_TOURNAMENTS") ?? "ZERO") != "ZERO"))
                return "Bạn chọn chưa từng đánh giải nên thành tích và số giải 12 tháng qua phải là \"chưa đánh giải\" / \"không giải nào\".";
            if (Get("TOURNAMENT_LEVEL") is string level && level != "NONE" && Get("BEST_RESULT") == "NONE")
                return "Bạn đã đánh giải, vui lòng chọn thành tích tốt nhất (ít nhất là \"Tham gia\").";
            return null;
        }

        /// <summary>
        /// Chấm điểm (gọi sau Validate): tổng điểm các câu quy về thang 0 - 100. Câu trả lời mâu thuẫn bị giảm điểm phần liên quan
        /// và ghi cờ (chỉ áp dụng khi bộ câu hỏi còn các câu / đáp án tương ứng)
        /// </summary>
        public static Result Score(IDictionary<string, string> answers, IDictionary<string, int> techniques, IReadOnlyList<FormQuestion> form)
        {
            var choice = form.Where(q => !q.IsScale).ToDictionary(q => q.Code);
            string? Get(string c) => choice.ContainsKey(c) ? answers[c].Trim().ToUpperInvariant() : null;
            var points = choice.Values.ToDictionary(q => q.Code, q => (double)q.Options.First(o => o.Value == Get(q.Code)).Points);

            var result = new Result();
            var scales = form.Where(q => q.IsScale).ToList();
            var scores = scales.Select(q => techniques[q.Code]).ToList();
            double average = scores.Count == 0 ? 0 : scores.Average();
            double techniquePoints = scales.Sum(q => (techniques[q.Code] - 1) / 4.0 * q.MaxPoints);

            static double Percent(string key) => (double)RuntimeSettings.Get(key) / 100;
            void CapPoints(string code, string key) => points[code] = Math.Min(points[code], (double)RuntimeSettings.Get(key));

            bool newPlayer = Get("YEARS") is "UNDER_6M" or "6M_1Y";
            if (scores.Count > 0 && average >= 4 && newPlayer)
            {
                techniquePoints *= Percent(SettingKeys.SkillOverclaimTechniquePercent);
                result.Flags.Add("Tự chấm kỹ thuật cao nhưng mới chơi dưới 1 năm");
            }
            else if (scores.Count > 0 && average >= 4 && Get("FREQUENCY") == "RARELY")
            {
                techniquePoints *= Percent(SettingKeys.SkillOverclaimTechniquePercent);
                result.Flags.Add("Tự chấm kỹ thuật cao nhưng chơi dưới 1 buổi / tuần");
            }
            if (scores.Count > 0 && scores.All(s => s == 5))
            {
                techniquePoints *= Percent(SettingKeys.SkillPerfectTechniquePercent);
                result.Flags.Add("Tự chấm tối đa mọi kỹ thuật");
            }
            if (Get("SELF_LEVEL") is "ADVANCED" or "PROFESSIONAL" && Get("TOURNAMENT_LEVEL") == "NONE")
            {
                CapPoints("SELF_LEVEL", SettingKeys.SkillOverclaimLevelMaxPoints);
                result.Flags.Add("Tự nhận trình độ khá / giỏi nhưng chưa từng đánh giải");
            }
            if (Get("SELF_LEVEL") == "PROFESSIONAL" && newPlayer)
            {
                CapPoints("SELF_LEVEL", SettingKeys.SkillOverclaimLevelMaxPoints);
                result.Flags.Add("Tự nhận trình độ giỏi nhưng mới chơi dưới 1 năm");
            }
            if (Get("BEST_RESULT") is "RUNNER_UP" or "CHAMPION" && Get("TOURNAMENT_LEVEL") is "PROVINCE" or "NATIONAL" && newPlayer)
            {
                CapPoints("BEST_RESULT", SettingKeys.SkillOverclaimResultMaxPoints);
                result.Flags.Add("Khai thành tích cấp tỉnh trở lên nhưng mới chơi dưới 1 năm");
            }

            double total = points.Values.Sum() + techniquePoints;
            double max = form.Sum(q => q.Max);
            result.Score = (int)Math.Round(Math.Clamp(max <= 0 ? 0 : total * (100.0 / max), 0, 100));
            result.ComputedRating = EloRules.MinRating + result.Score * (EloRules.MaxStartingRating - EloRules.MinRating) / 100;
            return result;
        }
    }
}
