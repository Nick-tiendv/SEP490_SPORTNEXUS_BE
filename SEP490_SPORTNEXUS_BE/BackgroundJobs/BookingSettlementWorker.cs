using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.BackgroundJobs
{
    /// <summary>
    /// Định kỳ: nhắc người đặt trả bù khi đơn chia tiền còn 15 phút trước hạn, hủy đơn chia tiền quá hạn 30 phút chưa đủ tiền, hủy kèo LFG chưa đủ người khi còn 2 ngày,
    /// chuyển tiền đang giữ cho chủ sân khi hết giờ ca + hạn khiếu nại (đơn không bị khiếu nại), tự check-out các lượt check-in khi hết giờ ca.
    /// Cấu hình: Wallet:SettlementEnabled (mặc định true), Wallet:SettlementIntervalMinutes (mặc định 5),
    /// Wallet:BookingSettlementHoldHours (hạn khiếu nại sau giờ chơi, mặc định 24), Wallet:BookingFeePercent (phí nền tảng, mặc định 0).
    /// </summary>
    public class BookingSettlementWorker : BackgroundService
    {
        private const double DefaultIntervalMinutes = 5;

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IConfiguration _configuration;
        private readonly ILogger<BookingSettlementWorker> _logger;

        public BookingSettlementWorker(IServiceScopeFactory scopeFactory, IConfiguration configuration, ILogger<BookingSettlementWorker> logger)
        {
            _scopeFactory = scopeFactory;
            _configuration = configuration;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (string.Equals(_configuration["Wallet:SettlementEnabled"], "false", StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogInformation("Booking settlement worker is disabled");
                return;
            }

            var interval = TimeSpan.FromMinutes(double.TryParse(_configuration["Wallet:SettlementIntervalMinutes"], out var m) && m > 0 ? m : DefaultIntervalMinutes);

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var service = scope.ServiceProvider.GetRequiredService<IBookingSettlementService>();
                    var bookingService = scope.ServiceProvider.GetRequiredService<IBookingService>();
                    var now = DateTimeOffset.UtcNow;
                    int remindedSplit = await bookingService.RemindUnpaidSplitBookingsAsync(now);
                    int expiredSplit = await bookingService.ExpireUnpaidSplitBookingsAsync(now);
                    int remindedLfg = await service.RemindUnfilledLfgHostsAsync(now, stoppingToken);
                    int expiredLfg = await service.ExpireUnfilledLfgAsync(now, stoppingToken);
                    int settled = await service.SettleDueAsync(now, stoppingToken);
                    int checkedOut = await scope.ServiceProvider.GetRequiredService<ICheckInService>().AutoCheckOutAsync(now, stoppingToken);
                    if (remindedSplit + expiredSplit + remindedLfg + expiredLfg + settled + checkedOut > 0)
                        _logger.LogInformation("Booking money: {Reminded} split bookings reminded, {Split} split bookings expired, {LfgReminded} LFG hosts reminded, {Lfg} LFG cards expired, {Settled} bookings paid to owners, {CheckedOut} check-ins closed",
                            remindedSplit, expiredSplit, remindedLfg, expiredLfg, settled, checkedOut);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Booking settlement run failed");
                }

                try
                {
                    await Task.Delay(interval, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }
}
