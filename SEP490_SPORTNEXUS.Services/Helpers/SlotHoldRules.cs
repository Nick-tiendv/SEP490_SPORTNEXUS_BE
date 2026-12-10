using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>
    /// Ca sân ở trạng thái Reserved được giữ bởi 1 trận đấu (BracketMatch.CourtSlotId, hoặc trận đặt giờ riêng có khung giờ chồng lên ca trên cùng sân)
    /// hoặc bởi khung giờ của 1 giải (CourtSlot.TournamentId). Ca chỉ thật sự bị giữ khi trận / giải đó còn diễn ra.
    /// </summary>
    public static class SlotHoldRules
    {
        /// <summary>Giải còn diễn ra: chưa xóa, chưa kết thúc / bị hủy</summary>
        public static Task<bool> IsTournamentActiveAsync(ApplicationDbContext context, Guid tournamentId) =>
            context.Tournaments.AsNoTracking().AnyAsync(t => t.Id == tournamentId && !t.IsDeleted
                && t.Status != TournamentStatus.FINISHED && t.Status != TournamentStatus.CANCELLED);

        /// <summary>
        /// Ca đang được 1 trận chưa kết thúc (trừ exceptMatchId) giữ: trận gắn đúng ca này, hoặc trận đặt giờ riêng (StartTime / EndTime)
        /// trên cùng sân có khung giờ chồng lên ca (1 trận có thể trải qua nhiều ca liền nhau)
        /// </summary>
        public static async Task<bool> IsHeldByMatchAsync(ApplicationDbContext context, Guid slotId, Guid? exceptMatchId = null)
        {
            var slot = await context.CourtSlots.AsNoTracking().Where(s => s.Id == slotId)
                .Select(s => new { s.CourtId, s.StartTime, s.EndTime }).FirstOrDefaultAsync();
            if (slot == null) return false;
            return await context.BracketMatches.AnyAsync(m => m.Id != exceptMatchId && !m.IsDeleted
                && m.Status != "FINISHED" && !m.Tournament.IsDeleted && m.Tournament.Status != TournamentStatus.FINISHED && m.Tournament.Status != TournamentStatus.CANCELLED
                && (m.CourtSlotId == slotId
                    || (m.StartTime != null && m.EndTime != null && m.CourtSlot!.CourtId == slot.CourtId && m.StartTime < slot.EndTime && slot.StartTime < m.EndTime)));
        }

        /// <summary>
        /// Tên các trận chưa kết thúc (trừ exceptMatchId) đang chiếm sân courtId trong khung [start, end) theo giờ thực tế của trận
        /// (giờ tự đặt, không có thì giờ ca). Rỗng = sân trống khung đó
        /// </summary>
        public static Task<List<string>> CourtConflictsAsync(ApplicationDbContext context, Guid courtId, DateTimeOffset start, DateTimeOffset end, Guid? exceptMatchId = null) =>
            context.BracketMatches.AsNoTracking().Where(m => m.Id != exceptMatchId && !m.IsDeleted && m.Status != "FINISHED"
                    && m.CourtSlot != null && m.CourtSlot.CourtId == courtId
                    && !m.Tournament.IsDeleted && m.Tournament.Status != TournamentStatus.FINISHED && m.Tournament.Status != TournamentStatus.CANCELLED
                    && (m.StartTime ?? m.CourtSlot.StartTime) < end && start < (m.EndTime ?? m.CourtSlot.EndTime))
                .Select(m => m.Tournament.Name + " - " + m.RoundName).ToListAsync();

        /// <summary>Ca đang bị giữ thật sự: bởi trận chưa kết thúc hoặc bởi khung giờ của giải còn diễn ra</summary>
        public static async Task<bool> IsSlotHeldAsync(ApplicationDbContext context, Guid slotId)
        {
            if (await IsHeldByMatchAsync(context, slotId)) return true;
            var tournamentId = await context.CourtSlots.Where(s => s.Id == slotId).Select(s => s.TournamentId).FirstOrDefaultAsync();
            return tournamentId.HasValue && await IsTournamentActiveAsync(context, tournamentId.Value);
        }
    }
}
