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
    /// Định kỳ hỏi PayOS kết quả các lệnh chuyển tiền rút (PayOS không có webhook cho chi hộ) và chốt yêu cầu rút tiền.
    /// Cấu hình: Wallet:PayoutStatusEnabled (mặc định true), Wallet:PayoutStatusIntervalMinutes (mặc định 2).
    /// </summary>
    public class PayoutStatusWorker : BackgroundService
    {
        private const double DefaultIntervalMinutes = 2;

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IConfiguration _configuration;
        private readonly ILogger<PayoutStatusWorker> _logger;

        public PayoutStatusWorker(IServiceScopeFactory scopeFactory, IConfiguration configuration, ILogger<PayoutStatusWorker> logger)
        {
            _scopeFactory = scopeFactory;
            _configuration = configuration;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (string.Equals(_configuration["Wallet:PayoutStatusEnabled"], "false", StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogInformation("Payout status worker is disabled");
                return;
            }

            var interval = TimeSpan.FromMinutes(double.TryParse(_configuration["Wallet:PayoutStatusIntervalMinutes"], out var m) && m > 0 ? m : DefaultIntervalMinutes);

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var service = scope.ServiceProvider.GetRequiredService<IWithdrawalService>();
                    int done = await service.ProcessPayoutsAsync(DateTimeOffset.UtcNow, stoppingToken);
                    if (done > 0) _logger.LogInformation("Payout status: settled {Count} withdrawals", done);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Payout status run failed");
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
