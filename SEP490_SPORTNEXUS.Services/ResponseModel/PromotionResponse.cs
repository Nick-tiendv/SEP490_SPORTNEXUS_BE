using System;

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
        /// <summary>SCHEDULED (chờ tới lượt) | ACTIVE | EXPIRED</summary>
        public string Status { get; set; } = null!;
    }

    public class CommissionSettingResponse
    {
        public decimal BookingFeePercent { get; set; }
        public DateTimeOffset? UpdatedAt { get; set; }
    }
}
