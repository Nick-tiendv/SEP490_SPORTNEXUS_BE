using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    public class AdminFacilityListItemResponse
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = null!;
        public string? StreetAddress { get; set; }
        public string? ProvinceCode { get; set; }
        public string? WardCode { get; set; }
        public string? ProvinceName { get; set; }
        public string? WardName { get; set; }
        public string? ThumbnailUrl { get; set; }
        public Guid OwnerId { get; set; }
        public string OwnerName { get; set; } = null!;
        public string? OwnerPhone { get; set; }
        public string Status { get; set; } = null!;
        public string ApprovalStatus { get; set; } = null!;
        public bool IsLocked { get; set; }
        public string? LockedReason { get; set; }
        public bool IsSuspended { get; set; }
        public bool IsDeleted { get; set; }
        public DateTimeOffset CreateAt { get; set; }
        public int CourtCount { get; set; }
        public double AverageRating { get; set; }
        public int ReviewCount { get; set; }
        public int TotalBookings { get; set; }
        /// <summary>Khiếu nại về cơ sở chưa xử lý xong</summary>
        public int OpenReportCount { get; set; }
    }

    public class AdminFacilityDetailResponse : FacilityResponse
    {
        public bool IsDeleted { get; set; }
        public DateTimeOffset? ModifiedAt { get; set; }

        public string OwnerName { get; set; } = null!;
        public string? OwnerEmail { get; set; }
        public string? OwnerPhone { get; set; }
        public string? OwnerAvatarUrl { get; set; }
        public bool OwnerIsActive { get; set; }

        public DateTimeOffset? ReviewedAt { get; set; }
        public Guid? ReviewedById { get; set; }
        public string? ReviewedByName { get; set; }

        public DateTimeOffset? LockedAt { get; set; }
        public Guid? LockedById { get; set; }
        public string? LockedByName { get; set; }

        public AdminFacilityStatsDto Stats { get; set; } = new();
    }

    /// <summary>Thống kê từng sân con của 1 cơ sở trong kỳ (cùng cách tính với dashboard chủ sân)</summary>
    public class AdminCourtStatisticsResponse
    {
        public Guid FacilityId { get; set; }
        public string FacilityName { get; set; } = null!;
        public DateTime From { get; set; }
        public DateTime To { get; set; }
        /// <summary>Tổng cả cơ sở trong kỳ: số đơn (kể cả đã hủy), đơn hủy, doanh thu</summary>
        public int TotalBookings { get; set; }
        public int CancelledBookings { get; set; }
        public decimal TotalRevenue { get; set; }
        public double OccupancyRate { get; set; }
        /// <summary>Từng sân con (chưa xóa), sắp theo doanh thu giảm dần</summary>
        public List<DashboardCourtItem> Courts { get; set; } = new();
    }

    public class AdminFacilityStatsDto
    {
        public int TotalBookings { get; set; }
        /// <summary>Đơn chưa hủy mà giờ chơi chưa kết thúc</summary>
        public int UpcomingBookings { get; set; }
        public int CancelledBookings { get; set; }
        /// <summary>Doanh thu từ đơn đã thanh toán / đã check-in</summary>
        public decimal Revenue { get; set; }
        public int TotalReports { get; set; }
        public int OpenReports { get; set; }
        public int TotalTournaments { get; set; }
    }

    public class AdminFacilityStatisticsResponse
    {
        public int TotalFacilities { get; set; }
        /// <summary>Đang hiện công khai (hoạt động, đã duyệt, không khóa)</summary>
        public int PublicFacilities { get; set; }
        public int InactiveFacilities { get; set; }
        public int PendingApproval { get; set; }
        public int Rejected { get; set; }
        public int Locked { get; set; }
        /// <summary>Đang tạm ngưng do chủ sân không phản hồi khiếu nại quá 48 giờ (chưa xóa)</summary>
        public int Suspended { get; set; }
        /// <summary>Đã bị chủ sân xóa / đóng</summary>
        public int Deleted { get; set; }
        /// <summary>Cơ sở mới tạo trong tháng hiện tại (giờ Việt Nam)</summary>
        public int NewThisMonth { get; set; }
        public int TotalCourts { get; set; }
        public int TotalOwners { get; set; }
        /// <summary>Phân bố theo khu vực (phần cuối của địa chỉ, thường là tỉnh / thành phố)</summary>
        public List<FacilityAreaStatItem> ByArea { get; set; } = new();
        public List<FacilityRankItem> TopByRevenue { get; set; } = new();
        public List<FacilityRankItem> TopRated { get; set; } = new();
        public List<FacilityRankItem> MostReported { get; set; } = new();
    }

    public class FacilityAreaStatItem
    {
        public string Area { get; set; } = null!;
        public int Count { get; set; }
    }

    public class FacilityRankItem
    {
        public Guid FacilityId { get; set; }
        public string FacilityName { get; set; } = null!;
        public string OwnerName { get; set; } = null!;
        public decimal Revenue { get; set; }
        public double AverageRating { get; set; }
        public int ReviewCount { get; set; }
        public int ReportCount { get; set; }
    }

    public class AdminSportCategoryResponse : SportCategoryResponse
    {
        public bool IsDeleted { get; set; }
        /// <summary>true = Admin chưa chọn luật, scoringRule là luật tự nhận theo tên môn (form hiện "Tự nhận theo tên")</summary>
        public bool ScoringRuleAuto { get; set; }
        /// <summary>true = Admin chưa chọn loại môn, sportType là loại tự suy theo luật tính điểm</summary>
        public bool SportTypeAuto { get; set; }
        /// <summary>Số sân con đang dùng môn này</summary>
        public int CourtCount { get; set; }
        public int TournamentCount { get; set; }
    }

    public class AdminAmenityResponse : AmenityResponse
    {
        public bool IsDeleted { get; set; }
        /// <summary>Số cơ sở đang gắn tiện ích này</summary>
        public int FacilityCount { get; set; }
    }
}
