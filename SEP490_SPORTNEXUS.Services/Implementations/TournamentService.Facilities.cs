using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Giải tổ chức ở nhiều cơ sở: Ban tổ chức chọn ca ở cơ sở phụ, ca và tiền thuê được giữ ngay, chủ cơ sở trả lời trong hạn duyệt giải (và trước ca đầu tiên).
    /// Đồng ý: trận xếp được vào các ca đó, tiền thuê chuyển cho chủ cơ sở sau từng ca như cơ sở chính.
    /// Từ chối / quá hạn / Ban tổ chức rút: trả ca, hoàn 100%
    /// </summary>
    public partial class TournamentService
    {
        /// <summary>Ban tổ chức xin thuê thêm ca ở 1 cơ sở khác. Mỗi cơ sở 1 yêu cầu đang mở; muốn thêm ca nữa thì đặt sân như khách, ca đã trả tiền dùng được cho giải</summary>
        public async Task<ApiResponse<object?>> RequestFacilityAsync(Guid actorId, Guid tournamentId, RequestFacilityRequest request)
        {
            var slotIds = request.CourtSlotIds?.Distinct().ToList() ?? new();
            if (slotIds.Count == 0) return Res(400, "Vui lòng chọn ít nhất 1 ca sân ở cơ sở phụ.");
            if (slotIds.Count > MaxRequestedSlots) return Res(400, $"Chỉ được chọn tối đa {MaxRequestedSlots} ca sân.");
            var note = request.Note?.Trim();
            if (note?.Length > 500) return Res(400, "Lời nhắn tối đa 500 ký tự.");

            await using var tx = await _context.Database.BeginTransactionAsync();
            await LockTournamentAsync(tournamentId);
            var tour = await _context.Tournaments.Include(t => t.Facility).FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);
            // Tiền thuê trừ ví Ban tổ chức nên Admin không gửi thay
            var error = ManageError(tour, actorId, false);
            if (error != null) return error;
            if (tour!.ApprovalStatus != TournamentApprovalStatuses.Approved) return Res(400, "Giải phải được duyệt trước khi thuê thêm cơ sở.");
            if (request.FacilityId == tour.FacilityId) return Res(400, "Đây là cơ sở chính của giải.");
            var facility = await _context.Facilities.AsNoTracking().Where(FacilityRules.IsPublic).FirstOrDefaultAsync(f => f.Id == request.FacilityId && !f.IsSuspended);
            if (facility == null) return Res(404, "Cơ sở không tồn tại hoặc đang ngừng nhận đặt sân.");
            if (await _context.TournamentFacilities.AnyAsync(f => f.TournamentId == tournamentId && f.FacilityId == request.FacilityId && !f.IsDeleted
                    && (f.Status == TournamentFacilityStatuses.Pending || f.Status == TournamentFacilityStatuses.Approved)))
                return Res(400, "Đã có yêu cầu với cơ sở này. Muốn thêm ca, hãy đặt sân tại cơ sở như bình thường: ca đã thanh toán dùng được cho giải khi cơ sở đã đồng ý.");

            var now = DateTimeOffset.UtcNow;
            var slots = await _context.CourtSlots.AsNoTracking().Where(s => slotIds.Contains(s.Id) && !s.IsDeleted && !s.Court.IsDeleted && s.Court.FacilityId == facility.Id
                && s.Court.CategoryId == tour.CategoryId && s.Court.Status == CourtStatuses.Active).Select(s => new { s.Id, s.StartTime }).ToListAsync();
            if (slots.Count != slotIds.Count) return Res(400, "Có ca sân không tồn tại, không thuộc sân con cùng môn đang hoạt động của cơ sở.");
            if (tour.StartDate.HasValue)
            {
                DateTime first = VietnamTime.ToVietnam(tour.StartDate.Value).Date, last = VietnamTime.ToVietnam(tour.EndDate ?? tour.StartDate.Value).Date;
                var outside = slots.FirstOrDefault(s => VietnamTime.ToVietnam(s.StartTime).Date is var d && (d < first || d > last));
                if (outside != null) return Res(400, $"Ca {VietnamTime.Format(outside.StartTime)} nằm ngoài thời gian giải ({first:dd/MM/yyyy} - {last:dd/MM/yyyy}).");
            }

            var hold = await RequestedSlotReservation.ReserveAsync(_context, tournamentId, slotIds, now);
            if (hold.BlockedSlots < slotIds.Count)
                return Res(409, $"{slotIds.Count - hold.BlockedSlots} ca vừa có người đặt hoặc đang được giữ, chưa gửi yêu cầu. Vui lòng tải lại lịch và chọn ca khác.", hold);
            var (rent, holdError) = await TournamentRentalHelper.HoldAsync(_context, _walletRepo, tour, facility.OwnerId, await _context.CourtSlots.Where(s => slotIds.Contains(s.Id)).ToListAsync());
            if (holdError != null) return Res(400, holdError);

            // Cơ sở của chính Ban tổ chức: không cần ai duyệt
            bool own = facility.OwnerId == actorId;
            var firstSlot = slots.Min(s => s.StartTime);
            var row = new TournamentFacility
            {
                Id = Guid.NewGuid(), TournamentId = tournamentId, FacilityId = facility.Id, RequestNote = string.IsNullOrEmpty(note) ? null : note, CreatedAt = now,
                Status = own ? TournamentFacilityStatuses.Approved : TournamentFacilityStatuses.Pending, RespondedAt = own ? now : null,
                RespondBy = now + ApprovalWindow < firstSlot ? now + ApprovalWindow : firstSlot
            };
            _context.TournamentFacilities.Add(row);
            await _context.SaveChangesAsync();
            await tx.CommitAsync();
            if (own) return Res(201, $"Đã thêm {facility.Name} vào giải với {slotIds.Count} ca.", new { row.Id, row.Status });
            await NotifyTournamentAsync(new[] { facility.OwnerId }, "Có giải đấu muốn thuê sân của bạn",
                $"Giải \"{tour.Name}\" muốn dùng thêm {slotIds.Count} ca tại {facility.Name}, tiền thuê {rent:N0} Điểm đang được giữ. Vui lòng trả lời trước {VietnamTime.Format(row.RespondBy)}, quá hạn yêu cầu tự hủy.", tournamentId);
            return Res(201, $"Đã gửi yêu cầu tới {facility.Name}. Đã giữ {slotIds.Count} ca và {rent:N0} Điểm tiền thuê, chờ chủ sân đồng ý.", new { row.Id, row.Status, row.RespondBy, rentHeld = rent });
        }

        /// <summary>Đọc lại yêu cầu sau khi khóa giải: 2 người cùng xử lý 1 yêu cầu thì chỉ 1 lượt được tính</summary>
        private async Task<TournamentFacility?> LockFacilityRequestAsync(Guid requestId)
        {
            var tournamentId = await _context.TournamentFacilities.Where(f => f.Id == requestId && !f.IsDeleted).Select(f => (Guid?)f.TournamentId).FirstOrDefaultAsync();
            if (tournamentId == null) return null;
            await LockTournamentAsync(tournamentId.Value);
            return await _context.TournamentFacilities.Include(f => f.Tournament).Include(f => f.Facility).FirstAsync(f => f.Id == requestId);
        }

        /// <summary>Đóng yêu cầu chưa được đồng ý: trả các ca đang giữ ở cơ sở phụ, hoàn 100% tiền thuê. Trả về số tiền đã hoàn</summary>
        private async Task<decimal> ReturnFacilitySlotsAsync(TournamentFacility row, string status, DateTimeOffset now)
        {
            row.Status = status;
            row.RespondedAt = now;
            var slotIds = await _context.CourtSlots.Where(s => s.TournamentId == row.TournamentId && s.Status == CourtSlotStatus.Reserved && s.Court.FacilityId == row.FacilityId).Select(s => s.Id).ToListAsync();
            var (refunded, _) = await TournamentRentalHelper.SettleAsync(_context, _walletRepo, _configuration, await TournamentRentalHelper.HeldAsync(_context, row.TournamentId, slotIds), now, 100m);
            await _context.SaveChangesAsync();
            await _context.CourtSlots.Where(s => slotIds.Contains(s.Id)).ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, CourtSlotStatus.Available).SetProperty(x => x.TournamentId, (Guid?)null));
            return refunded;
        }

        /// <summary>Chủ cơ sở đồng ý / từ chối cho giải dùng sân (từ chối phải có lý do)</summary>
        public async Task<ApiResponse<object?>> RespondFacilityAsync(Guid ownerId, Guid requestId, bool approve, string? note)
        {
            note = note?.Trim();
            if (!approve && string.IsNullOrEmpty(note)) return Res(400, "Vui lòng nhập lý do từ chối.");
            if (note?.Length > 500) return Res(400, "Phản hồi tối đa 500 ký tự.");
            await using var tx = await _context.Database.BeginTransactionAsync();
            var row = await LockFacilityRequestAsync(requestId);
            if (row == null) return Res(404, "Yêu cầu không tồn tại.");
            if (row.Facility.OwnerId != ownerId) return Res(403, "Chỉ chủ cơ sở mới được trả lời yêu cầu này.");
            var now = DateTimeOffset.UtcNow;
            if (row.Status != TournamentFacilityStatuses.Pending || row.RespondBy <= now) return Res(400, "Yêu cầu đã được xử lý hoặc đã quá hạn trả lời.");
            row.OwnerNote = string.IsNullOrEmpty(note) ? null : note;
            decimal refunded = 0;
            if (approve) { row.Status = TournamentFacilityStatuses.Approved; row.RespondedAt = now; }
            else refunded = await ReturnFacilitySlotsAsync(row, TournamentFacilityStatuses.Rejected, now);
            await _context.SaveChangesAsync();
            await tx.CommitAsync();
            await NotifyTournamentAsync(new[] { row.Tournament.OrganizerId }, approve ? "Cơ sở phụ đã đồng ý" : "Cơ sở phụ từ chối", approve
                ? $"{row.Facility.Name} đồng ý cho giải \"{row.Tournament.Name}\" dùng các ca đã chọn. Bạn có thể xếp trận sang cơ sở này."
                : $"{row.Facility.Name} từ chối giải \"{row.Tournament.Name}\": {note}. Đã trả các ca và hoàn {refunded:N0} Điểm tiền thuê về ví.", row.TournamentId);
            if (approve && row.Tournament.AutoRunMode != null) AutoRunSignal.Wake();
            return Res(200, approve ? "Đã đồng ý cho giải dùng sân." : "Đã từ chối, các ca đã mở lại cho khách đặt.");
        }

        /// <summary>Ban tổ chức rút yêu cầu khi chủ cơ sở chưa trả lời</summary>
        public async Task<ApiResponse<object?>> WithdrawFacilityAsync(Guid actorId, Guid requestId)
        {
            await using var tx = await _context.Database.BeginTransactionAsync();
            var row = await LockFacilityRequestAsync(requestId);
            if (row == null) return Res(404, "Yêu cầu không tồn tại.");
            if (row.Tournament.OrganizerId != actorId) return Res(403, "Chỉ Ban tổ chức của giải mới được rút yêu cầu.");
            if (row.Status != TournamentFacilityStatuses.Pending) return Res(400, "Chỉ rút được yêu cầu chủ cơ sở chưa trả lời.");
            var refunded = await ReturnFacilitySlotsAsync(row, TournamentFacilityStatuses.Withdrawn, DateTimeOffset.UtcNow);
            await tx.CommitAsync();
            return Res(200, $"Đã rút yêu cầu, hoàn {refunded:N0} Điểm tiền thuê về ví.");
        }

        /// <summary>Job: yêu cầu quá hạn chủ cơ sở chưa trả lời thì trả ca, hoàn 100% và báo Ban tổ chức</summary>
        private async Task<int> ProcessExpiredFacilityRequestsAsync(DateTimeOffset now)
        {
            var ids = await _context.TournamentFacilities.Where(f => !f.IsDeleted && f.Status == TournamentFacilityStatuses.Pending && f.RespondBy <= now).Select(f => f.Id).Take(50).ToListAsync();
            int done = 0;
            foreach (var id in ids)
            {
                await using var tx = await _context.Database.BeginTransactionAsync();
                var row = await LockFacilityRequestAsync(id);
                await _context.Entry(row!).ReloadAsync();
                if (row!.Status != TournamentFacilityStatuses.Pending) continue;
                var refunded = await ReturnFacilitySlotsAsync(row, TournamentFacilityStatuses.Expired, now);
                await tx.CommitAsync();
                done++;
                await NotifyTournamentAsync(new[] { row.Tournament.OrganizerId }, "Cơ sở phụ không trả lời kịp",
                    $"{row.Facility.Name} chưa trả lời yêu cầu của giải \"{row.Tournament.Name}\" trong hạn. Đã trả các ca và hoàn {refunded:N0} Điểm tiền thuê về ví.", row.TournamentId);
            }
            return done;
        }

        private async Task<List<TournamentFacilityResponse>> FacilityRequestsAsync(IQueryable<TournamentFacility> query)
        {
            var rows = await query.AsNoTracking().OrderByDescending(f => f.CreatedAt).Take(200).Select(f => new TournamentFacilityResponse
            {
                Id = f.Id, TournamentId = f.TournamentId, TournamentName = f.Tournament.Name, OrganizerName = _context.Accounts.Where(a => a.Id == f.Tournament.OrganizerId).Select(a => a.FullName).FirstOrDefault(),
                FacilityId = f.FacilityId, FacilityName = f.Facility.Name, FacilityAddress = f.Facility.StreetAddress, Status = f.Status, RequestNote = f.RequestNote, OwnerNote = f.OwnerNote,
                CreatedAt = f.CreatedAt, RespondBy = f.RespondBy, RespondedAt = f.RespondedAt
            }).ToListAsync();
            var tourIds = rows.Select(r => r.TournamentId).Distinct().ToList(); var facilityIds = rows.Select(r => r.FacilityId).Distinct().ToList();
            var slots = (await _context.CourtSlots.AsNoTracking().Where(s => s.TournamentId != null && tourIds.Contains(s.TournamentId.Value) && facilityIds.Contains(s.Court.FacilityId) && !s.IsDeleted)
                .OrderBy(s => s.StartTime).ThenBy(s => s.Court.Name)
                .Select(s => new { Tour = s.TournamentId!.Value, s.Court.FacilityId, Item = new TournamentFacilitySlotItem { CourtSlotId = s.Id, CourtId = s.CourtId, CourtName = s.Court.Name, StartTime = s.StartTime, EndTime = s.EndTime, Price = s.Price } }).ToListAsync())
                .ToLookup(s => (s.Tour, s.FacilityId), s => s.Item);
            foreach (var r in rows.Where(r => r.Status is TournamentFacilityStatuses.Pending or TournamentFacilityStatuses.Approved)) r.Slots = slots[(r.TournamentId, r.FacilityId)].ToList();
            return rows;
        }

        /// <summary>Các cơ sở phụ của giải: Ban tổ chức / Admin thấy mọi yêu cầu, người khác chỉ thấy cơ sở đã đồng ý</summary>
        public async Task<ApiResponse<object?>> GetFacilitiesAsync(Guid tournamentId, Guid? viewerId = null, bool isAdmin = false)
        {
            var tour = await FindTournamentAsync(tournamentId);
            if (tour == null || (viewerId == null && !await IsPublicTournamentAsync(tournamentId))) return Res(404, "Giải đấu không tồn tại.");
            bool manage = isAdmin || tour.OrganizerId == viewerId;
            var rows = await FacilityRequestsAsync(_context.TournamentFacilities.Where(f => f.TournamentId == tournamentId && !f.IsDeleted && (manage || f.Status == TournamentFacilityStatuses.Approved)));
            if (!manage) foreach (var r in rows) { r.RequestNote = r.OwnerNote = null; foreach (var s in r.Slots) s.Price = null; }
            return Res(200, "Success", rows);
        }

        /// <summary>Hộp yêu cầu của chủ sân: các giải xin thuê sân ở cơ sở của tôi</summary>
        public async Task<ApiResponse<object?>> GetFacilityRequestsAsync(Guid ownerId, string? status = null)
        {
            var s = status?.Trim().ToUpperInvariant();
            return Res(200, "Success", await FacilityRequestsAsync(_context.TournamentFacilities.Where(f => f.Facility.OwnerId == ownerId && f.Tournament.OrganizerId != ownerId && !f.IsDeleted && (s == null || s == "" || f.Status == s))));
        }
    }
}
