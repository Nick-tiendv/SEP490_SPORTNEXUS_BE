using SEP490_SPORTNEXUS_BE.Services.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Repository;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Bookings;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Socials;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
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
        private readonly INotificationService _notificationService;

        public CheckInService(ApplicationDbContext context, IWalletRepository walletRepo, ILogger<CheckInService> logger, IConfiguration configuration, INotificationService notificationService)
        {
            _context = context;
            _walletRepo = walletRepo;
            _logger = logger;
            _configuration = configuration;
            _notificationService = notificationService;
        }

        internal const string InvalidQrMessage = "Mã QR không hợp lệ. Vui lòng mở vé trên ứng dụng SportNexus.";
        internal const string ExpiredQrMessage = "Mã QR không hợp lệ hoặc đã hết hạn, vui lòng mở lại vé trên ứng dụng.";
        internal const string OwnerTournamentScanMessage = "Bạn không thể check-in cho người dùng này vì người này tham gia giải đấu và Ban tổ chức là người có thẩm quyền check-in.";


        public Task<ApiResponse<object?>> ScanQrCodeAsync(Guid ownerId, Guid facilityId, string qrCode) => ScanAsync(ownerId, facilityId, qrCode, previewOnly: false);

        public Task<ApiResponse<object?>> PreviewQrCodeAsync(Guid ownerId, Guid facilityId, string qrCode) => ScanAsync(ownerId, facilityId, qrCode, previewOnly: true);

        /// <summary>
        /// Quét / kiểm tra vé. previewOnly = true: chạy đúng các bước kiểm tra như check-in thật nhưng không ghi gì (rollback),
        /// mã hợp lệ thì trả 200 kèm chủ vé + thông tin vé + canCheckIn / reason (lý do chưa check-in được)
        /// </summary>
        private async Task<ApiResponse<object?>> ScanAsync(Guid ownerId, Guid facilityId, string qrCode, bool previewOnly)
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
            // Vé dùng mã tĩnh BK- / LFG- / TN- (cố định theo vé); vẫn nhận mã động TICKET_ cũ để FE chuyển dần
            bool isStatic = false;
            long window = 0; string signature = "";
            QrTokens.TicketKind kind; Guid participantId;
            // Mã QR của 1 trận trên vé giải (TM-...): kiểm chữ ký sau khi nạp người tham gia
            Guid? ticketMatchId = null;
            var staticHit = await FindStaticTicketAsync(qrCode);
            if (QrTokens.TryParseMatchTicket(qrCode, out var parsedMatchId, out participantId, out signature))
            { kind = QrTokens.TicketKind.Tournament; ticketMatchId = parsedMatchId; }
            else if (staticHit != null) { (kind, participantId) = staticHit.Value; isStatic = true; }
            else if (!QrTokens.TryParseDynamic(qrCode, out kind, out participantId, out window, out signature))
                return new ApiResponse<object?> { StatusCode = 400, Message = InvalidQrMessage };
            var signingKey = BookingService.QrSigningKey(_configuration);

            using var tx = await _context.Database.BeginTransactionAsync();
            // Đã nhận ra chủ vé mà không check-in được: check-in thật trả 400; kiểm tra trả 200 kèm thông tin để chủ sân đối chiếu
            async Task<ApiResponse<object?>> Stop(string message, Guid? userId, string ticketType, object ticket)
            {
                if (!previewOnly) return new ApiResponse<object?> { StatusCode = 400, Message = message };
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return await PreviewResultAsync(userId, ticketType, ticket, message);
            }
            async Task<ApiResponse<object?>> Preview(Guid? userId, string ticketType, object ticket)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return await PreviewResultAsync(userId, ticketType, ticket, null);
            }
            try {
                // 1. Vé đặt sân: TICKET_{participantId}_{khung 30s}_{chữ ký}
                if (kind == QrTokens.TicketKind.Booking) {
                    var bp = await _context.BookingParticipants
                        .Include(x => x.Booking)
                            .ThenInclude(b => b.CourtSlot)
                                .ThenInclude(s => s.Court)
                                    .ThenInclude(c => c.Facility)
                        .FirstOrDefaultAsync(x => x.Id == participantId);
                    if (bp == null || string.IsNullOrEmpty(bp.QrCode)
                        || (!isStatic && !QrTokens.VerifyDynamic(bp.Id, bp.QrCode, window, signature, signingKey)))
                        return new ApiResponse<object?> { StatusCode = 400, Message = ExpiredQrMessage };

                    // Khóa đơn (cùng thứ tự với điểm danh thủ công / kết thúc ca) rồi đọc lại trạng thái
                    await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Bookings\" WHERE \"Id\" = {bp.BookingId} FOR UPDATE");
                    await _context.Entry(bp).ReloadAsync();
                    await _context.Entry(bp.Booking).ReloadAsync();
                    var bSlot = bp.Booking.CourtSlot;
                    var ticket = new
                    {
                        bookingId = bp.BookingId, facilityName = bSlot?.Court?.Facility?.Name, courtName = bSlot?.Court?.Name,
                        startTime = bSlot == null ? (DateTimeOffset?)null : VietnamTime.ToVietnam(bSlot.StartTime),
                        endTime = bSlot == null ? (DateTimeOffset?)null : VietnamTime.ToVietnam(bSlot.EndTime),
                        isHost = bp.UserId == bp.Booking.HostId, isCheckedIn = bp.IsCheckedIn
                    };

                    if (bp.Booking.Status == Repositories.Enums.BookingStatus.CANCELLED || bp.IsDeleted)
                        return await Stop("Đơn đặt sân này đã bị hủy, không thể check-in!", bp.UserId, "BOOKING", ticket);
                    if (bp.Booking.Status == Repositories.Enums.BookingStatus.PENDING)
                        return await Stop("Đơn chia tiền chưa góp đủ, chưa thể check-in!", bp.UserId, "BOOKING", ticket);

                    if (bp.Booking.CourtSlot?.Court != null && bp.Booking.CourtSlot.Court.FacilityId != facilityId)
                        return await Stop("Vé đặt sân này không thuộc cụm sân hiện tại!", bp.UserId, "BOOKING", ticket);

                    if (bp.IsCheckedIn) return await Stop("Vé cá nhân này đã được điểm danh!", bp.UserId, "BOOKING", ticket);
                    var timeError = await CheckTimeWindowAsync(_context, bp.Booking.CourtSlot!.StartTime, bp.Booking.CourtSlot.EndTime);
                    if (timeError != null) return await Stop(timeError, bp.UserId, "BOOKING", ticket);
                    if (await IsSessionEndedAsync(_context, bp.BookingId)) return await Stop(SessionEndedMessage, bp.UserId, "BOOKING", ticket);
                    if (previewOnly) return await Preview(bp.UserId, "BOOKING", ticket);
                    bp.IsCheckedIn = true;
                    _context.BookingParticipants.Update(bp);

                    if (bp.Booking.Status == Repositories.Enums.BookingStatus.PAID)
                    {
                        bp.Booking.Status = Repositories.Enums.BookingStatus.CHECKED_IN;
                        _context.Bookings.Update(bp.Booking);
                    }

                    _context.CheckInLogs.Add(new CheckInLog { Id = Guid.NewGuid(), FacilityId = facilityId, BookingParticipantId = bp.Id, ScannedById = ownerId });
                    var hostLateNote = await PenalizeLfgHostLateAsync(_context, bp.BookingId, bp.UserId, bp.Booking.CourtSlot.StartTime);
                    await _context.SaveChangesAsync(); await tx.CommitAsync();
                    await NotifyCheckedInAsync(_notificationService, _logger, bp.UserId, NotificationTypes.Booking, NotificationReferenceTypes.Booking, bp.BookingId);
                    return new ApiResponse<object?> { StatusCode = 200, Message = "Check-in Booking thành công!" + hostLateNote, Data = await TicketHolderAsync(bp.UserId, "BOOKING") };
                }

                // 2. Vé kèo LFG: TICKETL_...
                if (kind == QrTokens.TicketKind.Lfg) {
                    var lp = await _context.LfgParticipants
                        .Include(x => x.LfgCard)
                            .ThenInclude(c => c.Booking)
                                .ThenInclude(b => b.CourtSlot)
                                    .ThenInclude(s => s.Court)
                                        .ThenInclude(c => c.Facility)
                        .FirstOrDefaultAsync(x => x.Id == participantId && !x.IsDeleted);
                    if (lp == null || string.IsNullOrEmpty(lp.QrCode)
                        || (!isStatic && !QrTokens.VerifyDynamic(lp.Id, lp.QrCode, window, signature, signingKey)))
                        return new ApiResponse<object?> { StatusCode = 400, Message = ExpiredQrMessage };

                    var lSlot = lp.LfgCard.Booking.CourtSlot;
                    var ticket = new
                    {
                        lfgCardId = lp.LfgCardId, bookingId = lp.LfgCard.BookingId, facilityName = lSlot.Court.Facility?.Name, courtName = lSlot.Court.Name,
                        startTime = VietnamTime.ToVietnam(lSlot.StartTime), endTime = VietnamTime.ToVietnam(lSlot.EndTime),
                        side = lp.Side, amountHeld = lp.AmountPaid, isCheckedIn = lp.IsCheckedIn
                    };
                    var (lfgError, lfgMessage) = await CheckInLfgParticipantAsync(_context, _walletRepo, _logger, lp, facilityId, ownerId, previewOnly);
                    if (lfgError != null) return await Stop(lfgError, lp.UserId, "LFG", ticket);
                    if (previewOnly) return await Preview(lp.UserId, "LFG", ticket);
                    await _context.SaveChangesAsync(); await tx.CommitAsync();
                    await NotifyCheckedInAsync(_notificationService, _logger, lp.UserId, NotificationTypes.Lfg, NotificationReferenceTypes.LfgCard, lp.LfgCardId);
                    return new ApiResponse<object?> { StatusCode = 200, Message = "Check-in LFG thành công!" + lfgMessage, Data = await TicketHolderAsync(lp.UserId, "LFG") };
                }

                // 3. Vé giải đấu: TICKETT_...
                var tp = await _context.TournamentParticipants.Include(x => x.Tournament).FirstOrDefaultAsync(x => x.Id == participantId && !x.IsDeleted);
                if (tp == null || string.IsNullOrEmpty(tp.QrCode)
                    || (ticketMatchId.HasValue ? !QrTokens.VerifyMatchTicket(ticketMatchId.Value, tp.Id, tp.QrCode, signature, signingKey)
                        : !isStatic && !QrTokens.VerifyDynamic(tp.Id, tp.QrCode, window, signature, signingKey)))
                    return new ApiResponse<object?> { StatusCode = 400, Message = ExpiredQrMessage };
                var tourTicket = new
                {
                    tournamentId = tp.TournamentId, tournamentName = tp.Tournament.Name, teamId = tp.TeamId,
                    teamName = tp.TeamId == null ? null : await _context.Teams.AsNoTracking().Where(t => t.Id == tp.TeamId).Select(t => t.Name).FirstOrDefaultAsync(),
                    matchId = ticketMatchId, isCheckedIn = tp.IsCheckedIn
                };
                if (tp.Tournament.FacilityId != facilityId)
                    return await Stop("Vé giải đấu này không thuộc cụm sân hiện tại!", tp.UserId, "TOURNAMENT", tourTicket);
                // Giải do người khác tổ chức: Ban tổ chức / nhân sự điểm danh của giải điểm danh, chủ sân không quét thay
                if (tp.Tournament.OrganizerId != ownerId)
                    return await Stop(OwnerTournamentScanMessage, tp.UserId, "TOURNAMENT", tourTicket);

                await LockTournamentParticipantAsync(_context, tp);
                var (tourMatch, tourError) = await TournamentMatchCheckInAsync(_context, tp, ticketMatchId);
                if (tourError != null) return await Stop(tourError, tp.UserId, "TOURNAMENT", tourTicket);
                if (previewOnly) return await Preview(tp.UserId, "TOURNAMENT", tourTicket);
                MarkTournamentCheckedIn(_context, tp, tourMatch!.Id, facilityId, ownerId);
                await _context.SaveChangesAsync(); await tx.CommitAsync();
                await NotifyTournamentCheckedInAsync(_notificationService, _logger, tp, tourMatch);
                return new ApiResponse<object?> { StatusCode = 200, Message = "Check-in Giải đấu thành công!", Data = await TicketHolderAsync(tp.UserId, "TOURNAMENT") };
            } catch (Exception ex) {
                await tx.RollbackAsync();
                _logger.LogError(ex, "Check-in scan failed at facility {FacilityId}", facilityId);
                return new ApiResponse<object?> { StatusCode = 500, Message = previewOnly ? "Kiểm tra mã QR thất bại, vui lòng thử lại sau." : "Check-in thất bại, vui lòng thử lại sau." };
            }
        }

        /// <summary>Tra mã tĩnh BK- / LFG- / TN- ra loại vé và participantId; null nếu không phải mã tĩnh hoặc không tồn tại</summary>
        private async Task<(QrTokens.TicketKind Kind, Guid ParticipantId)?> FindStaticTicketAsync(string code)
        {
            if (code.StartsWith(QrTokens.BookingPrefix + "-", StringComparison.Ordinal))
            {
                var id = await _context.BookingParticipants.Where(x => x.QrCode == code).Select(x => (Guid?)x.Id).FirstOrDefaultAsync();
                return id == null ? null : (QrTokens.TicketKind.Booking, id.Value);
            }
            if (code.StartsWith(QrTokens.LfgPrefix + "-", StringComparison.Ordinal))
            {
                var id = await _context.LfgParticipants.Where(x => x.QrCode == code && !x.IsDeleted).Select(x => (Guid?)x.Id).FirstOrDefaultAsync();
                return id == null ? null : (QrTokens.TicketKind.Lfg, id.Value);
            }
            if (code.StartsWith(QrTokens.TournamentPrefix + "-", StringComparison.Ordinal))
            {
                var id = await _context.TournamentParticipants.Where(x => x.QrCode == code && !x.IsDeleted).Select(x => (Guid?)x.Id).FirstOrDefaultAsync();
                return id == null ? null : (QrTokens.TicketKind.Tournament, id.Value);
            }
            return null;
        }

        /// <summary>Kết quả kiểm tra vé: chủ vé (họ tên, ảnh để đối chiếu) + thông tin vé + check-in được không</summary>
        private async Task<ApiResponse<object?>> PreviewResultAsync(Guid? userId, string ticketType, object ticket, string? blockReason)
        {
            var u = userId.HasValue
                ? await _context.Accounts.AsNoTracking().Where(a => a.Id == userId.Value).Select(a => new { a.FullName, a.AvatarUrl }).FirstOrDefaultAsync()
                : null;
            return new ApiResponse<object?>
            {
                StatusCode = 200,
                Message = blockReason ?? "Vé hợp lệ, bấm Check-in để xác nhận.",
                Data = new
                {
                    canCheckIn = blockReason == null, reason = blockReason, ticketType,
                    userId, fullName = u?.FullName, avatarUrl = u?.AvatarUrl,
                    ticket
                }
            };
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
        /// Check-in 1 vé kèo LFG, dùng chung cho quét QR và điểm danh thủ công (chưa SaveChanges). lp cần nạp sẵn LfgCard.Booking.CourtSlot.Court.
        /// Khóa dòng kèo rồi đơn sân (cùng thứ tự với rời kèo / hủy kèo / job chuyển tiền) rồi đọc lại trạng thái người chơi.
        /// Trả Error != null khi không check-in được; Message là phần nối sau "Check-in LFG thành công!"
        /// </summary>
        internal static async Task<(string? Error, string Message)> CheckInLfgParticipantAsync(ApplicationDbContext context, IWalletRepository walletRepo, ILogger logger,
            LfgParticipant lp, Guid facilityId, Guid scannedById, bool previewOnly = false)
        {
            await context.LfgCards.FromSqlInterpolated($"SELECT * FROM \"LfgCards\" WHERE \"Id\" = {lp.LfgCardId} FOR UPDATE").FirstAsync();
            await context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Bookings\" WHERE \"Id\" = {lp.LfgCard.BookingId} FOR UPDATE");
            await context.Entry(lp).ReloadAsync();
            await context.Entry(lp.LfgCard).ReloadAsync();

            if (lp.IsDeleted || lp.Status != LfgParticipantStatus.ACCEPTED || lp.QrCode == null || lp.LfgCard.Status == LfgCardStatus.CANCELLED)
                return ("Vé LFG không còn hiệu lực (kèo đã hủy hoặc người chơi đã rời kèo)!", "");
            if (lp.LfgCard.Booking.CourtSlot.Court.FacilityId != facilityId)
                return ("Vé LFG này không thuộc cụm sân hiện tại!", "");
            if (lp.IsCheckedIn) return ("Vé cá nhân này đã được điểm danh!", "");
            // Check-in kèo gắn tiền tạm giữ vào đơn sân nên chỉ cho phép khi đã gần giờ chơi
            var timeError = await CheckTimeWindowAsync(context, lp.LfgCard.Booking.CourtSlot.StartTime, lp.LfgCard.Booking.CourtSlot.EndTime);
            if (timeError != null) return (timeError, "");
            if (await IsSessionEndedAsync(context, lp.LfgCard.BookingId)) return (SessionEndedMessage, "");
            // Kiểm tra mã QR: dừng trước khi ghi check-in / chuyển tiền
            if (previewOnly) return (null, "");

            lp.IsCheckedIn = true;
            context.LfgParticipants.Update(lp);
            context.CheckInLogs.Add(new CheckInLog { Id = Guid.NewGuid(), FacilityId = facilityId, LfgParticipantId = lp.Id, ScannedById = scannedById });
            var lateNote = await PenalizeLateAsync(context, lp.UserId!.Value, lp.LfgCardId, lp.LfgCard.SideSize, lp.InvitedById, lp.LfgCard.Booking.CourtSlot.StartTime);

            // Người chơi đã có mặt -> tiền đang tạm giữ thành phần góp tiền sân của người chơi (chủ kèo được hoàn phần đó)
            bool released = await LfgEscrowHelper.ReleaseAsync(context, walletRepo, logger, lp, lp.LfgCard);
            return (null, (released && lp.AmountPaid > 0 ? $" {lp.AmountPaid:N0} Điểm tạm giữ đã được tính vào tiền sân." : "") + lateNote);
        }

        /// <summary>Báo người chơi đã được check-in vé đơn / vé kèo (màn vé làm mờ QR); lỗi gửi không ảnh hưởng check-in</summary>
        internal static async Task NotifyCheckedInAsync(INotificationService notificationService, ILogger logger, Guid? userId, string type, string referenceType, Guid referenceId)
        {
            if (!userId.HasValue) return;
            try
            {
                await notificationService.SendAndLogNotificationAsync(userId.Value, "Đã check-in",
                    $"Bạn đã được check-in lúc {VietnamTime.ToVietnam(DateTimeOffset.UtcNow):HH:mm}. Mã QR vé không còn dùng được cho ca này.",
                    type, referenceType, referenceId);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Send check-in notification failed for user {UserId}", userId);
            }
        }

        /// <summary>Khóa dòng vé giải (FOR UPDATE) rồi đọc lại trạng thái: hai người quét cùng lúc không tạo 2 lượt check-in</summary>
        internal static async Task LockTournamentParticipantAsync(ApplicationDbContext context, TournamentParticipant tp)
        {
            await context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"TournamentParticipants\" WHERE \"Id\" = {tp.Id} FOR UPDATE");
            await context.Entry(tp).ReloadAsync();
        }

        internal const int TournamentCheckInOpenBeforeMinutes = 45;

        /// <summary>Id các dòng người tham gia cùng phía với vé: chính vé, hoặc mọi thành viên của đội (trận ghi 1 dòng đại diện của đội)</summary>
        internal static Task<List<Guid>> SideIdsAsync(ApplicationDbContext context, TournamentParticipant tp) =>
            context.TournamentParticipants.Where(x => x.TournamentId == tp.TournamentId && !x.IsDeleted
                && (x.Id == tp.Id || (tp.TeamId != null && x.TeamId == tp.TeamId))).Select(x => x.Id).ToListAsync();

        /// <summary>
        /// Điều kiện điểm danh vé giải cho 1 trận (mỗi trận điểm danh riêng), dùng chung cho chủ sân là Ban tổ chức quét QR và
        /// Ban tổ chức / nhân sự điểm danh: đã thanh toán, giải chưa kết thúc / hủy, trận của đấu thủ / đội chưa xong và đã xếp ca,
        /// từ 45 phút trước giờ trận, chưa điểm danh trận này. matchId = null (mã vé TN- / nhập participantId): trận chưa xong sớm nhất đã xếp ca.
        /// Trả về trận được điểm danh (null nếu không xác định được) và lỗi. Cần tp.Tournament đã nạp
        /// </summary>
        internal static async Task<(BracketMatch? Match, string? Error)> TournamentMatchCheckInAsync(ApplicationDbContext context, TournamentParticipant tp, Guid? matchId)
        {
            if (tp.PaymentStatus is not (PaymentStatus.PAID or PaymentStatus.CHECKED_IN))
                return (null, $"Trạng thái thanh toán của người tham gia là '{tp.PaymentStatus}', chưa thể điểm danh thi đấu.");
            if (tp.Tournament.Status is TournamentStatus.FINISHED or TournamentStatus.CANCELLED) return (null, "Giải đấu đã kết thúc hoặc đã bị hủy, không thể điểm danh.");

            var sideIds = await SideIdsAsync(context, tp);
            var sideMatches = context.BracketMatches.Include(m => m.CourtSlot).Where(m => m.TournamentId == tp.TournamentId && !m.IsDeleted
                && ((m.Participant1Id != null && sideIds.Contains(m.Participant1Id.Value)) || (m.Participant2Id != null && sideIds.Contains(m.Participant2Id.Value))));
            var match = matchId.HasValue
                ? await sideMatches.FirstOrDefaultAsync(m => m.Id == matchId.Value)
                : await sideMatches.Where(m => m.Status != "FINISHED" && m.CourtSlot != null).OrderBy(m => m.CourtSlot!.StartTime).FirstOrDefaultAsync();
            if (match == null)
                return (null, matchId.HasValue ? "Người tham gia này không thi đấu trận đã chọn." : "Đấu thủ / đội chưa có trận nào được xếp lịch để điểm danh.");
            if (match.Status == "FINISHED") return (match, "Trận đấu đã kết thúc, không thể điểm danh.");
            if (match.CourtSlot == null) return (match, "Trận đấu chưa được xếp lịch, chưa thể điểm danh.");
            if (DateTimeOffset.UtcNow < match.CourtSlot.StartTime.AddMinutes(-TournamentCheckInOpenBeforeMinutes))
                return (match, $"Chưa tới giờ check-in: mở từ {TournamentCheckInOpenBeforeMinutes} phút trước trận ({VietnamTime.Format(match.CourtSlot.StartTime)}).");
            if (await context.CheckInLogs.AnyAsync(c => c.BracketMatchId == match.Id && c.TournamentParticipantId == tp.Id && !c.IsDeleted))
                return (match, "Người tham gia này đã được điểm danh cho trận này trước đó.");
            return (match, null);
        }

        internal static void MarkTournamentCheckedIn(ApplicationDbContext context, TournamentParticipant tp, Guid matchId, Guid facilityId, Guid scannedById)
        {
            tp.IsCheckedIn = true;
            tp.PaymentStatus = PaymentStatus.CHECKED_IN;
            context.TournamentParticipants.Update(tp);
            context.CheckInLogs.Add(new CheckInLog { Id = Guid.NewGuid(), FacilityId = facilityId, TournamentParticipantId = tp.Id, BracketMatchId = matchId, ScannedById = scannedById });
        }

        /// <summary>Báo người chơi đã được điểm danh 1 trận (màn vé làm mờ mã QR của trận đó); lỗi gửi không ảnh hưởng điểm danh</summary>
        internal static async Task NotifyTournamentCheckedInAsync(INotificationService notificationService, ILogger logger, TournamentParticipant tp, BracketMatch match)
        {
            if (!tp.UserId.HasValue) return;
            try
            {
                await notificationService.SendAndLogNotificationAsync(tp.UserId.Value, "Đã điểm danh trận đấu",
                    $"Bạn đã được điểm danh trận {match.RoundName} tại giải \"{tp.Tournament.Name}\". Mã QR của trận này không còn dùng được.",
                    NotificationTypes.Tournament, NotificationReferenceTypes.Tournament, tp.TournamentId);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Send tournament check-in notification failed for participant {ParticipantId}", tp.Id);
            }
        }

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
                            // Mở lại chỉ áp dụng lượt điểm danh cả giải cũ; lượt theo trận đã đóng khi có kết quả trận đó
                            || (c.BracketMatchId == null && c.TournamentParticipantId == winnerId && c.CheckOutType == CheckOutType.MATCH_END)))
                .ToListAsync();

            foreach (var log in logs)
            {
                bool reopen = eliminatedId != null && log.BracketMatchId == null && log.TournamentParticipantId == winnerId;
                log.CheckedOutAt = reopen ? null : now;
                log.CheckOutType = reopen ? null : CheckOutType.MATCH_END;
            }
        }

        /// <summary>Có kết quả trận: check-out các lượt điểm danh còn mở của trận đó (gọi trong transaction của luồng giải, trước SaveChanges)</summary>
        internal static async Task CheckOutMatchAsync(ApplicationDbContext context, Guid matchId, DateTimeOffset now)
        {
            foreach (var log in await context.CheckInLogs.Where(c => !c.IsDeleted && c.BracketMatchId == matchId && c.CheckedOutAt == null).ToListAsync())
            {
                log.CheckedOutAt = now;
                log.CheckOutType = CheckOutType.MATCH_END;
            }
        }

        private static readonly string[] HistoryTypes = { "BOOKING", "LFG", "TOURNAMENT" };

        /// <summary>
        /// Lịch sử check-in của chính người chơi (mới nhất trước): vé đặt sân, vé kèo LFG và vé giải đấu
        /// (giải đấu đội: lượt check-in của đội mà người chơi đang là thành viên). type lọc theo một loại vé
        /// </summary>
        public async Task<ApiResponse<List<MyTicketResponse>?>> GetMyTicketsAsync(Guid userId)
        {
            var now = DateTimeOffset.UtcNow;
            static string StatusOf(bool cancelled, bool checkedIn, bool ended, bool pending) =>
                cancelled ? "CANCELLED" : checkedIn ? "CHECKED_IN" : ended ? "EXPIRED" : pending ? "PENDING_PAYMENT" : "ACTIVE";

            // Vé đặt sân: bỏ dòng góp tiền của người chơi kèo (không có mã) và người bị bỏ khỏi đơn
            var bookings = await _context.BookingParticipants.AsNoTracking()
                .Where(p => p.UserId == userId && !p.IsDeleted && p.QrCode != null && !p.Booking.IsDeleted)
                .Select(p => new
                {
                    p.BookingId, p.QrCode, p.IsCheckedIn, p.Booking.Status,
                    Facility = p.Booking.CourtSlot.Court.Facility.Name, Court = p.Booking.CourtSlot.Court.Name,
                    p.Booking.CourtSlot.StartTime, p.Booking.CourtSlot.EndTime
                }).ToListAsync();

            var lfgs = await _context.LfgParticipants.AsNoTracking()
                .Where(p => p.UserId == userId && !p.IsDeleted && p.QrCode != null && p.Status == LfgParticipantStatus.ACCEPTED)
                .Select(p => new
                {
                    p.LfgCardId, p.QrCode, p.IsCheckedIn, CardStatus = p.LfgCard.Status,
                    Facility = p.LfgCard.Booking.CourtSlot.Court.Facility.Name, Court = p.LfgCard.Booking.CourtSlot.Court.Name,
                    p.LfgCard.Booking.CourtSlot.StartTime, p.LfgCard.Booking.CourtSlot.EndTime
                }).ToListAsync();

            var tours = await _context.TournamentParticipants.AsNoTracking()
                .Where(p => p.UserId == userId && !p.IsDeleted && p.QrCode != null && !p.Tournament.IsDeleted)
                .Select(p => new
                {
                    p.Id, p.TeamId, p.PaymentStatus,
                    p.TournamentId, p.QrCode, p.IsCheckedIn, p.Tournament.Name, p.Tournament.Status,
                    Facility = p.Tournament.Facility.Name, p.Tournament.StartDate, p.Tournament.EndDate
                }).ToListAsync();

            // Vé giải điểm danh theo trận: các trận đã đủ 2 bên của đấu thủ / đội, mỗi trận 1 mã QR (TM-...)
            var tourIds = tours.Select(t => t.TournamentId).Distinct().ToList();
            var tourRows = await _context.TournamentParticipants.AsNoTracking()
                .Where(x => tourIds.Contains(x.TournamentId) && !x.IsDeleted).Select(x => new { x.Id, x.TournamentId, x.TeamId }).ToListAsync();
            var tourMatches = await _context.BracketMatches.AsNoTracking()
                .Where(m => tourIds.Contains(m.TournamentId) && !m.IsDeleted && m.Participant1Id != null && m.Participant2Id != null)
                .Select(m => new
                {
                    m.Id, m.TournamentId, m.RoundName, m.GroupName, m.Status, P1 = m.Participant1Id!.Value, P2 = m.Participant2Id!.Value,
                    P1Name = m.Participant1!.Team != null ? m.Participant1.Team.Name : m.Participant1.User!.FullName,
                    P2Name = m.Participant2!.Team != null ? m.Participant2.Team.Name : m.Participant2.User!.FullName,
                    Court = m.CourtSlot != null ? m.CourtSlot.Court.Name : null,
                    Start = m.CourtSlot != null ? (DateTimeOffset?)m.CourtSlot.StartTime : null,
                    End = m.CourtSlot != null ? (DateTimeOffset?)m.CourtSlot.EndTime : null
                }).ToListAsync();
            var myTourIds = tours.Select(t => t.Id).ToList();
            var matchCheckIns = (await _context.CheckInLogs.AsNoTracking()
                    .Where(c => !c.IsDeleted && c.BracketMatchId != null && c.TournamentParticipantId != null && myTourIds.Contains(c.TournamentParticipantId.Value))
                    .Select(c => new { Pid = c.TournamentParticipantId!.Value, Mid = c.BracketMatchId!.Value }).ToListAsync())
                .Select(x => (x.Pid, x.Mid)).ToHashSet();
            var signingKey = BookingService.QrSigningKey(_configuration);
            List<MyTicketMatchResponse> MatchesOf(Guid pid, Guid tournamentId, Guid? teamId, string? qrCode, PaymentStatus paymentStatus, TournamentStatus tourStatus)
            {
                var side = tourRows.Where(r => r.TournamentId == tournamentId && (r.Id == pid || (teamId != null && r.TeamId == teamId))).Select(r => r.Id).ToHashSet();
                bool usable = qrCode != null && paymentStatus is PaymentStatus.PAID or PaymentStatus.CHECKED_IN;
                return tourMatches.Where(m => m.TournamentId == tournamentId && (side.Contains(m.P1) || side.Contains(m.P2)))
                    .OrderBy(m => m.Start ?? DateTimeOffset.MaxValue)
                    .Select(m =>
                    {
                        bool checkedIn = matchCheckIns.Contains((pid, m.Id));
                        var status = tourStatus == TournamentStatus.CANCELLED ? "CANCELLED" : m.Status == "FINISHED" ? "FINISHED" : checkedIn ? "CHECKED_IN" : "ACTIVE";
                        return new MyTicketMatchResponse
                        {
                            MatchId = m.Id, RoundName = m.RoundName, GroupName = m.GroupName, OpponentName = side.Contains(m.P1) ? m.P2Name : m.P1Name,
                            CourtName = m.Court, StartTime = m.Start == null ? null : VietnamTime.ToVietnam(m.Start.Value),
                            EndTime = m.End == null ? null : VietnamTime.ToVietnam(m.End.Value),
                            QrCode = usable && status is "ACTIVE" or "CHECKED_IN" ? QrTokens.MatchTicket(m.Id, pid, qrCode!, signingKey) : null,
                            IsCheckedIn = checkedIn, Status = status
                        };
                    }).ToList();
            }

            var result = new List<MyTicketResponse>();
            result.AddRange(bookings.Select(b => new MyTicketResponse
            {
                TicketType = "BOOKING", RefId = b.BookingId, FacilityName = b.Facility, CourtName = b.Court,
                StartTime = VietnamTime.ToVietnam(b.StartTime), EndTime = VietnamTime.ToVietnam(b.EndTime),
                IsCheckedIn = b.IsCheckedIn,
                Status = StatusOf(b.Status == BookingStatus.CANCELLED, b.IsCheckedIn, b.EndTime <= now, b.Status == BookingStatus.PENDING),
                QrCode = b.Status == BookingStatus.PENDING ? null : b.QrCode
            }));
            result.AddRange(lfgs.Select(l => new MyTicketResponse
            {
                TicketType = "LFG", RefId = l.LfgCardId, FacilityName = l.Facility, CourtName = l.Court,
                StartTime = VietnamTime.ToVietnam(l.StartTime), EndTime = VietnamTime.ToVietnam(l.EndTime),
                QrCode = l.QrCode, IsCheckedIn = l.IsCheckedIn,
                Status = StatusOf(l.CardStatus == LfgCardStatus.CANCELLED, l.IsCheckedIn, l.EndTime <= now, false)
            }));
            result.AddRange(tours.Select(t => new MyTicketResponse
            {
                TicketType = "TOURNAMENT", RefId = t.TournamentId, Title = t.Name, FacilityName = t.Facility,
                StartTime = t.StartDate == null ? null : VietnamTime.ToVietnam(t.StartDate.Value),
                EndTime = t.EndDate == null ? null : VietnamTime.ToVietnam(t.EndDate.Value),
                QrCode = t.QrCode, IsCheckedIn = t.IsCheckedIn,
                // Điểm danh theo từng trận (Matches) nên vé giải không chuyển CHECKED_IN sau trận đầu
                Status = StatusOf(t.Status == TournamentStatus.CANCELLED, false,
                    t.Status == TournamentStatus.FINISHED || (t.EndDate != null && t.EndDate <= now), false),
                Matches = MatchesOf(t.Id, t.TournamentId, t.TeamId, t.QrCode, t.PaymentStatus, t.Status)
            }));

            return new ApiResponse<List<MyTicketResponse>?>
            {
                StatusCode = 200, Message = "Success",
                Data = result.OrderBy(t => t.StartTime ?? DateTimeOffset.MaxValue).ToList()
            };
        }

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

        /// <summary>Người check-in vé đơn là chủ kèo LFG của đơn và trễ quá 15 phút: trừ điểm Fair Play (dùng chung cho quét QR và điểm danh thủ công)</summary>
        internal static async Task<string> PenalizeLfgHostLateAsync(ApplicationDbContext context, Guid bookingId, Guid userId, DateTimeOffset startTime)
        {
            var hostCard = await context.LfgCards.AsNoTracking().Where(c => c.BookingId == bookingId && c.HostId == userId && c.Status != LfgCardStatus.CANCELLED && !c.IsDeleted)
                .Select(c => new { c.Id, c.SideSize }).FirstOrDefaultAsync();
            return hostCard == null ? "" : await PenalizeLateAsync(context, userId, hostCard.Id, hostCard.SideSize, null, startTime);
        }

        /// <summary>Check-in kèo LFG sau giờ bắt đầu quá 15 phút: trừ điểm Fair Play (kèo đối kháng thì trừ người đại diện)</summary>
        private static async Task<string> PenalizeLateAsync(ApplicationDbContext context, Guid userId, Guid cardId, int? sideSize, Guid? invitedById, DateTimeOffset startTime)
        {
            if (DateTimeOffset.UtcNow <= startTime + FairPlayRules.LateAfter) return "";
            var target = LfgRules.Representative(sideSize, userId, invitedById);
            var applied = await FairPlayRules.ApplyAsync(context, target, FairPlayRules.LatePenalty, FairPlayRules.SourceLate,
                target == userId ? "Check-in kèo LFG trễ quá 15 phút" : "Người trong nhóm bạn đại diện check-in kèo LFG trễ quá 15 phút", cardId);
            return applied == 0 ? "" : $" Người chơi đến trễ quá {FairPlayRules.LateAfter.TotalMinutes:0} phút nên bị trừ {Math.Abs(applied):0.##} điểm Fair Play.";
        }
    }
}
