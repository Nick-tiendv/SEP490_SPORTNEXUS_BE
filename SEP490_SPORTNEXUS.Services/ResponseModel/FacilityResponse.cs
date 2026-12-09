using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    public class FacilityResponse
    {
        public Guid Id { get; set; }
        public Guid OwnerId { get; set; }
        public string Name { get; set; } = null!;
        public string? StreetAddress { get; set; }
        public string? ProvinceCode { get; set; }
        public string? WardCode { get; set; }
        public string? ProvinceName { get; set; }
        public string? WardName { get; set; }
        public double? Latitude { get; set; }
        public double? Longitude { get; set; }
        public string? Description { get; set; }
        /// <summary>Nội quy riêng của cơ sở</summary>
        public string? Rules { get; set; }
        public bool AutoGenerateSlots { get; set; }
        /// <summary>Cơ sở có ưu đãi gói định kỳ (RecurringDiscountPercent > 0)</summary>
        public bool IsBulkDiscountEnabled { get; set; }
        /// <summary>% giảm mỗi buổi cho gói định kỳ (0 = không giảm, ẩn nhãn ưu đãi)</summary>
        public int RecurringDiscountPercent { get; set; }
        public string? Phone { get; set; }
        /// <summary>Giờ mở / đóng cửa (giờ Việt Nam)</summary>
        public TimeSpan? OpenTime { get; set; }
        public TimeSpan? CloseTime { get; set; }
        public string Status { get; set; } = null!;
        /// <summary>PENDING | APPROVED | REJECTED (Admin duyệt)</summary>
        public string ApprovalStatus { get; set; } = null!;
        public string? RejectReason { get; set; }
        /// <summary>Admin đã khóa cơ sở</summary>
        public bool IsLocked { get; set; }
        public string? LockedReason { get; set; }
        /// <summary>Tự động tạm ngưng do khiếu nại quá 48 giờ chưa phản hồi: chặn đặt sân mới và rút tiền</summary>
        public bool IsSuspended { get; set; }
        /// <summary>Chủ sân đang bị Admin khóa: cơ sở ngừng nhận đặt sân mới (chỉ có ở chi tiết cơ sở)</summary>
        public bool IsOwnerLocked { get; set; }
        /// <summary>Chỉ có khi sửa cơ sở: true = đã đổi giờ mở / đóng cửa, ca đã sinh giữ nguyên (gợi ý "Áp dụng lại từ ngày" cho từng sân con)</summary>
        public bool? SlotConfigChanged { get; set; }
        public DateTimeOffset CreateAt { get; set; }
        public List<string> Images { get; set; } = new List<string>();
        /// <summary>Ảnh kèm Id (dùng để xóa / đặt ảnh đại diện); ảnh đại diện đứng đầu</summary>
        public List<FacilityImageResponse> ImageItems { get; set; } = new List<FacilityImageResponse>();
        public List<AmenityResponse> Amenities { get; set; } = new List<AmenityResponse>();
        public List<CourtResponse> Courts { get; set; } = new List<CourtResponse>();
        public double AverageRating { get; set; }
        public int ReviewCount { get; set; }
    }

    public class FacilityImageResponse
    {
        public Guid Id { get; set; }
        public string Url { get; set; } = null!;
        public bool IsThumbnail { get; set; }
    }

    public class FacilityBookingResponse
    {
        public Guid BookingId { get; set; }
        public Guid CourtId { get; set; }
        public string CourtName { get; set; } = null!;
        public string? SportName { get; set; }
        public DateTimeOffset StartTime { get; set; }
        public DateTimeOffset EndTime { get; set; }
        public decimal TotalAmount { get; set; }
        public string Status { get; set; } = null!;
        public bool IsWalkIn { get; set; }
        public string? CustomerNote { get; set; }
        public Guid HostId { get; set; }
        public string HostName { get; set; } = null!;
        public string? HostPhone { get; set; }
        public int ParticipantCount { get; set; }
        public List<FacilityBookingParticipantDto> Participants { get; set; } = new();
        public DateTimeOffset CreatedAt { get; set; }
    }

    public class FacilityBookingParticipantDto
    {
        public Guid UserId { get; set; }
        public string FullName { get; set; } = null!;
        public string? Phone { get; set; }
        public decimal AmountContributed { get; set; }
        public string PaymentStatus { get; set; } = null!;
        public bool IsCheckedIn { get; set; }
    }

    public class PagedResponse<T>
    {
        public int Page { get; set; }
        public int PageSize { get; set; }
        public int TotalItems { get; set; }
        public int TotalPages => PageSize == 0 ? 0 : (int)Math.Ceiling(TotalItems / (double)PageSize);
        public List<T> Items { get; set; } = new();
    }

    /// <summary>Tỉnh / thành có cơ sở đang hoạt động, kèm danh sách phường/xã</summary>
    public class FacilityLocationResponse
    {
        public string ProvinceCode { get; set; } = null!;
        public string ProvinceName { get; set; } = null!;
        public int FacilityCount { get; set; }
        public List<WardLocationDto> Wards { get; set; } = new();
    }

    public class WardLocationDto
    {
        public string WardCode { get; set; } = null!;
        public string WardName { get; set; } = null!;
    }

    public class FacilitySearchItemResponse
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = null!;

        public string? StreetAddress { get; set; }
        public string? ProvinceCode { get; set; }
        public string? WardCode { get; set; }
        public string? ProvinceName { get; set; }
        public string? WardName { get; set; }

        public double? Latitude { get; set; }
        public double? Longitude { get; set; }
        public string Status { get; set; } = null!;
        public string? ThumbnailUrl { get; set; }
        public bool IsPromoted { get; set; }
        /// <summary>Cơ sở có ưu đãi gói định kỳ (RecurringDiscountPercent > 0)</summary>
        public bool IsBulkDiscountEnabled { get; set; }
        /// <summary>% giảm gói định kỳ, hiển thị nhãn "-X%" (0 = ẩn nhãn)</summary>
        public int RecurringDiscountPercent { get; set; }
        public TimeSpan? OpenTime { get; set; }
        public TimeSpan? CloseTime { get; set; }
        public double? DistanceKm { get; set; }
        public decimal? MinPrice { get; set; }
        public decimal? MaxPrice { get; set; }
        public double AverageRating { get; set; }
        public int ReviewCount { get; set; }
        public int CourtCount { get; set; }
        public int? AvailableSlotCount { get; set; }
        public List<CourtResponse> Courts { get; set; } = new();
        public List<SportCategoryResponse> Sports { get; set; } = new();
        public List<AmenityResponse> Amenities { get; set; } = new();
    }

    public class FacilityReviewResponse
    {
        public Guid Id { get; set; }
        public Guid UserId { get; set; }
        public string UserFullName { get; set; } = null!;
        public string? UserAvatarUrl { get; set; }
        public int Rating { get; set; }
        public string? Comment { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public string? OwnerReply { get; set; }
        public DateTimeOffset? RepliedAt { get; set; }
        /// <summary>Sân con đã chơi (null với giải đấu và đánh giá cũ)</summary>
        public string? CourtName { get; set; }
        /// <summary>Tên giải khi đánh giá lượt thi đấu giải</summary>
        public string? TournamentName { get; set; }
        /// <summary>Giờ bắt đầu lượt chơi được đánh giá (ca sân / ngày khai mạc giải)</summary>
        public DateTimeOffset? PlayedAt { get; set; }
    }

    public class MyFacilityReviewResponse : FacilityReviewResponse
    {
        /// <summary>Lượt chơi được đánh giá: đúng 1 trong 3 có giá trị (cả 3 null = đánh giá cũ)</summary>
        public Guid? BookingId { get; set; }
        public Guid? LfgCardId { get; set; }
        public Guid? TournamentId { get; set; }
        public Guid? CourtId { get; set; }
        /// <summary>Lần sửa duy nhất; null = chưa sửa</summary>
        public DateTimeOffset? EditedAt { get; set; }
        /// <summary>Hạn được sửa (48 giờ từ lúc đánh giá); null = đã dùng lượt sửa</summary>
        public DateTimeOffset? EditableUntil => EditedAt == null ? CreatedAt + Implementations.FacilityReviewService.EditWindow : null;
        public Guid FacilityId { get; set; }
        public string FacilityName { get; set; } = null!;
        public string? FacilityAddress { get; set; }
        public string? FacilityThumbnailUrl { get; set; }
        /// <summary>Đánh giá đã bị Admin ẩn (chỉ người viết và Admin thấy)</summary>
        public bool IsHidden { get; set; }
        public string? HiddenReason { get; set; }
    }

    public class AdminFacilityReviewResponse : MyFacilityReviewResponse
    {
        public string? UserEmail { get; set; }
        public Guid FacilityOwnerId { get; set; }
        public string FacilityOwnerName { get; set; } = null!;
        public DateTimeOffset? HiddenAt { get; set; }
        public Guid? HiddenById { get; set; }
        public string? HiddenByName { get; set; }
    }

    public class AdminReviewStatisticsResponse
    {
        public int TotalReviews { get; set; }
        public int VisibleReviews { get; set; }
        public int HiddenReviews { get; set; }
        /// <summary>Điểm trung bình toàn hệ thống (chỉ tính review đang hiển thị)</summary>
        public double AverageRating { get; set; }
        public int NewReviewsLast30Days { get; set; }
        /// <summary>Tỷ lệ review đang hiển thị đã được chủ sân phản hồi (%)</summary>
        public double OwnerReplyRate { get; set; }
        public Dictionary<int, int> RatingDistribution { get; set; } = new();
        public List<FacilityReviewStatisticsItem> TopRatedFacilities { get; set; } = new();
        public List<FacilityReviewStatisticsItem> LowestRatedFacilities { get; set; } = new();
    }

    public class FacilityReviewEligibilityResponse
    {
        public bool CanReview { get; set; }
        public string? Reason { get; set; }
        /// <summary>Review hiện có của user tại sân này (nếu đã đánh giá) để FE chuyển sang chế độ sửa</summary>
        public Guid? ExistingReviewId { get; set; }
    }

    public class OwnerReviewStatisticsResponse
    {
        public int TotalReviews { get; set; }
        public double AverageRating { get; set; }
        public int RepliedCount { get; set; }
        public int UnrepliedCount { get; set; }
        /// <summary>Tỷ lệ đã phản hồi (%)</summary>
        public double ReplyRate { get; set; }
        public int NewReviewsLast30Days { get; set; }
        public Dictionary<int, int> RatingDistribution { get; set; } = new();
        public List<FacilityReviewStatisticsItem> Facilities { get; set; } = new();
    }

    public class FacilityReviewStatisticsItem
    {
        public Guid FacilityId { get; set; }
        public string FacilityName { get; set; } = null!;
        public int TotalReviews { get; set; }
        public double AverageRating { get; set; }
        public int UnrepliedCount { get; set; }
        public Dictionary<int, int> RatingDistribution { get; set; } = new();
    }

    public class FacilityReviewPageResponse : PagedResponse<FacilityReviewResponse>
    {
        public double AverageRating { get; set; }
        public int TotalReviews { get; set; }
        /// <summary>Số lượng đánh giá theo từng mức sao: key 1..5</summary>
        public Dictionary<int, int> RatingDistribution { get; set; } = new();
    }
}
