using System;
using System.ComponentModel.DataAnnotations;

namespace SEP490_SPORTNEXUS_BE.Services.RequestModel
{
    public class AdminFacilityFilterRequest
    {
        /// <summary>Tìm theo tên / địa chỉ cơ sở, tên / SĐT / email chủ sân</summary>
        public string? Keyword { get; set; }
        public Guid? OwnerId { get; set; }
        /// <summary>ACTIVE | INACTIVE (trạng thái hoạt động do chủ sân đặt)</summary>
        public string? Status { get; set; }
        /// <summary>PENDING | APPROVED | REJECTED</summary>
        public string? ApprovalStatus { get; set; }
        public bool? IsLocked { get; set; }
        /// <summary>true: chỉ cơ sở đang tạm ngưng (chủ sân không phản hồi khiếu nại 48 giờ); false: chỉ cơ sở không tạm ngưng</summary>
        public bool? IsSuspended { get; set; }
        /// <summary>true: chỉ cơ sở đã bị chủ sân xóa / đóng; false (mặc định): chỉ cơ sở chưa xóa</summary>
        public bool IsDeleted { get; set; } = false;
        /// <summary>newest (mặc định) | oldest | name | rating | bookings</summary>
        public string? SortBy { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 20;
    }

    public class RejectFacilityRequest
    {
        [Required(ErrorMessage = "Vui lòng nhập lý do từ chối.")]
        [MaxLength(500, ErrorMessage = "Lý do tối đa 500 ký tự.")]
        public string Reason { get; set; } = null!;
    }

    public class LockFacilityRequest
    {
        [Required(ErrorMessage = "Vui lòng nhập lý do khóa cơ sở.")]
        [MaxLength(500, ErrorMessage = "Lý do tối đa 500 ký tự.")]
        public string Reason { get; set; } = null!;

        /// <summary>true: hủy và hoàn tiền 100% mọi đơn đặt sắp tới của cơ sở</summary>
        public bool CancelUpcomingBookings { get; set; } = false;
    }

    public class SportCategoryRequest
    {
        [Required(ErrorMessage = "Vui lòng nhập tên môn thể thao.")]
        [MaxLength(100, ErrorMessage = "Tên môn tối đa 100 ký tự.")]
        public string Name { get; set; } = null!;

        [MaxLength(5000, ErrorMessage = "Luật chơi tối đa 5000 ký tự.")]
        public string? RulesDescription { get; set; }

        /// <summary>
        /// Luật tính điểm: BADMINTON | PICKLEBALL | TABLE_TENNIS | TENNIS | VOLLEYBALL | FOOTBALL | BASKETBALL | GENERIC_SETS | GENERIC_TOTAL,
        /// hoặc AUTO (= tự nhận theo tên môn). Thêm mới: bỏ trống = AUTO. Sửa: bỏ trống (null) = giữ nguyên.
        /// Tên môn hệ thống không nhận ra (vd "Hockey") thì bắt buộc chọn, không dùng AUTO được
        /// </summary>
        public string? ScoringRule { get; set; }

        /// <summary>
        /// Loại môn: TEAM (đồng đội, giải chỉ theo đội) | RACKET (đơn / đôi) | INDIVIDUAL (cá nhân hoặc đội) | AUTO (suy theo luật tính điểm).
        /// Thêm mới: bỏ trống = AUTO. Sửa: bỏ trống = giữ nguyên
        /// </summary>
        public string? SportType { get; set; }

        /// <summary>Thời lượng ca mặc định (15-480 phút). Thêm mới: bỏ trống = 120. Sửa: bỏ trống = giữ nguyên</summary>
        public int? DefaultSlotMinutes { get; set; }

        /// <summary>
        /// Số người tối thiểu / tối đa một đội (1-50). Tối đa cũng là số thành viên tối đa của đội (Team) và đội đăng ký giải (tính cả dự bị);
        /// môn vợt không dùng (đội luôn 2 người). Sửa: bỏ trống = giữ nguyên, 0 = bỏ giới hạn (về mặc định của loại môn)
        /// </summary>
        public int? MinTeamSize { get; set; }
        public int? MaxTeamSize { get; set; }
    }

    public class AmenityRequest
    {
        [Required(ErrorMessage = "Vui lòng nhập tên tiện ích.")]
        [MaxLength(100, ErrorMessage = "Tên tiện ích tối đa 100 ký tự.")]
        public string Name { get; set; } = null!;

        /// <summary>Mã icon để FE hiển thị (vd: wifi, parking, shower)</summary>
        [MaxLength(50, ErrorMessage = "Mã icon tối đa 50 ký tự.")]
        public string? IconCode { get; set; }
    }
}
