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
    /// Định kỳ chạy các việc Fair Play: nhắc đánh giá sau trận, phạt không đến check-in kèo LFG, chốt điểm theo đánh giá khi hết hạn, tự hồi điểm dưới 40.
    /// Cấu hình: FairPlay:JobEnabled (mặc định true), FairPlay:JobIntervalMinutes (mặc định 15), FairPlay:RatingWindowHours (mặc định 24).
    /// </summary>
    public class FairPlayWorker : BackgroundService
    {
        private const double DefaultIntervalMinutes = 15;

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IConfiguration _configuration;
        private readonly ILogger<FairPlayWorker> _logger;

        public FairPlayWorker(IServiceScopeFactory scopeFactory, IConfiguration configuration, ILogger<FairPlayWorker> logger)
        {
            _scopeFactory = scopeFactory;
            _configuration = configuration;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (string.Equals(_configuration["FairPlay:JobEnabled"], "false", StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogInformation("Fair Play worker is disabled");
                return;
            }

            var interval = TimeSpan.FromMinutes(double.TryParse(_configuration["FairPlay:JobIntervalMinutes"], out var m) && m > 0 ? m : DefaultIntervalMinutes);

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var service = scope.ServiceProvider.GetRequiredService<IFairPlayService>();
                    int done = await service.ProcessDueAsync(DateTimeOffset.UtcNow, stoppingToken);
                    if (done > 0) _logger.LogInformation("Fair Play job: processed {Count} items", done);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Fair Play job run failed");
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
