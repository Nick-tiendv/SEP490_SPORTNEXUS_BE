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
    /// Định kỳ đánh dấu EXPIRED các lệnh nạp tiền PayOS quá hạn chưa thanh toán và báo cho người dùng.
    /// Cấu hình: Wallet:DepositExpiryEnabled (mặc định true), Wallet:DepositExpiryIntervalMinutes (mặc định 5), PayOS:DepositExpireMinutes (mặc định 15).
    /// </summary>
    public class DepositExpiryWorker : BackgroundService
    {
        private const double DefaultIntervalMinutes = 5;

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IConfiguration _configuration;
        private readonly ILogger<DepositExpiryWorker> _logger;

        public DepositExpiryWorker(IServiceScopeFactory scopeFactory, IConfiguration configuration, ILogger<DepositExpiryWorker> logger)
        {
            _scopeFactory = scopeFactory;
            _configuration = configuration;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (string.Equals(_configuration["Wallet:DepositExpiryEnabled"], "false", StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogInformation("Deposit expiry worker is disabled");
                return;
            }

            var interval = TimeSpan.FromMinutes(double.TryParse(_configuration["Wallet:DepositExpiryIntervalMinutes"], out var m) && m > 0 ? m : DefaultIntervalMinutes);

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var service = scope.ServiceProvider.GetRequiredService<IWalletService>();
                    int expired = await service.ExpirePendingDepositsAsync(DateTimeOffset.UtcNow, stoppingToken);
                    if (expired > 0) _logger.LogInformation("Deposit expiry: expired {Count} deposits", expired);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Deposit expiry run failed");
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
