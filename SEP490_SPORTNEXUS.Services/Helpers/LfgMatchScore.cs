using System;
using System.Collections.Generic;
using System.Linq;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>
    /// Điểm phù hợp giữa 1 kèo LFG và 1 người chơi (0 - 100), dựa trên khảo sát và hành vi, KHÔNG dùng Elo:
    /// trình độ 30, khung giờ rảnh 25, khoảng cách 20, nội dung hay chơi 10, Fair Play của chủ kèo 10, sân từng chơi 5.
    /// Người chơi không chơi môn của kèo: 0 (không gợi ý)
    /// </summary>
    public static class LfgMatchScore
    {
        private static readonly string[] Levels = { "BEGINNER", "INTERMEDIATE", "ADVANCED", "PROFESSIONAL" };
        private static readonly string[] DayNames = { "Chủ nhật", "thứ 2", "thứ 3", "thứ 4", "thứ 5", "thứ 6", "thứ 7" };
        public const int DefaultRadiusKm = 10;

        /// <param name="DistanceKm">Khoảng cách tới người chơi, tính trong PostGIS (ST_Distance trên geography); null = cơ sở hoặc người chơi chưa có vị trí</param>
        public record CardInfo(Guid SportCategoryId, string? SkillLevelTag, DateTimeOffset Start, DateTimeOffset End,
            int? SideSize, decimal HostFairPlay, Guid FacilityId, double? DistanceKm = null);

        public record PlayerInfo(Dictionary<Guid, (string Skill, string? Formats)> Sports, List<(int Day, TimeOnly Start, TimeOnly End)> FreeTimes,
            double? Latitude, double? Longitude, int? RadiusKm, HashSet<Guid> FacilitiesPlayed);

        public static (int Score, List<string> Reasons) Score(CardInfo card, PlayerInfo player)
        {
            var reasons = new List<string>();
            if (!player.Sports.TryGetValue(card.SportCategoryId, out var sport)) return (0, reasons);
            // Ngoài bán kính di chuyển trong khảo sát: không gợi ý
            int radius = player.RadiusKm ?? DefaultRadiusKm;
            if (card.DistanceKm.HasValue && card.DistanceKm.Value > radius) return (0, reasons);
            int score = 0;

            // Trình độ
            int mine = Array.IndexOf(Levels, sport.Skill);
            int wanted = Array.IndexOf(Levels, (card.SkillLevelTag ?? "").Trim().ToUpperInvariant());
            if (wanted < 0) { score += 15; reasons.Add("Kèo không giới hạn trình độ"); }
            else if (wanted == mine) { score += 30; reasons.Add($"Cùng trình độ {Levels[wanted]}"); }
            else if (mine >= 0 && Math.Abs(wanted - mine) == 1) { score += 15; reasons.Add("Trình độ gần với bạn"); }

            // Khung giờ rảnh (giờ Việt Nam)
            var start = VietnamTime.ToVietnam(card.Start);
            if (player.FreeTimes.Any(f => FitsFreeTime(card.Start, card.End, f.Day, f.Start, f.End)))
            { score += 25; reasons.Add($"Đúng khung giờ bạn rảnh ({DayNames[(int)start.DayOfWeek]} {start:HH:mm})"); }

            // Khoảng cách tới khu vực hay chơi
            if (card.DistanceKm.HasValue)
            {
                double km = card.DistanceKm.Value;
                score += (int)Math.Round(20 - 10 * km / radius); reasons.Add($"Cách bạn {km:0.#} km");
            }

            // Nội dung hay chơi (đơn / đôi / số người mỗi đội)
            if (card.SideSize.HasValue && !string.IsNullOrEmpty(sport.Formats))
            {
                var formats = sport.Formats.Split(',');
                bool hit = formats.Contains(card.SideSize.Value.ToString())
                    || (card.SideSize == 1 && formats.Contains("SINGLES")) || (card.SideSize == 2 && formats.Contains("DOUBLES"));
                if (hit) { score += 10; reasons.Add("Đúng nội dung bạn hay chơi"); }
            }

            // Uy tín chủ kèo
            score += (int)Math.Clamp(Math.Round(card.HostFairPlay / 10), 0, 10);
            if (card.HostFairPlay >= 90) reasons.Add("Chủ kèo có điểm Fair Play cao");

            // Hành vi: sân từng chơi
            if (player.FacilitiesPlayed.Contains(card.FacilityId)) { score += 5; reasons.Add("Sân bạn từng chơi"); }

            return (Math.Min(score, 100), reasons);
        }

        /// <summary>
        /// Ca (giờ UTC) nằm trọn trong khung rảnh (thứ + giờ Việt Nam). Ca kết thúc sang ngày hôm sau (vd 23:00 - 00:00) thì khung rảnh
        /// phải kéo tới cuối ngày (từ 23:59; Postgres lưu giờ tới micro giây nên 23:59:59.9999999 bị làm tròn)
        /// </summary>
        public static bool FitsFreeTime(DateTimeOffset startUtc, DateTimeOffset endUtc, int day, TimeOnly freeStart, TimeOnly freeEnd)
        {
            var s = VietnamTime.ToVietnam(startUtc); var e = VietnamTime.ToVietnam(endUtc);
            if ((int)s.DayOfWeek != day || freeStart > TimeOnly.FromTimeSpan(s.TimeOfDay)) return false;
            return e.Date > s.Date ? freeEnd >= new TimeOnly(23, 59) : TimeOnly.FromTimeSpan(e.TimeOfDay) <= freeEnd;
        }
    }
}
