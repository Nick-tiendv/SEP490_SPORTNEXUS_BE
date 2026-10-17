using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>
    /// Ca sân ở trạng thái Reserved được giữ bởi 1 trận đấu (BracketMatch.CourtSlotId)
    /// hoặc bởi khung giờ của 1 giải (CourtSlot.TournamentId). Ca chỉ thật sự bị giữ khi trận / giải đó còn diễn ra.
    /// </summary>
    public static class SlotHoldRules
    {
        /// <summary>Giải còn diễn ra: chưa xóa, chưa kết thúc; giải mẹ thì còn ít nhất 1 bảng con chưa kết thúc</summary>
        public static async Task<bool> IsTournamentActiveAsync(ApplicationDbContext context, Guid tournamentId)
        {
            var tour = await context.Tournaments.AsNoTracking()
                .Where(t => t.Id == tournamentId)
                .Select(t => new { t.IsDeleted, t.Status })
                .FirstOrDefaultAsync();
            if (tour == null || tour.IsDeleted || tour.Status == TournamentStatus.FINISHED || tour.Status == TournamentStatus.CANCELLED) return false;

            var children = await context.Tournaments.AsNoTracking()
                .Where(c => c.ParentTournamentId == tournamentId && !c.IsDeleted)
                .Select(c => c.Status)
                .ToListAsync();
            return children.Count == 0 || children.Any(s => s != TournamentStatus.FINISHED && s != TournamentStatus.CANCELLED);
        }

        /// <summary>Ca đang được 1 trận chưa kết thúc (trừ exceptMatchId) giữ</summary>
        public static Task<bool> IsHeldByMatchAsync(ApplicationDbContext context, Guid slotId, Guid? exceptMatchId = null) =>
            context.BracketMatches.AnyAsync(m => m.CourtSlotId == slotId && m.Id != exceptMatchId && !m.IsDeleted
                && m.Status != "FINISHED" && !m.Tournament.IsDeleted && m.Tournament.Status != TournamentStatus.FINISHED && m.Tournament.Status != TournamentStatus.CANCELLED);

        /// <summary>Ca đang bị giữ thật sự: bởi trận chưa kết thúc hoặc bởi khung giờ của giải còn diễn ra</summary>
        public static async Task<bool> IsSlotHeldAsync(ApplicationDbContext context, Guid slotId)
        {
            if (await IsHeldByMatchAsync(context, slotId)) return true;
            var tournamentId = await context.CourtSlots.Where(s => s.Id == slotId).Select(s => s.TournamentId).FirstOrDefaultAsync();
            return tournamentId.HasValue && await IsTournamentActiveAsync(context, tournamentId.Value);
        }
    }
}
