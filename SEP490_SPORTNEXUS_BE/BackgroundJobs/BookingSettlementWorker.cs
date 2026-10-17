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
    /// Định kỳ chuyển tiền đặt sân đang giữ tạm cho chủ sân (đơn đã chơi xong, qua thời gian giữ, không có khiếu nại).
    /// Cấu hình: Wallet:SettlementEnabled (mặc định true), Wallet:SettlementIntervalMinutes (mặc định 5),
    /// Wallet:BookingSettlementHoldHours (giữ tiền bao lâu sau giờ chơi, mặc định 24), Wallet:BookingFeePercent (phí nền tảng, mặc định 0).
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
                    int settled = await service.SettleDueAsync(DateTimeOffset.UtcNow, stoppingToken);
                    if (settled > 0) _logger.LogInformation("Booking settlement: paid out {Count} bookings to owners", settled);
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
