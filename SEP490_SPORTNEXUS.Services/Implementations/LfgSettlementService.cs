using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Repositories.Repository;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Chốt tiền tạm giữ LFG cho chủ kèo sau giờ chơi (chạy định kỳ bởi LfgEscrowReleaseWorker).
    /// Người chơi đã check-in thì được chuyển ngay lúc check-in (CheckInService); job này lo phần người không đến.
    /// </summary>
    public class LfgSettlementService : ILfgSettlementService
    {
        /// <summary>Số giờ chờ sau khi ca sân kết thúc trước khi chuyển tiền cho chủ kèo (thời gian để người chơi báo cáo)</summary>
        private const int DefaultGraceHours = 2;
        private const int MaxCardsPerRun = 100;

        private readonly ApplicationDbContext _context;
        private readonly IWalletRepository _walletRepo;
        private readonly INotificationService _notificationService;
        private readonly IConfiguration _configuration;
        private readonly ILogger<LfgSettlementService> _logger;

        public LfgSettlementService(ApplicationDbContext context, IWalletRepository walletRepo, INotificationService notificationService,
            IConfiguration configuration, ILogger<LfgSettlementService> logger)
        {
            _context = context;
            _walletRepo = walletRepo;
            _notificationService = notificationService;
            _configuration = configuration;
            _logger = logger;
        }

        public async Task<int> ReleaseDueAsync(DateTimeOffset now, CancellationToken cancellationToken = default)
        {
            var graceHours = double.TryParse(_configuration["Lfg:EscrowReleaseGraceHours"], out var h) && h >= 0 ? h : DefaultGraceHours;
            var cutoff = now.ToUniversalTime().AddHours(-graceHours);

            var cardIds = await _context.LfgParticipants.AsNoTracking()
                .Where(p => !p.IsDeleted && p.Status == LfgParticipantStatus.ACCEPTED && p.PaymentStatus == PaymentStatus.HELD
                    && !p.LfgCard.IsDeleted && p.LfgCard.Status != LfgCardStatus.CANCELLED
                    && p.LfgCard.Booking.Status != BookingStatus.CANCELLED
                    && p.LfgCard.Booking.CourtSlot.EndTime <= cutoff
                    && !_context.SystemReports.Any(r => !r.IsDeleted
                        && (r.Status == ReportStatus.PENDING || r.Status == ReportStatus.OWNER_RESPONDED)
                        && (r.BookingId == p.LfgCard.BookingId || r.TargetObjectId == p.LfgCardId)))
                .Select(p => p.LfgCardId)
                .Distinct()
                .Take(MaxCardsPerRun)
                .ToListAsync(cancellationToken);

            int releasedTotal = 0;
            foreach (var cardId in cardIds)
            {
                cancellationToken.ThrowIfCancellationRequested();
                releasedTotal += await ReleaseCardAsync(cardId, cutoff, cancellationToken);
            }
            return releasedTotal;
        }

        private async Task<int> ReleaseCardAsync(Guid cardId, DateTimeOffset cutoff, CancellationToken cancellationToken)
        {
            _context.ChangeTracker.Clear();
            List<(Guid UserId, decimal Amount)> released = new();
            Guid hostId;

            using (var tx = await _context.Database.BeginTransactionAsync(cancellationToken))
            {
                try
                {
                    // Khóa dòng kèo: không chạy song song với hủy kèo / rời kèo / check-in
                    var card = await _context.LfgCards
                        .FromSqlInterpolated($"SELECT * FROM \"LfgCards\" WHERE \"Id\" = {cardId} FOR UPDATE")
                        .FirstOrDefaultAsync(cancellationToken);
                    if (card == null || card.IsDeleted || card.Status == LfgCardStatus.CANCELLED)
                    {
                        await tx.RollbackAsync(cancellationToken);
                        return 0;
                    }
                    hostId = card.HostId;

                    var booking = await _context.Bookings.AsNoTracking()
                        .Where(b => b.Id == card.BookingId)
                        .Select(b => new { b.Status, b.CourtSlot.EndTime })
                        .FirstAsync(cancellationToken);
                    if (booking.Status == BookingStatus.CANCELLED || booking.EndTime > cutoff)
                    {
                        await tx.RollbackAsync(cancellationToken);
                        return 0;
                    }

                    // Đang có báo cáo chưa xử lý về kèo / đơn đặt sân -> giữ tiền tới khi Admin xử lý xong
                    bool hasOpenReport = await _context.SystemReports.AnyAsync(r => !r.IsDeleted
                        && (r.Status == ReportStatus.PENDING || r.Status == ReportStatus.OWNER_RESPONDED)
                        && (r.BookingId == card.BookingId || r.TargetObjectId == card.Id), cancellationToken);
                    if (hasOpenReport)
                    {
                        await tx.RollbackAsync(cancellationToken);
                        return 0;
                    }

                    var participants = await _context.LfgParticipants
                        .Where(p => p.LfgCardId == cardId && !p.IsDeleted && p.UserId != null
                            && p.Status == LfgParticipantStatus.ACCEPTED && p.PaymentStatus == PaymentStatus.HELD)
                        .ToListAsync(cancellationToken);
                    if (participants.Count == 0)
                    {
                        await tx.RollbackAsync(cancellationToken);
                        return 0;
                    }

                    // Khóa trước tất cả ví liên quan theo cùng thứ tự để tránh deadlock
                    await _walletRepo.GetOrCreateWalletsForUpdateAsync(participants.Select(p => p.UserId!.Value).Append(card.HostId));
                    foreach (var p in participants)
                    {
                        if (await LfgEscrowHelper.ReleaseAsync(_context, _walletRepo, _logger, p, card))
                            released.Add((p.UserId!.Value, p.AmountPaid));
                    }

                    await _context.SaveChangesAsync(cancellationToken);
                    await tx.CommitAsync(cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    await tx.RollbackAsync(CancellationToken.None);
                    throw;
                }
                catch (Exception ex)
                {
                    await tx.RollbackAsync(CancellationToken.None);
                    _logger.LogError(ex, "Release LFG escrow for card {CardId} failed", cardId);
                    return 0;
                }
            }

            _logger.LogInformation("Released LFG escrow for card {CardId}: {Count} participants, {Amount} total", cardId, released.Count, released.Sum(r => r.Amount));
            await NotifyAsync(hostId, cardId, released);
            return released.Count;
        }

        private async Task NotifyAsync(Guid hostId, Guid cardId, List<(Guid UserId, decimal Amount)> released)
        {
            // Thông báo là phụ: lỗi gửi thông báo không làm hỏng việc chuyển tiền
            var total = released.Sum(r => r.Amount);
            var targets = released.Where(r => r.Amount > 0)
                .Select(r => (r.UserId, Body: $"Kèo bạn tham gia đã kết thúc. Khoản {r.Amount:N0} Điểm tạm giữ đã được tính vào tiền sân và sẽ chuyển cho chủ sân."))
                .ToList();
            if (total > 0)
                targets.Add((hostId, $"Bạn được hoàn {total:N0} Điểm tiền sân do {released.Count(r => r.Amount > 0)} người tham gia kèo đã góp phần của họ."));

            foreach (var (userId, body) in targets)
            {
                try
                {
                    await _notificationService.SendAndLogNotificationAsync(userId, "Đã chốt tiền kèo", body, "LFG", NotificationReferenceTypes.LfgCard, cardId);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Send LFG release notification for card {CardId} failed for user {UserId}", cardId, userId);
                }
            }
        }
    }
}
