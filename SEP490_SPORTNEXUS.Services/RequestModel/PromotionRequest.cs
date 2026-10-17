using System;

namespace SEP490_SPORTNEXUS_BE.Services.RequestModel
{
    public class PromotionPackageRequest
    {
        public string Name { get; set; } = null!;
        public string? Description { get; set; }
        /// <summary>FACILITY (đẩy cơ sở lên đầu tìm kiếm) | TOURNAMENT (đẩy giải lên đầu danh sách giải)</summary>
        public string TargetType { get; set; } = null!;
        public int DurationDays { get; set; }
        public decimal Price { get; set; }
        public bool? IsActive { get; set; }
    }

    public class PurchasePromotionRequest
    {
        public Guid PackageId { get; set; }
        /// <summary>Id cơ sở (gói FACILITY) hoặc giải đấu mẹ (gói TOURNAMENT)</summary>
        public Guid TargetId { get; set; }
    }

    public class CommissionSettingRequest
    {
        /// <summary>% hoa hồng nền tảng trên mỗi đơn đặt sân (0 - 50)</summary>
        public decimal BookingFeePercent { get; set; }
    }
}
