using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Bookings;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Check-out khi khách rời sân và phụ phí chơi lố giờ: chủ sân quét lại mã QR vé (đặt sân / kèo) lúc khách rời sân,
    /// hệ thống ghi giờ ra thực tế và phụ phí (thu tại quầy, không trừ ví). Khách không quét thì hệ thống vẫn tự check-out lúc hết ca
    /// và báo chủ sân; chủ sân có thể tự ghi nhận giờ ra. Lượt check-in / check-out là bằng chứng khi khiếu nại
    /// </summary>
    public partial class CheckInService
    {
        public async Task<ApiResponse<object?>> ScanCheckOutAsync(Guid ownerId, Guid facilityId, string qrCode)
        {
            if (string.IsNullOrWhiteSpace(qrCode)) return Res(400, "Mã QR không được để trống.");
            if (!await _context.Facilities.AnyAsync(f => f.Id == facilityId && f.OwnerId == ownerId && !f.IsDeleted))
                return Res(403, "Bạn không phải chủ của cơ sở này nên không thể check-out tại đây.");

            qrCode = qrCode.Trim();
            const string tournamentMessage = "Vé giải đấu được check-out theo kết quả trận, không quét check-out.";
            if (QrTokens.TryParseMatchTicket(qrCode, out _, out _, out _)) return Res(400, tournamentMessage);
            bool isStatic = false;
            long window = 0; string signature = "";
            QrTokens.TicketKind kind; Guid participantId;
            var staticHit = await FindStaticTicketAsync(qrCode);
            if (staticHit != null) { (kind, participantId) = staticHit.Value; isStatic = true; }
            else if (!QrTokens.TryParseDynamic(qrCode, out kind, out participantId, out window, out signature))
                return Res(400, InvalidQrMessage);
            if (kind == QrTokens.TicketKind.Tournament) return Res(400, tournamentMessage);
            var signingKey = BookingService.QrSigningKey(_configuration);

            Guid bookingId;
            if (kind == QrTokens.TicketKind.Booking)
            {
                var bp = await _context.BookingParticipants.AsNoTracking().FirstOrDefaultAsync(x => x.Id == participantId);
                if (bp == null || string.IsNullOrEmpty(bp.QrCode) || (!isStatic && !QrTokens.VerifyDynamic(bp.Id, bp.QrCode, window, signature, signingKey)))
                    return Res(400, ExpiredQrMessage);
                bookingId = bp.BookingId;
            }
            else
            {
                var lp = await _context.LfgParticipants.AsNoTracking().Include(x => x.LfgCard).FirstOrDefaultAsync(x => x.Id == participantId && !x.IsDeleted);
                if (lp == null || string.IsNullOrEmpty(lp.QrCode) || (!isStatic && !QrTokens.VerifyDynamic(lp.Id, lp.QrCode, window, signature, signingKey)))
                    return Res(400, ExpiredQrMessage);
                bookingId = lp.LfgCard.BookingId;
            }

            var now = DateTimeOffset.UtcNow;
            using var tx = await _context.Database.BeginTransactionAsync();
            var (booking, error) = await LockBookingForCheckOutAsync(bookingId);
            if (error != null) return error;
            var slot = booking!.CourtSlot;
            if (slot.Court.FacilityId != facilityId) return Res(400, "Vé này không thuộc cụm sân hiện tại!");
            if (now < slot.StartTime) return Res(400, "Ca chơi chưa bắt đầu, chưa thể check-out.");
            if (now > slot.EndTime + BookingOvertime.QrWindow)
                return Res(400, $"Đã quá {BookingOvertime.QrWindow.TotalMinutes:0} phút sau giờ hết ca nên không quét check-out được nữa. "
                    + $"Chủ sân ghi nhận giờ ra trong chi tiết đơn (trong {BookingOvertime.OwnerRecordWindow.TotalHours:0} giờ sau giờ hết ca).");

            var logs = await SessionLogs(bookingId).ToListAsync();
            if (logs.Count == 0) return Res(400, "Chưa có người chơi nào check-in ca này nên không có gì để check-out.");
            var ended = logs.Where(l => l.CheckOutType == CheckOutType.OWNER).Select(l => l.CheckedOutAt).Min();
            if (ended.HasValue) return Res(400, $"Chủ sân đã kết thúc ca này lúc {VietnamTime.ToVietnam(ended.Value):HH:mm}, không cần check-out.");

            // Mọi lượt còn mở hoặc đã được hệ thống tự check-out lúc hết ca: giờ ra = lúc quét
            foreach (var log in logs.Where(l => l.CheckedOutAt == null || l.CheckOutType == CheckOutType.AUTO))
            {
                log.CheckedOutAt = now;
                log.CheckOutType = CheckOutType.QR;
            }
            var (minutes, billable, fee) = RecordOvertime(booking, now, BookingOvertime.SourceQr, ownerId);
            await _context.SaveChangesAsync();
            await tx.CommitAsync();

            var result = BookingOvertime.Describe(minutes, billable, fee);
            await NotifyOvertimeAsync(booking, minutes, fee, result);
            return new ApiResponse<object?>
            {
                StatusCode = 200,
                Message = $"Check-out lúc {VietnamTime.ToVietnam(now):HH:mm}, {result}.",
                Data = OvertimeData(booking, billable)
            };
        }

        public async Task<ApiResponse<object?>> RecordOvertimeAsync(Guid ownerId, Guid bookingId, DateTimeOffset actualEndAt)
        {
            var now = DateTimeOffset.UtcNow;
            using var tx = await _context.Database.BeginTransactionAsync();
            var (booking, error) = await LockBookingForCheckOutAsync(bookingId);
            if (error != null) return error;
            var slot = booking!.CourtSlot;
            if (slot.Court.Facility.OwnerId != ownerId) return Res(403, "Bạn không có quyền ghi nhận giờ ra cho đơn của cơ sở khác.");
            if (now < slot.EndTime) return Res(400, "Ca chơi chưa hết giờ. Khách về sớm thì bấm Kết thúc ca.");
            if (now > slot.EndTime + BookingOvertime.OwnerRecordWindow)
                return Res(400, $"Đã quá hạn ghi nhận giờ ra ({BookingOvertime.OwnerRecordWindow.TotalHours:0} giờ sau giờ hết ca).");
            if (!await SessionLogs(bookingId).AnyAsync()) return Res(400, "Chưa có người chơi nào check-in ca này.");
            if (actualEndAt <= slot.EndTime) return Res(400, $"Giờ ra phải sau giờ hết ca ({VietnamTime.ToVietnam(slot.EndTime):HH:mm}).");
            if (actualEndAt > now) return Res(400, "Giờ ra không được ở tương lai.");

            var (minutes, billable, fee) = RecordOvertime(booking, actualEndAt, BookingOvertime.SourceOwner, ownerId);
            AuditTrail.Add(_context, ownerId, "RECORD_BOOKING_OVERTIME", "Bookings", null,
                new { booking.Id, booking.ActualEndAt, booking.OvertimeMinutes, booking.OvertimeFee });
            await _context.SaveChangesAsync();
            await tx.CommitAsync();

            var result = BookingOvertime.Describe(minutes, billable, fee);
            await NotifyOvertimeAsync(booking, minutes, fee, result);
            return new ApiResponse<object?>
            {
                StatusCode = 200,
                Message = $"Đã ghi nhận giờ ra {VietnamTime.ToVietnam(actualEndAt):HH:mm}, {result}.",
                Data = OvertimeData(booking, billable)
            };
        }

        private static ApiResponse<object?> Res(int code, string message) => new() { StatusCode = code, Message = message };

        /// <summary>Khóa đơn (cùng thứ tự với quét check-in / kết thúc ca) rồi nạp đơn kèm ca sân, sân, cơ sở</summary>
        private async Task<(Booking? Booking, ApiResponse<object?>? Error)> LockBookingForCheckOutAsync(Guid bookingId)
        {
            await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Bookings\" WHERE \"Id\" = {bookingId} FOR UPDATE");
            var booking = await _context.Bookings.Include(b => b.CourtSlot).ThenInclude(s => s.Court).ThenInclude(c => c.Facility)
                .FirstOrDefaultAsync(b => b.Id == bookingId && !b.IsDeleted);
            if (booking == null) return (null, Res(404, "Không tìm thấy đơn đặt sân."));
            if (booking.Status == BookingStatus.CANCELLED) return (null, Res(400, "Đơn đặt sân đã bị hủy."));
            // Giờ ra quét QR là bằng chứng: không quét lại, không sửa thủ công
            if (booking.OvertimeSource == BookingOvertime.SourceQr)
                return (null, Res(400, $"Ca này đã quét check-out lúc {VietnamTime.ToVietnam(booking.ActualEndAt!.Value):HH:mm}."));
            return (booking, null);
        }

        /// <summary>Lượt check-in của đơn: vé đơn và vé kèo LFG gắn với đơn</summary>
        private IQueryable<Repositories.Entities.Facilities.CheckInLog> SessionLogs(Guid bookingId) =>
            _context.CheckInLogs.Where(c => !c.IsDeleted
                && ((c.BookingParticipantId != null && c.BookingParticipant!.BookingId == bookingId)
                    || (c.LfgParticipantId != null && c.LfgParticipant!.LfgCard.BookingId == bookingId)));

        private static (int Minutes, int Billable, decimal Fee) RecordOvertime(Booking booking, DateTimeOffset actualEnd, string source, Guid ownerId)
        {
            var slot = booking.CourtSlot;
            var (minutes, billable, fee) = BookingOvertime.Calculate(slot.StartTime, slot.EndTime, slot.Price, actualEnd);
            booking.ActualEndAt = actualEnd;
            booking.OvertimeMinutes = minutes;
            booking.OvertimeFee = fee;
            booking.OvertimeSource = source;
            booking.OvertimeRecordedById = ownerId;
            return (minutes, billable, fee);
        }

        private static object OvertimeData(Booking b, int billable) => new
        {
            bookingId = b.Id,
            actualEndAt = VietnamTime.ToVietnam(b.ActualEndAt!.Value),
            overtimeMinutes = b.OvertimeMinutes,
            billableMinutes = billable,
            overtimeFee = b.OvertimeFee,
            overtimeSource = b.OvertimeSource
        };

        /// <summary>Báo chủ đơn giờ ra và phụ phí (nếu lố) để làm bằng chứng; lỗi gửi không ảnh hưởng check-out</summary>
        private async Task NotifyOvertimeAsync(Booking booking, int minutes, decimal fee, string result)
        {
            if (minutes <= 0) return;
            try
            {
                await _notificationService.SendAndLogNotificationAsync(booking.HostId, fee > 0 ? "Phụ phí chơi lố giờ" : "Ghi nhận giờ ra",
                    $"Ca {booking.CourtSlot.Court.Name} ({VietnamTime.ToVietnam(booking.CourtSlot.StartTime):HH:mm} - {VietnamTime.ToVietnam(booking.CourtSlot.EndTime):HH:mm} "
                    + $"ngày {VietnamTime.ToVietnam(booking.CourtSlot.StartTime):dd/MM}) kết thúc lúc {VietnamTime.ToVietnam(booking.ActualEndAt!.Value):HH:mm}, {result}.",
                    NotificationTypes.Booking, NotificationReferenceTypes.Booking, booking.Id);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Send overtime notification failed for booking {BookingId}", booking.Id);
            }
        }

        /// <summary>Hệ thống vừa tự check-out lúc hết ca (khách chưa quét): báo chủ sân để quét check-out khi khách rời sân hoặc tự ghi nhận giờ ra</summary>
        private async Task NotifyOwnersAutoCheckedOutAsync(IReadOnlyCollection<Guid> bookingIds)
        {
            var rows = await _context.Bookings.AsNoTracking()
                .Where(b => bookingIds.Contains(b.Id) && b.OvertimeSource == null)
                .Select(b => new { b.Id, b.CourtSlot.Court.Facility.OwnerId, Court = b.CourtSlot.Court.Name, b.CourtSlot.StartTime, b.CourtSlot.EndTime })
                .ToListAsync();
            foreach (var b in rows)
            {
                try
                {
                    await _notificationService.SendAndLogNotificationAsync(b.OwnerId, "Ca sân đã tự check-out",
                        $"Ca {b.Court} ({VietnamTime.ToVietnam(b.StartTime):HH:mm} - {VietnamTime.ToVietnam(b.EndTime):HH:mm} ngày {VietnamTime.ToVietnam(b.StartTime):dd/MM}) "
                        + $"đã tự check-out lúc hết giờ vì khách chưa quét mã check-out. Nếu khách còn chơi, quét mã vé khi khách rời sân "
                        + $"(trong {BookingOvertime.QrWindow.TotalMinutes:0} phút) hoặc ghi nhận giờ ra trong chi tiết đơn (trong {BookingOvertime.OwnerRecordWindow.TotalHours:0} giờ).",
                        NotificationTypes.Booking, NotificationReferenceTypes.Booking, b.Id);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Send auto check-out notification failed for booking {BookingId}", b.Id);
                }
            }
        }
    }
}
