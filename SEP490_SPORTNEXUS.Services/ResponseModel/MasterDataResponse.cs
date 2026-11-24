using System;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    public class SportCategoryResponse
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = null!;
        public string? RulesDescription { get; set; }
        /// <summary>Luật tính điểm đang áp dụng (đã tự nhận theo tên nếu Admin chưa chọn)</summary>
        public string ScoringRule { get; set; } = "GENERIC_SETS";
        /// <summary>SETS (thắng theo số ván / set) | TOTAL_SCORE (thắng theo tổng điểm)</summary>
        public string ScoringMode { get; set; } = "SETS";
        public int DefaultSlotMinutes { get; set; } = 120;
        public int? MinTeamSize { get; set; }
        public int? MaxTeamSize { get; set; }
    }

    public class AmenityResponse
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = null!;
        public string? IconCode { get; set; }
    }

    /// <summary>Tỉnh / thành hoặc phường / xã (mã theo danh mục hành chính sau sắp xếp 01/07/2025)</summary>
    public class AreaOptionResponse
    {
        public string Code { get; set; } = null!;
        public string Name { get; set; } = null!;
    }
}
