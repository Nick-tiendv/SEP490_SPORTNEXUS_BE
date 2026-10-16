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
    /// Định kỳ gửi các đợt thông báo hệ thống đã tới giờ hẹn.
    /// Cấu hình: Notification:BroadcastWorkerEnabled (mặc định true), Notification:BroadcastIntervalSeconds (mặc định 60).
    /// </summary>
    public class NotificationBroadcastWorker : BackgroundService
    {
        private const double DefaultIntervalSeconds = 60;

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IConfiguration _configuration;
        private readonly ILogger<NotificationBroadcastWorker> _logger;

        public NotificationBroadcastWorker(IServiceScopeFactory scopeFactory, IConfiguration configuration, ILogger<NotificationBroadcastWorker> logger)
        {
            _scopeFactory = scopeFactory;
            _configuration = configuration;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (string.Equals(_configuration["Notification:BroadcastWorkerEnabled"], "false", StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogInformation("Notification broadcast worker is disabled");
                return;
            }

            var seconds = double.TryParse(_configuration["Notification:BroadcastIntervalSeconds"], out var s) && s > 0 ? s : DefaultIntervalSeconds;
            var interval = TimeSpan.FromSeconds(seconds);

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var service = scope.ServiceProvider.GetRequiredService<IAdminNotificationService>();
                    int sent = await service.DispatchDueBroadcastsAsync(DateTimeOffset.UtcNow, stoppingToken);
                    if (sent > 0) _logger.LogInformation("Notification broadcast worker: dispatched {Count} broadcasts", sent);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Notification broadcast worker run failed");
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
