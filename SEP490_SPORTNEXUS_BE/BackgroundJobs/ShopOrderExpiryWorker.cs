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
    /// Định kỳ 30 phút tự hủy đơn mua tại sân PENDING / READY quá hạn giữ hàng (ShopService.OrderHoldHours), trả tồn kho và báo khách.
    /// Tắt bằng cấu hình Shop:OrderExpiryEnabled = false.
    /// </summary>
    public class ShopOrderExpiryWorker : BackgroundService
    {
        private static readonly TimeSpan Interval = TimeSpan.FromMinutes(30);

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IConfiguration _configuration;
        private readonly ILogger<ShopOrderExpiryWorker> _logger;

        public ShopOrderExpiryWorker(IServiceScopeFactory scopeFactory, IConfiguration configuration, ILogger<ShopOrderExpiryWorker> logger)
        {
            _scopeFactory = scopeFactory;
            _configuration = configuration;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (string.Equals(_configuration["Shop:OrderExpiryEnabled"], "false", StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogInformation("Shop order expiry worker is disabled");
                return;
            }

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var service = scope.ServiceProvider.GetRequiredService<IShopService>();
                    int expired = await service.ExpireStaleOrdersAsync(DateTimeOffset.UtcNow, stoppingToken);
                    if (expired > 0) _logger.LogInformation("Shop order expiry: cancelled {Count} orders", expired);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Shop order expiry run failed");
                }

                try
                {
                    await Task.Delay(Interval, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }
}
