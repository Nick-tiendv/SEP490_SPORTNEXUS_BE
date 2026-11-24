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
    /// Mỗi giờ quét khiếu nại BOOKING / FACILITY mở quá 48 giờ mà chủ sân chưa phản hồi (vẫn PENDING) và tạm ngưng cơ sở đó (IsSuspended = true).
    /// Cấu hình: Report:FacilitySuspensionEnabled (mặc định true), Report:FacilitySuspensionIntervalMinutes (mặc định 60).
    /// </summary>
    public class FacilitySuspensionWorker : BackgroundService
    {
        private const double DefaultIntervalMinutes = 60;

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IConfiguration _configuration;
        private readonly ILogger<FacilitySuspensionWorker> _logger;

        public FacilitySuspensionWorker(IServiceScopeFactory scopeFactory, IConfiguration configuration, ILogger<FacilitySuspensionWorker> logger)
        {
            _scopeFactory = scopeFactory;
            _configuration = configuration;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (string.Equals(_configuration["Report:FacilitySuspensionEnabled"], "false", StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogInformation("Facility suspension worker is disabled");
                return;
            }

            var interval = TimeSpan.FromMinutes(double.TryParse(_configuration["Report:FacilitySuspensionIntervalMinutes"], out var m) && m > 0 ? m : DefaultIntervalMinutes);

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var service = scope.ServiceProvider.GetRequiredService<IReportService>();
                    int suspended = await service.SuspendOverdueFacilitiesAsync(DateTimeOffset.UtcNow, stoppingToken);
                    if (suspended > 0) _logger.LogInformation("Facility suspension: suspended {Count} facilities", suspended);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Facility suspension run failed");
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
