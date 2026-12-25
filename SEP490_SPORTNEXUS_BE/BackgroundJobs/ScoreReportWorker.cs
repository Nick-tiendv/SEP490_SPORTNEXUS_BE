using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.BackgroundJobs
{
    /// <summary>Định kỳ 30 giây chốt các tỉ số 2 bên tự báo đã quá hạn xác nhận (mặc định 5 phút; TournamentWorker chạy 5 phút / lần nên quá thưa)</summary>
    public class ScoreReportWorker : BackgroundService
    {
        private static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<ScoreReportWorker> _logger;

        public ScoreReportWorker(IServiceScopeFactory scopeFactory, ILogger<ScoreReportWorker> logger)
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
                    int closed = await scope.ServiceProvider.GetRequiredService<ITournamentService>().ProcessScoreReportsAsync(DateTimeOffset.UtcNow);
                    if (closed > 0) _logger.LogInformation("Score reports: processed {Count} overdue reports", closed);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Score report run failed");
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
