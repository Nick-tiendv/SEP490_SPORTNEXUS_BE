using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Repositories.Repository;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Tiền thuê ca sân của giải do người ngoài tổ chức (Ban tổ chức không phải chủ sân):
    /// - Gửi form: giữ tiền thuê các ca trong ví Ban tổ chức (Balance -> FrozenBalance)
    /// - Đá xong ca: chuyển cho chủ sân, trừ phí nền tảng (cùng % với đặt sân)
    /// - Trả ca trước giờ đá (hủy giải, đá xong sớm): hoàn Ban tổ chức theo mốc hủy đặt sân, phần còn lại về chủ sân
    /// - Bị từ chối / quá hạn duyệt / rút form / chủ sân tự trả ca: hoàn 100%
    /// Giao dịch dùng Status riêng (TOURNAMENT_RENT...) để không lẫn với lệ phí người chơi (Status SUCCESS).
    /// Mọi hàm khóa ví và không tự mở transaction: gọi trong transaction của luồng gọi rồi SaveChanges + commit
    /// </summary>
    public static class TournamentRentalHelper
    {
        public const string HoldStatus = "TOURNAMENT_RENT";
        public const string RefundStatus = "TOURNAMENT_RENT_REFUND";
        public const string EarningStatus = "TOURNAMENT_RENT_EARNING";

        /// <summary>Giữ tiền thuê các ca vừa giữ cho giải. Ban tổ chức là chủ sân thì không giữ. Trả về lỗi nếu ví không đủ</summary>
        public static async Task<(decimal Held, string? Error)> HoldAsync(ApplicationDbContext context, IWalletRepository walletRepo,
            Tournament tour, Guid ownerId, IReadOnlyCollection<CourtSlot> slots)
        {
            if (tour.OrganizerId == ownerId || slots.Count == 0) return (0, null);
            decimal total = slots.Sum(s => s.Price);
            var wallet = await walletRepo.GetOrCreateWalletForUpdateAsync(tour.OrganizerId);
            if (wallet.Balance < total)
                return (0, $"Số dư không đủ để giữ tiền thuê {slots.Count} ca sân (cần {total:N0} Điểm, số dư hiện tại {wallet.Balance:N0} Điểm).");

            wallet.Balance -= total;
            wallet.FrozenBalance += total;
            context.Transactions.Add(new Transaction
            {
                Id = Guid.NewGuid(), WalletId = wallet.Id, Type = TransactionType.FREEZE, Amount = total,
                ReferenceId = tour.Id, Status = HoldStatus, CreatedAt = DateTimeOffset.UtcNow
            });
            foreach (var s in slots)
                context.TournamentCourtRentals.Add(new TournamentCourtRental
                {
                    Id = Guid.NewGuid(), TournamentId = tour.Id, CourtSlotId = s.Id, PayerId = tour.OrganizerId, OwnerId = ownerId, Amount = s.Price
                });
            return (total, null);
        }

        /// <summary>Tiền thuê còn đang giữ của giải (lọc theo ca nếu truyền slotIds)</summary>
        public static Task<List<TournamentCourtRental>> HeldAsync(ApplicationDbContext context, Guid tournamentId, ICollection<Guid>? slotIds = null) =>
            context.TournamentCourtRentals.Include(r => r.CourtSlot)
                .Where(r => r.TournamentId == tournamentId && !r.IsDeleted && r.Status == TournamentRentalStatuses.Held
                    && (slotIds == null || slotIds.Contains(r.CourtSlotId)))
                .ToListAsync();

        /// <summary>
        /// Chốt tiền thuê: refundPercent = null thì hoàn theo mốc hủy đặt sân tính tới giờ bắt đầu ca (ca đã bắt đầu = 0%),
        /// không thấp hơn minRefundPercent với ca chưa tới giờ.
        /// Phần không hoàn chuyển cho chủ sân, trừ phí nền tảng. Trả về (đã hoàn Ban tổ chức, chủ sân thực nhận)
        /// </summary>
        public static async Task<(decimal Refunded, decimal OwnerEarning)> SettleAsync(ApplicationDbContext context, IWalletRepository walletRepo,
            IConfiguration configuration, IReadOnlyCollection<TournamentCourtRental> rentals, DateTimeOffset now, decimal? refundPercent,
            decimal minRefundPercent = 0)
        {
            var held = rentals.Where(r => r.Status == TournamentRentalStatuses.Held && !r.IsDeleted).ToList();
            if (held.Count == 0) return (0, 0);

            var slotStarts = await context.CourtSlots.AsNoTracking()
                .Where(s => held.Select(r => r.CourtSlotId).Contains(s.Id))
                .ToDictionaryAsync(s => s.Id, s => s.StartTime);
            var wallets = await walletRepo.GetOrCreateWalletsForUpdateAsync(held.Select(r => r.PayerId).Concat(held.Select(r => r.OwnerId)).Distinct());
            decimal feePercent = await PlatformSettings.GetBookingFeePercentAsync(context, configuration);

            decimal totalRefund = 0, totalEarning = 0;
            foreach (var r in held)
            {
                var start = slotStarts.TryGetValue(r.CourtSlotId, out var st) ? st : now;
                // minRefundPercent: sàn hoàn cho ca chưa tới giờ (vd giải kết thúc sớm, ca được trả lại cho khách đặt)
                decimal pct = refundPercent ?? (start <= now ? 0m : Math.Max(minRefundPercent, BookingCancelPolicy.Evaluate(start - now, false, false).RefundPercent));
                decimal refund = Math.Round(r.Amount * pct / 100m, 0);
                decimal toOwner = r.Amount - refund;
                decimal fee = Math.Round(toOwner * feePercent / 100m, 0);

                var payer = wallets[r.PayerId];
                payer.FrozenBalance = Math.Max(0, payer.FrozenBalance - r.Amount);
                if (refund > 0)
                {
                    payer.Balance += refund;
                    context.Transactions.Add(new Transaction
                    {
                        Id = Guid.NewGuid(), WalletId = payer.Id, Type = TransactionType.REFUND, Amount = refund,
                        ReferenceId = r.TournamentId, Status = RefundStatus, CreatedAt = now
                    });
                }
                if (toOwner > 0)
                {
                    context.Transactions.Add(new Transaction
                    {
                        Id = Guid.NewGuid(), WalletId = payer.Id, Type = TransactionType.RELEASE, Amount = toOwner,
                        ReferenceId = r.TournamentId, Status = HoldStatus, CreatedAt = now
                    });
                    var owner = wallets[r.OwnerId];
                    owner.Balance += toOwner - fee;
                    if (toOwner - fee > 0)
                        context.Transactions.Add(new Transaction
                        {
                            Id = Guid.NewGuid(), WalletId = owner.Id, Type = TransactionType.DEPOSIT, Amount = toOwner - fee,
                            ReferenceId = r.TournamentId, Status = EarningStatus, CreatedAt = now
                        });
                }

                r.RefundedAmount = refund;
                r.OwnerEarning = toOwner - fee;
                r.PlatformFee = fee;
                r.Status = TournamentRentalStatuses.Settled;
                r.SettledAt = now;
                totalRefund += refund;
                totalEarning += toOwner - fee;
            }
            return (totalRefund, totalEarning);
        }

        /// <summary>Giải chưa được duyệt bị từ chối / quá hạn duyệt / rút form: hoàn 100% tiền thuê và trả mọi ca đang giữ</summary>
        public static async Task<(int ReleasedSlots, decimal Refunded)> ReturnPendingAsync(ApplicationDbContext context, IWalletRepository walletRepo,
            IConfiguration configuration, Guid tournamentId)
        {
            var (refunded, _) = await SettleAsync(context, walletRepo, configuration, await HeldAsync(context, tournamentId), DateTimeOffset.UtcNow, 100m);
            return (await ReleasePendingSlotsAsync(context, tournamentId), refunded);
        }

        /// <summary>Trả mọi ca đang giữ cho giải chưa được duyệt (từ chối / quá hạn / rút form) về trống. Trả về số ca đã trả</summary>
        public static Task<int> ReleasePendingSlotsAsync(ApplicationDbContext context, Guid tournamentId) =>
            context.CourtSlots
                .Where(s => s.TournamentId == tournamentId && s.Status == CourtSlotStatus.Reserved)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, CourtSlotStatus.Available).SetProperty(x => x.TournamentId, (Guid?)null));
    }
}
