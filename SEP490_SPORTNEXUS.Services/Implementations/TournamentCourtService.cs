using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Giữ khung giờ sân cho giải đấu: các ca trong khung chuyển sang Reserved và gắn với giải (CourtSlot.TournamentId),
    /// khách không đặt được. Trận đấu không bắt buộc phải phân vào ca; chủ sân chỉ cần cho người chơi vào sân và nhập điểm.
    /// Nhập tỷ số chung kết thì ca chưa dùng tự trả lại.
    /// </summary>
    public class TournamentCourtService : ITournamentCourtService
    {
        private const int MaxBlockDays = 14;

        private readonly ApplicationDbContext _context;
        private readonly SEP490_SPORTNEXUS_BE.Repositories.Repository.IWalletRepository _walletRepo;
        private readonly Microsoft.Extensions.Configuration.IConfiguration _configuration;
        private readonly INotificationService _notificationService;

        public TournamentCourtService(ApplicationDbContext context, SEP490_SPORTNEXUS_BE.Repositories.Repository.IWalletRepository walletRepo,
            Microsoft.Extensions.Configuration.IConfiguration configuration, INotificationService notificationService)
        {
            _context = context;
            _walletRepo = walletRepo;
            _configuration = configuration;
            _notificationService = notificationService;
        }

        public const string RentedSlotReleaseBlockedMessage =
            "Các ca này Ban tổ chức đã thuê cho giải đã được duyệt, chủ sân không tự trả được. Vui lòng liên hệ Quản trị viên nếu cần đổi ca.";

        public async Task<ApiResponse<TournamentCourtBlockResultResponse?>> BlockAsync(Guid userId, Guid tournamentId, TournamentCourtBlockRequest request, bool isAdmin = false)
        {
            if (request == null) return Fail<TournamentCourtBlockResultResponse?>(400, "Dữ liệu không hợp lệ");
            if (request.CourtIds == null || request.CourtIds.Count == 0) return Fail<TournamentCourtBlockResultResponse?>(400, "Vui lòng chọn ít nhất 1 sân con");
            var rangeError = ValidateRange(request, allowPast: false);
            if (rangeError != null) return Fail<TournamentCourtBlockResultResponse?>(400, rangeError);

            var (tour, error) = await GetManagedTournamentAsync(userId, tournamentId, isAdmin);
            if (error != null) return Fail<TournamentCourtBlockResultResponse?>(error.Value.Status, error.Value.Message);
            if (!await SlotHoldRules.IsTournamentActiveAsync(_context, tournamentId))
                return Fail<TournamentCourtBlockResultResponse?>(400, "Giải đấu đã kết thúc, không thể giữ sân");

            var courtIds = request.CourtIds.Distinct().ToList();
            var courtRows = await _context.Courts.AsNoTracking()
                .Where(c => courtIds.Contains(c.Id) && c.FacilityId == tour!.FacilityId && !c.IsDeleted)
                .Select(c => new { c.Id, c.Name, c.CategoryId })
                .ToListAsync();
            if (courtRows.Count != courtIds.Count)
                return Fail<TournamentCourtBlockResultResponse?>(400, "Có sân con không thuộc cơ sở tổ chức giải hoặc đã bị xóa");
            var wrongSport = courtRows.Where(c => c.CategoryId != tour!.CategoryId).Select(c => c.Name).ToList();
            if (wrongSport.Count > 0)
                return Fail<TournamentCourtBlockResultResponse?>(400, $"Sân con không cùng môn với giải: {string.Join(", ", wrongSport)}");
            var courts = courtRows.ToDictionary(c => c.Id, c => c.Name);

            // Khóa các ca (SELECT ... FOR UPDATE) trong transaction rồi mới kiểm tra trạng thái: lượt đặt sân chạy cùng lúc phải chờ,
            // không ghi đè được ca khách vừa đặt thành "giữ cho giải"
            await using var tx = await _context.Database.BeginTransactionAsync();
            var candidateIds = (await FindSlotsAsync(courtIds, request)).Select(s => s.Id).ToList();
            var slots = candidateIds.Count == 0 ? new List<CourtSlot>() : await _context.CourtSlots
                .FromSqlInterpolated($"SELECT * FROM \"CourtSlots\" WHERE \"Id\" = ANY({candidateIds.ToArray()}) ORDER BY \"Id\" FOR UPDATE")
                .ToListAsync();
            slots = slots.Where(s => !s.IsDeleted).OrderBy(s => s.StartTime).ToList();
            var result = new TournamentCourtBlockResultResponse { MatchedSlots = slots.Count };
            var slotIds = slots.Select(s => s.Id).ToList();
            var bookings = (await _context.Bookings.AsNoTracking()
                .Where(b => slotIds.Contains(b.CourtSlotId) && !b.IsDeleted && b.Status != BookingStatus.CANCELLED)
                .Select(b => new { b.Id, b.CourtSlotId })
                .ToListAsync())
                .GroupBy(b => b.CourtSlotId).ToDictionary(g => g.Key, g => g.First().Id);

            foreach (var slot in slots)
            {
                string? conflict = null;
                if (slot.TournamentId == tournamentId && slot.Status == CourtSlotStatus.Reserved)
                {
                    result.AlreadyBlockedSlots++;
                    continue;
                }
                if (slot.Status is CourtSlotStatus.Booked or CourtSlotStatus.Locking)
                    conflict = "Đã có khách đặt";
                else if (slot.Status == CourtSlotStatus.Reserved)
                {
                    // Ca giữ cho trận của chính giải này thì gom vào khung; giữ bởi giải / trận khác thì báo trùng
                    bool ownMatch = await _context.BracketMatches.AnyAsync(m => m.CourtSlotId == slot.Id && !m.IsDeleted && m.TournamentId == tournamentId);
                    bool heldByOther = !ownMatch && (await SlotHoldRules.IsHeldByMatchAsync(_context, slot.Id)
                        || (slot.TournamentId.HasValue && slot.TournamentId != tournamentId && await SlotHoldRules.IsTournamentActiveAsync(_context, slot.TournamentId.Value)));
                    if (heldByOther) conflict = "Đã được giữ cho giải / trận đấu khác";
                }

                if (conflict != null)
                {
                    result.Conflicts.Add(new TournamentCourtConflictItem
                    {
                        SlotId = slot.Id,
                        CourtId = slot.CourtId,
                        CourtName = courts[slot.CourtId],
                        StartTime = VietnamTime.ToVietnam(slot.StartTime),
                        EndTime = VietnamTime.ToVietnam(slot.EndTime),
                        Reason = conflict,
                        BookingId = bookings.TryGetValue(slot.Id, out var bid) ? bid : null
                    });
                    continue;
                }

                // Ca trống / đang khóa / giữ "mồ côi": chuyển sang giữ cho giải
                slot.Status = CourtSlotStatus.Reserved;
                slot.TournamentId = tournamentId;
                result.BlockedSlots++;
            }

            // Có ca đã có khách đặt / giải khác giữ: không giữ phần nào (rollback), trả danh sách ca bị trùng
            if (result.Conflicts.Count > 0)
            {
                await tx.RollbackAsync();
                result.BlockedSlots = 0;
                return new ApiResponse<TournamentCourtBlockResultResponse?>
                {
                    StatusCode = 409,
                    Message = $"{result.Conflicts.Count} ca trong khung giờ đã có khách đặt / giải khác giữ, chưa giữ ca nào. Xem danh sách conflicts, chọn khung khác hoặc xử lý đơn của khách trước.",
                    Data = result
                };
            }
            await _context.SaveChangesAsync();
            await tx.CommitAsync();

            string message;
            if (slots.Count == 0) message = "Không có ca nào trong khung giờ này. Hãy sinh ca cho sân con trước (khách cũng chưa đặt được khung giờ này)";
            else
            {
                message = $"Đã giữ {result.BlockedSlots} ca cho giải";
                if (result.AlreadyBlockedSlots > 0) message += $", {result.AlreadyBlockedSlots} ca đã giữ từ trước";
                if (result.Conflicts.Count > 0) message += $". {result.Conflicts.Count} ca không giữ được (đã có khách đặt / giải khác giữ), xem danh sách conflicts";
            }
            return new ApiResponse<TournamentCourtBlockResultResponse?> { StatusCode = 200, Message = message, Data = result };
        }

        public async Task<ApiResponse<TournamentCourtBlockResultResponse?>> ReleaseAsync(Guid userId, Guid tournamentId, TournamentCourtReleaseRequest request, bool isAdmin = false)
        {
            request ??= new TournamentCourtReleaseRequest();
            var (tour, error) = await GetManagedTournamentAsync(userId, tournamentId, isAdmin);
            if (error != null) return Fail<TournamentCourtBlockResultResponse?>(error.Value.Status, error.Value.Message);

            bool hasRange = request.DateFrom.HasValue;
            if (hasRange)
            {
                var rangeError = ValidateRange(request, allowPast: true);
                if (rangeError != null) return Fail<TournamentCourtBlockResultResponse?>(400, rangeError);
            }

            var now = DateTimeOffset.UtcNow;
            var query = _context.CourtSlots.Where(s => s.TournamentId == tournamentId && !s.IsDeleted && s.Status == CourtSlotStatus.Reserved && s.StartTime > now);
            if (request.CourtIds != null && request.CourtIds.Count > 0)
            {
                var ids = request.CourtIds.Distinct().ToList();
                query = query.Where(s => ids.Contains(s.CourtId));
            }
            var slots = await query.ToListAsync();
            if (hasRange) slots = slots.Where(s => InRange(s, request)).ToList();

            // Giải đã được duyệt: không tự trả ca Ban tổ chức đã thuê của người khác, ở cơ sở chính lẫn cơ sở phụ (chỉ Admin trả được)
            int rentedKept = 0;
            if (!isAdmin && tour!.ApprovalStatus == TournamentApprovalStatuses.Approved)
            {
                var ids = slots.Select(s => s.Id).ToList();
                var rented = (await _context.TournamentCourtRentals.AsNoTracking()
                    .Where(r => r.TournamentId == tournamentId && !r.IsDeleted && r.Status == TournamentRentalStatuses.Held && ids.Contains(r.CourtSlotId))
                    .Select(r => r.CourtSlotId).ToListAsync()).ToHashSet();
                rentedKept = slots.Count(s => rented.Contains(s.Id));
                slots = slots.Where(s => !rented.Contains(s.Id)).ToList();
                if (slots.Count == 0 && rentedKept > 0) return Fail<TournamentCourtBlockResultResponse?>(400, RentedSlotReleaseBlockedMessage);
            }

            var result = new TournamentCourtBlockResultResponse { MatchedSlots = slots.Count + rentedKept };
            // Chủ sân / Admin tự trả ca: hoàn 100% tiền thuê của các ca đó cho Ban tổ chức
            await using var tx = await _context.Database.BeginTransactionAsync();
            var rentals = await TournamentRentalHelper.HeldAsync(_context, tournamentId, slots.Select(sl => sl.Id).ToList());
            await TournamentRentalHelper.SettleAsync(_context, _walletRepo, _configuration, rentals, now, 100m);
            foreach (var slot in slots)
            {
                // Ca đang có trận chưa đá (kể cả trận đặt giờ riêng trải qua ca này) thì vẫn giữ nguyên cho giải
                if (!await SlotHoldRules.IsHeldByMatchAsync(_context, slot.Id))
                {
                    slot.TournamentId = null;
                    slot.Status = CourtSlotStatus.Available;
                    result.BlockedSlots++;
                }
                else result.AlreadyBlockedSlots++;
            }
            await _context.SaveChangesAsync();
            await tx.CommitAsync();

            var message = slots.Count == 0 ? "Không có ca nào đang giữ cho giải trong khung giờ này" : $"Đã trả {result.BlockedSlots} ca cho khách đặt";
            if (rentals.Count > 0) message += $", hoàn {rentals.Sum(r => r.RefundedAmount):N0} Điểm tiền thuê cho Ban tổ chức";
            if (result.AlreadyBlockedSlots > 0) message += $", {result.AlreadyBlockedSlots} ca vẫn giữ vì đã xếp trận đấu";
            if (rentedKept > 0) message += $", {rentedKept} ca Ban tổ chức đã thuê vẫn giữ (chỉ Quản trị viên trả được)";

            // Báo Ban tổ chức khi ca của giải bị trả (người trả không phải Ban tổ chức)
            if (result.BlockedSlots > 0 && tour!.OrganizerId != userId)
            {
                decimal refunded = rentals.Sum(r => r.RefundedAmount);
                try
                {
                    await _notificationService.SendAndLogNotificationAsync(tour.OrganizerId, "Ca sân của giải đã bị trả",
                        $"{(isAdmin ? "Quản trị viên" : "Chủ sân")} đã trả {result.BlockedSlots} ca sân của giải \"{tour.Name}\""
                        + (refunded > 0 ? $", hoàn {refunded:N0} Điểm tiền thuê về ví của bạn" : "") + ". Vui lòng xem lại lịch sân và phân sân cho các trận.",
                        NotificationTypes.Tournament, NotificationReferenceTypes.Tournament, tour.Id);
                }
                catch { /* Thông báo là phụ */ }
            }
            return new ApiResponse<TournamentCourtBlockResultResponse?> { StatusCode = 200, Message = message, Data = result };
        }

        public async Task<ApiResponse<TournamentCourtScheduleResponse?>> GetScheduleAsync(Guid tournamentId)
        {
            var tour = await _context.Tournaments.AsNoTracking()
                .Where(t => t.Id == tournamentId && !t.IsDeleted)
                .Select(t => new { t.Id, t.Name })
                .FirstOrDefaultAsync();
            if (tour == null) return Fail<TournamentCourtScheduleResponse?>(404, "Giải đấu không tồn tại");

            var blockSlots = await _context.CourtSlots.AsNoTracking()
                .Where(s => s.TournamentId == tournamentId && !s.IsDeleted && s.Status == CourtSlotStatus.Reserved)
                .OrderBy(s => s.CourtId).ThenBy(s => s.StartTime)
                .Select(s => new { s.CourtId, CourtName = s.Court.Name, FacilityName = s.Court.Facility.Name, s.StartTime, s.EndTime })
                .ToListAsync();

            // Gộp các ca liền nhau của cùng 1 sân con thành 1 khung giờ
            var blocks = new List<TournamentCourtBlockItem>();
            foreach (var s in blockSlots)
            {
                var last = blocks.LastOrDefault();
                if (last != null && last.CourtId == s.CourtId && last.EndTime == VietnamTime.ToVietnam(s.StartTime))
                {
                    last.EndTime = VietnamTime.ToVietnam(s.EndTime);
                    last.SlotCount++;
                }
                else blocks.Add(new TournamentCourtBlockItem
                {
                    CourtId = s.CourtId,
                    CourtName = s.CourtName,
                    FacilityName = s.FacilityName,
                    StartTime = VietnamTime.ToVietnam(s.StartTime),
                    EndTime = VietnamTime.ToVietnam(s.EndTime),
                    SlotCount = 1
                });
            }

            var matches = await _context.BracketMatches.AsNoTracking()
                .Where(m => m.TournamentId == tournamentId && !m.IsDeleted && m.CourtSlotId != null)
                .OrderBy(m => m.StartTime ?? m.CourtSlot!.StartTime)
                .Select(m => new { m.Id, m.RoundName, m.Status, m.CourtSlot!.CourtId, CourtName = m.CourtSlot.Court.Name, FacilityName = m.CourtSlot.Court.Facility.Name, StartTime = m.StartTime ?? m.CourtSlot.StartTime, EndTime = m.EndTime ?? m.CourtSlot.EndTime })
                .ToListAsync();

            var officials = await TournamentService.LoadOfficialsAsync(_context, matches.Select(m => m.Id).ToList());
            var data = new TournamentCourtScheduleResponse
            {
                TournamentId = tour.Id,
                TournamentName = tour.Name,
                Blocks = blocks.OrderBy(b => b.StartTime).ThenBy(b => b.CourtName).ToList(),
                Matches = matches.Select(m => new TournamentMatchCourtItem
                {
                    MatchId = m.Id,
                    RoundName = m.RoundName,
                    Status = m.Status,
                    CourtId = m.CourtId,
                    CourtName = m.CourtName,
                    FacilityName = m.FacilityName,
                    StartTime = VietnamTime.ToVietnam(m.StartTime),
                    EndTime = VietnamTime.ToVietnam(m.EndTime),
                    Officials = officials.GetValueOrDefault(m.Id) ?? new()
                }).ToList()
            };
            return new ApiResponse<TournamentCourtScheduleResponse?>
            {
                StatusCode = 200,
                Message = data.Blocks.Count == 0 && data.Matches.Count == 0 ? "Giải chưa xếp sân thi đấu" : "Success",
                Data = data
            };
        }

        private async Task<(Tournament? Tour, (int Status, string Message)? Error)> GetManagedTournamentAsync(Guid userId, Guid tournamentId, bool isAdmin)
        {
            var tour = await _context.Tournaments.AsNoTracking().Include(t => t.Facility)
                .FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);
            if (tour == null) return (null, (404, "Giải đấu không tồn tại"));
            if (tour.Facility.OwnerId != userId && !isAdmin) return (null, (403, "Bạn không có quyền quản lý sân của giải đấu này"));
            return (tour, null);
        }

        /// <summary>Ca của các sân con trong khoảng ngày, giao với khung giờ (giờ Việt Nam)</summary>
        private async Task<List<CourtSlot>> FindSlotsAsync(List<Guid> courtIds, TournamentCourtReleaseRequest request)
        {
            var now = DateTimeOffset.UtcNow;
            var from = VietnamTime.StartOfDayUtc(request.DateFrom!.Value);
            var to = VietnamTime.StartOfDayUtc((request.DateTo ?? request.DateFrom.Value).Date.AddDays(1));
            var slots = await _context.CourtSlots.AsNoTracking()
                .Where(s => courtIds.Contains(s.CourtId) && !s.IsDeleted && s.EndTime > from && s.StartTime < to && s.StartTime > now)
                .OrderBy(s => s.StartTime)
                .ToListAsync();
            return slots.Where(s => InRange(s, request)).ToList();
        }

        private static bool InRange(CourtSlot s, TournamentCourtReleaseRequest r)
        {
            if (!r.StartTime.HasValue) return true;
            var start = VietnamTime.ToVietnam(s.StartTime);
            var end = VietnamTime.ToVietnam(s.EndTime);
            var blockStart = new DateTimeOffset(start.Date.Add(r.StartTime.Value), VietnamTime.Offset);
            var blockEnd = new DateTimeOffset(start.Date.Add(r.EndTime!.Value), VietnamTime.Offset);
            // Ca giao với khung giờ (kể cả giao 1 phần) đều tính, để sân trống trọn khung
            return start < blockEnd && end > blockStart;
        }

        private static string? ValidateRange(TournamentCourtReleaseRequest r, bool allowPast)
        {
            if (!r.DateFrom.HasValue) return "Vui lòng chọn ngày (DateFrom)";
            var to = r.DateTo ?? r.DateFrom.Value;
            if (r.DateFrom.Value.Date > to.Date) return "DateFrom không được lớn hơn DateTo";
            if (!allowPast && r.DateFrom.Value.Date < VietnamTime.Today) return "Không thể giữ sân cho ngày đã qua";
            if ((to.Date - r.DateFrom.Value.Date).TotalDays + 1 > MaxBlockDays) return $"Mỗi lần chỉ được chọn tối đa {MaxBlockDays} ngày";
            if (r.StartTime.HasValue != r.EndTime.HasValue) return "Vui lòng truyền đủ cả StartTime và EndTime";
            if (r.StartTime.HasValue && (r.StartTime < TimeSpan.Zero || r.EndTime > TimeSpan.FromHours(24) || r.StartTime >= r.EndTime))
                return "Khung giờ không hợp lệ (StartTime phải trước EndTime, trong khoảng 00:00 - 24:00)";
            return null;
        }

        private static ApiResponse<T> Fail<T>(int statusCode, string message) => new() { StatusCode = statusCode, Message = message, Data = default };
    }
}
