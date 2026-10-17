using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Repositories.Repository;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Chuyển tiền đặt sân cho chủ sân: đơn đã thanh toán / check-in, ca đã kết thúc quá Wallet:BookingSettlementHoldHours giờ
    /// (mặc định 24h, để khách kịp khiếu nại) và không có khiếu nại đang xử lý.
    /// </summary>
    public class BookingSettlementService : IBookingSettlementService
    {
        private const double DefaultHoldHours = 24;
        private static readonly ReportStatus[] OpenReportStatuses = { ReportStatus.PENDING, ReportStatus.OWNER_RESPONDED };

        private readonly ApplicationDbContext _context;
        private readonly IWalletRepository _walletRepo;
        private readonly IConfiguration _configuration;
        private readonly INotificationService _notificationService;
        private readonly ILogger<BookingSettlementService> _logger;

        public BookingSettlementService(ApplicationDbContext context, IWalletRepository walletRepo, IConfiguration configuration,
            INotificationService notificationService, ILogger<BookingSettlementService> logger)
        {
            _context = context;
            _walletRepo = walletRepo;
            _configuration = configuration;
            _notificationService = notificationService;
            _logger = logger;
        }

        public TimeSpan HoldTime =>
            TimeSpan.FromHours(double.TryParse(_configuration["Wallet:BookingSettlementHoldHours"], NumberStyles.Number, CultureInfo.InvariantCulture, out var h) && h >= 0 ? h : DefaultHoldHours);

        public async Task<int> SettleDueAsync(DateTimeOffset now, CancellationToken cancellationToken = default)
        {
            var cutoff = now - HoldTime;
            var dueIds = await _context.Bookings.AsNoTracking()
                .Where(b => !b.IsDeleted && b.SettledAt == null
                    && (b.Status == BookingStatus.PAID || b.Status == BookingStatus.CHECKED_IN)
                    && b.CourtSlot.EndTime <= cutoff
                    && (b.DynamicQRCode == null || !b.DynamicQRCode.StartsWith("WALKIN|"))
                    && !_context.SystemReports.Any(r => r.BookingId == b.Id && !r.IsDeleted && OpenReportStatuses.Contains(r.Status)))
                .OrderBy(b => b.CourtSlot.EndTime)
                .Select(b => b.Id)
                .Take(200)
                .ToListAsync(cancellationToken);

            int settled = 0;
            foreach (var bookingId in dueIds)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    decimal credited;
                    using (var tx = await _context.Database.BeginTransactionAsync(cancellationToken))
                    {
                        // Đánh dấu có điều kiện: nhiều tiến trình cùng chạy cũng chỉ chốt 1 lần
                        int claimed = await _context.Bookings
                            .Where(b => b.Id == bookingId && b.SettledAt == null && (b.Status == BookingStatus.PAID || b.Status == BookingStatus.CHECKED_IN))
                            .ExecuteUpdateAsync(s => s.SetProperty(b => b.SettledAt, now), cancellationToken);
                        if (claimed == 0)
                        {
                            await tx.RollbackAsync(cancellationToken);
                            continue;
                        }

                        credited = await BookingPayoutHelper.SyncOwnerEarningAsync(_context, _walletRepo, _configuration, bookingId);
                        await _context.SaveChangesAsync(cancellationToken);
                        await tx.CommitAsync(cancellationToken);
                    }
                    _context.ChangeTracker.Clear();
                    settled++;

                    if (credited > 0) await NotifyOwnerAsync(bookingId, credited);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    _context.ChangeTracker.Clear();
                    _logger.LogError(ex, "Settle booking {BookingId} failed", bookingId);
                }
            }
            return settled;
        }

        private async Task NotifyOwnerAsync(Guid bookingId, decimal amount)
        {
            try
            {
                var info = await _context.Bookings.AsNoTracking().Where(b => b.Id == bookingId)
                    .Select(b => new { b.CourtSlot.Court.Facility.OwnerId, FacilityName = b.CourtSlot.Court.Facility.Name, CourtName = b.CourtSlot.Court.Name, b.CourtSlot.StartTime })
                    .FirstAsync();
                await _notificationService.SendAndLogNotificationAsync(info.OwnerId, "Đã nhận tiền đặt sân",
                    $"Bạn nhận {amount:N0}đ cho đơn tại {info.FacilityName} - {info.CourtName} ({VietnamTime.Format(info.StartTime)}).",
                    NotificationTypes.Wallet, NotificationReferenceTypes.Booking, bookingId);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Notify owner about settled booking {BookingId} failed", bookingId);
            }
        }
    }
}
