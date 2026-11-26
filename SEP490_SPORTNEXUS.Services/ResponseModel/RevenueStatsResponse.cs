using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    /// <summary>
    /// Doanh thu theo kỳ. Chủ sân: TotalRevenue = NetRevenue = tiền thực nhận vào ví (sổ giao dịch).
    /// Admin: TotalRevenue = doanh thu nền tảng (khớp PlatformRevenue của thống kê dòng tiền), NetRevenue = sau khi trừ tiền trợ giá voucher.
    /// GrossRevenue = GMV (giá trị đơn trước giảm giá / hoa hồng + phí giải + gói đẩy tin)
    /// </summary>
    public class RevenueStatsResponse
    {
        /// <summary>OWNER | ADMIN</summary>
        public string Scope { get; set; } = null!;
        public Guid? FacilityId { get; set; }
        public string GroupBy { get; set; } = null!;
        public string CompareMode { get; set; } = null!;
        public DateTime From { get; set; }
        public DateTime To { get; set; }
        public DateTime ComparisonFrom { get; set; }
        public DateTime ComparisonTo { get; set; }

        public decimal TotalRevenue { get; set; }
        public decimal ComparisonRevenue { get; set; }
        /// <summary>% tăng trưởng so với kỳ so sánh; null khi kỳ so sánh = 0 mà kỳ này &gt; 0</summary>
        public double? GrowthPercent { get; set; }
        public decimal GrossRevenue { get; set; }
        public decimal ComparisonGrossRevenue { get; set; }
        public decimal NetRevenue { get; set; }
        public decimal ComparisonNetRevenue { get; set; }
        /// <summary>Phí nền tảng của các đơn / giải trong kỳ (chủ sân: đã bị trừ; Admin: hoa hồng thu được)</summary>
        public decimal PlatformFee { get; set; }
        /// <summary>Số đơn đặt sân được ghi nhận doanh thu (chơi xong + đơn hủy có giữ phí)</summary>
        public int Bookings { get; set; }
        public int ComparisonBookings { get; set; }

        public List<RevenueSourceItem> RevenueBySource { get; set; } = new();
        public List<RevenueSeriesItem> CurrentSeries { get; set; } = new();
        /// <summary>Cùng số phần tử và thứ tự với CurrentSeries (phần tử thứ i so với phần tử thứ i)</summary>
        public List<RevenueSeriesItem> ComparisonSeries { get; set; } = new();
        /// <summary>Chỉ phạm vi OWNER: chi phí chủ sân trả cho nền tảng trong kỳ</summary>
        public OwnerExpensesItem? Expenses { get; set; }
        /// <summary>Chỉ phạm vi OWNER: TotalRevenue (thực nhận) - Expenses.Total</summary>
        public decimal? NetProfit { get; set; }
    }

    public class OwnerExpensesItem
    {
        /// <summary>Mua gói đẩy tin (đã trừ phần được hoàn)</summary>
        public decimal Promotion { get; set; }
        /// <summary>Phạt chủ sân hủy đơn của khách</summary>
        public decimal OwnerCancelPenalty { get; set; }
        public decimal Total { get; set; }
    }

    public class RevenueSeriesItem
    {
        /// <summary>vd 2026-11-23 | 2026-11 | 2026-Q4 | 2026</summary>
        public string Label { get; set; } = null!;
        public DateTime PeriodStart { get; set; }
        public DateTime PeriodEnd { get; set; }
        public decimal Revenue { get; set; }
        public decimal GrossRevenue { get; set; }
        public decimal NetRevenue { get; set; }
        public decimal PlatformFee { get; set; }
        public int Bookings { get; set; }
    }

    public class RevenueSourceItem
    {
        /// <summary>SINGLE_BOOKING | RECURRING_PACKAGE | LFG | TOURNAMENT_FEE | PROMOTION | OWNER_CANCEL_PENALTY</summary>
        public string Source { get; set; } = null!;
        public string Label { get; set; } = null!;
        public decimal Revenue { get; set; }
        public decimal ComparisonRevenue { get; set; }
        public double? GrowthPercent { get; set; }
        public decimal GrossRevenue { get; set; }
    }

    /// <summary>
    /// So sánh doanh thu nền tảng Quý này với Quý trước (GET /api/v1/admin/dashboard/quarter-comparison).
    /// Quý này tính từ đầu quý tới hôm nay; Quý trước lấy cùng số ngày tính từ đầu quý (vd 01/10-24/11 so với 01/07-24/08)
    /// </summary>
    public class QuarterComparisonResponse
    {
        public QuarterRevenueItem CurrentQuarter { get; set; } = new();
        public QuarterRevenueItem PreviousQuarter { get; set; } = new();
        /// <summary>% tăng / giảm so với Quý trước; null khi Quý trước = 0 mà Quý này > 0</summary>
        public double? GrowthPercent { get; set; }
    }

    public class QuarterRevenueItem
    {
        /// <summary>vd "2026-Q4"</summary>
        public string Label { get; set; } = null!;
        public DateTime From { get; set; }
        public DateTime To { get; set; }
        /// <summary>Doanh thu nền tảng (cùng định nghĩa TotalRevenue của revenue-stats)</summary>
        public decimal Revenue { get; set; }
        public int Bookings { get; set; }
    }

    public class SeedRevenueHistoryResponse
    {
        public int FacilitiesSeeded { get; set; }
        public int MonthsSeeded { get; set; }
        /// <summary>Số tháng bỏ qua vì đã seed trước đó (chạy lại không tạo trùng)</summary>
        public int MonthsSkipped { get; set; }
        public int BookingsCreated { get; set; }
        public int RecurringPackagesCreated { get; set; }
        public int LfgCardsCreated { get; set; }
        public int CancelledBookingsCreated { get; set; }
        public decimal OwnerEarnings { get; set; }
        public decimal PlatformFees { get; set; }
    }
}
