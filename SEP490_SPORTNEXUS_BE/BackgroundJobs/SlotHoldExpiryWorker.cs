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
    /// Định kỳ 30 giây trả về Available các ca giữ chỗ tạm đã quá hạn (người dùng bỏ trang thanh toán),
    /// interceptor ca sân sẽ báo SignalR "courtSlotsChanged" để giao diện người khác mở lại ca
    /// </summary>
    public class SlotHoldExpiryWorker : BackgroundService
    {
        private static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<SlotHoldExpiryWorker> _logger;

        public SlotHoldExpiryWorker(IServiceScopeFactory scopeFactory, ILogger<SlotHoldExpiryWorker> logger)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var service = scope.ServiceProvider.GetRequiredService<IBookingService>();
                    var now = DateTimeOffset.UtcNow;
                    int released = await service.ExpireSlotHoldsAsync(now);
                    if (released > 0) _logger.LogInformation("Slot hold expiry: released {Count} slots", released);
                    // Đơn chia tiền quá hạn góp: hủy sát giờ để màn đếm ngược nhận "statusChanged" ngay khi hết giờ
                    int expiredSplit = await service.ExpireUnpaidSplitBookingsAsync(now);
                    if (expiredSplit > 0) _logger.LogInformation("Split booking expiry: cancelled {Count} bookings", expiredSplit);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Slot hold expiry run failed");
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
