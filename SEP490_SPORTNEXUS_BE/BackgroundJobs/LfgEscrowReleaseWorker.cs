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
    /// Định kỳ chuyển tiền LFG đang tạm giữ cho chủ kèo khi ca sân đã kết thúc quá thời gian chờ.
    /// Cấu hình: Lfg:EscrowReleaseEnabled (mặc định true), Lfg:EscrowReleaseIntervalMinutes (mặc định 5),
    /// Lfg:EscrowReleaseGraceHours (mặc định 2).
    /// </summary>
    public class LfgEscrowReleaseWorker : BackgroundService
    {
        private const double DefaultIntervalMinutes = 5;

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IConfiguration _configuration;
        private readonly ILogger<LfgEscrowReleaseWorker> _logger;

        public LfgEscrowReleaseWorker(IServiceScopeFactory scopeFactory, IConfiguration configuration, ILogger<LfgEscrowReleaseWorker> logger)
        {
            _scopeFactory = scopeFactory;
            _configuration = configuration;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (string.Equals(_configuration["Lfg:EscrowReleaseEnabled"], "false", StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogInformation("LFG escrow release worker is disabled");
                return;
            }

            var minutes = double.TryParse(_configuration["Lfg:EscrowReleaseIntervalMinutes"], out var m) && m > 0 ? m : DefaultIntervalMinutes;
            var interval = TimeSpan.FromMinutes(minutes);

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var settlement = scope.ServiceProvider.GetRequiredService<ILfgSettlementService>();
                    int released = await settlement.ReleaseDueAsync(DateTimeOffset.UtcNow, stoppingToken);
                    if (released > 0) _logger.LogInformation("LFG escrow release: released {Count} participants", released);
                    // Yêu cầu hủy kèo quá hạn bỏ phiếu: kèo vẫn diễn ra
                    var lfg = scope.ServiceProvider.GetRequiredService<ILfgService>();
                    int expiredRequests = await lfg.ExpireCancelRequestsAsync(DateTimeOffset.UtcNow, stoppingToken);
                    if (expiredRequests > 0) _logger.LogInformation("LFG cancel requests expired: {Count}", expiredRequests);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "LFG escrow release run failed");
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
