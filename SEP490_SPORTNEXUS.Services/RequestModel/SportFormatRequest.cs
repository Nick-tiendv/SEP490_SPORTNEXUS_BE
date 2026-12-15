namespace SEP490_SPORTNEXUS_BE.Services.RequestModel
{
    /// <summary>
    /// Admin thêm / sửa thể thức thi đấu của môn. Môn tính theo ván (cầu lông, tennis, pickleball...) dùng nhóm "ván";
    /// môn tính tổng điểm (bóng đá, bóng rổ) dùng nhóm "hiệp" - trường của nhóm còn lại bị bỏ qua
    /// </summary>
    public class SportFormatRequest
    {
        public string Name { get; set; } = null!;
        public string? Description { get; set; }
        /// <summary>true = thể thức chọn sẵn khi tạo giải (các thể thức khác của môn bỏ mặc định)</summary>
        public bool IsDefault { get; set; }
        public bool IsActive { get; set; } = true;
        public int DisplayOrder { get; set; }
        /// <summary>Số người thi đấu mỗi bên (đơn 1, đôi 2, sân 5 / 7 / 11, bóng rổ 3 / 5), null = không quy định</summary>
        public int? PlayersPerSide { get; set; }

        // ---- Môn tính theo ván
        /// <summary>Số ván cần thắng: 1 = đánh 1 ván, 2 = thắng 2 trong 3, 3 = thắng 3 trong 5</summary>
        public int? SetsToWin { get; set; }
        /// <summary>Điểm (tennis: số game) để thắng 1 ván</summary>
        public int? PointsToWin { get; set; }
        /// <summary>Điểm ván quyết định nếu khác các ván khác, null = như các ván khác</summary>
        public int? DecidingSetPoints { get; set; }
        public bool WinByTwo { get; set; } = true;
        /// <summary>Điểm trần khi phải thắng cách 2 (cầu lông 30, tennis 7 = tie-break), null = không trần</summary>
        public int? PointCap { get; set; }

        // ---- Môn tính tổng điểm (hiệp)
        public int? RegularPeriods { get; set; }
        /// <summary>Số hiệp phụ tối đa khi hòa ở trận loại trực tiếp, 0 = không đá hiệp phụ</summary>
        public int ExtraTimePeriods { get; set; }
        public int? ExtraTimeMinutes { get; set; }
        /// <summary>Vẫn hòa (sau hiệp phụ nếu có) thì đá luân lưu</summary>
        public bool PenaltyShootout { get; set; }
        public bool AllowDrawInGroupStage { get; set; }
        /// <summary>Điểm / bàn tối đa một hiệp (chặn nhập nhầm)</summary>
        public int? MaxPointsPerPeriod { get; set; }
        /// <summary>Điểm xếp hạng vòng bảng khi thắng / hòa</summary>
        public int WinPoints { get; set; } = 1;
        public int DrawPoints { get; set; }

        // ---- Thời gian (để hiển thị luật và ước tính thời lượng trận khi xếp lịch)
        /// <summary>Phút mỗi hiệp; môn tính theo ván là phút ước tính mỗi ván</summary>
        public int? PeriodMinutes { get; set; }
        public int BreakBetweenPeriodsMinutes { get; set; }
        /// <summary>Bù giờ tối đa mỗi hiệp (môn tính theo hiệp)</summary>
        public int MaxStoppageMinutes { get; set; }

        // ---- Điểm danh trận, null = theo cấu hình chung của hệ thống
        /// <summary>Số thành viên tối thiểu của đội phải điểm danh mới tính là có mặt</summary>
        public int? MinPlayersPresent { get; set; }
        public int? CheckInOpenBeforeMinutes { get; set; }
        public int? NoShowWaitMinutes { get; set; }
    }
}
