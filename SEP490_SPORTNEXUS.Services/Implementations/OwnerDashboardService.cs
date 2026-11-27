using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Thống kê kinh doanh cho chủ sân. Đơn được tính theo ngày chơi (giờ bắt đầu ca, giờ Việt Nam).
    /// Doanh thu = tiền đơn đã thanh toán / check-in + phí hủy giữ lại của đơn bị hủy.
    /// </summary>
    public class OwnerDashboardService : IOwnerDashboardService
    {
        private const int MaxRangeDays = 366;
        private static readonly ReportStatus[] OpenReportStatuses = { ReportStatus.PENDING, ReportStatus.OWNER_RESPONDED };

        private readonly ApplicationDbContext _context;

        public OwnerDashboardService(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<ApiResponse<OwnerDashboardResponse?>> GetDashboardAsync(Guid ownerId, OwnerDashboardRequest request)
        {
            request ??= new OwnerDashboardRequest();
            var to = (request.To ?? VietnamTime.Today).Date;
            var from = (request.From ?? to.AddDays(-29)).Date;
            if (from > to) return Fail(400, "Ngày bắt đầu không được sau ngày kết thúc");
            if ((to - from).TotalDays + 1 > MaxRangeDays) return Fail(400, $"Chỉ xem được tối đa {MaxRangeDays} ngày mỗi lần");

            var facilityQuery = _context.Facilities.AsNoTracking().Where(f => f.OwnerId == ownerId && !f.IsDeleted);
            if (request.FacilityId.HasValue)
            {
                var facility = await _context.Facilities.AsNoTracking().FirstOrDefaultAsync(f => f.Id == request.FacilityId.Value && !f.IsDeleted);
                if (facility == null) return Fail(404, "Không tìm thấy cơ sở thể thao");
                if (facility.OwnerId != ownerId) return Fail(403, "Bạn không có quyền xem thống kê của cơ sở này");
                facilityQuery = facilityQuery.Where(f => f.Id == request.FacilityId.Value);
            }
            var facilityIds = await facilityQuery.Select(f => f.Id).ToListAsync();

            var fromUtc = VietnamTime.StartOfDayUtc(from);
            var toUtc = VietnamTime.StartOfDayUtc(to.AddDays(1));

            var bookings = await _context.Bookings.AsNoTracking()
                .Where(b => !b.IsDeleted && facilityIds.Contains(b.CourtSlot.Court.FacilityId)
                    && b.CourtSlot.StartTime >= fromUtc && b.CourtSlot.StartTime < toUtc)
                .Select(b => new
                {
                    b.Id,
                    b.Status,
                    b.TotalAmount,
                    b.RefundedAmount,
                    b.OwnerEarning,
                    b.PlatformFee,
                    b.SettledAt,
                    // Phần voucher hệ thống bù cho chủ sân (đơn còn giữ voucher)
                    Subsidy = b.VoucherId != null ? b.DiscountAmount : 0,
                    b.DynamicQRCode,
                    b.CourtSlot.StartTime,
                    b.CourtSlot.CourtId,
                    CourtName = b.CourtSlot.Court.Name,
                    b.CourtSlot.Court.FacilityId,
                    FacilityName = b.CourtSlot.Court.Facility.Name,
                    // Phí hủy giữ lại (không bị hoàn) của đơn đã hủy
                    Penalty = _context.BookingCancellations.Where(c => c.BookingId == b.Id && !c.IsDeleted).Sum(c => (decimal?)c.PenaltyAmount) ?? 0
                })
                .ToListAsync();

            var slots = await _context.CourtSlots.AsNoTracking()
                .Where(s => !s.IsDeleted && facilityIds.Contains(s.Court.FacilityId) && !s.Court.IsDeleted
                    && s.StartTime >= fromUtc && s.StartTime < toUtc && s.Status != CourtSlotStatus.Maintenance && s.Status != CourtSlotStatus.Reserved)
                .Select(s => new { s.CourtId, s.Status })
                .ToListAsync();

            bool IsCompleted(BookingStatus s) => s is BookingStatus.PAID or BookingStatus.CHECKED_IN;
            bool IsWalkIn(string? qr) => qr != null && qr.StartsWith("WALKIN|", StringComparison.OrdinalIgnoreCase);
            decimal RevenueOf(BookingStatus status, decimal amount, decimal penalty) =>
                IsCompleted(status) ? amount : status == BookingStatus.CANCELLED ? penalty : 0;
            // Giá trị đơn đã chơi: tiền khách trả + tiền bù voucher - tiền đã hoàn (khiếu nại hoàn một phần vẫn giữ trạng thái đơn)
            decimal ValueOf(decimal total, decimal subsidy, decimal refunded) => Math.Max(0, total + subsidy - refunded);

            var completed = bookings.Where(b => IsCompleted(b.Status)).ToList();
            var cancelled = bookings.Where(b => b.Status == BookingStatus.CANCELLED).ToList();
            var active = bookings.Where(b => b.Status != BookingStatus.CANCELLED).ToList();

            decimal bookingRevenue = completed.Sum(b => ValueOf(b.TotalAmount, b.Subsidy, b.RefundedAmount));
            decimal cancellationFee = cancelled.Sum(b => b.Penalty);
            decimal walkInRevenue = completed.Where(b => IsWalkIn(b.DynamicQRCode)).Sum(b => b.TotalAmount);
            int bookedSlots = slots.Count(s => s.Status == CourtSlotStatus.Booked);

            decimal ownerEarning = bookings.Where(b => !IsWalkIn(b.DynamicQRCode)).Sum(b => b.OwnerEarning);
            decimal pendingSettlement = completed.Where(b => !IsWalkIn(b.DynamicQRCode) && b.SettledAt == null).Sum(b => ValueOf(b.TotalAmount, b.Subsidy, b.RefundedAmount));
            decimal tournamentRent = await _context.TournamentCourtRentals.AsNoTracking()
                .Where(r => !r.IsDeleted && r.OwnerId == ownerId && r.Status == TournamentRentalStatuses.Settled
                    && facilityIds.Contains(r.CourtSlot.Court.FacilityId) && r.CourtSlot.StartTime >= fromUtc && r.CourtSlot.StartTime < toUtc)
                .SumAsync(r => (decimal?)r.OwnerEarning) ?? 0;
            var shop = await _context.ProductOrders.AsNoTracking()
                .Where(o => !o.IsDeleted && facilityIds.Contains(o.FacilityId) && o.Status == ProductOrderStatuses.PickedUp
                    && (o.UpdatedAt ?? o.CreatedAt) >= fromUtc && (o.UpdatedAt ?? o.CreatedAt) < toUtc)
                .GroupBy(o => 1).Select(g => new { Count = g.Count(), Sum = g.Sum(o => o.TotalAmount) }).FirstOrDefaultAsync();
            var ratings = _context.FacilityReviews.Where(r => facilityIds.Contains(r.FacilityId) && !r.IsDeleted && !r.IsHidden);
            var now = DateTimeOffset.UtcNow;
            var todayEnd = VietnamTime.StartOfDayUtc(VietnamTime.Today.AddDays(1));

            var courtSlots = slots.GroupBy(s => s.CourtId).ToDictionary(g => g.Key, g => (Sellable: g.Count(), Booked: g.Count(x => x.Status == CourtSlotStatus.Booked)));
            var courts = await _context.Courts.AsNoTracking()
                .Where(c => facilityIds.Contains(c.FacilityId) && !c.IsDeleted)
                .Select(c => new { c.Id, c.Name, FacilityName = c.Facility.Name, SportName = c.Category.Name })
                .ToListAsync();

            var data = new OwnerDashboardResponse
            {
                FacilityId = request.FacilityId,
                From = from,
                To = to,
                TotalBookings = bookings.Count,
                CompletedBookings = completed.Count,
                CheckedInBookings = bookings.Count(b => b.Status == BookingStatus.CHECKED_IN),
                CancelledBookings = cancelled.Count,
                CancellationRate = bookings.Count == 0 ? 0 : Math.Round(cancelled.Count * 100.0 / bookings.Count, 1),
                BookingRevenue = bookingRevenue,
                CancellationFeeRevenue = cancellationFee,
                TotalRevenue = bookingRevenue + cancellationFee,
                WalkInRevenue = walkInRevenue,
                OwnerEarning = ownerEarning,
                PlatformFee = bookings.Where(b => !IsWalkIn(b.DynamicQRCode)).Sum(b => b.PlatformFee),
                PendingSettlement = pendingSettlement,
                TournamentRentRevenue = tournamentRent,
                WalletRevenue = ownerEarning + tournamentRent,
                ShopRevenue = shop?.Sum ?? 0,
                ShopOrders = shop?.Count ?? 0,
                OnlineRevenue = bookingRevenue - walkInRevenue,
                SellableSlots = slots.Count,
                BookedSlots = bookedSlots,
                OccupancyRate = slots.Count == 0 ? 0 : Math.Round(bookedSlots * 100.0 / slots.Count, 1),
                ReviewCount = await ratings.CountAsync(),
                AverageRating = Math.Round(await ratings.AverageAsync(r => (double?)r.Rating) ?? 0, 1),
                UpcomingTodayBookings = await _context.Bookings.CountAsync(b => !b.IsDeleted && facilityIds.Contains(b.CourtSlot.Court.FacilityId)
                    && b.Status != BookingStatus.CANCELLED && b.CourtSlot.StartTime > now && b.CourtSlot.StartTime < todayEnd),
                OpenReports = await _context.SystemReports.CountAsync(r => !r.IsDeleted && r.FacilityId != null && facilityIds.Contains(r.FacilityId.Value)
                    && OpenReportStatuses.Contains(r.Status)),

                // Đủ mọi ngày trong kỳ (ngày không có đơn = 0) để FE vẽ biểu đồ liền mạch
                RevenueByDay = Enumerable.Range(0, (int)(to - from).TotalDays + 1)
                    .Select(i => from.AddDays(i))
                    .Select(day =>
                    {
                        var ofDay = bookings.Where(b => VietnamTime.ToVietnam(b.StartTime).Date == day).ToList();
                        return new DashboardDayItem
                        {
                            Date = day,
                            Bookings = ofDay.Count(b => b.Status != BookingStatus.CANCELLED),
                            Revenue = ofDay.Sum(b => RevenueOf(b.Status, ValueOf(b.TotalAmount, b.Subsidy, b.RefundedAmount), b.Penalty))
                        };
                    }).ToList(),

                RevenueByCourt = courts.Select(c =>
                {
                    var ofCourt = bookings.Where(b => b.CourtId == c.Id).ToList();
                    var (sellable, booked) = courtSlots.TryGetValue(c.Id, out var v) ? v : (0, 0);
                    return new DashboardCourtItem
                    {
                        CourtId = c.Id,
                        CourtName = c.Name,
                        FacilityName = c.FacilityName,
                        SportName = c.SportName,
                        Bookings = ofCourt.Count(b => b.Status != BookingStatus.CANCELLED),
                        CancelledBookings = ofCourt.Count(b => b.Status == BookingStatus.CANCELLED),
                        UpcomingBookings = ofCourt.Count(b => b.Status != BookingStatus.CANCELLED && b.StartTime > now),
                        Revenue = ofCourt.Sum(b => RevenueOf(b.Status, ValueOf(b.TotalAmount, b.Subsidy, b.RefundedAmount), b.Penalty)),
                        SellableSlots = sellable,
                        BookedSlots = booked,
                        OccupancyRate = sellable == 0 ? 0 : Math.Round(booked * 100.0 / sellable, 1)
                    };
                }).OrderByDescending(c => c.Revenue).ThenBy(c => c.CourtName).ToList(),

                RevenueByFacility = bookings.GroupBy(b => new { b.FacilityId, b.FacilityName })
                    .Select(g => new DashboardFacilityItem
                    {
                        FacilityId = g.Key.FacilityId,
                        FacilityName = g.Key.FacilityName,
                        Bookings = g.Count(b => b.Status != BookingStatus.CANCELLED),
                        Revenue = g.Sum(b => RevenueOf(b.Status, ValueOf(b.TotalAmount, b.Subsidy, b.RefundedAmount), b.Penalty))
                    })
                    .OrderByDescending(f => f.Revenue).ToList(),

                BookingsByHour = Enumerable.Range(0, 24)
                    .Select(h => new DashboardHourItem { Hour = h, Bookings = active.Count(b => VietnamTime.ToVietnam(b.StartTime).Hour == h) })
                    .ToList(),

                BookingsByWeekday = Enum.GetValues<DayOfWeek>()
                    .Select(d => new DashboardWeekdayItem { DayOfWeek = d, Bookings = active.Count(b => VietnamTime.ToVietnam(b.StartTime).DayOfWeek == d) })
                    .ToList()
            };

            // Lý do hủy: cùng tập đơn bị hủy ở trên (theo ngày chơi trong kỳ), mỗi đơn lấy lần hủy đầu tiên
            var cancelledIds = cancelled.Select(b => b.Id).ToList();
            var cancelRows = await _context.BookingCancellations.AsNoTracking()
                .Where(c => !c.IsDeleted && cancelledIds.Contains(c.BookingId))
                .Select(c => new { c.BookingId, c.CancelledBy, c.Booking.HostId, c.Reason, c.RefundAmount, c.PenaltyAmount, c.CreatedAt })
                .ToListAsync();
            var grouped = cancelRows.GroupBy(c => c.BookingId).Select(g => g.OrderBy(c => c.CreatedAt).First())
                .Select(c => (Group: ClassifyCancelReason(c.Reason, c.CancelledBy == ownerId ? "OWNER" : c.CancelledBy == c.HostId ? "CUSTOMER" : "ADMIN"), c.RefundAmount, c.PenaltyAmount))
                .GroupBy(x => x.Group)
                .ToList();
            data.CancellationReasons = grouped.Select(g => new DashboardCancelReasonItem
            {
                Reason = g.Key.Reason, CancelledBy = g.Key.Actor, IsPreset = g.Key.IsPreset,
                Count = g.Count(),
                Percent = cancelled.Count == 0 ? 0 : Math.Round(g.Count() * 100.0 / cancelled.Count, 1),
                RefundedAmount = g.Sum(x => x.RefundAmount),
                PenaltyAmount = g.Sum(x => x.PenaltyAmount)
            }).OrderByDescending(x => x.Count).ThenBy(x => x.Reason).ToList();

            return new ApiResponse<OwnerDashboardResponse?>
            {
                StatusCode = 200,
                Message = facilityIds.Count == 0 ? "Bạn chưa có cơ sở nào" : "Success",
                Data = data
            };
        }

        public async Task<ApiResponse<RevenueStatsResponse?>> GetRevenueStatsAsync(Guid ownerId, RevenueStatsRequest request)
        {
            request ??= new RevenueStatsRequest();
            var facilityQuery = _context.Facilities.AsNoTracking().Where(f => f.OwnerId == ownerId && !f.IsDeleted);
            if (request.FacilityId.HasValue)
            {
                var facility = await _context.Facilities.AsNoTracking().FirstOrDefaultAsync(f => f.Id == request.FacilityId.Value && !f.IsDeleted);
                if (facility == null) return new() { StatusCode = 404, Message = "Không tìm thấy cơ sở thể thao" };
                if (facility.OwnerId != ownerId) return new() { StatusCode = 403, Message = "Bạn không có quyền xem thống kê của cơ sở này" };
                facilityQuery = facilityQuery.Where(f => f.Id == request.FacilityId.Value);
            }
            var facilityIds = await facilityQuery.Select(f => f.Id).ToListAsync();
            var (data, code, message) = await RevenueStats.BuildAsync(_context, request, ownerId, facilityIds);
            if (code == 200 && facilityIds.Count == 0) message = "Bạn chưa có cơ sở nào";
            return new ApiResponse<RevenueStatsResponse?> { StatusCode = code, Message = message, Data = data };
        }

        public async Task<ApiResponse<List<CourtRevenueItem>?>> GetRevenueByCourtAsync(Guid ownerId, OwnerDashboardRequest request)
        {
            var res = await GetDashboardAsync(ownerId, request);
            return new ApiResponse<List<CourtRevenueItem>?>
            {
                StatusCode = res.StatusCode,
                Message = res.Message,
                Data = res.Data?.RevenueByCourt.Select(c => new CourtRevenueItem { CourtName = c.CourtName, Revenue = c.Revenue }).ToList()
            };
        }

        public const string OtherCancelReason = "Khác (tự nhập lý do)";

        /// <summary>
        /// Gom lý do hủy về nhóm để thống kê: lý do chọn sẵn của người đặt / chủ sân (bỏ phần ghi chú), lý do hệ thống ghi
        /// (kèo LFG, hết hạn góp tiền, Admin xử lý khiếu nại), còn lại (tự nhập) gom vào "Khác"
        /// </summary>
        public static (string Reason, string Actor, bool IsPreset) ClassifyCancelReason(string? reason, string actor)
        {
            var r = (reason ?? "").Trim();
            if (actor == "ADMIN")
                return (r.StartsWith("[Admin xử lý khiếu nại]") ? "Admin hủy khi xử lý khiếu nại" : "Admin hủy đơn", actor, false);
            if (actor == "OWNER")
            {
                if (r.StartsWith("[Chủ sân hủy]")) r = r["[Chủ sân hủy]".Length..].Trim();
                var preset = BookingService.OwnerCancellationReasons
                    .Where(kv => kv.Key != BookingService.OwnerCustomCancelReasonId).Select(kv => kv.Value.Label)
                    .FirstOrDefault(l => r.StartsWith(l, StringComparison.Ordinal));
                return preset != null ? (preset, actor, true) : (OtherCancelReason, actor, false);
            }

            if (r.StartsWith("Hủy gói định kỳ:")) r = r["Hủy gói định kỳ:".Length..].Trim();
            var customer = BookingService.PresetCancellationReasons.Values.FirstOrDefault(l => r.StartsWith(l, StringComparison.Ordinal));
            if (customer != null) return (customer, actor, true);
            if (r.StartsWith("Hủy kèo LFG:")) return ("Chủ kèo hủy kèo LFG", actor, false);
            if (r.StartsWith("Kèo chưa đủ người")) return ("Kèo LFG không đủ người, hệ thống tự hủy", actor, false);
            if (r.StartsWith("Hết hạn góp tiền")) return ("Đơn chia tiền hết hạn góp tiền, hệ thống tự hủy", actor, false);
            if (r.StartsWith("Tạo kèo LFG thất bại")) return ("Lỗi hệ thống khi tạo kèo LFG", actor, false);
            return (OtherCancelReason, actor, false);
        }

        private static ApiResponse<OwnerDashboardResponse?> Fail(int statusCode, string message) =>
            new() { StatusCode = statusCode, Message = message, Data = null };
    }
}
