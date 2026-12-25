using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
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
    /// Tiền thuê ca sân của giải và giải quá ngày kết thúc:
    /// - Job: ca đã đá xong thì chuyển tiền thuê đang giữ cho chủ sân (trừ phí nền tảng)
    /// - Job: giải đã duyệt quá ngày kết thúc 24h mà chưa xong thì nhắc Ban tổ chức; quá 48h thì trả ca, chốt tiền thuê
    ///   và chuyển cho Admin quyết định lệ phí người chơi (chuyển Ban tổ chức hay hoàn người chơi)
    /// </summary>
    public partial class TournamentService
    {
        internal static TimeSpan OverdueRemindAfter => RuntimeSettings.Hours(SettingKeys.TournamentRentalOverdueRemindHours);
        internal static TimeSpan OverdueAdminAfter => RuntimeSettings.Hours(SettingKeys.TournamentRentalOverdueAdminHours);

        /// <summary>Job: chuyển tiền thuê các ca đã đá xong cho chủ sân. Trả về số ca đã chốt</summary>
        private async Task<int> ProcessRentalPayoutsAsync(DateTimeOffset now)
        {
            var tournamentIds = await _context.TournamentCourtRentals.AsNoTracking()
                .Where(r => !r.IsDeleted && r.Status == TournamentRentalStatuses.Held && r.CourtSlot.EndTime <= now
                    && r.Tournament.ApprovalStatus == TournamentApprovalStatuses.Approved)
                .Select(r => r.TournamentId).Distinct().Take(50).ToListAsync();
            int done = 0;
            var refundedByLock = new List<(Guid TournamentId, decimal Amount)>();
            foreach (var id in tournamentIds)
            {
                await using var tx = await _context.Database.BeginTransactionAsync();
                var rentals = (await TournamentRentalHelper.HeldAsync(_context, id)).Where(r => r.CourtSlot.EndTime <= now).ToList();
                var refunded = await SettleEndedRentalsAsync(rentals, now);
                if (refunded > 0) refundedByLock.Add((id, refunded));
                await _context.SaveChangesAsync();
                await tx.CommitAsync();
                done += rentals.Count;
            }
            foreach (var (tid, amount) in refundedByLock.Where(x => x.Amount > 0))
            {
                var t = await _context.Tournaments.AsNoTracking().Where(x => x.Id == tid).Select(x => new { x.OrganizerId, x.Name }).FirstAsync();
                await NotifyTournamentAsync(new[] { t.OrganizerId }, "Hoàn tiền thuê sân do cơ sở bị khóa",
                    $"Cơ sở của giải \"{t.Name}\" đang bị Quản trị viên khóa nên các ca đã qua không thi đấu được. Đã hoàn {amount:N0} Điểm tiền thuê sân về ví của bạn.", tid);
            }
            return done;
        }

        /// <summary>
        /// Chốt tiền thuê các ca đã qua giờ: chuyển cho chủ sân; ca ở cơ sở đang bị Admin khóa (lỗi phía cơ sở, giải không đá được) hoàn 100% cho Ban tổ chức.
        /// Trả về số tiền đã hoàn. Chưa SaveChanges
        /// </summary>
        private async Task<decimal> SettleEndedRentalsAsync(List<TournamentCourtRental> rentals, DateTimeOffset now)
        {
            var slotIds = rentals.Select(r => r.CourtSlotId).ToList();
            var locked = (await _context.CourtSlots.Where(s => slotIds.Contains(s.Id) && s.Court.Facility.IsLocked).Select(s => s.Id).ToListAsync()).ToHashSet();
            var (refunded, _) = await TournamentRentalHelper.SettleAsync(_context, _walletRepo, _configuration, rentals.Where(r => locked.Contains(r.CourtSlotId)).ToList(), now, 100m);
            await TournamentRentalHelper.SettleAsync(_context, _walletRepo, _configuration, rentals.Where(r => !locked.Contains(r.CourtSlotId)).ToList(), now, 0m);
            return refunded;
        }

        /// <summary>Job: giải đã duyệt quá ngày kết thúc mà chưa xong (chưa nhập chung kết, chưa hủy)</summary>
        private async Task<int> ProcessOverdueTournamentsAsync(DateTimeOffset now)
        {
            var remindBefore = now - OverdueRemindAfter;
            var adminBefore = now - OverdueAdminAfter;
            var overdue = await _context.Tournaments
                .Where(t => !t.IsDeleted && t.ApprovalStatus == TournamentApprovalStatuses.Approved && t.SettledAt == null
                    && (t.Status == TournamentStatus.OPEN || t.Status == TournamentStatus.IN_PROGRESS)
                    && t.AwaitingAdminSettlementAt == null
                    && (t.EndDate ?? t.StartDate) != null && (t.EndDate ?? t.StartDate) <= remindBefore)
                .Take(50).ToListAsync();
            int done = 0;
            foreach (var t in overdue)
            {
                var end = (t.EndDate ?? t.StartDate)!.Value;
                if (end <= adminBefore)
                {
                    // Quá 48h: trả ca, chốt tiền thuê (ca đã qua về chủ sân), chờ Admin quyết định lệ phí
                    await using var tx = await _context.Database.BeginTransactionAsync();
                    t.AwaitingAdminSettlementAt = now;
                    t.OverdueRemindedAt ??= now;
                    await _context.SaveChangesAsync();
                    await ReleaseTournamentCourtTimeAsync(t.Id);
                    await tx.CommitAsync();
                    var adminIds = await _context.Accounts.AsNoTracking().Where(a => a.RoleId == RoleIds.Admin && a.IsActive && !a.IsDeleted).Select(a => a.Id).ToListAsync();
                    await NotifyTournamentAsync(adminIds, "Giải quá hạn chưa kết thúc cần xử lý",
                        $"Giải \"{t.Name}\" đã quá ngày kết thúc {OverdueAdminAfter.TotalHours:0} giờ mà Ban tổ chức chưa nhập kết quả chung kết. "
                        + "Vui lòng chọn chuyển lệ phí cho Ban tổ chức hoặc hoàn cho người chơi.", t.Id);
                    await NotifyTournamentAsync(new[] { t.OrganizerId }, "Giải đã chuyển cho Quản trị viên xử lý",
                        $"Giải \"{t.Name}\" quá ngày kết thúc {OverdueAdminAfter.TotalHours:0} giờ mà chưa có kết quả chung kết. Quản trị viên sẽ quyết định lệ phí người chơi.", t.Id);
                    done++;
                }
                else if (t.OverdueRemindedAt == null)
                {
                    t.OverdueRemindedAt = now;
                    await _context.SaveChangesAsync();
                    await NotifyTournamentAsync(new[] { t.OrganizerId }, "Giải đã quá ngày kết thúc",
                        $"Giải \"{t.Name}\" đã qua ngày kết thúc nhưng chưa có kết quả chung kết. Hãy nhập kết quả trong "
                        + $"{(OverdueAdminAfter - OverdueRemindAfter).TotalHours:0} giờ tới, quá hạn Quản trị viên sẽ quyết định lệ phí người chơi.", t.Id);
                    done++;
                }
            }
            return done;
        }

        /// <summary>
        /// Admin chốt giải quá hạn chưa kết thúc: PAY_ORGANIZER = chuyển lệ phí cho Ban tổ chức (trừ phí nền tảng), giải FINISHED;
        /// REFUND_PLAYERS = hoàn 100% lệ phí cho người chơi, giải CANCELLED. Trả các ca còn giữ và chốt tiền thuê sân
        /// </summary>
        public async Task<ApiResponse<object?>> SettleOverdueAsync(Guid adminId, Guid tournamentId, string? action, string? note)
        {
            action = action?.Trim().ToUpperInvariant();
            if (action is not ("PAY_ORGANIZER" or "REFUND_PLAYERS")) return Res(400, "action chỉ nhận: PAY_ORGANIZER, REFUND_PLAYERS.");
            note = note?.Trim();
            if (note?.Length > 500) return Res(400, "Ghi chú tối đa 500 ký tự.");

            await using var tx = await _context.Database.BeginTransactionAsync();
            await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Tournaments\" WHERE \"Id\" = {tournamentId} FOR UPDATE");
            var tour = await _context.Tournaments.FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);
            if (tour == null) return Res(404, "Giải đấu không tồn tại.");
            await _context.Entry(tour).ReloadAsync();
            if (tour.AwaitingAdminSettlementAt == null || tour.SettledAt != null || tour.Status is TournamentStatus.FINISHED or TournamentStatus.CANCELLED)
                return Res(400, "Giải không ở trạng thái chờ Quản trị viên chốt.");

            var participantIds = await _context.TournamentParticipants.Where(p => p.TournamentId == tour.Id && !p.IsDeleted).Select(p => p.Id).ToListAsync();
            var userIds = await GetParticipantUserIdsAsync(participantIds);
            decimal amount;
            if (action == "PAY_ORGANIZER")
            {
                await SettleTournamentMoneyAsync(tour.Id);
                tour.Status = TournamentStatus.FINISHED;
                amount = _context.Transactions.Local.Where(x => x.ReferenceId == tour.Id && x.Type == TransactionType.DEPOSIT && x.Status == TournamentFeeStatus)
                    .Sum(x => x.Amount);
            }
            else
            {
                (amount, _) = await ReturnTournamentMoneyAsync(tour);
                await PromotionService.EndAndRefundAsync(_context, _walletRepo, PromotionService.Tournament, tour.Id);
                tour.Status = TournamentStatus.CANCELLED;
                tour.CancelledAt = DateTimeOffset.UtcNow;
                tour.CancelReason = string.IsNullOrEmpty(note) ? "Giải quá hạn không có kết quả, Quản trị viên hoàn lệ phí." : note;
                await _context.TournamentParticipants
                    .Where(p => p.TournamentId == tour.Id && !p.IsDeleted && p.PaymentStatus == PaymentStatus.PAID)
                    .ExecuteUpdateAsync(s => s.SetProperty(p => p.PaymentStatus, PaymentStatus.REFUNDED));
            }
            tour.AwaitingAdminSettlementAt = null;
            await _context.SaveChangesAsync();
            await ReleaseTournamentCourtTimeAsync(tour.Id);
            await tx.CommitAsync();

            if (action == "PAY_ORGANIZER")
                await NotifyTournamentAsync(new[] { tour.OrganizerId }, "Giải đã được chốt",
                    $"Quản trị viên đã chốt giải \"{tour.Name}\" và chuyển {amount:N0} Điểm lệ phí (đã trừ phí nền tảng) vào ví của bạn.", tour.Id);
            else
            {
                await NotifyTournamentAsync(userIds, "Giải đã bị hủy, hoàn lệ phí",
                    $"Giải \"{tour.Name}\" không có kết quả nên Quản trị viên đã hủy và hoàn lệ phí về ví của bạn.", tour.Id);
                await NotifyTournamentAsync(new[] { tour.OrganizerId }, "Giải đã bị hủy",
                    $"Giải \"{tour.Name}\" không có kết quả chung kết nên Quản trị viên đã hủy và hoàn lệ phí cho người chơi.", tour.Id);
            }
            return Res(200, action == "PAY_ORGANIZER"
                    ? $"Đã chốt giải, chuyển {amount:N0} Điểm lệ phí cho Ban tổ chức."
                    : $"Đã hủy giải, hoàn {amount:N0} Điểm lệ phí cho người chơi.",
                new { tournamentId, action, amount, status = tour.Status.ToString() });
        }
    }
}
