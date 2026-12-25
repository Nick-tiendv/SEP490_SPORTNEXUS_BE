using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.BackgroundJobs
{
    /// <summary>Tự điều phối sân (Auto-Run) và phát hiện sự cố của các giải đang diễn ra: chạy mỗi 30 giây, và chạy ngay khi có trận vừa nhập kết quả</summary>
    public class AutoRunWorker : BackgroundService
    {
        private static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<AutoRunWorker> _logger;

        public AutoRunWorker(IServiceScopeFactory scopeFactory, ILogger<AutoRunWorker> logger)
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
                    int called = await scope.ServiceProvider.GetRequiredService<ITournamentService>().ProcessAutoRunAsync(DateTimeOffset.UtcNow);
                    if (called > 0) _logger.LogInformation("Auto-run: {Count} matches called / suggested", called);
                    int incidents = await scope.ServiceProvider.GetRequiredService<ITournamentService>().ProcessIncidentsAsync(DateTimeOffset.UtcNow);
                    if (incidents > 0) _logger.LogInformation("Tournament incidents: {Count} opened", incidents);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Auto-run failed");
                }

                try
                {
                    await AutoRunSignal.WaitAsync(Interval, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }
}
