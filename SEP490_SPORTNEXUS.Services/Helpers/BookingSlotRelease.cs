using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Bookings;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>
    /// Trả ca của đơn vừa hủy. Khi đặt nhiều ca liền nhau cùng sân, BookingService.MergeConsecutiveSlots nối ca đầu thành 1 ca dài
    /// và xóa mềm các ca sau (đánh dấu bằng MarkMergedPiece). Hủy đơn thì tách lại đúng các ca ban đầu, không để lại ca dài giá cộng dồn
    /// </summary>
    public static class BookingSlotRelease
    {
        /// <summary>
        /// Đánh dấu ca con đã gộp vào ca dài của đơn: xóa mềm + Booked. Không luồng nào khác tạo ra cặp này
        /// (mọi luồng xóa ca đều bỏ qua ca Booked), nên khi hủy đơn tìm lại được đúng các ca con
        /// </summary>
        public static void MarkMergedPiece(CourtSlot piece)
        {
            piece.IsDeleted = true;
            piece.Status = CourtSlotStatus.Booked;
            piece.HeldByUserId = null;
            piece.HeldUntil = null;
        }

        /// <summary>
        /// Đưa ca của đơn đã hủy về status (Available / Maintenance). Ca dài do gộp: ca dài (đơn đã hủy vẫn trỏ tới, giữ nguyên giờ / giá
        /// để lịch sử đơn đúng) bị xóa mềm, tạo lại ca đầu và khôi phục các ca con với giờ, giá ban đầu.
        /// Ca đã được đơn khác đặt lại thì không đụng vào. Gọi trong transaction của luồng hủy (có SaveChanges giữa chừng)
        /// </summary>
        public static async Task ReleaseAsync(ApplicationDbContext context, Booking booking, CourtSlotStatus status)
        {
            var slot = booking.CourtSlot;
            if (slot == null) return;
            if (await context.Bookings.AnyAsync(b => b.CourtSlotId == slot.Id && b.Id != booking.Id && !b.IsDeleted && b.Status != BookingStatus.CANCELLED))
                return;

            var pieces = slot.IsDeleted ? new List<CourtSlot>() : await context.CourtSlots
                .Where(s => s.CourtId == slot.CourtId && s.IsDeleted && s.Status == CourtSlotStatus.Booked
                    && s.StartTime > slot.StartTime && s.EndTime <= slot.EndTime)
                .OrderBy(s => s.StartTime)
                .ToListAsync();
            decimal headPrice = slot.Price - pieces.Sum(p => p.Price);
            if (!IsMergedChain(slot, pieces) || headPrice < 0
                || await context.CourtSlots.AnyAsync(s => s.CourtId == slot.CourtId && s.Id != slot.Id && !s.IsDeleted
                    && s.StartTime < slot.EndTime && s.EndTime > slot.StartTime))
            {
                slot.Status = status;
                return;
            }

            slot.Status = status;
            slot.IsDeleted = true;
            // Lưu trước để ca dài ra khỏi ràng buộc không trùng (CourtId, StartTime) của ca chưa xóa, rồi mới tạo lại ca đầu cùng giờ bắt đầu
            await context.SaveChangesAsync();

            context.CourtSlots.Add(new CourtSlot
            {
                Id = Guid.NewGuid(),
                CourtId = slot.CourtId,
                StartTime = slot.StartTime,
                EndTime = pieces[0].StartTime,
                Price = headPrice,
                Status = status
            });
            foreach (var p in pieces)
            {
                p.IsDeleted = false;
                p.Status = status;
            }
        }

        /// <summary>Các ca con nối liền nhau, nằm sau ca đầu và kết thúc đúng giờ kết thúc của ca dài</summary>
        private static bool IsMergedChain(CourtSlot slot, List<CourtSlot> pieces)
        {
            if (pieces.Count == 0 || pieces[0].StartTime <= slot.StartTime || pieces[^1].EndTime != slot.EndTime) return false;
            for (int i = 0; i < pieces.Count; i++)
            {
                if (pieces[i].EndTime <= pieces[i].StartTime) return false;
                if (i > 0 && pieces[i].StartTime != pieces[i - 1].EndTime) return false;
            }
            return true;
        }
    }
}
