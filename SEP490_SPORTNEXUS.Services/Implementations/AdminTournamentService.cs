using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>Admin quản lý giải toàn hệ thống: danh sách, thống kê, khóa / mở khóa giải vi phạm (hủy giải dùng chung TournamentService)</summary>
    public class AdminTournamentService : IAdminTournamentService
    {
        private readonly ApplicationDbContext _context;
        private readonly INotificationService _notificationService;
        private readonly SEP490_SPORTNEXUS_BE.Repositories.Repository.IWalletRepository _walletRepo;
        private readonly Microsoft.Extensions.Configuration.IConfiguration _configuration;

        public AdminTournamentService(ApplicationDbContext context, INotificationService notificationService,
            SEP490_SPORTNEXUS_BE.Repositories.Repository.IWalletRepository walletRepo, Microsoft.Extensions.Configuration.IConfiguration configuration)
        {
            _context = context;
            _notificationService = notificationService;
            _walletRepo = walletRepo;
            _configuration = configuration;
        }

        /// <summary>Dòng giải trong danh sách Admin (dùng chung cho danh sách và lấy lại 1 giải sau khi duyệt)</summary>
        private System.Linq.Expressions.Expression<Func<Tournament, AdminTournamentItemResponse>> ToItem =>
            t => new AdminTournamentItemResponse
            {
                Id = t.Id,
                Name = t.Name,
                Status = t.Status.ToString(),
                Format = t.Format,
                CategoryType = t.CategoryType.ToString(),
                FacilityId = t.FacilityId,
                FacilityName = t.Facility.Name,
                OwnerId = t.Facility.OwnerId,
                OwnerName = _context.Accounts.Where(a => a.Id == t.Facility.OwnerId).Select(a => a.FullName).FirstOrDefault(),
                OrganizerId = t.OrganizerId,
                OrganizerName = t.Organizer.FullName,
                ApprovalStatus = t.ApprovalStatus,
                ApprovalNote = t.ApprovalNote,
                OwnerApprovedAt = t.OwnerApprovedAt,
                OwnerNote = t.OwnerNote,
                ContractFileUrl = t.ContractFileUrl,
                StartDate = t.StartDate,
                EndDate = t.EndDate,
                CategoryId = t.CategoryId,
                CategoryName = _context.SportCategories.Where(c => c.Id == t.CategoryId).Select(c => c.Name).FirstOrDefault(),
                ParticipantCount = _context.TournamentParticipants.Count(p => !p.IsDeleted && p.TournamentId == t.Id),
                PrizeFundAmount = t.PrizeFundAmount,
                PrizePaidAmount = t.PrizePaidAmount,
                IsLocked = t.IsLocked,
                LockReason = t.LockReason,
                CancelledAt = t.CancelledAt,
                CancelReason = t.CancelReason,
                SettledAt = t.SettledAt,
                ApprovalDeadline = t.ApprovalDeadline,
                AwaitingAdminSettlementAt = t.AwaitingAdminSettlementAt
            };

        public async Task<ApiResponse<PagedResponse<AdminTournamentItemResponse>?>> GetTournamentsAsync(string? keyword, string? status, Guid? facilityId, Guid? ownerId, bool? isLocked, int page, int pageSize, string? approvalStatus = null, bool? awaitingSettlement = null)
        {
            page = Math.Max(1, page);
            pageSize = pageSize < 1 ? 20 : Math.Min(pageSize, 100);
            var query = _context.Tournaments.AsNoTracking().Where(t => !t.IsDeleted);

            if (!string.IsNullOrWhiteSpace(keyword))
            {
                var k = keyword.Trim().ToLower();
                query = query.Where(t => t.Name.ToLower().Contains(k) || t.Facility.Name.ToLower().Contains(k) || t.Organizer.FullName.ToLower().Contains(k));
            }
            if (!string.IsNullOrWhiteSpace(status))
            {
                if (!Enum.TryParse<TournamentStatus>(status, true, out var st))
                    return Fail<PagedResponse<AdminTournamentItemResponse>?>(400, "status chỉ nhận: OPEN, IN_PROGRESS, FINISHED, CANCELLED");
                query = query.Where(t => t.Status == st);
            }
            if (facilityId.HasValue) query = query.Where(t => t.FacilityId == facilityId.Value);
            if (ownerId.HasValue) query = query.Where(t => t.Facility.OwnerId == ownerId.Value);
            if (isLocked.HasValue) query = query.Where(t => t.IsLocked == isLocked.Value);
            // Giải quá hạn chờ Admin chốt (PAY_ORGANIZER / REFUND_PLAYERS)
            if (awaitingSettlement.HasValue)
                query = awaitingSettlement.Value
                    ? query.Where(t => t.AwaitingAdminSettlementAt != null && t.SettledAt == null)
                    : query.Where(t => t.AwaitingAdminSettlementAt == null);
            if (!string.IsNullOrWhiteSpace(approvalStatus))
            {
                var ap = approvalStatus.Trim().ToUpperInvariant();
                if (ap is not (TournamentApprovalStatuses.Approved or TournamentApprovalStatuses.PendingOwner or TournamentApprovalStatuses.PendingAdmin
                    or TournamentApprovalStatuses.Rejected or "PENDING"))
                    return Fail<PagedResponse<AdminTournamentItemResponse>?>(400, "approvalStatus chỉ nhận: APPROVED, PENDING (chờ chủ sân hoặc Admin), PENDING_OWNER, PENDING_ADMIN, REJECTED");
                // PENDING: mọi giải đang chờ duyệt (chờ chủ sân hoặc chờ Admin)
                query = ap == "PENDING"
                    ? query.Where(t => t.ApprovalStatus == TournamentApprovalStatuses.PendingOwner || t.ApprovalStatus == TournamentApprovalStatuses.PendingAdmin)
                    : query.Where(t => t.ApprovalStatus == ap);
            }

            var total = await query.CountAsync();
            var items = await query
                .OrderByDescending(t => t.IsLocked).ThenByDescending(t => t.CreatedAt).ThenBy(t => t.Id)
                .Skip((page - 1) * pageSize).Take(pageSize)
                .Select(ToItem)
                .ToListAsync();
            await FillDocumentsAsync(items);

            return Ok(new PagedResponse<AdminTournamentItemResponse> { Page = page, PageSize = pageSize, TotalItems = total, Items = items });
        }

        public async Task<ApiResponse<AdminTournamentStatisticsResponse?>> GetStatisticsAsync()
        {
            var all = _context.Tournaments.AsNoTracking().Where(t => !t.IsDeleted);
            var tournamentIds = all.Select(t => t.Id);
            var tx = _context.Transactions.AsNoTracking().Where(t => t.ReferenceId != null && tournamentIds.Contains(t.ReferenceId.Value));

            var byStatus = await all.GroupBy(t => t.Status).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count);
            var top = await all.GroupBy(t => new { t.FacilityId, t.Facility.Name })
                .Select(g => new AdminTournamentTopFacility { FacilityId = g.Key.FacilityId, FacilityName = g.Key.Name, TournamentCount = g.Count() })
                .OrderByDescending(x => x.TournamentCount).Take(5).ToListAsync();

            return Ok(new AdminTournamentStatisticsResponse
            {
                TotalTournaments = await all.CountAsync(),
                Open = await all.CountAsync(t => t.Status == TournamentStatus.OPEN && t.ApprovalStatus == TournamentApprovalStatuses.Approved),
                InProgress = byStatus.GetValueOrDefault(TournamentStatus.IN_PROGRESS),
                Finished = byStatus.GetValueOrDefault(TournamentStatus.FINISHED),
                Cancelled = byStatus.GetValueOrDefault(TournamentStatus.CANCELLED),
                Locked = await all.CountAsync(t => t.IsLocked),
                PendingAdminApproval = await all.CountAsync(t => t.ApprovalStatus == TournamentApprovalStatuses.PendingAdmin),
                PendingOwnerApproval = await all.CountAsync(t => t.ApprovalStatus == TournamentApprovalStatuses.PendingOwner),
                Rejected = await all.CountAsync(t => t.ApprovalStatus == TournamentApprovalStatuses.Rejected),
                AwaitingSettlement = await all.CountAsync(t => t.AwaitingAdminSettlementAt != null && t.SettledAt == null),
                TotalParticipants = await _context.TournamentParticipants.CountAsync(p => !p.IsDeleted && !p.Tournament.IsDeleted),
                EntryFeesToOwners = await tx.Where(t => t.Type == TransactionType.DEPOSIT && t.Status == "TOURNAMENT_FEE").SumAsync(t => (decimal?)t.Amount) ?? 0,
                EntryFeesRefunded = await tx.Where(t => t.Type == TransactionType.REFUND && t.Status == "SUCCESS").SumAsync(t => (decimal?)t.Amount) ?? 0,
                PrizeFundsHeld = await all.Where(t => t.SettledAt == null).SumAsync(t => (decimal?)(t.PrizeFundAmount - t.PrizePaidAmount)) ?? 0,
                PrizesPaid = await tx.Where(t => t.Type == TransactionType.RELEASE && t.Status == "PRIZE_PAYOUT").SumAsync(t => (decimal?)t.Amount) ?? 0,
                TopFacilities = top
            });
        }

        public async Task<ApiResponse<AdminTournamentItemResponse?>> SetLockAsync(Guid adminId, Guid tournamentId, bool locked, string? reason)
        {
            var tour = await _context.Tournaments.Include(t => t.Facility).FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);
            if (tour == null) return Fail<AdminTournamentItemResponse?>(404, "Giải đấu không tồn tại");
            reason = reason?.Trim();
            if (locked)
            {
                if (tour.IsLocked) return Fail<AdminTournamentItemResponse?>(400, "Giải đã bị khóa");
                if (tour.Status is not (TournamentStatus.OPEN or TournamentStatus.IN_PROGRESS))
                    return Fail<AdminTournamentItemResponse?>(400, "Chỉ khóa được giải đang mở đăng ký hoặc đang diễn ra");
                if (string.IsNullOrEmpty(reason)) return Fail<AdminTournamentItemResponse?>(400, "Vui lòng nhập lý do khóa giải");
                if (reason.Length > 500) return Fail<AdminTournamentItemResponse?>(400, "Lý do tối đa 500 ký tự");
            }
            else if (!tour.IsLocked) return Fail<AdminTournamentItemResponse?>(400, "Giải không bị khóa");
            // Giải tạm hoãn vì cơ sở bị khóa: chỉ mở lại khi mở khóa cơ sở
            else if (tour.Facility.IsLocked && tour.LockReason != null && tour.LockReason.StartsWith(AdminFacilityService.FacilityLockPrefix))
                return Fail<AdminTournamentItemResponse?>(400, "Giải đang tạm hoãn vì cơ sở bị khóa, hãy mở khóa cơ sở để giải tiếp tục");

            tour.IsLocked = locked;
            tour.LockReason = locked ? reason : null;
            await _context.SaveChangesAsync();

            try
            {
                await _notificationService.SendAndLogNotificationAsync(tour.OrganizerId,
                    locked ? "Giải đấu bị tạm khóa" : "Giải đấu đã được mở khóa",
                    locked ? $"Quản trị viên đã tạm khóa giải \"{tour.Name}\": giải bị ẩn khỏi danh sách và ngừng nhận đăng ký. Lý do: {reason}"
                           : $"Giải \"{tour.Name}\" đã được mở khóa và hiển thị trở lại.",
                    NotificationTypes.Tournament, NotificationReferenceTypes.Tournament, tour.Id);
            }
            catch { /* Thông báo là phụ */ }

            // Người đã đăng ký giải cũng được báo (trừ Ban tổ chức đã báo ở trên)
            var userIds = await _context.TournamentParticipants.AsNoTracking()
                .Where(p => !p.IsDeleted && p.UserId != null && p.TournamentId == tour.Id && p.UserId != tour.OrganizerId)
                .Select(p => p.UserId!.Value).Distinct().ToListAsync();
            foreach (var userId in userIds)
            {
                try
                {
                    await _notificationService.SendAndLogNotificationAsync(userId,
                        locked ? "Giải đấu tạm khóa" : "Giải đấu tiếp tục",
                        locked ? $"Giải \"{tour.Name}\" bạn đăng ký đang bị Quản trị viên tạm khóa. Lý do: {reason}. Giải tạm ẩn cho tới khi được mở khóa."
                               : $"Giải \"{tour.Name}\" bạn đăng ký đã được mở khóa và tiếp tục.",
                        NotificationTypes.Tournament, NotificationReferenceTypes.Tournament, tour.Id);
                }
                catch { /* Thông báo là phụ */ }
            }

            var item = await _context.Tournaments.AsNoTracking().Where(t => t.Id == tournamentId)
                .Select(t => new AdminTournamentItemResponse
                {
                    Id = t.Id, Name = t.Name, Status = t.Status.ToString(), Format = t.Format, CategoryType = t.CategoryType.ToString(),
                    FacilityId = t.FacilityId, FacilityName = t.Facility.Name, OwnerId = t.Facility.OwnerId, CategoryId = t.CategoryId,
                    IsLocked = t.IsLocked, LockReason = t.LockReason, CancelledAt = t.CancelledAt, CancelReason = t.CancelReason, SettledAt = t.SettledAt,
                    PrizeFundAmount = t.PrizeFundAmount, PrizePaidAmount = t.PrizePaidAmount,
                    OrganizerId = t.OrganizerId, OrganizerName = t.Organizer.FullName, ApprovalStatus = t.ApprovalStatus, ApprovalNote = t.ApprovalNote
                }).FirstAsync();
            return Ok<AdminTournamentItemResponse?>(item, locked ? "Đã khóa giải đấu" : "Đã mở khóa giải đấu");
        }

        /// <summary>
        /// Duyệt / từ chối yêu cầu tổ chức giải của người chơi.
        /// Duyệt (public): giải đang chờ Admin (PENDING_ADMIN); giải hiện công khai và nhận đăng ký.
        /// Các ca cụ thể Ban tổ chức đã chọn (requestedSchedule.courtSlotIds) còn trống thì tự khóa cho giải ngay lúc duyệt;
        /// ca đã có khách đặt / bị giữ thì bỏ qua và trả trong courtReservation.conflicts.
        /// Từ chối: giải đang chờ duyệt bất kỳ cấp nào, bắt buộc lý do, giải không mở đăng ký
        /// </summary>
        public async Task<ApiResponse<AdminTournamentItemResponse?>> ReviewRequestAsync(Guid adminId, Guid tournamentId, bool approve, string? reason)
        {
            var tour = await _context.Tournaments.FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);
            if (tour == null) return Fail<AdminTournamentItemResponse?>(404, "Giải đấu không tồn tại");
            if (approve ? tour.ApprovalStatus != TournamentApprovalStatuses.PendingAdmin : !TournamentApprovalStatuses.IsPending(tour.ApprovalStatus))
                return Fail<AdminTournamentItemResponse?>(400, "Giải đấu không ở trạng thái chờ duyệt");
            reason = reason?.Trim();
            if (!approve && string.IsNullOrEmpty(reason)) return Fail<AdminTournamentItemResponse?>(400, "Vui lòng nhập lý do từ chối");
            if (reason?.Length > 500) return Fail<AdminTournamentItemResponse?>(400, "Lý do tối đa 500 ký tự");
            if (approve && tour.ApprovalDeadline.HasValue && tour.ApprovalDeadline <= DateTimeOffset.UtcNow)
                return Fail<AdminTournamentItemResponse?>(400, $"Đã quá hạn duyệt {TournamentRules.Label(TournamentRules.ApprovalWindowMinutes)}, giải sẽ tự bị từ chối và trả ca sân. Ban tổ chức cần gửi lại yêu cầu.");

            TournamentCourtBlockResultResponse? reservation = null;
            int releasedSlots = 0;
            decimal refundedRent = 0;
            await using (var tx = await _context.Database.BeginTransactionAsync())
            {
                // Khóa dòng giải rồi đọc lại: duyệt trùng lúc Ban tổ chức rút form / job hết hạn duyệt không làm giải "đã duyệt" mà ca đã trả
                await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Tournaments\" WHERE \"Id\" = {tournamentId} FOR UPDATE");
                await _context.Entry(tour).ReloadAsync();
                if (tour.IsDeleted || (approve ? tour.ApprovalStatus != TournamentApprovalStatuses.PendingAdmin : !TournamentApprovalStatuses.IsPending(tour.ApprovalStatus)))
                {
                    await tx.RollbackAsync();
                    return Fail<AdminTournamentItemResponse?>(409, "Trạng thái giải vừa thay đổi (Ban tổ chức rút yêu cầu hoặc đã quá hạn duyệt), vui lòng tải lại.");
                }
                tour.ApprovalStatus = approve ? TournamentApprovalStatuses.Approved : TournamentApprovalStatuses.Rejected;
                tour.ApprovalNote = approve ? null : reason;
                // Ca đã được giữ từ lúc gửi form; giải cũ (chưa giữ) thì khóa các ca còn trống lúc duyệt
                if (approve)
                    reservation = await RequestedSlotReservation.ReserveAsync(_context, tour.Id, TournamentService.RequestedSlotIds(tour.RequestedScheduleJson), DateTimeOffset.UtcNow);
                else
                    (releasedSlots, refundedRent) = await TournamentRentalHelper.ReturnPendingAsync(_context, _walletRepo, _configuration, tour.Id);
                await _context.SaveChangesAsync();
                await tx.CommitAsync();
            }
            bool hasRequestedSlots = reservation != null && reservation.MatchedSlots > 0;
            string reservationText = !hasRequestedSlots ? ""
                : $" Đã khóa {reservation!.BlockedSlots + reservation.AlreadyBlockedSlots} ca sân Ban tổ chức chọn"
                  + (reservation.Conflicts.Count > 0 ? $", {reservation.Conflicts.Count} ca không khóa được (đã có khách đặt / bị giữ)." : ".");

            try
            {
                await _notificationService.SendAndLogNotificationAsync(tour.OrganizerId,
                    approve ? "Yêu cầu tổ chức giải đã được duyệt" : "Yêu cầu tổ chức giải bị từ chối",
                    approve ? $"Giải \"{tour.Name}\" đã được duyệt và bắt đầu nhận đăng ký.{reservationText}"
                            : $"Giải \"{tour.Name}\" không được duyệt. Lý do: {reason}"
                              + (releasedSlots > 0 ? $" Đã trả {releasedSlots} ca sân đang giữ" : "")
                              + (refundedRent > 0 ? $", hoàn {refundedRent:N0} Điểm tiền thuê sân về ví." : (releasedSlots > 0 ? "." : "")),
                    NotificationTypes.Tournament, NotificationReferenceTypes.Tournament, tour.Id);

                // Giải do người khác tổ chức tại cơ sở: báo chủ sân tên giải, cơ sở, thời gian để giữ sân
                var facility = await _context.Facilities.AsNoTracking().Where(f => f.Id == tour.FacilityId)
                    .Select(f => new { f.OwnerId, f.Name }).FirstOrDefaultAsync();
                if (approve && facility != null && facility.OwnerId != tour.OrganizerId)
                {
                    var organizer = await _context.Accounts.AsNoTracking().Where(a => a.Id == tour.OrganizerId).Select(a => a.FullName).FirstOrDefaultAsync();
                    await _notificationService.SendAndLogNotificationAsync(facility.OwnerId,
                        "Có giải đấu tổ chức tại cơ sở của bạn",
                        $"Giải \"{tour.Name}\" của {organizer} tại {facility.Name} đã được duyệt, thi đấu từ "
                        + (tour.StartDate.HasValue ? Helpers.VietnamTime.Format(tour.StartDate.Value) : "(chưa có ngày)")
                        + (tour.EndDate.HasValue ? $" đến {Helpers.VietnamTime.Format(tour.EndDate.Value)}" : "")
                        + (hasRequestedSlots ? $".{reservationText} Vui lòng xem lịch sân của giải." : ". Vui lòng xem lịch và giữ sân cho giải."),
                        NotificationTypes.Tournament, NotificationReferenceTypes.Tournament, tour.Id);
                }
            }
            catch { /* Thông báo là phụ */ }

            var item = await _context.Tournaments.AsNoTracking().Where(t => t.Id == tournamentId).Select(ToItem).FirstOrDefaultAsync();
            if (item != null) { item.CourtReservation = reservation; await FillDocumentsAsync(new() { item }); }
            return Ok<AdminTournamentItemResponse?>(item, approve ? "Đã duyệt yêu cầu tổ chức giải." + reservationText : "Đã từ chối yêu cầu tổ chức giải");
        }

        /// <summary>Hồ sơ Ban tổ chức nộp (kèm tên file gốc) để Admin xem khi duyệt</summary>
        private async Task FillDocumentsAsync(List<AdminTournamentItemResponse> items)
        {
            var ids = items.Select(i => i.Id).ToList();
            var docs = await _context.Tournaments.AsNoTracking().Where(t => ids.Contains(t.Id))
                .Select(t => new { t.Id, t.DocumentsJson, t.RulesFileUrls, t.ContractFileUrl }).ToDictionaryAsync(t => t.Id);
            foreach (var i in items)
                if (docs.TryGetValue(i.Id, out var d))
                    i.Documents = TournamentDocuments.ToResponse(TournamentDocuments.Read(d.DocumentsJson, d.RulesFileUrls, d.ContractFileUrl), canSeeRestricted: true);
        }

        private static ApiResponse<T> Ok<T>(T data, string message = "Success") => new() { StatusCode = 200, Message = message, Data = data };
        private static ApiResponse<T> Fail<T>(int statusCode, string message) => new() { StatusCode = statusCode, Message = message, Data = default };
    }
}
