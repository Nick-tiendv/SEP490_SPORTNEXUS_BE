using SEP490_SPORTNEXUS_BE.Services.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Repository;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Bookings;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Socials;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    public class CheckInService : ICheckInService
    {
        private readonly ApplicationDbContext _context;
        private readonly IWalletRepository _walletRepo;
        private readonly ILogger<CheckInService> _logger;
        private readonly IConfiguration _configuration;

        public CheckInService(ApplicationDbContext context, IWalletRepository walletRepo, ILogger<CheckInService> logger, IConfiguration configuration)
        {
            _context = context;
            _walletRepo = walletRepo;
            _logger = logger;
            _configuration = configuration;
        }


        public async Task<ApiResponse<object?>> ScanQrCodeAsync(Guid ownerId, Guid facilityId, string qrCode)
        {
            if (string.IsNullOrWhiteSpace(qrCode))
            {
                return new ApiResponse<object?> { StatusCode = 400, Message = "Mã QR không được để trống." };
            }

            // Chỉ chủ của cơ sở mới được check-in tại cơ sở đó
            bool ownsFacility = await _context.Facilities.AnyAsync(f => f.Id == facilityId && f.OwnerId == ownerId && !f.IsDeleted);
            if (!ownsFacility)
                return new ApiResponse<object?> { StatusCode = 403, Message = "Bạn không phải chủ của cơ sở này nên không thể check-in tại đây." };

            qrCode = qrCode.Trim();
            using var tx = await _context.Database.BeginTransactionAsync();
            try {
                // 1. Check BookingParticipants: mã QR tĩnh lưu trong DB, hoặc mã động TICKET_{participantId}_{khung 30s}_{chữ ký}
                var bookingQuery = _context.BookingParticipants
                    .Include(x => x.Booking)
                        .ThenInclude(b => b.CourtSlot)
                            .ThenInclude(s => s.Court);
                BookingParticipant? bp;
                if (QrTokens.TryParseDynamic(qrCode, out var participantId, out var window, out var signature))
                {
                    bp = await bookingQuery.FirstOrDefaultAsync(x => x.Id == participantId);
                    if (bp == null || string.IsNullOrEmpty(bp.QrCode)
                        || !QrTokens.VerifyDynamic(bp.Id, bp.QrCode, window, signature, BookingService.QrSigningKey(_configuration)))
                        return new ApiResponse<object?> { StatusCode = 400, Message = "Mã QR không hợp lệ hoặc đã hết hạn, vui lòng mở lại vé trên ứng dụng." };
                }
                else
                {
                    bp = await bookingQuery.FirstOrDefaultAsync(x => x.QrCode == qrCode);
                }

                if (bp != null) {
                    if (bp.Booking.Status == Repositories.Enums.BookingStatus.CANCELLED || bp.IsDeleted)
                        return new ApiResponse<object?> { StatusCode = 400, Message = "Đơn đặt sân này đã bị hủy, không thể check-in!" };
                    if (bp.Booking.Status == Repositories.Enums.BookingStatus.PENDING)
                        return new ApiResponse<object?> { StatusCode = 400, Message = "Đơn chia tiền chưa góp đủ, chưa thể check-in!" };

                    if (bp.Booking.CourtSlot?.Court != null && bp.Booking.CourtSlot.Court.FacilityId != facilityId)
                        return new ApiResponse<object?> { StatusCode = 400, Message = "Vé đặt sân này không thuộc cụm sân hiện tại!" };

                    if (bp.IsCheckedIn) return new ApiResponse<object?> { StatusCode = 400, Message = "Vé cá nhân này đã được điểm danh!" };
                    var timeError = await CheckTimeWindowAsync(_context, bp.Booking.CourtSlot!.StartTime, bp.Booking.CourtSlot.EndTime);
                    if (timeError != null) return new ApiResponse<object?> { StatusCode = 400, Message = timeError };
                    if (await IsSessionEndedAsync(_context, bp.BookingId)) return new ApiResponse<object?> { StatusCode = 400, Message = SessionEndedMessage };
                    bp.IsCheckedIn = true;
                    _context.BookingParticipants.Update(bp);

                    if (bp.Booking.Status == Repositories.Enums.BookingStatus.PAID)
                    {
                        bp.Booking.Status = Repositories.Enums.BookingStatus.CHECKED_IN;
                        _context.Bookings.Update(bp.Booking);
                    }

                    _context.CheckInLogs.Add(new CheckInLog { Id = Guid.NewGuid(), FacilityId = facilityId, BookingParticipantId = bp.Id, ScannedById = ownerId });
                    var hostCard = await _context.LfgCards.AsNoTracking().Where(c => c.BookingId == bp.BookingId && c.HostId == bp.UserId && c.Status != Repositories.Enums.LfgCardStatus.CANCELLED && !c.IsDeleted)
                        .Select(c => new { c.Id, c.SideSize }).FirstOrDefaultAsync();
                    var hostLateNote = hostCard == null ? "" : await PenalizeLateAsync(bp.UserId, hostCard.Id, hostCard.SideSize, null, bp.Booking.CourtSlot.StartTime);
                    await _context.SaveChangesAsync(); await tx.CommitAsync();
                    return new ApiResponse<object?> { StatusCode = 200, Message = "Check-in Booking thành công!" + hostLateNote, Data = await TicketHolderAsync(bp.UserId, "BOOKING") };
                }

                // 2. Check LfgParticipants
                var lp = await _context.LfgParticipants
                    .Include(x => x.LfgCard)
                        .ThenInclude(c => c.Booking)
                            .ThenInclude(b => b.CourtSlot)
                                .ThenInclude(s => s.Court)
                    .FirstOrDefaultAsync(x => x.QrCode == qrCode && !x.IsDeleted);
                if (lp != null) {
                    // Khóa dòng kèo (cùng thứ tự với rời kèo / hủy kèo / job chuyển tiền) rồi đọc lại trạng thái người chơi
                    await _context.LfgCards.FromSqlInterpolated($"SELECT * FROM \"LfgCards\" WHERE \"Id\" = {lp.LfgCardId} FOR UPDATE").FirstAsync();
                    await _context.Entry(lp).ReloadAsync();
                    await _context.Entry(lp.LfgCard).ReloadAsync();

                    if (lp.Status != Repositories.Enums.LfgParticipantStatus.ACCEPTED || lp.LfgCard.Status == Repositories.Enums.LfgCardStatus.CANCELLED)
                        return new ApiResponse<object?> { StatusCode = 400, Message = "Vé LFG không còn hiệu lực (kèo đã hủy hoặc người chơi đã rời kèo)!" };

                    if (lp.LfgCard.Booking.CourtSlot.Court.FacilityId != facilityId)
                        return new ApiResponse<object?> { StatusCode = 400, Message = "Vé LFG này không thuộc cụm sân hiện tại!" };

                    if (lp.IsCheckedIn) return new ApiResponse<object?> { StatusCode = 400, Message = "Vé cá nhân này đã được điểm danh!" };
                    // Check-in kèo gắn tiền tạm giữ vào đơn sân nên chỉ cho phép khi đã gần giờ chơi
                    var lfgTimeError = await CheckTimeWindowAsync(_context, lp.LfgCard.Booking.CourtSlot.StartTime, lp.LfgCard.Booking.CourtSlot.EndTime);
                    if (lfgTimeError != null) return new ApiResponse<object?> { StatusCode = 400, Message = lfgTimeError };
                    if (await IsSessionEndedAsync(_context, lp.LfgCard.BookingId)) return new ApiResponse<object?> { StatusCode = 400, Message = SessionEndedMessage };
                    lp.IsCheckedIn = true;
                    _context.LfgParticipants.Update(lp);
                    _context.CheckInLogs.Add(new CheckInLog { Id = Guid.NewGuid(), FacilityId = facilityId, LfgParticipantId = lp.Id, ScannedById = ownerId });
                    var lateNote = await PenalizeLateAsync(lp.UserId!.Value, lp.LfgCardId, lp.LfgCard.SideSize, lp.InvitedById, lp.LfgCard.Booking.CourtSlot.StartTime);

                    // Người chơi đã có mặt -> tiền đang tạm giữ thành phần góp tiền sân của người chơi (chủ kèo được hoàn phần đó)
                    bool released = await LfgEscrowHelper.ReleaseAsync(_context, _walletRepo, _logger, lp, lp.LfgCard);
                    await _context.SaveChangesAsync(); await tx.CommitAsync();
                    return new ApiResponse<object?>
                    {
                        StatusCode = 200,
                        Message = (released && lp.AmountPaid > 0
                            ? $"Check-in LFG thành công! {lp.AmountPaid:N0} Điểm tạm giữ đã được tính vào tiền sân."
                            : "Check-in LFG thành công!") + lateNote,
                        Data = await TicketHolderAsync(lp.UserId, "LFG")
                    };
                }

                // 3. Check TournamentParticipants
                var tp = await _context.TournamentParticipants.Include(x => x.Tournament).FirstOrDefaultAsync(x => x.QrCode == qrCode && !x.IsDeleted);
                if (tp != null) {
                    if (tp.Tournament.FacilityId != facilityId)
                        return new ApiResponse<object?> { StatusCode = 400, Message = "Vé giải đấu này không thuộc cụm sân hiện tại!" };
                    if (tp.IsCheckedIn || tp.PaymentStatus == Repositories.Enums.PaymentStatus.CHECKED_IN) return new ApiResponse<object?> { StatusCode = 400, Message = "Vé cá nhân này đã được điểm danh!" };
                    // Đã xếp lịch trận: chỉ mở check-in từ 45 phút trước trận sắp tới của đấu thủ / đội
                    var sideIds = await _context.TournamentParticipants.Where(x => x.TournamentId == tp.TournamentId && !x.IsDeleted
                        && (x.Id == tp.Id || (tp.TeamId != null && x.TeamId == tp.TeamId))).Select(x => x.Id).ToListAsync();
                    var nextStart = await _context.BracketMatches.Where(m => m.TournamentId == tp.TournamentId && !m.IsDeleted && m.Status != "FINISHED" && m.CourtSlot != null
                            && ((m.Participant1Id != null && sideIds.Contains(m.Participant1Id.Value)) || (m.Participant2Id != null && sideIds.Contains(m.Participant2Id.Value))))
                        .OrderBy(m => m.CourtSlot!.StartTime).Select(m => (DateTimeOffset?)m.CourtSlot!.StartTime).FirstOrDefaultAsync();
                    if (nextStart.HasValue && DateTimeOffset.UtcNow < nextStart.Value.AddMinutes(-45))
                        return new ApiResponse<object?> { StatusCode = 400, Message = $"Chưa tới giờ check-in: mở từ 45 phút trước trận ({VietnamTime.Format(nextStart.Value)})." };
                    tp.IsCheckedIn = true;
                    tp.PaymentStatus = Repositories.Enums.PaymentStatus.CHECKED_IN;
                    _context.TournamentParticipants.Update(tp);
                    _context.CheckInLogs.Add(new CheckInLog { Id = Guid.NewGuid(), FacilityId = facilityId, TournamentParticipantId = tp.Id, ScannedById = ownerId });
                    await _context.SaveChangesAsync(); await tx.CommitAsync();
                    return new ApiResponse<object?> { StatusCode = 200, Message = "Check-in Giải đấu thành công!", Data = await TicketHolderAsync(tp.UserId, "TOURNAMENT") };
                }

                return new ApiResponse<object?> { StatusCode = 404, Message = "Không tìm thấy mã QR hợp lệ." };
            } catch (Exception ex) {
                await tx.RollbackAsync();
                _logger.LogError(ex, "Check-in scan failed at facility {FacilityId}", facilityId);
                return new ApiResponse<object?> { StatusCode = 500, Message = "Check-in thất bại, vui lòng thử lại sau." };
            }
        }

        /// <summary>Được check-in từ trước giờ chơi X phút (cài đặt CheckInOpenBeforeMinutes, mặc định 30) tới khi hết ca</summary>
        internal static async Task<string?> CheckTimeWindowAsync(ApplicationDbContext context, DateTimeOffset start, DateTimeOffset end)
        {
            var before = TimeSpan.FromMinutes(await PlatformSettings.GetCheckInOpenBeforeMinutesAsync(context));
            var now = DateTimeOffset.UtcNow;
            if (now < start - before)
                return before == TimeSpan.Zero
                    ? $"Chưa tới giờ check-in. Chỉ được check-in từ giờ chơi {VietnamTime.Format(start)}."
                    : $"Chưa tới giờ check-in. Chỉ được check-in từ {VietnamTime.Format(start - before)} (trước giờ chơi {before.TotalMinutes:0} phút).";
            if (now > end) return "Ca chơi đã kết thúc, không thể check-in.";
            return null;
        }

        /// <summary>Ca sân đã được chủ sân kết thúc sớm thì không cho check-in thêm</summary>
        internal static Task<bool> IsSessionEndedAsync(ApplicationDbContext context, Guid bookingId) =>
            context.CheckInLogs.AnyAsync(c => !c.IsDeleted && c.CheckOutType == CheckOutType.OWNER
                && ((c.BookingParticipantId != null && c.BookingParticipant!.BookingId == bookingId)
                    || (c.LfgParticipantId != null && c.LfgParticipant!.LfgCard.BookingId == bookingId)));

        internal const string SessionEndedMessage = "Chủ sân đã kết thúc ca chơi này, không thể check-in thêm.";

        /// <summary>
        /// Hết giờ ca: tự check-out các lượt vé đặt sân / vé kèo LFG còn mở, giờ check-out = giờ kết thúc ca.
        /// Vé giải đấu được check-out theo kết quả trận (CheckOutTournamentAsync)
        /// </summary>
        public async Task<int> AutoCheckOutAsync(DateTimeOffset now, CancellationToken cancellationToken = default)
        {
            var due = await _context.CheckInLogs
                .Where(c => !c.IsDeleted && c.CheckedOutAt == null && (
                    (c.BookingParticipantId != null && c.BookingParticipant!.Booking.CourtSlot.EndTime <= now)
                    || (c.LfgParticipantId != null && c.LfgParticipant!.LfgCard.Booking.CourtSlot.EndTime <= now)))
                .Select(c => new
                {
                    Log = c,
                    End = c.BookingParticipantId != null ? c.BookingParticipant!.Booking.CourtSlot.EndTime : c.LfgParticipant!.LfgCard.Booking.CourtSlot.EndTime
                })
                .Take(500)
                .ToListAsync(cancellationToken);
            if (due.Count == 0) return 0;

            foreach (var row in due)
            {
                row.Log.CheckedOutAt = row.End;
                row.Log.CheckOutType = CheckOutType.AUTO;
            }
            await _context.SaveChangesAsync(cancellationToken);
            _context.ChangeTracker.Clear();
            return due.Count;
        }

        /// <summary>
        /// Check-out vé giải đấu sau khi có kết quả trận (gọi trong transaction của luồng giải, trước SaveChanges):
        /// eliminatedId = đấu thủ bị loại ở trận này (null = giải kết thúc / bị hủy: check-out mọi lượt còn mở).
        /// Khi sửa tỉ số làm đổi đội thắng, lượt của đội nay thắng (đã bị check-out ở lần nhập trước) được mở lại
        /// </summary>
        /// <summary>Chủ vé để người quét đối chiếu đúng người: họ tên, ảnh đại diện, loại vé</summary>
        private async Task<object?> TicketHolderAsync(Guid? userId, string ticketType)
        {
            if (!userId.HasValue) return new { ticketType };
            var u = await _context.Accounts.AsNoTracking().Where(a => a.Id == userId.Value).Select(a => new { a.FullName, a.AvatarUrl }).FirstOrDefaultAsync();
            return new { ticketType, userId, fullName = u?.FullName, avatarUrl = u?.AvatarUrl };
        }

        internal static async Task CheckOutTournamentAsync(ApplicationDbContext context, Guid tournamentId, Guid? eliminatedId, Guid? winnerId, DateTimeOffset now)
        {
            var logs = await context.CheckInLogs
                .Where(c => !c.IsDeleted && c.TournamentParticipantId != null && c.TournamentParticipant!.TournamentId == tournamentId && (
                    eliminatedId == null
                        ? c.CheckedOutAt == null
                        : (c.TournamentParticipantId == eliminatedId && c.CheckedOutAt == null)
                            || (c.TournamentParticipantId == winnerId && c.CheckOutType == CheckOutType.MATCH_END)))
                .ToListAsync();

            foreach (var log in logs)
            {
                bool reopen = eliminatedId != null && log.TournamentParticipantId == winnerId;
                log.CheckedOutAt = reopen ? null : now;
                log.CheckOutType = reopen ? null : CheckOutType.MATCH_END;
            }
        }

        private static readonly string[] HistoryTypes = { "BOOKING", "LFG", "TOURNAMENT" };

        /// <summary>
        /// Lịch sử check-in của chính người chơi (mới nhất trước): vé đặt sân, vé kèo LFG và vé giải đấu
        /// (giải đấu đội: lượt check-in của đội mà người chơi đang là thành viên). type lọc theo một loại vé
        /// </summary>
        public async Task<ApiResponse<PagedResponse<CheckInHistoryItemResponse>?>> GetMyHistoryAsync(Guid userId, string? type, int page, int pageSize)
        {
            page = page < 1 ? 1 : page;
            pageSize = pageSize < 1 ? 20 : Math.Min(pageSize, 100);
            var kind = string.IsNullOrWhiteSpace(type) ? null : type.Trim().ToUpperInvariant();
            if (kind != null && !HistoryTypes.Contains(kind))
                return new ApiResponse<PagedResponse<CheckInHistoryItemResponse>?> { StatusCode = 400, Message = "type chỉ nhận: BOOKING, LFG, TOURNAMENT.", Data = null };

            var query = _context.CheckInLogs.AsNoTracking().Where(c => !c.IsDeleted && (
                (c.BookingParticipantId != null && c.BookingParticipant!.UserId == userId)
                || (c.LfgParticipantId != null && c.LfgParticipant!.UserId == userId)
                || (c.TournamentParticipantId != null && (c.TournamentParticipant!.UserId == userId
                    || (c.TournamentParticipant.TeamId != null && c.TournamentParticipant.Team!.Members.Any(m => m.AccountId == userId && !m.IsDeleted))))));
            if (kind == "BOOKING") query = query.Where(c => c.BookingParticipantId != null);
            else if (kind == "LFG") query = query.Where(c => c.LfgParticipantId != null);
            else if (kind == "TOURNAMENT") query = query.Where(c => c.TournamentParticipantId != null);

            int total = await query.CountAsync();
            var rows = await query.OrderByDescending(c => c.CheckedInAt).Skip((page - 1) * pageSize).Take(pageSize)
                .Select(c => new
                {
                    c.Id,
                    c.CheckedInAt,
                    c.CheckedOutAt,
                    c.CheckOutType,
                    c.FacilityId,
                    FacilityName = c.Facility.Name,
                    IsBooking = c.BookingParticipantId != null,
                    IsLfg = c.LfgParticipantId != null,
                    BookingId = c.BookingParticipantId != null ? (Guid?)c.BookingParticipant!.BookingId : null,
                    LfgCardId = c.LfgParticipantId != null ? (Guid?)c.LfgParticipant!.LfgCardId : null,
                    TournamentId = c.TournamentParticipantId != null ? (Guid?)c.TournamentParticipant!.TournamentId : null,
                    TournamentName = c.TournamentParticipantId != null ? c.TournamentParticipant!.Tournament.Name : null,
                    TournamentCategoryId = c.TournamentParticipantId != null ? (Guid?)c.TournamentParticipant!.Tournament.CategoryId : null,
                    BookingCourt = c.BookingParticipantId != null ? c.BookingParticipant!.Booking.CourtSlot.Court.Name : null,
                    BookingSport = c.BookingParticipantId != null ? c.BookingParticipant!.Booking.CourtSlot.Court.Category.Name : null,
                    BookingStart = c.BookingParticipantId != null ? (DateTimeOffset?)c.BookingParticipant!.Booking.CourtSlot.StartTime : null,
                    BookingEnd = c.BookingParticipantId != null ? (DateTimeOffset?)c.BookingParticipant!.Booking.CourtSlot.EndTime : null,
                    LfgCourt = c.LfgParticipantId != null ? c.LfgParticipant!.LfgCard.Booking.CourtSlot.Court.Name : null,
                    LfgSport = c.LfgParticipantId != null ? c.LfgParticipant!.LfgCard.Booking.CourtSlot.Court.Category.Name : null,
                    LfgStart = c.LfgParticipantId != null ? (DateTimeOffset?)c.LfgParticipant!.LfgCard.Booking.CourtSlot.StartTime : null,
                    LfgEnd = c.LfgParticipantId != null ? (DateTimeOffset?)c.LfgParticipant!.LfgCard.Booking.CourtSlot.EndTime : null,
                }).ToListAsync();

            var categoryIds = rows.Where(r => r.TournamentCategoryId.HasValue).Select(r => r.TournamentCategoryId!.Value).Distinct().ToList();
            var sportNames = await _context.SportCategories.AsNoTracking().Where(s => categoryIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Name);

            var items = rows.Select(r =>
            {
                var start = r.IsBooking ? r.BookingStart : r.IsLfg ? r.LfgStart : null;
                var end = r.IsBooking ? r.BookingEnd : r.IsLfg ? r.LfgEnd : null;
                return new CheckInHistoryItemResponse
                {
                    Id = r.Id,
                    Type = r.IsBooking ? "BOOKING" : r.IsLfg ? "LFG" : "TOURNAMENT",
                    ReferenceId = r.IsBooking ? r.BookingId : r.IsLfg ? r.LfgCardId : r.TournamentId,
                    FacilityId = r.FacilityId,
                    FacilityName = r.FacilityName,
                    CourtName = r.IsBooking ? r.BookingCourt : r.IsLfg ? r.LfgCourt : null,
                    SportName = r.IsBooking ? r.BookingSport : r.IsLfg ? r.LfgSport
                        : r.TournamentCategoryId.HasValue && sportNames.TryGetValue(r.TournamentCategoryId.Value, out var sport) ? sport : null,
                    TournamentName = r.TournamentName,
                    StartTime = start.HasValue ? VietnamTime.ToVietnam(start.Value) : null,
                    EndTime = end.HasValue ? VietnamTime.ToVietnam(end.Value) : null,
                    CheckedInAt = VietnamTime.ToVietnam(r.CheckedInAt),
                    IsLate = start.HasValue && r.CheckedInAt > start.Value + FairPlayRules.LateAfter,
                    CheckedOutAt = r.CheckedOutAt.HasValue ? VietnamTime.ToVietnam(r.CheckedOutAt.Value) : null,
                    CheckOutType = r.CheckOutType?.ToString(),
                    // Check-in sớm trước giờ chơi rồi check-out: tính từ lúc check-in, không âm
                    DurationMinutes = r.CheckedOutAt.HasValue ? (int)Math.Max(0, (r.CheckedOutAt.Value - r.CheckedInAt).TotalMinutes) : null
                };
            }).ToList();

            return new ApiResponse<PagedResponse<CheckInHistoryItemResponse>?>
            {
                StatusCode = 200,
                Message = total == 0 ? "Bạn chưa có lượt check-in nào" : "Success",
                Data = new PagedResponse<CheckInHistoryItemResponse> { Page = page, PageSize = pageSize, TotalItems = total, Items = items }
            };
        }

        public async Task<ApiResponse<object?>> RateFairPlayAsync(Guid reviewerId, Guid revieweeId, Guid contextId, int score, string comment, int? reasonId = null)
        {
            if (score < 1 || score > 5) return new ApiResponse<object?> { StatusCode = 400, Message = "Điểm đánh giá phải từ 1 đến 5." };
            // Chống bạo lực mạng: đánh giá thấp phải nêu lý do cụ thể
            if (score <= 2)
            {
                if (reasonId == null || !FairPlayRules.ReviewReasons.ContainsKey(reasonId.Value))
                    return new ApiResponse<object?> { StatusCode = 400, Message = $"Đánh giá 1-2 sao bắt buộc chọn lý do (reasonId): {string.Join(", ", FairPlayRules.ReviewReasons.Select(r => $"{r.Key}-{r.Value}"))}." };
                if (reasonId == FairPlayRules.OtherReasonId && string.IsNullOrWhiteSpace(comment))
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Chọn lý do \"Khác\" thì cần ghi rõ nhận xét." };
            }
            else reasonId = null;
            if (reviewerId == revieweeId) return new ApiResponse<object?> { StatusCode = 400, Message = "Không thể tự đánh giá bản thân." };
            if (await _context.FairPlayRatings.AnyAsync(r => r.ReviewerId == reviewerId && r.RevieweeId == revieweeId && r.ContextId == contextId && !r.IsDeleted))
                return new ApiResponse<object?> { StatusCode = 409, Message = "Bạn đã đánh giá người chơi này trong trận này rồi." };

            // Bảo vệ "Tấm khiên": cả 2 phải cùng check-in trong trận (kèo LFG tính cả chủ kèo check-in bằng vé đơn đặt sân)
            var ctx = await FairPlayService.GetContextAsync(_context, contextId);
            if (ctx == null) return new ApiResponse<object?> { StatusCode = 404, Message = "Không tìm thấy trận đấu." };
            if (!ctx.Value.CheckedIn.Contains(reviewerId) || !ctx.Value.CheckedIn.Contains(revieweeId))
                return new ApiResponse<object?> { StatusCode = 403, Message = "Chỉ những người cùng Check-in tại sân mới được đánh giá thái độ nhau!" };

            // Chỉ đánh giá trong hạn: từ giờ bắt đầu trận tới khi hết hạn đánh giá; sau đó điểm của trận đã được chốt
            var now = DateTimeOffset.UtcNow;
            if (now < ctx.Value.Start) return new ApiResponse<object?> { StatusCode = 400, Message = "Trận chưa bắt đầu, chưa thể đánh giá." };
            if (now > ctx.Value.End + FairPlayService.RatingWindow(_configuration)
                || await _context.FairPlayContextSettlements.AnyAsync(s => s.ContextId == contextId && s.RatingsSettledAt != null))
                return new ApiResponse<object?> { StatusCode = 400, Message = "Đã hết hạn đánh giá cho trận này." };

            comment = comment?.Trim() ?? "";
            if (comment.Length > 500) return new ApiResponse<object?> { StatusCode = 400, Message = "Nhận xét tối đa 500 ký tự." };
            _context.FairPlayRatings.Add(new FairPlayRating
            {
                Id = Guid.NewGuid(), ReviewerId = reviewerId, RevieweeId = revieweeId, ContextId = contextId, Score = score,
                Comment = comment.Length == 0 ? null : comment, ReasonId = reasonId
            });
            await _context.SaveChangesAsync();
            // Điểm Fair Play được cộng / trừ một lần cho cả trận khi hết hạn đánh giá (theo trung bình số sao nhận được)
            return new ApiResponse<object?> { StatusCode = 201, Message = "Đánh giá thành công! Điểm Fair Play của người chơi sẽ được cập nhật khi hết hạn đánh giá của trận." };
        }

        /// <summary>Check-in kèo LFG sau giờ bắt đầu quá 15 phút: trừ điểm Fair Play (kèo đối kháng thì trừ người đại diện)</summary>
        private async Task<string> PenalizeLateAsync(Guid userId, Guid cardId, int? sideSize, Guid? invitedById, DateTimeOffset startTime)
        {
            if (DateTimeOffset.UtcNow <= startTime + FairPlayRules.LateAfter) return "";
            var target = LfgRules.Representative(sideSize, userId, invitedById);
            var applied = await FairPlayRules.ApplyAsync(_context, target, FairPlayRules.LatePenalty, FairPlayRules.SourceLate,
                target == userId ? "Check-in kèo LFG trễ quá 15 phút" : "Người trong nhóm bạn đại diện check-in kèo LFG trễ quá 15 phút", cardId);
            return applied == 0 ? "" : $" Người chơi đến trễ quá {FairPlayRules.LateAfter.TotalMinutes:0} phút nên bị trừ {Math.Abs(applied):0.##} điểm Fair Play.";
        }
    }
}
