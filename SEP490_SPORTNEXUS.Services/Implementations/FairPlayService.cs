using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Socials;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.System;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Fair Play của người chơi: lịch sử điểm, danh sách trận đang chờ mình đánh giá, và các việc định kỳ
    /// (nhắc đánh giá, phạt không đến, chốt điểm theo đánh giá khi hết hạn, tự hồi điểm dưới 40). Luật điểm: xem FairPlayRules
    /// </summary>
    public class FairPlayService : IFairPlayService
    {
        public const string ContextLfg = "LFG";
        public const string ContextBooking = "BOOKING";
        private const int BatchSize = 100;
        /// <summary>Chỉ xử lý trận kết thúc trong khoảng này (không xử lý lại dữ liệu quá cũ)</summary>
        private static readonly TimeSpan LookBack = TimeSpan.FromDays(7);
        /// <summary>Chờ sau giờ kết thúc rồi mới phạt không đến (phòng chủ sân check-in muộn)</summary>
        private static readonly TimeSpan NoShowGrace = TimeSpan.FromMinutes(30);

        private readonly ApplicationDbContext _context;
        private readonly IConfiguration _configuration;
        private readonly INotificationService _notificationService;
        private readonly ILogger<FairPlayService> _logger;

        public FairPlayService(ApplicationDbContext context, IConfiguration configuration, INotificationService notificationService, ILogger<FairPlayService> logger)
        {
            _context = context;
            _configuration = configuration;
            _notificationService = notificationService;
            _logger = logger;
        }

        /// <summary>Hạn đánh giá sau khi trận kết thúc: FairPlay:RatingWindowHours (mặc định 24)</summary>
        public static TimeSpan RatingWindow(IConfiguration configuration) =>
            TimeSpan.FromHours(int.TryParse(configuration["FairPlay:RatingWindowHours"], out var h) && h >= 1 && h <= 168 ? h : 24);

        /// <summary>
        /// Những người đã check-in của một trận. Kèo LFG: người nhận suất + chủ kèo (check-in bằng vé của đơn đặt sân);
        /// đơn đặt sân: những người góp tiền trong đơn. Trả về null nếu không tìm thấy trận
        /// </summary>
        internal static async Task<(string Type, DateTimeOffset Start, DateTimeOffset End, HashSet<Guid> CheckedIn)?> GetContextAsync(ApplicationDbContext context, Guid contextId)
        {
            var card = await context.LfgCards.AsNoTracking().Where(c => c.Id == contextId && !c.IsDeleted)
                .Select(c => new { c.BookingId, c.Booking.CourtSlot.StartTime, c.Booking.CourtSlot.EndTime }).FirstOrDefaultAsync();
            if (card != null)
            {
                var users = await context.LfgParticipants.AsNoTracking()
                    .Where(p => p.LfgCardId == contextId && !p.IsDeleted && p.IsCheckedIn && p.UserId != null).Select(p => p.UserId!.Value)
                    .Union(context.BookingParticipants.AsNoTracking().Where(p => p.BookingId == card.BookingId && !p.IsDeleted && p.IsCheckedIn).Select(p => p.UserId))
                    .ToListAsync();
                return (ContextLfg, card.StartTime, card.EndTime, users.ToHashSet());
            }
            var booking = await context.Bookings.AsNoTracking().Where(b => b.Id == contextId && !b.IsDeleted)
                .Select(b => new { b.CourtSlot.StartTime, b.CourtSlot.EndTime }).FirstOrDefaultAsync();
            if (booking == null) return null;
            var bookingUsers = await context.BookingParticipants.AsNoTracking()
                .Where(p => p.BookingId == contextId && !p.IsDeleted && p.IsCheckedIn).Select(p => p.UserId).ToListAsync();
            return (ContextBooking, booking.StartTime, booking.EndTime, bookingUsers.ToHashSet());
        }

        // =========================================================================
        // NGƯỜI CHƠI
        // =========================================================================

        public async Task<ApiResponse<FairPlayHistoryResponse?>> GetMyHistoryAsync(Guid userId, int page, int pageSize)
        {
            page = page < 1 ? 1 : page;
            pageSize = pageSize < 1 ? 20 : Math.Min(pageSize, 100);
            var account = await _context.Accounts.AsNoTracking().Where(a => a.Id == userId)
                .Select(a => new { a.FairPlayScore, a.IsClaimBanned, a.ClaimBanReason, a.ClaimBannedUntil }).FirstOrDefaultAsync();
            if (account == null) return new ApiResponse<FairPlayHistoryResponse?> { StatusCode = 404, Message = "Không tìm thấy tài khoản", Data = null };

            var query = _context.FairPlayAdjustments.AsNoTracking().Where(a => a.UserId == userId && !a.IsDeleted);
            int total = await query.CountAsync();
            var items = await query.OrderByDescending(a => a.CreatedAt).Skip((page - 1) * pageSize).Take(pageSize)
                .Select(a => new FairPlayHistoryItemResponse
                {
                    Id = a.Id, Delta = a.Delta, ScoreAfter = a.ScoreAfter, Source = a.Source, Reason = a.Reason, ReferenceId = a.ReferenceId, CreatedAt = a.CreatedAt
                }).ToListAsync();

            var ratings = _context.FairPlayRatings.AsNoTracking().Where(r => r.RevieweeId == userId && !r.IsDeleted && !r.IsHidden);
            var min = await FairPlayRules.GetMinClaimScoreAsync(_context);
            var banned = account.IsClaimBanned && (account.ClaimBannedUntil == null || account.ClaimBannedUntil > DateTimeOffset.UtcNow);
            return new ApiResponse<FairPlayHistoryResponse?>
            {
                StatusCode = 200,
                Message = "Success",
                Data = new FairPlayHistoryResponse
                {
                    FairPlayScore = account.FairPlayScore,
                    MinClaimScore = min,
                    RecoveryCap = FairPlayRules.RecoveryCap,
                    IsLfgBlocked = banned || account.FairPlayScore < min,
                    ClaimBanReason = banned ? account.ClaimBanReason : null,
                    ClaimBannedUntil = banned ? account.ClaimBannedUntil : null,
                    RatingCount = await ratings.CountAsync(),
                    AverageRating = await ratings.AverageAsync(r => (double?)r.Score) is double avg ? Math.Round(avg, 2) : null,
                    History = new PagedResponse<FairPlayHistoryItemResponse> { Page = page, PageSize = pageSize, TotalItems = total, Items = items }
                }
            };
        }

        /// <summary>Các đánh giá Fair Play mình đã chấm cho người khác (mới nhất trước), kèm thông tin trận</summary>
        public async Task<ApiResponse<PagedResponse<MyGivenRatingResponse>?>> GetMyGivenRatingsAsync(Guid userId, int page, int pageSize)
        {
            page = page < 1 ? 1 : page;
            pageSize = pageSize < 1 ? 20 : Math.Min(pageSize, 100);
            var query = _context.FairPlayRatings.AsNoTracking().Where(r => r.ReviewerId == userId && !r.IsDeleted);
            int total = await query.CountAsync();
            var items = await query.OrderByDescending(r => r.CreatedAt).Skip((page - 1) * pageSize).Take(pageSize)
                .Select(r => new MyGivenRatingResponse
                {
                    Id = r.Id, RevieweeId = r.RevieweeId, RevieweeName = r.Reviewee.FullName, RevieweeAvatarUrl = r.Reviewee.AvatarUrl,
                    ContextId = r.ContextId, Score = r.Score, Comment = r.Comment, IsHidden = r.IsHidden, HiddenReason = r.HiddenReason, CreatedAt = r.CreatedAt
                }).ToListAsync();

            var ids = items.Select(i => i.ContextId).Distinct().ToList();
            var lfg = await _context.LfgCards.AsNoTracking().Where(c => ids.Contains(c.Id))
                .Select(c => new { c.Id, Facility = c.Booking.CourtSlot.Court.Facility.Name, Court = c.Booking.CourtSlot.Court.Name, Sport = c.Booking.CourtSlot.Court.Category.Name, c.Booking.CourtSlot.StartTime, c.Booking.CourtSlot.EndTime })
                .ToDictionaryAsync(c => c.Id);
            var bookings = await _context.Bookings.AsNoTracking().Where(b => ids.Contains(b.Id))
                .Select(b => new { b.Id, Facility = b.CourtSlot.Court.Facility.Name, Court = b.CourtSlot.Court.Name, Sport = b.CourtSlot.Court.Category.Name, b.CourtSlot.StartTime, b.CourtSlot.EndTime })
                .ToDictionaryAsync(b => b.Id);
            foreach (var item in items)
            {
                if (lfg.TryGetValue(item.ContextId, out var c))
                {
                    item.ContextType = ContextLfg; item.FacilityName = c.Facility; item.CourtName = c.Court; item.SportName = c.Sport; item.StartTime = c.StartTime; item.EndTime = c.EndTime;
                }
                else if (bookings.TryGetValue(item.ContextId, out var b))
                {
                    item.ContextType = ContextBooking; item.FacilityName = b.Facility; item.CourtName = b.Court; item.SportName = b.Sport; item.StartTime = b.StartTime; item.EndTime = b.EndTime;
                }
            }
            return new ApiResponse<PagedResponse<MyGivenRatingResponse>?>
            {
                StatusCode = 200,
                Message = total == 0 ? "Bạn chưa đánh giá người chơi nào" : "Success",
                Data = new PagedResponse<MyGivenRatingResponse> { Page = page, PageSize = pageSize, TotalItems = total, Items = items }
            };
        }

        /// <summary>Các trận mình đã check-in, đang trong hạn đánh giá, còn người cùng chơi chưa được mình đánh giá</summary>
        public async Task<ApiResponse<List<PendingRatingResponse>>> GetPendingRatingsAsync(Guid userId)
        {
            var now = DateTimeOffset.UtcNow;
            var from = now - RatingWindow(_configuration);

            var lfgIds = await _context.LfgParticipants.AsNoTracking()
                .Where(p => p.UserId == userId && p.IsCheckedIn && !p.IsDeleted && !p.LfgCard.IsDeleted
                    && p.LfgCard.Booking.CourtSlot.StartTime <= now && p.LfgCard.Booking.CourtSlot.EndTime >= from)
                .Select(p => p.LfgCardId)
                .Union(_context.LfgCards.AsNoTracking().Where(c => !c.IsDeleted && c.HostId == userId
                    && c.Booking.CourtSlot.StartTime <= now && c.Booking.CourtSlot.EndTime >= from
                    && c.Booking.Participants.Any(p => p.UserId == userId && p.IsCheckedIn && !p.IsDeleted)).Select(c => c.Id))
                .ToListAsync();
            // Đơn đặt sân thường (không phải đơn của kèo LFG) có nhiều người góp tiền
            var bookingIds = await _context.BookingParticipants.AsNoTracking()
                .Where(p => p.UserId == userId && p.IsCheckedIn && !p.IsDeleted && !p.Booking.IsDeleted
                    && p.Booking.CourtSlot.StartTime <= now && p.Booking.CourtSlot.EndTime >= from
                    && !_context.LfgCards.Any(c => c.BookingId == p.BookingId))
                .Select(p => p.BookingId).Distinct().ToListAsync();

            var settled = await _context.FairPlayContextSettlements.AsNoTracking()
                .Where(s => s.RatingsSettledAt != null && (lfgIds.Contains(s.ContextId) || bookingIds.Contains(s.ContextId)))
                .Select(s => s.ContextId).ToListAsync();
            var rated = await _context.FairPlayRatings.AsNoTracking()
                .Where(r => r.ReviewerId == userId && !r.IsDeleted && (lfgIds.Contains(r.ContextId) || bookingIds.Contains(r.ContextId)))
                .Select(r => new { r.ContextId, r.RevieweeId }).ToListAsync();

            var result = new List<PendingRatingResponse>();
            foreach (var contextId in lfgIds.Concat(bookingIds).Except(settled))
            {
                var ctx = await GetContextAsync(_context, contextId);
                if (ctx == null) continue;
                var targets = ctx.Value.CheckedIn.Where(u => u != userId && !rated.Any(r => r.ContextId == contextId && r.RevieweeId == u)).ToList();
                if (targets.Count == 0) continue;

                var info = ctx.Value.Type == ContextLfg
                    ? await _context.LfgCards.AsNoTracking().Where(c => c.Id == contextId).Select(c => new { FacilityId = c.Booking.CourtSlot.Court.FacilityId, Facility = c.Booking.CourtSlot.Court.Facility.Name, Court = c.Booking.CourtSlot.Court.Name, Sport = c.Booking.CourtSlot.Court.Category.Name }).FirstAsync()
                    : await _context.Bookings.AsNoTracking().Where(b => b.Id == contextId).Select(b => new { FacilityId = b.CourtSlot.Court.FacilityId, Facility = b.CourtSlot.Court.Facility.Name, Court = b.CourtSlot.Court.Name, Sport = b.CourtSlot.Court.Category.Name }).FirstAsync();
                var people = await _context.Accounts.AsNoTracking().Where(a => targets.Contains(a.Id))
                    .Select(a => new PendingRatingUserResponse { UserId = a.Id, FullName = a.FullName, AvatarUrl = a.AvatarUrl }).ToListAsync();
                result.Add(new PendingRatingResponse
                {
                    ContextId = contextId,
                    ContextType = ctx.Value.Type,
                    FacilityId = info.FacilityId,
                    FacilityName = info.Facility,
                    CourtName = info.Court,
                    SportName = info.Sport,
                    StartTime = ctx.Value.Start,
                    EndTime = ctx.Value.End,
                    RatingDeadline = ctx.Value.End + RatingWindow(_configuration),
                    Players = people
                });
            }
            return new ApiResponse<List<PendingRatingResponse>>
            {
                StatusCode = 200,
                Message = result.Count == 0 ? "Không có trận nào đang chờ bạn đánh giá" : "Success",
                Data = result.OrderBy(r => r.RatingDeadline).ToList()
            };
        }

        // =========================================================================
        // VIỆC ĐỊNH KỲ
        // =========================================================================

        public async Task<int> ProcessDueAsync(DateTimeOffset now, CancellationToken ct = default)
        {
            int done = 0;
            done += await SafeRunAsync(() => SendRatingRemindersAsync(now, ct), "rating reminders");
            done += await SafeRunAsync(() => PenalizeNoShowsAsync(now, ct), "no-show penalties");
            done += await SafeRunAsync(() => SettleRatingsAsync(now, ct), "rating settlement");
            done += await SafeRunAsync(() => RecoverScoresAsync(now, ct), "score recovery");
            return done;
        }

        private async Task<int> SafeRunAsync(Func<Task<int>> run, string name)
        {
            try { return await run(); }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                _context.ChangeTracker.Clear();
                _logger.LogError(ex, "Fair Play job {Job} failed", name);
                return 0;
            }
        }

        private async Task<FairPlayContextSettlement> GetOrAddSettlementAsync(Guid contextId, string type)
        {
            var s = await _context.FairPlayContextSettlements.FirstOrDefaultAsync(x => x.ContextId == contextId);
            if (s == null)
            {
                s = new FairPlayContextSettlement { Id = Guid.NewGuid(), ContextId = contextId, ContextType = type };
                _context.FairPlayContextSettlements.Add(s);
            }
            return s;
        }

        /// <summary>Trận vừa kết thúc có từ 2 người check-in trở lên: nhắc mọi người đánh giá nhau trước khi hết hạn</summary>
        private async Task<int> SendRatingRemindersAsync(DateTimeOffset now, CancellationToken ct)
        {
            var from = now - RatingWindow(_configuration);
            var lfg = await _context.LfgCards.AsNoTracking()
                .Where(c => !c.IsDeleted && c.Status != LfgCardStatus.CANCELLED && c.Booking.CourtSlot.EndTime <= now && c.Booking.CourtSlot.EndTime > from
                    && !_context.FairPlayContextSettlements.Any(s => s.ContextId == c.Id && s.ReminderSentAt != null))
                .Select(c => c.Id).Take(BatchSize).ToListAsync(ct);
            var bookings = await _context.Bookings.AsNoTracking()
                .Where(b => !b.IsDeleted && b.Status == BookingStatus.CHECKED_IN && b.CourtSlot.EndTime <= now && b.CourtSlot.EndTime > from
                    && !_context.LfgCards.Any(c => c.BookingId == b.Id)
                    && b.Participants.Count(p => p.IsCheckedIn && !p.IsDeleted) >= 2
                    && !_context.FairPlayContextSettlements.Any(s => s.ContextId == b.Id && s.ReminderSentAt != null))
                .Select(b => b.Id).Take(BatchSize).ToListAsync(ct);

            int sent = 0;
            foreach (var (id, type) in lfg.Select(x => (x, ContextLfg)).Concat(bookings.Select(x => (x, ContextBooking))))
            {
                var ctx = await GetContextAsync(_context, id);
                var s = await GetOrAddSettlementAsync(id, type);
                s.ReminderSentAt = now;
                await _context.SaveChangesAsync(ct);
                if (ctx == null || ctx.Value.CheckedIn.Count < 2) continue;
                var deadline = ctx.Value.End + RatingWindow(_configuration);
                foreach (var userId in ctx.Value.CheckedIn)
                {
                    await NotifyAsync(userId, "Đánh giá người chơi cùng trận",
                        $"Trận của bạn đã kết thúc. Hãy đánh giá tinh thần thi đấu của những người chơi cùng trước {VietnamTime.Format(deadline)}.",
                        type == ContextLfg ? NotificationTypes.Lfg : NotificationTypes.Booking,
                        type == ContextLfg ? NotificationReferenceTypes.LfgCard : NotificationReferenceTypes.Booking, id);
                }
                sent++;
            }
            return sent;
        }

        /// <summary>
        /// Kèo LFG đã kết thúc: người đã vào kèo (kể cả chủ kèo) mà không check-in bị trừ 10 điểm. Bỏ qua kèo không ai check-in
        /// (cơ sở không dùng check-in nên không xác định được ai vắng)
        /// </summary>
        private async Task<int> PenalizeNoShowsAsync(DateTimeOffset now, CancellationToken ct)
        {
            var until = now - NoShowGrace;
            var since = now - LookBack;
            var cardIds = await _context.LfgCards.AsNoTracking()
                .Where(c => !c.IsDeleted && c.Status != LfgCardStatus.CANCELLED && c.Booking.Status != BookingStatus.CANCELLED
                    && c.Booking.CourtSlot.EndTime <= until && c.Booking.CourtSlot.EndTime > since
                    && !_context.FairPlayContextSettlements.Any(s => s.ContextId == c.Id && s.NoShowProcessedAt != null))
                .Select(c => c.Id).Take(BatchSize).ToListAsync(ct);

            int count = 0;
            foreach (var cardId in cardIds)
            {
                var card = await _context.LfgCards.AsNoTracking().Where(c => c.Id == cardId).Select(c => new { c.HostId, c.BookingId, c.SideSize }).FirstAsync(ct);
                var participants = await _context.LfgParticipants.AsNoTracking()
                    .Where(p => p.LfgCardId == cardId && !p.IsDeleted && p.UserId != null && p.Status == LfgParticipantStatus.ACCEPTED)
                    .Select(p => new { UserId = p.UserId!.Value, p.IsCheckedIn, p.InvitedById }).ToListAsync(ct);
                bool hostCheckedIn = await _context.BookingParticipants.AnyAsync(p => p.BookingId == card.BookingId && p.UserId == card.HostId && p.IsCheckedIn && !p.IsDeleted, ct);

                bool anyCheckedIn = hostCheckedIn || participants.Any(p => p.IsCheckedIn);
                var s = await GetOrAddSettlementAsync(cardId, ContextLfg);
                s.NoShowProcessedAt = now;
                if (anyCheckedIn)
                {
                    var absent = participants.Where(p => !p.IsCheckedIn)
                        .Select(p => (Target: LfgRules.Representative(card.SideSize, p.UserId, p.InvitedById), Who: p.UserId)).ToList();
                    if (!hostCheckedIn) absent.Add((card.HostId, card.HostId));
                    foreach (var a in absent)
                    {
                        var applied = await FairPlayRules.ApplyAsync(_context, a.Target, FairPlayRules.NoShowPenalty, FairPlayRules.SourceNoShow,
                            a.Target == a.Who ? "Không đến check-in kèo LFG" : "Người trong nhóm bạn đại diện không đến check-in kèo LFG", cardId);
                        if (applied != 0)
                            await NotifyAsync(a.Target, "Bị trừ điểm Fair Play",
                                (a.Target == a.Who ? "Bạn không check-in kèo đã tham gia" : "Một người trong nhóm bạn đại diện không check-in kèo")
                                + $" nên bị trừ {Math.Abs(applied):0.##} điểm Fair Play.", NotificationTypes.Lfg, NotificationReferenceTypes.LfgCard, cardId);
                        count++;
                    }
                }
                await _context.SaveChangesAsync(ct);
            }
            return count;
        }

        /// <summary>
        /// Hết hạn đánh giá: mỗi người được cộng / trừ tổng điểm các phiếu nhận được trong trận (một lần cho cả trận). Phiếu của tài khoản mới
        /// (chơi dưới 5 trận) chỉ tính 1/3. Rớt quá 10 điểm (nghi review bombing) thì chưa trừ, tạo ticket PENDING cho Admin xem xét
        /// </summary>
        private async Task<int> SettleRatingsAsync(DateTimeOffset now, CancellationToken ct)
        {
            var window = RatingWindow(_configuration);
            var since = now - LookBack - window;
            var contextIds = await _context.FairPlayRatings.AsNoTracking()
                .Where(r => !r.IsDeleted && r.CreatedAt > since
                    && !_context.FairPlayContextSettlements.Any(s => s.ContextId == r.ContextId && s.RatingsSettledAt != null))
                .Select(r => r.ContextId).Distinct().Take(BatchSize).ToListAsync(ct);

            int count = 0;
            foreach (var contextId in contextIds)
            {
                var ctx = await GetContextAsync(_context, contextId);
                if (ctx == null || ctx.Value.End + window > now) continue;

                var ratings = await _context.FairPlayRatings.AsNoTracking()
                    .Where(r => r.ContextId == contextId && !r.IsDeleted && !r.IsHidden)
                    .Select(r => new { r.RevieweeId, r.ReviewerId, r.Score }).ToListAsync(ct);
                var reviewerMatches = await FairPlayRules.PlayedMatchesAsync(_context, ratings.Select(r => r.ReviewerId).Distinct().ToList(), ct);

                // Kèo đối kháng: điểm của người đi cùng nhóm tính cho người đại diện
                Dictionary<Guid, Guid> representative = new();
                if (ctx.Value.Type == ContextLfg)
                {
                    var sideSize = await _context.LfgCards.Where(c => c.Id == contextId).Select(c => c.SideSize).FirstAsync(ct);
                    if (sideSize.HasValue)
                        representative = await _context.LfgParticipants.AsNoTracking()
                            .Where(p => p.LfgCardId == contextId && p.UserId != null && p.InvitedById != null)
                            .ToDictionaryAsync(p => p.UserId!.Value, p => p.InvitedById!.Value, ct);
                }

                foreach (var g in ratings.GroupBy(r => representative.TryGetValue(r.RevieweeId, out var rep) ? rep : r.RevieweeId))
                {
                    double avg = g.Average(r => r.Score);
                    var delta = Math.Round(g.Sum(r => FairPlayRules.VoteDelta(r.Score) * FairPlayRules.VoteWeight(reviewerMatches.GetValueOrDefault(r.ReviewerId))), 2);
                    if (delta < -FairPlayRules.ReviewBombingThreshold)
                    {
                        HoldForReview(g.Key, contextId, delta, avg, g.Count());
                        await NotifyAsync(g.Key, "Điểm Fair Play đang được xem xét",
                            $"Trận vừa qua bạn nhận nhiều đánh giá thấp (trung bình {avg:0.##} sao, {g.Count()} lượt). Hệ thống tạm chưa trừ điểm và chuyển Admin xem xét lại.",
                            NotificationTypes.Review, null, contextId);
                        count++;
                        continue;
                    }
                    var applied = await FairPlayRules.ApplyAsync(_context, g.Key, delta, FairPlayRules.SourceRating,
                        $"Đánh giá trung bình {avg:0.##} sao từ {g.Count()} lượt trong trận", contextId);
                    if (applied != 0)
                        await NotifyAsync(g.Key, applied > 0 ? "Được cộng điểm Fair Play" : "Bị trừ điểm Fair Play",
                            $"Trận vừa qua bạn được đánh giá trung bình {avg:0.##} sao nên được {(applied > 0 ? "cộng" : "trừ")} {Math.Abs(applied):0.##} điểm Fair Play.",
                            NotificationTypes.Review, null, contextId);
                    count++;
                }

                var s = await GetOrAddSettlementAsync(contextId, ctx.Value.Type);
                s.RatingsSettledAt = now;
                await _context.SaveChangesAsync(ct);
            }
            return count;
        }

        /// <summary>Ticket tự động cho Admin: điểm Fair Play bị treo (chưa trừ) chờ xem xét. Người bị đánh giá đứng tên để theo dõi ticket</summary>
        private void HoldForReview(Guid userId, Guid contextId, decimal delta, double avg, int votes) =>
            _context.SystemReports.Add(new SystemReport
            {
                Id = Guid.NewGuid(), ReporterId = userId, TargetType = ReportTargetType.USER, TargetUserId = userId, TargetObjectId = contextId,
                Reason = "Nghi vấn review bombing Fair Play",
                Description = $"Hệ thống tự tạo: người chơi nhận {votes} lượt đánh giá trong 1 trận (trung bình {avg:0.##} sao), tổng {delta:0.##} điểm Fair Play "
                    + $"(đã tính trọng số), vượt ngưỡng rớt {FairPlayRules.ReviewBombingThreshold:0} điểm. Điểm chưa bị trừ. "
                    + "Admin xử lý RESOLVE_NO_REFUND để xác nhận trừ điểm, REJECT để bỏ (không trừ).",
                Status = ReportStatus.PENDING, PendingFairPlayDelta = delta
            });

        /// <summary>Điểm dưới 40: mỗi ngày tự hồi 1 điểm (tối đa tới 40)</summary>
        private async Task<int> RecoverScoresAsync(DateTimeOffset now, CancellationToken ct)
        {
            var dayAgo = now.AddDays(-1);
            var userIds = await _context.Accounts.AsNoTracking()
                .Where(a => !a.IsDeleted && a.RoleId != RoleIds.Admin && a.FairPlayScore < FairPlayRules.RecoveryCap
                    && !_context.FairPlayAdjustments.Any(x => x.UserId == a.Id && x.Source == FairPlayRules.SourceRecovery && x.CreatedAt > dayAgo))
                .Select(a => a.Id).Take(500).ToListAsync(ct);
            foreach (var id in userIds)
                await FairPlayRules.ApplyAsync(_context, id, FairPlayRules.RecoveryPerDay, FairPlayRules.SourceRecovery, "Tự hồi điểm mỗi ngày (tối đa 40)", maxScore: FairPlayRules.RecoveryCap);
            if (userIds.Count > 0) await _context.SaveChangesAsync(ct);
            return userIds.Count;
        }

        private async Task NotifyAsync(Guid userId, string title, string body, string type, string? referenceType, Guid? referenceId)
        {
            try { await _notificationService.SendAndLogNotificationAsync(userId, title, body, type, referenceType, referenceId); }
            catch (Exception ex) { _logger.LogWarning(ex, "Fair Play notification to {UserId} failed", userId); }
        }
    }
}
