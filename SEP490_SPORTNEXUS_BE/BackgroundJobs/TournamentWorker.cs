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
    /// Định kỳ: bảng đấu hết hạn đăng ký mà thiếu người (báo Ban tổ chức, quá 24 giờ không quyết thì tự hủy, hoàn lệ phí),
    /// trận quá giờ 15 phút mà chỉ 1 bên check-in (xử thua bên vắng, trừ Fair Play).
    /// Cấu hình: Tournament:JobEnabled (mặc định true), Tournament:JobIntervalMinutes (mặc định 5).
    /// </summary>
    public class TournamentWorker : BackgroundService
    {
        private const double DefaultIntervalMinutes = 5;
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IConfiguration _configuration;
        private readonly ILogger<TournamentWorker> _logger;

        public TournamentWorker(IServiceScopeFactory scopeFactory, IConfiguration configuration, ILogger<TournamentWorker> logger)
        {
            _scopeFactory = scopeFactory;
            _configuration = configuration;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (string.Equals(_configuration["Tournament:JobEnabled"], "false", StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogInformation("Tournament worker is disabled");
                return;
            }
            var interval = TimeSpan.FromMinutes(double.TryParse(_configuration["Tournament:JobIntervalMinutes"], out var m) && m > 0 ? m : DefaultIntervalMinutes);
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var service = scope.ServiceProvider.GetRequiredService<ITournamentService>();
                    int done = await service.ProcessDueAsync(DateTimeOffset.UtcNow, stoppingToken);
                    if (done > 0) _logger.LogInformation("Tournament job: processed {Count} items", done);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Tournament job run failed");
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
