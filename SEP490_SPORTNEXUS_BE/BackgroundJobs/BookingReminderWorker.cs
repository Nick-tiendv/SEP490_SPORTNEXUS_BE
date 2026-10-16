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
    /// Định kỳ gửi thông báo "sắp tới giờ chơi".
    /// Cấu hình: Booking:ReminderEnabled (mặc định true), Booking:ReminderIntervalMinutes (mặc định 5),
    /// Booking:ReminderLeadMinutes (nhắc trước bao nhiêu phút, mặc định 120).
    /// </summary>
    public class BookingReminderWorker : BackgroundService
    {
        private const double DefaultIntervalMinutes = 5;
        private const double DefaultLeadMinutes = 120;

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IConfiguration _configuration;
        private readonly ILogger<BookingReminderWorker> _logger;

        public BookingReminderWorker(IServiceScopeFactory scopeFactory, IConfiguration configuration, ILogger<BookingReminderWorker> logger)
        {
            _scopeFactory = scopeFactory;
            _configuration = configuration;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (string.Equals(_configuration["Booking:ReminderEnabled"], "false", StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogInformation("Booking reminder worker is disabled");
                return;
            }

            var interval = TimeSpan.FromMinutes(double.TryParse(_configuration["Booking:ReminderIntervalMinutes"], out var m) && m > 0 ? m : DefaultIntervalMinutes);
            var lead = TimeSpan.FromMinutes(double.TryParse(_configuration["Booking:ReminderLeadMinutes"], out var l) && l > 0 ? l : DefaultLeadMinutes);

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var service = scope.ServiceProvider.GetRequiredService<IBookingReminderService>();
                    int reminded = await service.SendDueRemindersAsync(DateTimeOffset.UtcNow, lead, stoppingToken);
                    if (reminded > 0) _logger.LogInformation("Booking reminder: reminded {Count} bookings", reminded);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Booking reminder run failed");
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
