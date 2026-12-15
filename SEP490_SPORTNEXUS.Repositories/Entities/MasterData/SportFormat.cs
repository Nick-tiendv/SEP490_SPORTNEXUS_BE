using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.MasterData
{
    /// <summary>
    /// Thể thức thi đấu mẫu của một môn, chỉ Admin tạo / sửa (vd "Sân 7 - 2 hiệp x 25 phút", "Cầu lông 3 ván 21 điểm").
    /// Ban tổ chức chỉ chọn 1 thể thức khi tạo giải; giải lưu bản chụp (Tournament.SportFormatJson) nên Admin sửa thể thức sau đó
    /// không làm đổi luật của giải đã tạo.
    /// Môn tính theo ván / set dùng nhóm trường "ván"; môn tính tổng điểm (bóng đá, bóng rổ) dùng nhóm trường "hiệp"
    /// </summary>
    public class SportFormat : Entity<Guid>
    {
        public Guid SportCategoryId { get; set; }
        [ForeignKey(nameof(SportCategoryId))]
        public SportCategory SportCategory { get; set; } = null!;

        [Required, MaxLength(100)]
        public string Name { get; set; } = null!;
        [MaxLength(1000)]
        public string? Description { get; set; }
        /// <summary>Thể thức chọn sẵn khi Ban tổ chức tạo giải (mỗi môn 1 thể thức mặc định)</summary>
        public bool IsDefault { get; set; }
        /// <summary>false = ẩn, không chọn được cho giải mới (giải cũ vẫn giữ bản chụp)</summary>
        public bool IsActive { get; set; } = true;
        public int DisplayOrder { get; set; }
        /// <summary>Số người thi đấu chính mỗi bên (đơn 1, đôi 2, sân 5 / 7 / 11, bóng rổ 3 / 5), null = không quy định</summary>
        public int? PlayersPerSide { get; set; }

        // ---- Môn tính theo ván / set (cầu lông, tennis, pickleball)
        /// <summary>Số ván cần thắng để thắng trận (1 = đánh 1 ván, 2 = thắng 2 trong 3, 3 = thắng 3 trong 5)</summary>
        public int? SetsToWin { get; set; }
        /// <summary>Điểm (tennis: số game) bên thắng ván phải đạt</summary>
        public int? PointsToWin { get; set; }
        /// <summary>Điểm của ván quyết định (vd 15), null = như các ván khác</summary>
        public int? DecidingSetPoints { get; set; }
        /// <summary>Phải thắng cách 2 điểm khi hòa sát mốc</summary>
        public bool WinByTwo { get; set; } = true;
        /// <summary>Điểm trần: chạm mốc này thì thắng cách 1 cũng được (cầu lông 30, tennis 7 = tie-break), null = không trần</summary>
        public int? PointCap { get; set; }

        // ---- Môn tính tổng điểm (bóng đá, bóng rổ)
        /// <summary>Số hiệp chính (bóng đá 2, bóng rổ 4)</summary>
        public int? RegularPeriods { get; set; }
        /// <summary>Số hiệp phụ tối đa khi hòa ở trận loại trực tiếp (0 = không đá hiệp phụ)</summary>
        public int ExtraTimePeriods { get; set; }
        public int? ExtraTimeMinutes { get; set; }
        /// <summary>Hòa sau hiệp phụ (hoặc không có hiệp phụ) thì đá luân lưu</summary>
        public bool PenaltyShootout { get; set; }
        /// <summary>Vòng bảng được hòa</summary>
        public bool AllowDrawInGroupStage { get; set; }
        /// <summary>Điểm / bàn tối đa của một bên trong một hiệp (chặn nhập nhầm)</summary>
        public int? MaxPointsPerPeriod { get; set; }
        /// <summary>Điểm xếp hạng vòng bảng</summary>
        public int WinPoints { get; set; } = 1;
        public int DrawPoints { get; set; }

        // ---- Thời gian (môn ván: PeriodMinutes là thời lượng ước tính mỗi ván)
        public int? PeriodMinutes { get; set; }
        /// <summary>Nghỉ giữa hai hiệp / ván</summary>
        public int BreakBetweenPeriodsMinutes { get; set; }
        /// <summary>Bù giờ tối đa mỗi hiệp (để hiển thị luật và ước tính thời lượng trận)</summary>
        public int MaxStoppageMinutes { get; set; }

        // ---- Điểm danh (null = dùng cấu hình chung của hệ thống)
        /// <summary>Số người tối thiểu của một bên phải điểm danh mới được tính là có mặt</summary>
        public int? MinPlayersPresent { get; set; }
        public int? CheckInOpenBeforeMinutes { get; set; }
        public int? NoShowWaitMinutes { get; set; }

        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
        public DateTimeOffset? UpdatedAt { get; set; }
    }
}
