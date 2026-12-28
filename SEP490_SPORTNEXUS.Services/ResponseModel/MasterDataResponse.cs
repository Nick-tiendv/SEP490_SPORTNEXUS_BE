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
        /// <summary>TEAM (đồng đội) | RACKET (đơn / đôi) | INDIVIDUAL (cá nhân hoặc đội): loại đang áp dụng</summary>
        public string SportType { get; set; } = "INDIVIDUAL";
        public int DefaultSlotMinutes { get; set; } = 120;
        public int? MinTeamSize { get; set; }
        public int? MaxTeamSize { get; set; }
        /// <summary>
        /// Số người mỗi đội hợp lệ của môn: môn vợt [1, 2] (đơn / đôi); môn đồng đội = có sẵn (bóng đá 5, 7, 11; bóng rổ 3, 5) cộng số người của
        /// các thể thức đang bật (Admin thêm thể thức sân 8 thì có 8); null = không giới hạn theo thể thức
        /// </summary>
        public System.Collections.Generic.IReadOnlyList<int>? AllowedTeamSizes { get; set; }
        /// <summary>Môn đồng đội: giải chỉ thi đấu theo đội, minTeamSize = số đá chính (1 trong AllowedTeamSizes), tối đa = maxTeamSize của môn, không đặt thì gấp đôi, không quá 15</summary>
        public bool IsTeamSport { get; set; }
        /// <summary>Số thành viên tối đa của 1 đội (Team) môn này, tính cả đội trưởng: môn vợt 2; môn khác = maxTeamSize của môn, không đặt thì bóng đá 15, bóng rổ 10, còn lại 20</summary>
        public int MaxTeamMembers { get; set; }
        /// <summary>Giới hạn nhập tỉ số của môn: FE đặt max / kiểm tra ô nhập điểm theo đây</summary>
        public SportScoringLimits Scoring { get; set; } = new();
        /// <summary>
        /// Thể thức thi đấu của riêng môn này (mặc định đứng đầu), rỗng = môn chưa có thể thức (giải dùng luật tính điểm mặc định).
        /// Danh sách công khai chỉ có thể thức đang dùng; danh sách Admin có cả thể thức ẩn / lỗi (isActive, configError)
        /// </summary>
        public System.Collections.Generic.List<SportFormatResponse> Formats { get; set; } = new();
    }

    public class SportScoringLimits
    {
        public string ScoringRule { get; set; } = "GENERIC_SETS";
        /// <summary>SETS | TOTAL_SCORE</summary>
        public string ScoringMode { get; set; } = "SETS";
        /// <summary>Tên một hiệp: Ván / Set / Hiệp</summary>
        public string PeriodLabel { get; set; } = "Hiệp";
        /// <summary>Số hiệp tối đa mỗi trận</summary>
        public int MaxPeriods { get; set; }
        /// <summary>Điểm tối đa của một bên trong một hiệp (ô nhập điểm max = số này)</summary>
        public int MaxPointsPerPeriod { get; set; }
        /// <summary>Môn tính theo ván: bên thắng ván phải đạt tối thiểu số điểm này (null = không có)</summary>
        public int? TargetPoints { get; set; }
        /// <summary>Mốc điểm của ván quyết định (vd bóng chuyền set 5 tới 15), null = như các ván khác</summary>
        public int? DecidingPeriodTargetPoints { get; set; }
        /// <summary>Phải thắng cách 2 điểm sau khi hòa sát mốc (tới khi chạm MaxPointsPerPeriod)</summary>
        public bool WinByTwo { get; set; }
        /// <summary>Bóng đá: hòa thì nhập loạt sút luân lưu</summary>
        public bool AllowsPenaltyShootout { get; set; }
        public int? MaxPenaltyShootoutGoals { get; set; }
        /// <summary>Theo thể thức của giải (null = luật cũ): môn ván - số ván cần thắng</summary>
        public int? SetsToWin { get; set; }
        /// <summary>Theo thể thức của giải: môn hiệp - số hiệp chính phải nhập đủ; hiệp phụ (tối đa ExtraTimePeriods) chỉ nhập khi hòa</summary>
        public int? RegularPeriods { get; set; }
        public int ExtraTimePeriods { get; set; }
        /// <summary>Vòng bảng được hòa (không cần luân lưu)</summary>
        public bool AllowDrawInGroupStage { get; set; }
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
