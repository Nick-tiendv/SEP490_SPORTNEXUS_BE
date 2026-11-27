using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    public class CourtDetailResponse : CourtResponse
    {
        public string FacilityName { get; set; } = null!;
        public string? FacilityAddress { get; set; }
        public TimeSpan? FacilityOpenTime { get; set; }
        public TimeSpan? FacilityCloseTime { get; set; }
        /// <summary>Số ca còn trống trong 7 ngày tới</summary>
        public int AvailableSlotsNext7Days { get; set; }
        /// <summary>Giá thấp / cao nhất của các ca sắp tới</summary>
        public decimal? MinUpcomingPrice { get; set; }
        public decimal? MaxUpcomingPrice { get; set; }
    }

    /// <summary>Lịch toàn bộ sân con của cơ sở trong 1 ngày (màn quản lý của chủ sân)</summary>
    public class FacilityCalendarResponse
    {
        public Guid FacilityId { get; set; }
        public string FacilityName { get; set; } = null!;
        public DateTime Date { get; set; }
        public int TotalSlots { get; set; }
        public int BookedSlots { get; set; }
        public int AvailableSlots { get; set; }
        public int LockedSlots { get; set; }
        /// <summary>Ca đang giữ cho trận đấu giải</summary>
        public int ReservedSlots { get; set; }
        /// <summary>Ca đang giữ chỗ cho đơn chia tiền chưa góp đủ (Locking)</summary>
        public int PendingSlots { get; set; }
        public List<CalendarCourtDto> Courts { get; set; } = new();
    }

    /// <summary>Lịch nhiều ngày của cơ sở (mỗi ngày 1 phần tử trong Days)</summary>
    public class FacilityCalendarRangeResponse
    {
        public Guid FacilityId { get; set; }
        public string FacilityName { get; set; } = null!;
        public DateTime From { get; set; }
        public DateTime To { get; set; }
        public int TotalSlots { get; set; }
        public int BookedSlots { get; set; }
        public int AvailableSlots { get; set; }
        public int LockedSlots { get; set; }
        public int ReservedSlots { get; set; }
        /// <summary>Ca đang giữ chỗ cho đơn chia tiền chưa góp đủ (Locking)</summary>
        public int PendingSlots { get; set; }
        public List<FacilityCalendarResponse> Days { get; set; } = new();
    }

    /// <summary>Lịch trống của cả cơ sở trong 1 ngày (cho người chơi chọn sân)</summary>
    public class FacilityAvailabilityResponse
    {
        public Guid FacilityId { get; set; }
        public string FacilityName { get; set; } = null!;
        public DateTime Date { get; set; }
        public TimeSpan? OpenTime { get; set; }
        public TimeSpan? CloseTime { get; set; }
        /// <summary>Tổng số ca đặt được trong ngày</summary>
        public int AvailableSlots { get; set; }
        public List<AvailabilityCourtDto> Courts { get; set; } = new();
    }

    public class AvailabilityCourtDto
    {
        public Guid CourtId { get; set; }
        public string CourtName { get; set; } = null!;
        public Guid CategoryId { get; set; }
        public string? SportName { get; set; }
        public string Status { get; set; } = null!;
        public decimal DefaultPrice { get; set; }
        /// <summary>Sân con đang nhận đặt (không bảo trì / ngưng)</summary>
        public bool IsBookable { get; set; }
        public int AvailableSlots { get; set; }
        public List<CourtSlotResponse> Slots { get; set; } = new();
    }

    /// <summary>Kết quả sinh ca của từng sân con khi sinh cho cả cơ sở</summary>
    public class FacilityGenerateResultItem
    {
        public Guid CourtId { get; set; }
        public string CourtName { get; set; } = null!;
        public bool Success { get; set; }
        public string Message { get; set; } = null!;
        public int CreatedSlots { get; set; }
        public int UpdatedSlots { get; set; }
        public int SkippedSlots { get; set; }
        public int PastSlots { get; set; }
    }

    public class CalendarCourtDto
    {
        public Guid CourtId { get; set; }
        public string CourtName { get; set; } = null!;
        public string? SportName { get; set; }
        public string Status { get; set; } = null!;
        public List<CalendarSlotDto> Slots { get; set; } = new();
    }

    public class CalendarSlotDto : CourtSlotResponse
    {
        public Guid? BookingId { get; set; }
        public string? BookingStatus { get; set; }
        public string? CustomerName { get; set; }
        public string? CustomerPhone { get; set; }
        public bool IsWalkIn { get; set; }
        /// <summary>Giải đấu đang giữ khung giờ chứa ca này</summary>
        public Guid? TournamentId { get; set; }
        public string? TournamentName { get; set; }
        /// <summary>Trận đấu giải đang giữ ca (Status = Reserved)</summary>
        public Guid? MatchId { get; set; }
        public string? MatchName { get; set; }
        /// <summary>Kèo LFG gắn với đơn của ca (null = không có kèo)</summary>
        public Guid? LfgCardId { get; set; }
    }

    public class BulkSlotResultResponse
    {
        /// <summary>Số ca khớp điều kiện lọc (chưa bắt đầu)</summary>
        public int MatchedSlots { get; set; }
        public int AffectedSlots { get; set; }
        /// <summary>Ca bị bỏ qua vì đã có người đặt hoặc không đúng trạng thái</summary>
        public int SkippedSlots { get; set; }
        /// <summary>Chỉ có ở xóa hàng loạt: true = có ngày vừa bị xóa hết ca, job tự sinh ca sẽ sinh lại (muốn nghỉ cả ngày thì dùng LOCK)</summary>
        public bool WillRegenerate { get; set; }
        /// <summary>Các ngày (giờ Việt Nam) sẽ được tự sinh lại ca</summary>
        public List<DateTime> RegenerateDates { get; set; } = new();
    }

    public class OwnerDashboardResponse
    {
        public Guid? FacilityId { get; set; }
        public DateTime From { get; set; }
        public DateTime To { get; set; }

        public int TotalBookings { get; set; }
        /// <summary>Đơn đã thanh toán / đã check-in</summary>
        public int CompletedBookings { get; set; }
        public int CheckedInBookings { get; set; }
        public int CancelledBookings { get; set; }
        /// <summary>% đơn bị hủy</summary>
        public double CancellationRate { get; set; }

        /// <summary>
        /// Giá trị đơn đã thanh toán / check-in (gộp, chưa trừ phí nền tảng): tiền khách trả + tiền hệ thống bù voucher - tiền đã hoàn do khiếu nại
        /// </summary>
        public decimal BookingRevenue { get; set; }
        /// <summary>Tiền đặt sân đã thực về ví chủ sân (đã trừ phí nền tảng) của các đơn trong kỳ, không gồm đơn vãng lai trả tại quầy</summary>
        public decimal OwnerEarning { get; set; }
        /// <summary>Phí nền tảng đã trừ của các đơn trong kỳ</summary>
        public decimal PlatformFee { get; set; }
        /// <summary>Giá trị đơn online đã thanh toán nhưng chưa quyết toán về ví (chưa chơi / đang trong hạn khiếu nại)</summary>
        public decimal PendingSettlement { get; set; }
        /// <summary>Tiền thuê sân giải đấu đã về ví (đã trừ phí) cho các ca trong kỳ</summary>
        public decimal TournamentRentRevenue { get; set; }
        /// <summary>Tổng tiền đã về ví trong kỳ = OwnerEarning + TournamentRentRevenue</summary>
        public decimal WalletRevenue { get; set; }
        /// <summary>Doanh thu Shop tại sân (đơn PICKED_UP trong kỳ, tiền mặt tại quầy, không qua ví)</summary>
        public decimal ShopRevenue { get; set; }
        public int ShopOrders { get; set; }
        /// <summary>Phí hủy giữ lại từ các đơn bị hủy</summary>
        public decimal CancellationFeeRevenue { get; set; }
        public decimal TotalRevenue { get; set; }
        public decimal OnlineRevenue { get; set; }
        public decimal WalkInRevenue { get; set; }

        /// <summary>Số ca mở bán trong kỳ (không tính ca khóa / bảo trì)</summary>
        public int SellableSlots { get; set; }
        public int BookedSlots { get; set; }
        /// <summary>% ca đã có người đặt / ca mở bán</summary>
        public double OccupancyRate { get; set; }

        public double AverageRating { get; set; }
        public int ReviewCount { get; set; }
        /// <summary>Đơn hôm nay chưa tới giờ chơi</summary>
        public int UpcomingTodayBookings { get; set; }
        public int OpenReports { get; set; }

        public List<DashboardDayItem> RevenueByDay { get; set; } = new();
        public List<DashboardCourtItem> RevenueByCourt { get; set; } = new();
        public List<DashboardFacilityItem> RevenueByFacility { get; set; } = new();
        /// <summary>Số đơn theo giờ bắt đầu (0-23, giờ Việt Nam): xem khung giờ đông khách</summary>
        public List<DashboardHourItem> BookingsByHour { get; set; } = new();
        /// <summary>Số đơn theo thứ (0 = Chủ nhật ... 6 = Thứ 7)</summary>
        public List<DashboardWeekdayItem> BookingsByWeekday { get; set; } = new();
        /// <summary>Thống kê lý do hủy của các đơn bị hủy trong kỳ, nhiều nhất trước</summary>
        public List<DashboardCancelReasonItem> CancellationReasons { get; set; } = new();
    }

    public class DashboardCancelReasonItem
    {
        /// <summary>Lý do đã gom nhóm: lý do chọn sẵn (bỏ phần ghi chú thêm); lý do tự nhập gom vào "Khác (tự nhập lý do)"</summary>
        public string Reason { get; set; } = null!;
        /// <summary>Ai hủy: CUSTOMER (người đặt / hệ thống hủy thay người đặt) | OWNER (chủ sân) | ADMIN</summary>
        public string CancelledBy { get; set; } = null!;
        /// <summary>true = lý do chọn trong danh sách có sẵn, false = lý do tự nhập / hệ thống ghi</summary>
        public bool IsPreset { get; set; }
        public int Count { get; set; }
        /// <summary>% trên tổng số đơn bị hủy trong kỳ</summary>
        public double Percent { get; set; }
        /// <summary>Tiền đã hoàn cho khách</summary>
        public decimal RefundedAmount { get; set; }
        /// <summary>Phí hủy giữ lại</summary>
        public decimal PenaltyAmount { get; set; }
    }

    public class DashboardDayItem
    {
        public DateTime Date { get; set; }
        public int Bookings { get; set; }
        public decimal Revenue { get; set; }
    }

    public class DashboardCourtItem
    {
        public Guid CourtId { get; set; }
        public string CourtName { get; set; } = null!;
        public string FacilityName { get; set; } = null!;
        public string? SportName { get; set; }
        /// <summary>Số đơn không bị hủy</summary>
        public int Bookings { get; set; }
        public int CancelledBookings { get; set; }
        /// <summary>Đơn không bị hủy mà giờ chơi chưa bắt đầu</summary>
        public int UpcomingBookings { get; set; }
        /// <summary>Tiền đơn đã thanh toán / check-in + phí hủy giữ lại</summary>
        public decimal Revenue { get; set; }
        public int SellableSlots { get; set; }
        public int BookedSlots { get; set; }
        public double OccupancyRate { get; set; }
    }

    /// <summary>1 cột của biểu đồ doanh thu theo sân con (GET /api/v1/owner/dashboard/revenue-by-court)</summary>
    public class CourtRevenueItem
    {
        public string CourtName { get; set; } = null!;
        public decimal Revenue { get; set; }
    }

    public class DashboardFacilityItem
    {
        public Guid FacilityId { get; set; }
        public string FacilityName { get; set; } = null!;
        public int Bookings { get; set; }
        public decimal Revenue { get; set; }
    }

    public class DashboardHourItem
    {
        public int Hour { get; set; }
        public int Bookings { get; set; }
    }

    public class DashboardWeekdayItem
    {
        public DayOfWeek DayOfWeek { get; set; }
        public int Bookings { get; set; }
    }
}
