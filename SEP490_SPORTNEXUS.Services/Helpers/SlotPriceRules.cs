using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>Bảng giá theo khung giờ / thứ (giờ vàng, cuối tuần) lưu trên sân con (Court.PriceRulesJson, jsonb)</summary>
    public static class SlotPriceRules
    {
        private const decimal MaxPrice = 100_000_000m;
        public const int MaxRules = 20;

        public static List<SlotPriceRule> Parse(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return new List<SlotPriceRule>();
            try { return JsonSerializer.Deserialize<List<SlotPriceRule>>(json) ?? new List<SlotPriceRule>(); }
            catch (JsonException) { return new List<SlotPriceRule>(); }
        }

        /// <summary>Danh sách rỗng lưu thành null</summary>
        public static string? Serialize(List<SlotPriceRule>? rules) =>
            rules == null || rules.Count == 0 ? null : JsonSerializer.Serialize(rules);

        public static string? Validate(List<SlotPriceRule>? rules)
        {
            if (rules == null) return null;
            if (rules.Count > MaxRules) return $"Bảng giá tối đa {MaxRules} khung giờ";
            foreach (var rule in rules)
            {
                if (rule == null) return "Khung giờ của bảng giá không hợp lệ";
                if (rule.StartTime < TimeSpan.Zero || rule.EndTime > TimeSpan.FromHours(24) || rule.StartTime >= rule.EndTime)
                    return "Khung giờ của bảng giá không hợp lệ (StartTime phải trước EndTime, trong khoảng 00:00 - 24:00)";
                if (rule.Price <= 0 || rule.Price > MaxPrice)
                    return $"Giá trong bảng giá phải lớn hơn 0 và không vượt quá {MaxPrice:N0} Điểm";
                if (rule.DaysOfWeek != null && rule.DaysOfWeek.Any(d => !Enum.IsDefined(d)))
                    return "Thứ trong bảng giá chỉ nhận 0 (Chủ nhật) đến 6 (Thứ 7)";
            }
            return null;
        }

        /// <summary>Giá của ca bắt đầu lúc <paramref name="time"/> ngày thứ <paramref name="day"/>: quy tắc khớp đầu tiên, không khớp thì giá gốc</summary>
        public static decimal PriceFor(List<SlotPriceRule> rules, DayOfWeek day, TimeSpan time, decimal basePrice) =>
            rules.FirstOrDefault(r => time >= r.StartTime && time < r.EndTime
                && (r.DaysOfWeek == null || r.DaysOfWeek.Count == 0 || r.DaysOfWeek.Contains(day)))?.Price ?? basePrice;
    }
}
