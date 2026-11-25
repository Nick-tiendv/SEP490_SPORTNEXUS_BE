using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>
    /// Khóa các ca Ban tổ chức đã chọn khi Admin duyệt giải: ca còn trống chuyển sang Reserved và gắn với giải,
    /// ca đã có khách đặt / bị giải - trận khác giữ / đã qua giờ thì bỏ qua và trả về danh sách để báo.
    /// Phải gọi trong transaction của nơi gọi (SELECT ... FOR UPDATE để không đè ca khách vừa đặt)
    /// </summary>
    public static class RequestedSlotReservation
    {
        public static async Task<TournamentCourtBlockResultResponse> ReserveAsync(ApplicationDbContext context, Guid tournamentId, List<Guid> slotIds, DateTimeOffset now)
        {
            var result = new TournamentCourtBlockResultResponse();
            if (slotIds.Count == 0) return result;

            var slots = await context.CourtSlots
                .FromSqlInterpolated($"SELECT * FROM \"CourtSlots\" WHERE \"Id\" = ANY({slotIds.ToArray()}) ORDER BY \"Id\" FOR UPDATE")
                .ToListAsync();
            result.MatchedSlots = slots.Count;
            var courtIds = slots.Select(s => s.CourtId).Distinct().ToList();
            var courtNames = await context.Courts.AsNoTracking().Where(c => courtIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name);
            var ids = slots.Select(s => s.Id).ToList();
            var bookings = (await context.Bookings.AsNoTracking()
                .Where(b => ids.Contains(b.CourtSlotId) && !b.IsDeleted && b.Status != BookingStatus.CANCELLED)
                .Select(b => new { b.Id, b.CourtSlotId }).ToListAsync())
                .GroupBy(b => b.CourtSlotId).ToDictionary(g => g.Key, g => g.First().Id);

            foreach (var slot in slots.OrderBy(s => s.StartTime))
            {
                if (slot.TournamentId == tournamentId && slot.Status == CourtSlotStatus.Reserved)
                {
                    result.AlreadyBlockedSlots++;
                    continue;
                }
                string? conflict = null;
                if (slot.IsDeleted) conflict = "Ca đã bị xóa";
                else if (slot.StartTime <= now) conflict = "Ca đã qua giờ";
                else if (bookings.ContainsKey(slot.Id) || slot.Status is CourtSlotStatus.Booked or CourtSlotStatus.Locking) conflict = "Đã có khách đặt";
                else if (slot.Status == CourtSlotStatus.Maintenance) conflict = "Sân đang bảo trì";
                else if (slot.Status == CourtSlotStatus.Reserved && await SlotHoldRules.IsSlotHeldAsync(context, slot.Id)) conflict = "Đã được giữ cho giải / trận đấu khác";

                if (conflict != null)
                {
                    result.Conflicts.Add(new TournamentCourtConflictItem
                    {
                        SlotId = slot.Id,
                        CourtId = slot.CourtId,
                        CourtName = courtNames.GetValueOrDefault(slot.CourtId) ?? "",
                        StartTime = VietnamTime.ToVietnam(slot.StartTime),
                        EndTime = VietnamTime.ToVietnam(slot.EndTime),
                        Reason = conflict,
                        BookingId = bookings.TryGetValue(slot.Id, out var bid) ? bid : null
                    });
                    continue;
                }

                slot.Status = CourtSlotStatus.Reserved;
                slot.TournamentId = tournamentId;
                result.BlockedSlots++;
            }
            return result;
        }
    }
}
