using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    public class PromotionPackageResponse
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = null!;
        public string? Description { get; set; }
        public string TargetType { get; set; } = null!;
        public int DurationDays { get; set; }
        public decimal Price { get; set; }
        public bool IsActive { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
    }

    public class PromotionResponse
    {
        public Guid Id { get; set; }
        public Guid PackageId { get; set; }
        public string PackageName { get; set; } = null!;
        public Guid OwnerId { get; set; }
        public string? OwnerName { get; set; }
        public string TargetType { get; set; } = null!;
        public Guid TargetId { get; set; }
        public string TargetName { get; set; } = null!;
        public decimal Price { get; set; }
        public DateTimeOffset StartAt { get; set; }
        public DateTimeOffset EndAt { get; set; }
        /// <summary>SCHEDULED (chờ tới lượt) | ACTIVE | EXPIRED | CANCELLED (kết thúc sớm do giải bị hủy / cơ sở bị khóa, đã hoàn phần chưa dùng)</summary>
        public string Status { get; set; } = null!;
        /// <summary>Số tiền đã hoàn khi lượt bị kết thúc sớm</summary>
        public decimal RefundedAmount { get; set; }
        /// <summary>Tình trạng mục tiêu: ACTIVE | LOCKED | DELETED (cơ sở) ; ACTIVE | LOCKED | CANCELLED | FINISHED (giải)</summary>
        public string TargetStatus { get; set; } = "ACTIVE";
    }

    /// <summary>Danh sách lượt đẩy tin + tổng hợp (không phụ thuộc trang, theo bộ lọc trừ status / activeOnly)</summary>
    public class PromotionPageResponse : PagedResponse<PromotionResponse>
    {
        public PromotionSummary Summary { get; set; } = new();
    }

    public class PromotionSummary
    {
        public int Active { get; set; }
        public int Scheduled { get; set; }
        public int Expired { get; set; }
        public int Cancelled { get; set; }
        /// <summary>Tổng tiền bán gói trừ tiền đã hoàn</summary>
        public decimal NetRevenue { get; set; }
        public decimal RefundedAmount { get; set; }
    }

    public class CommissionSettingResponse
    {
        public decimal BookingFeePercent { get; set; }
        public DateTimeOffset? UpdatedAt { get; set; }
    }

    /// <summary>Cơ sở đang hoạt động có doanh thu / tỷ lệ lấp đầy thấp trong kỳ</summary>
    public class LowRevenueFacilityItem
    {
        public Guid FacilityId { get; set; }
        public string FacilityName { get; set; } = null!;
        public string? Address { get; set; }
        public Guid OwnerId { get; set; }
        public string OwnerName { get; set; } = null!;
        public string? OwnerEmail { get; set; }
        public string? OwnerPhone { get; set; }
        /// <summary>Chủ sân thực nhận trong kỳ (đơn chơi xong + phí hủy giữ lại, đã trừ phí nền tảng)</summary>
        public decimal Revenue { get; set; }
        /// <summary>GMV trong kỳ (giá trị đơn trước giảm giá / hoa hồng)</summary>
        public decimal GrossRevenue { get; set; }
        /// <summary>Số đơn đã chơi xong được ghi nhận trong kỳ</summary>
        public int Bookings { get; set; }
        public int SellableSlots { get; set; }
        public int BookedSlots { get; set; }
        public double OccupancyRate { get; set; }
        /// <summary>Đang chạy gói đẩy tin</summary>
        public bool IsPromoted { get; set; }
        public DateTimeOffset? PromotionEndsAt { get; set; }
        /// <summary>Lần gần nhất Admin gửi gợi ý mua gói đẩy tin (null = chưa gửi)</summary>
        public DateTimeOffset? LastRecommendedAt { get; set; }
    }

    public class LowRevenueFacilitiesResponse
    {
        public int Days { get; set; }
        public DateTime From { get; set; }
        public DateTime To { get; set; }
        public List<LowRevenueFacilityItem> Items { get; set; } = new();
    }

    /// <summary>Gợi ý mua gói đẩy tin (chủ sân mở từ thông báo để vào màn mua gói đã chọn sẵn gói + cơ sở)</summary>
    public class PromotionRecommendationResponse
    {
        public Guid Id { get; set; }
        public Guid FacilityId { get; set; }
        public string FacilityName { get; set; } = null!;
        public PromotionPackageResponse Package { get; set; } = null!;
        public string? Message { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        /// <summary>Cơ sở đang chạy gói đẩy tin (đã mua sau khi nhận gợi ý / còn hạn)</summary>
        public bool IsPromoted { get; set; }
    }
}
