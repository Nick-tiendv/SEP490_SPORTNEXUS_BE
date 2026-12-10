using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Nhân sự giải (Ban tổ chức tự có: app không tìm, không trả thù lao) và xếp lịch:
    /// - Người có tài khoản trong danh sách nhân sự (trọng tài) được nhập tỉ số tới khi giải kết thúc
    /// - Xếp lịch tự động vào các ca sân của giải, đề xuất trọng tài rảnh ít trận nhất; Ban tổ chức sửa lại được
    /// </summary>
    public partial class TournamentService
    {
        private static readonly string[] StaffRoles = { TournamentStaffRoles.Referee, TournamentStaffRoles.CheckIn, TournamentStaffRoles.Other };
        private static readonly Regex StaffPhoneRegex = new(@"^0[0-9]{9,10}$");
        /// <summary>Thời gian nghỉ tối thiểu của 1 đấu thủ giữa 2 trận khi xếp lịch tự động</summary>
        private static TimeSpan MinRestBetweenMatches => TournamentRules.MinRestBetweenMatches;

        private static ApiResponse<object?> Res(int status, string message, object? data = null) => new() { StatusCode = status, Message = message, Data = data };

        private Task<Tournament?> FindTournamentAsync(Guid tournamentId) =>
            _context.Tournaments.FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);

        private static bool IsClosed(Tournament t) => t.Status is TournamentStatus.FINISHED or TournamentStatus.CANCELLED;

        public async Task<ApiResponse<object?>> AddStaffAsync(Guid actorId, Guid tournamentId, AddTournamentStaffRequest request, bool isAdmin = false)
        {
            var tour = await FindTournamentAsync(tournamentId);
            if (tour == null) return Res(404, "Giải đấu không tồn tại.");
            if (tour.OrganizerId != actorId && !isAdmin) return Res(403, "Bạn không có quyền quản lý giải đấu này.");
            if (IsClosed(tour)) return Res(400, "Giải đấu đã kết thúc hoặc bị hủy.");

            var (input, inputError) = await ValidateStaffAsync(request);
            if (inputError != null) return inputError;
            if (input!.AccountId.HasValue && await _context.TournamentStaffs.AnyAsync(s => s.TournamentId == tour.Id && s.AccountId == input.AccountId && !s.IsDeleted))
                return Res(400, "Tài khoản này đã có trong danh sách nhân sự của giải.");
            if (input.Role == TournamentStaffRoles.CheckIn)
            {
                var limitError = await CheckInStaffLimitErrorAsync(tour, 1);
                if (limitError != null) return Res(400, limitError);
            }

            var staff = new TournamentStaff
            {
                Id = Guid.NewGuid(), TournamentId = tour.Id, FullName = input.FullName, Phone = input.Phone, Role = input.Role,
                AccountId = input.AccountId, Note = input.Note
            };
            _context.TournamentStaffs.Add(staff);
            await _context.SaveChangesAsync();
            if (staff.AccountId.HasValue)
                await NotifyTournamentAsync(new[] { staff.AccountId.Value }, "Bạn được thêm vào Ban tổ chức giải", StaffNotice(staff.Role, tour.Name), tour.Id);
            return Res(201, "Đã thêm nhân sự giải.", new { staff.Id, staff.FullName, staff.Phone, staff.Role, staff.AccountId, staff.Note });
        }

        public async Task<ApiResponse<object?>> GetStaffAsync(Guid actorId, Guid tournamentId, bool isAdmin = false)
        {
            var tour = await FindTournamentAsync(tournamentId);
            if (tour == null) return Res(404, "Giải đấu không tồn tại.");
            if (tour.OrganizerId != actorId && !isAdmin) return Res(403, "Bạn không có quyền quản lý giải đấu này.");
            var data = await _context.TournamentStaffs.AsNoTracking()
                .Where(s => s.TournamentId == tour.Id && !s.IsDeleted)
                .OrderBy(s => s.Role).ThenBy(s => s.FullName)
                .Select(s => new
                {
                    s.Id, s.FullName, s.Phone, s.Role, s.AccountId, s.Note,
                    AssignedMatches = _context.MatchOfficials.Count(o => o.TournamentStaffId == s.Id && !o.IsDeleted && o.BracketMatch.Status != "FINISHED")
                })
                .ToListAsync();
            return Res(200, data.Count == 0 ? "Giải chưa có nhân sự" : "Success", data);
        }

        /// <summary>Sửa thông tin 1 nhân sự (ghi đè họ tên, SĐT, vai trò, tài khoản, ghi chú). Bỏ vai trò trọng tài thì gỡ phân công ở trận chưa đá</summary>
        public async Task<ApiResponse<object?>> UpdateStaffAsync(Guid actorId, Guid tournamentId, Guid staffId, AddTournamentStaffRequest request, bool isAdmin = false)
        {
            var tour = await FindTournamentAsync(tournamentId);
            if (tour == null) return Res(404, "Giải đấu không tồn tại.");
            if (tour.OrganizerId != actorId && !isAdmin) return Res(403, "Bạn không có quyền quản lý giải đấu này.");
            if (IsClosed(tour)) return Res(400, "Giải đấu đã kết thúc hoặc bị hủy.");
            var staff = await _context.TournamentStaffs.FirstOrDefaultAsync(s => s.Id == staffId && s.TournamentId == tour.Id && !s.IsDeleted);
            if (staff == null) return Res(404, "Không tìm thấy nhân sự.");

            var (input, inputError) = await ValidateStaffAsync(request);
            if (inputError != null) return inputError;
            var role = input!.Role;
            bool newAccount = input.AccountId.HasValue && input.AccountId != staff.AccountId;
            if (newAccount && await _context.TournamentStaffs.AnyAsync(s => s.TournamentId == tour.Id && s.AccountId == input.AccountId && s.Id != staffId && !s.IsDeleted))
                return Res(400, "Tài khoản này đã có trong danh sách nhân sự của giải.");
            if (role == TournamentStaffRoles.CheckIn && staff.Role != TournamentStaffRoles.CheckIn)
            {
                var limitError = await CheckInStaffLimitErrorAsync(tour, 1);
                if (limitError != null) return Res(400, limitError);
            }

            if (staff.Role == TournamentStaffRoles.Referee && role != TournamentStaffRoles.Referee)
                _context.MatchOfficials.RemoveRange(await _context.MatchOfficials
                    .Where(o => o.TournamentStaffId == staffId && o.BracketMatch.Status != "FINISHED").ToListAsync());
            staff.FullName = input.FullName;
            staff.Phone = input.Phone;
            staff.Role = role;
            staff.AccountId = input.AccountId;
            staff.Note = input.Note;
            await _context.SaveChangesAsync();
            if (newAccount)
                await NotifyTournamentAsync(new[] { input.AccountId!.Value }, "Bạn được thêm vào Ban tổ chức giải", StaffNotice(role, tour.Name), tour.Id);
            return Res(200, "Đã cập nhật nhân sự giải.", new { staff.Id, staff.FullName, staff.Phone, staff.Role, staff.AccountId, staff.Note });
        }

        public async Task<ApiResponse<object?>> RemoveStaffAsync(Guid actorId, Guid tournamentId, Guid staffId, bool isAdmin = false)
        {
            var tour = await FindTournamentAsync(tournamentId);
            if (tour == null) return Res(404, "Giải đấu không tồn tại.");
            if (tour.OrganizerId != actorId && !isAdmin) return Res(403, "Bạn không có quyền quản lý giải đấu này.");
            var staff = await _context.TournamentStaffs.FirstOrDefaultAsync(s => s.Id == staffId && s.TournamentId == tour.Id && !s.IsDeleted);
            if (staff == null) return Res(404, "Không tìm thấy nhân sự.");
            staff.IsDeleted = true;
            // Bỏ phân công ở các trận chưa đá; trận đã xong giữ lịch sử
            _context.MatchOfficials.RemoveRange(await _context.MatchOfficials
                .Where(o => o.TournamentStaffId == staffId && o.BracketMatch.Status != "FINISHED").ToListAsync());
            await _context.SaveChangesAsync();
            return Res(200, "Đã xóa nhân sự khỏi giải.");
        }

        public async Task<ApiResponse<object?>> SetMatchOfficialsAsync(Guid actorId, Guid matchId, SetMatchOfficialsRequest request, bool isAdmin = false)
        {
            var match = await _context.BracketMatches.Include(m => m.Tournament).Include(m => m.CourtSlot)
                .FirstOrDefaultAsync(m => m.Id == matchId && !m.IsDeleted);
            if (match == null) return Res(404, "Trận đấu không tồn tại.");
            if (match.Tournament.OrganizerId != actorId && !isAdmin) return Res(403, "Bạn không có quyền quản lý giải đấu này.");
            if (match.Status == "FINISHED") return Res(400, "Trận đấu đã kết thúc, không thể đổi trọng tài.");

            var ids = (request?.StaffIds ?? new()).Distinct().ToList();
            var staffs = await _context.TournamentStaffs.Where(s => ids.Contains(s.Id) && s.TournamentId == match.TournamentId && !s.IsDeleted).ToListAsync();
            if (staffs.Count != ids.Count || staffs.Any(s => s.Role != TournamentStaffRoles.Referee))
                return Res(400, "Chỉ phân công được trọng tài (vai trò REFEREE) trong danh sách nhân sự của giải.");

            if (match.CourtSlot != null && ids.Count > 0)
            {
                var start = match.CourtSlot.StartTime; var end = match.CourtSlot.EndTime;
                var busy = await _context.MatchOfficials.Where(o => ids.Contains(o.TournamentStaffId) && !o.IsDeleted && o.BracketMatchId != matchId
                        && o.BracketMatch.Status != "FINISHED" && o.BracketMatch.CourtSlot != null
                        && o.BracketMatch.CourtSlot.StartTime < end && start < o.BracketMatch.CourtSlot.EndTime)
                    .Select(o => o.Staff.FullName).Distinct().ToListAsync();
                if (busy.Count > 0) return Res(400, $"Trọng tài đã có trận khác cùng giờ: {string.Join(", ", busy)}.");
            }

            _context.MatchOfficials.RemoveRange(await _context.MatchOfficials.Where(o => o.BracketMatchId == matchId).ToListAsync());
            _context.MatchOfficials.AddRange(ids.Select(id => new MatchOfficial { Id = Guid.NewGuid(), BracketMatchId = matchId, TournamentStaffId = id }));
            await _context.SaveChangesAsync();
            return Res(200, ids.Count == 0 ? "Đã bỏ phân công trọng tài." : "Đã phân công trọng tài cho trận.", new { matchId, staffIds = ids });
        }

        /// <summary>
        /// Xếp lịch tự động các trận chưa có ca của 1 giải: dùng ca sân đã giữ cho giải (hoặc ca Ban tổ chức đã đặt),
        /// sớm nhất trước, mỗi ca 1 trận, đấu thủ không trùng giờ và nghỉ tối thiểu 20 phút; rồi đề xuất trọng tài rảnh, ít trận nhất
        /// </summary>
        public async Task<ApiResponse<object?>> AutoScheduleAsync(Guid actorId, Guid tournamentId, bool isAdmin = false)
        {
            var tour = await _context.Tournaments.FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);
            if (tour == null) return Res(404, "Giải đấu không tồn tại.");
            if (tour.OrganizerId != actorId && !isAdmin) return Res(403, "Bạn không có quyền quản lý giải đấu này.");
            if (tour.Status != TournamentStatus.IN_PROGRESS) return Res(400, "Chỉ xếp lịch khi bảng đấu đã sinh sơ đồ và đang diễn ra.");
            var now = DateTimeOffset.UtcNow;

            var allMatches = await _context.BracketMatches.Include(m => m.CourtSlot)
                .Where(m => m.TournamentId == tournamentId && !m.IsDeleted).ToListAsync();
            var pending = allMatches.Where(m => m.Status == "SCHEDULED" && m.Participant1Id.HasValue && m.Participant2Id.HasValue && m.CourtSlotId == null)
                .OrderBy(m => m.Stage == BracketStages.Group ? 0 : 1).ThenBy(m => m.Stage == BracketStages.Group ? m.MatchIndex : -m.MatchIndex)
                .ToList();
            if (pending.Count == 0) return Res(200, "Không có trận nào cần xếp lịch.", new { scheduled = 0, unscheduled = 0 });

            // Ca dùng được: ca đã giữ cho giải, hoặc ca Ban tổ chức đã đặt tại cơ sở; chưa bị trận nào chưa xong dùng
            var usedSlotIds = await _context.BracketMatches.Where(m => m.CourtSlotId != null && m.Status != "FINISHED" && !m.IsDeleted)
                .Select(m => m.CourtSlotId!.Value).ToListAsync();
            var slots = await _context.CourtSlots.AsNoTracking()
                .Where(s => !s.IsDeleted && s.StartTime > now && s.Court.FacilityId == tour.FacilityId && s.Court.CategoryId == tour.CategoryId && !usedSlotIds.Contains(s.Id)
                    && ((s.Status == CourtSlotStatus.Reserved && s.TournamentId == tour.Id)
                        || (s.Status == CourtSlotStatus.Booked && _context.Bookings.Any(b => b.CourtSlotId == s.Id && !b.IsDeleted && b.HostId == tour.OrganizerId
                            && (b.Status == BookingStatus.PAID || b.Status == BookingStatus.CHECKED_IN)))))
                .OrderBy(s => s.StartTime).ThenBy(s => s.CourtId)
                .Select(s => new { s.Id, s.StartTime, s.EndTime })
                .ToListAsync();

            var busy = new Dictionary<Guid, List<(DateTimeOffset Start, DateTimeOffset End)>>();
            void Mark(Guid pid, DateTimeOffset s, DateTimeOffset e) { if (!busy.TryGetValue(pid, out var l)) busy[pid] = l = new(); l.Add((s, e)); }
            bool Free(Guid pid, DateTimeOffset s, DateTimeOffset e) =>
                !busy.TryGetValue(pid, out var l) || l.All(x => x.End + MinRestBetweenMatches <= s || e + MinRestBetweenMatches <= x.Start);
            foreach (var m in allMatches.Where(m => m.CourtSlot != null && m.Status != "FINISHED"))
            {
                if (m.Participant1Id.HasValue) Mark(m.Participant1Id.Value, m.CourtSlot!.StartTime, m.CourtSlot.EndTime);
                if (m.Participant2Id.HasValue) Mark(m.Participant2Id.Value, m.CourtSlot!.StartTime, m.CourtSlot.EndTime);
            }

            var free = slots.ToList();
            var scheduled = new List<(BracketMatch Match, DateTimeOffset Start, DateTimeOffset End)>();
            foreach (var m in pending)
            {
                var slot = free.FirstOrDefault(s => Free(m.Participant1Id!.Value, s.StartTime, s.EndTime) && Free(m.Participant2Id!.Value, s.StartTime, s.EndTime));
                if (slot == null) continue;
                free.Remove(slot);
                m.CourtSlotId = slot.Id;
                Mark(m.Participant1Id!.Value, slot.StartTime, slot.EndTime); Mark(m.Participant2Id!.Value, slot.StartTime, slot.EndTime);
                scheduled.Add((m, slot.StartTime, slot.EndTime));
            }

            // Đề xuất trọng tài: rảnh trong giờ trận, ít trận được phân nhất
            var referees = await _context.TournamentStaffs.Where(s => s.TournamentId == tour.Id && s.Role == TournamentStaffRoles.Referee && !s.IsDeleted)
                .Select(s => s.Id).ToListAsync();
            var refBusy = (await _context.MatchOfficials.Where(o => referees.Contains(o.TournamentStaffId) && !o.IsDeleted && o.BracketMatch.Status != "FINISHED" && o.BracketMatch.CourtSlot != null)
                    .Select(o => new { o.TournamentStaffId, o.BracketMatch.CourtSlot!.StartTime, o.BracketMatch.CourtSlot.EndTime }).ToListAsync())
                .GroupBy(x => x.TournamentStaffId).ToDictionary(g => g.Key, g => g.Select(x => (x.StartTime, x.EndTime)).ToList());
            int refereesAssigned = 0, missingReferee = 0;
            foreach (var (match, start, end) in scheduled)
            {
                var pick = referees
                    .Where(r => !refBusy.TryGetValue(r, out var l) || l.All(x => x.EndTime <= start || end <= x.StartTime))
                    .OrderBy(r => refBusy.TryGetValue(r, out var l) ? l.Count : 0)
                    .Cast<Guid?>().FirstOrDefault();
                if (pick == null) { missingReferee++; continue; }
                _context.MatchOfficials.Add(new MatchOfficial { Id = Guid.NewGuid(), BracketMatchId = match.Id, TournamentStaffId = pick.Value });
                if (!refBusy.TryGetValue(pick.Value, out var list)) refBusy[pick.Value] = list = new();
                list.Add((start, end));
                refereesAssigned++;
            }
            await _context.SaveChangesAsync();

            int unscheduled = pending.Count - scheduled.Count;
            string message = $"Đã xếp lịch {scheduled.Count} trận" + (unscheduled > 0 ? $", còn {unscheduled} trận chưa có ca phù hợp (hãy giữ / đặt thêm ca sân)" : "")
                + (referees.Count == 0 ? ". Giải chưa có trọng tài trong danh sách nhân sự." : missingReferee > 0 ? $". {missingReferee} trận chưa có trọng tài rảnh." : ".");
            return Res(200, message, new { scheduled = scheduled.Count, unscheduled, refereesAssigned, missingReferee });
        }

        /// <summary>Trọng tài được phân công của các trận (theo id trận)</summary>
        internal static async Task<Dictionary<Guid, List<MatchOfficialResponse>>> LoadOfficialsAsync(SEP490_SPORTNEXUS_BE.Repositories.ApplicationDbContext context, List<Guid> matchIds)
        {
            if (matchIds.Count == 0) return new();
            return (await context.MatchOfficials.AsNoTracking()
                    .Where(o => matchIds.Contains(o.BracketMatchId) && !o.IsDeleted && !o.Staff.IsDeleted)
                    .OrderBy(o => o.Staff.FullName)
                    .Select(o => new { o.BracketMatchId, Item = new MatchOfficialResponse { StaffId = o.TournamentStaffId, FullName = o.Staff.FullName, AccountId = o.Staff.AccountId } })
                    .ToListAsync())
                .GroupBy(x => x.BracketMatchId).ToDictionary(g => g.Key, g => g.Select(x => x.Item).ToList());
        }

        /// <summary>
        /// Được nhập tỉ số: Ban tổ chức, hoặc trọng tài (có tài khoản) được phân công đúng trận này (Admin kiểm tra ở nơi gọi);
        /// quyền của trọng tài tự hết khi giải kết thúc / bị hủy
        /// </summary>
        private async Task<bool> CanScoreAsync(BracketMatch match, Guid userId)
        {
            if (match.Tournament.OrganizerId == userId) return true;
            if (IsClosed(match.Tournament)) return false;
            return await _context.MatchOfficials.AnyAsync(o => o.BracketMatchId == match.Id && !o.IsDeleted
                && o.Staff.AccountId == userId && !o.Staff.IsDeleted && o.Staff.Role == TournamentStaffRoles.Referee);
        }

        /// <summary>
        /// Tài khoản SportNexus của nhân sự: theo usernameOrEmail (username hoặc email, không phân biệt hoa thường) hoặc accountId.
        /// Không truyền cả hai = nhân sự không có tài khoản (không nhập được tỉ số)
        /// </summary>
        private async Task<(Repositories.Entities.Identities.Account? Account, ApiResponse<object?>? Error)> ResolveStaffAccountAsync(AddTournamentStaffRequest request)
        {
            var key = request.UsernameOrEmail?.Trim().ToLower();
            if (!string.IsNullOrEmpty(key))
            {
                var byLogin = await _context.Accounts.AsNoTracking()
                    .FirstOrDefaultAsync(a => (a.Username.ToLower() == key || a.Email.ToLower() == key) && !a.IsDeleted && a.IsActive);
                return byLogin == null ? (null, Res(404, $"Không tìm thấy tài khoản có username / email \"{request.UsernameOrEmail!.Trim()}\". Nhân sự cần tự tạo tài khoản SportNexus trước.")) : (byLogin, null);
            }
            if (!request.AccountId.HasValue) return (null, null);
            var byId = await _context.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == request.AccountId && !a.IsDeleted && a.IsActive);
            return byId == null ? (null, Res(404, "Tài khoản nhân sự không tồn tại.")) : (byId, null);
        }

        /// <summary>Thông báo khi được thêm vào nhân sự giải: nói đúng quyền của từng vai trò</summary>
        private static string StaffNotice(string role, string tourName) => role switch
        {
            TournamentStaffRoles.CheckIn => $"Bạn là nhân sự điểm danh của giải \"{tourName}\" và có thể quét mã QR điểm danh người thi đấu tới khi giải kết thúc.",
            TournamentStaffRoles.Referee => $"Bạn là trọng tài của giải \"{tourName}\" và có thể nhập tỉ số các trận được phân công tới khi giải kết thúc.",
            _ => $"Bạn được Ban tổ chức thêm vào danh sách nhân sự của giải \"{tourName}\"."
        };

        private sealed record StaffInput(string FullName, string Phone, string Role, Guid? AccountId, string? Note);

        /// <summary>Kiểm tra 1 nhân sự (thêm / sửa / form tạo giải). Nhân sự điểm danh (CHECKIN) bắt buộc có tài khoản để quét mã</summary>
        private async Task<(StaffInput? Input, ApiResponse<object?>? Error)> ValidateStaffAsync(AddTournamentStaffRequest? request)
        {
            if (request == null) return (null, Res(400, "Dữ liệu không hợp lệ."));
            var (account, accountError) = await ResolveStaffAccountAsync(request);
            if (accountError != null) return (null, accountError);
            var name = request.FullName?.Trim() is { Length: > 0 } n ? n : account?.FullName;
            var phone = request.Phone?.Trim() is { Length: > 0 } p ? p : account?.Phone;
            var role = request.Role?.Trim().ToUpperInvariant();
            if (string.IsNullOrEmpty(name) || name.Length > 100) return (null, Res(400, "Vui lòng nhập họ tên nhân sự (tối đa 100 ký tự)."));
            if (phone == null || !StaffPhoneRegex.IsMatch(phone)) return (null, Res(400, "Số điện thoại nhân sự không hợp lệ."));
            if (role == null || !StaffRoles.Contains(role)) return (null, Res(400, "Vai trò chỉ nhận: REFEREE, CHECKIN, OTHER."));
            if (request.Note?.Length > 500) return (null, Res(400, "Ghi chú tối đa 500 ký tự."));
            if (role == TournamentStaffRoles.CheckIn && account == null)
                return (null, Res(400, "Nhân sự điểm danh cần có tài khoản SportNexus (accountId hoặc usernameOrEmail) để quét mã QR."));
            return (new StaffInput(name, phone, role, account?.Id, string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim()), null);
        }

        /// <summary>
        /// Số nhân sự điểm danh tối đa = số sân × 2. Số sân = số sân nhiều nhất trong 1 buổi của lịch sân yêu cầu;
        /// giải không có lịch sân thì lấy số sân con cùng môn đang hoạt động của cơ sở
        /// </summary>
        private async Task<int> MaxCheckInStaffAsync(string? requestedScheduleJson, Guid facilityId, Guid categoryId)
        {
            int courts = ParseRequestedSchedule(requestedScheduleJson).Select(r => r.CourtCount).DefaultIfEmpty(0).Max();
            if (courts <= 0)
                courts = await _context.Courts.CountAsync(c => c.FacilityId == facilityId && c.CategoryId == categoryId && !c.IsDeleted && c.Status == CourtStatuses.Active);
            return courts * 2;
        }

        private static string CheckInStaffLimitMessage(int max) => $"Tối đa {max} nhân sự điểm danh (số sân × 2).";

        /// <summary>Lỗi nếu thêm adding nhân sự điểm danh thì vượt giới hạn số sân × 2 của giải</summary>
        private async Task<string?> CheckInStaffLimitErrorAsync(Tournament tour, int adding)
        {
            int max = await MaxCheckInStaffAsync(tour.RequestedScheduleJson, tour.FacilityId, tour.CategoryId);
            int current = await _context.TournamentStaffs.CountAsync(s => s.TournamentId == tour.Id && !s.IsDeleted && s.Role == TournamentStaffRoles.CheckIn);
            return current + adding > max ? CheckInStaffLimitMessage(max) : null;
        }
    }
}
