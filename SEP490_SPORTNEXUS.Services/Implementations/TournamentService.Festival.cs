using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Ngày hội thể thao đa môn: gộp nhiều giải của cùng Ban tổ chức (mỗi giải vẫn tạo, duyệt, vận hành như bình thường),
    /// xếp vận động viên theo đơn vị (khoa, phòng ban...) và tổng sắp huy chương
    /// </summary>
    public partial class TournamentService
    {
        private const string NoUnit = "Chưa xếp đơn vị";

        private async Task<(TournamentFestival? Festival, ApiResponse<object?>? Error)> ManagedFestivalAsync(Guid actorId, Guid festivalId, bool isAdmin)
        {
            var festival = await _context.TournamentFestivals.FirstOrDefaultAsync(f => f.Id == festivalId && !f.IsDeleted);
            if (festival == null) return (null, Res(404, "Ngày hội không tồn tại."));
            return festival.OrganizerId == actorId || isAdmin ? (festival, null) : (null, Res(403, "Chỉ Ban tổ chức của ngày hội mới được thao tác."));
        }

        private static string? ApplyFestival(TournamentFestival f, FestivalRequest r)
        {
            var name = r.Name?.Trim();
            if (string.IsNullOrEmpty(name) || name.Length > 255) return "Tên ngày hội từ 1 đến 255 ký tự.";
            if (r.Description?.Length > 4000) return "Mô tả tối đa 4000 ký tự.";
            if (r.ImageUrl?.Length > 1000) return "Đường dẫn ảnh quá dài.";
            if (r.StartDate.HasValue && r.EndDate < r.StartDate) return "Ngày kết thúc phải sau ngày bắt đầu.";
            f.Name = name; f.Description = r.Description?.Trim(); f.ImageUrl = r.ImageUrl?.Trim(); f.StartDate = r.StartDate?.ToUniversalTime(); f.EndDate = r.EndDate?.ToUniversalTime();
            return null;
        }

        public async Task<ApiResponse<object?>> CreateFestivalAsync(Guid actorId, FestivalRequest request)
        {
            var festival = new TournamentFestival { Id = Guid.NewGuid(), OrganizerId = actorId };
            var error = ApplyFestival(festival, request);
            if (error != null) return Res(400, error);
            _context.TournamentFestivals.Add(festival);
            await _context.SaveChangesAsync();
            return Res(201, "Đã tạo ngày hội. Hãy thêm các giải của bạn vào ngày hội.", new { festival.Id });
        }

        public async Task<ApiResponse<object?>> UpdateFestivalAsync(Guid actorId, Guid festivalId, FestivalRequest request, bool isAdmin = false)
        {
            var (festival, error) = await ManagedFestivalAsync(actorId, festivalId, isAdmin);
            if (error != null) return error;
            var invalid = ApplyFestival(festival!, request);
            if (invalid != null) return Res(400, invalid);
            await _context.SaveChangesAsync();
            return Res(200, "Đã cập nhật ngày hội.");
        }

        /// <summary>Xóa ngày hội: các giải tách ra, vẫn chạy bình thường</summary>
        public async Task<ApiResponse<object?>> DeleteFestivalAsync(Guid actorId, Guid festivalId, bool isAdmin = false)
        {
            var (festival, error) = await ManagedFestivalAsync(actorId, festivalId, isAdmin);
            if (error != null) return error;
            festival!.IsDeleted = true;
            foreach (var t in await _context.Tournaments.Where(t => t.FestivalId == festivalId).ToListAsync()) t.FestivalId = null;
            await _context.SaveChangesAsync();
            return Res(200, "Đã xóa ngày hội, các giải vẫn giữ nguyên.");
        }

        /// <summary>Thêm / bỏ 1 giải của chính Ban tổ chức khỏi ngày hội</summary>
        public async Task<ApiResponse<object?>> SetFestivalTournamentAsync(Guid actorId, Guid festivalId, Guid tournamentId, bool attach, bool isAdmin = false)
        {
            var (festival, error) = await ManagedFestivalAsync(actorId, festivalId, isAdmin);
            if (error != null) return error;
            var tour = await _context.Tournaments.FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);
            if (tour == null) return Res(404, "Giải đấu không tồn tại.");
            if (!attach)
            {
                if (tour.FestivalId != festivalId) return Res(400, "Giải không nằm trong ngày hội này.");
                tour.FestivalId = null;
                await _context.SaveChangesAsync();
                return Res(200, "Đã bỏ giải khỏi ngày hội.");
            }
            if (tour.OrganizerId != festival!.OrganizerId) return Res(403, "Chỉ thêm được giải do Ban tổ chức ngày hội tổ chức.");
            if (tour.Status == TournamentStatus.CANCELLED || tour.ApprovalStatus == TournamentApprovalStatuses.Rejected) return Res(400, "Giải đã hủy hoặc bị từ chối.");
            if (tour.FestivalId == festivalId) return Res(400, "Giải đã nằm trong ngày hội này.");
            if (tour.FestivalId != null) return Res(400, "Giải đang thuộc ngày hội khác, hãy bỏ khỏi ngày hội đó trước.");
            tour.FestivalId = festivalId;
            await _context.SaveChangesAsync();
            return Res(200, "Đã thêm giải vào ngày hội.");
        }

        /// <summary>Người thi đấu của mọi giải trong ngày hội: (tài khoản, giải, dòng tham gia)</summary>
        private async Task<List<(Guid UserId, Guid TournamentId, Guid? TeamId)>> FestivalAthletesAsync(Guid festivalId) =>
            (await _context.TournamentParticipants.AsNoTracking().Where(p => p.Tournament.FestivalId == festivalId && !p.Tournament.IsDeleted && p.Tournament.Status != TournamentStatus.CANCELLED && !p.IsDeleted && p.UserId != null)
                .Select(p => new { UserId = p.UserId!.Value, p.TournamentId, p.TeamId }).ToListAsync()).Select(p => (p.UserId, p.TournamentId, p.TeamId)).ToList();

        /// <summary>Danh sách vận động viên của ngày hội để Ban tổ chức xếp đơn vị</summary>
        public async Task<ApiResponse<object?>> GetFestivalMembersAsync(Guid actorId, Guid festivalId, bool isAdmin = false)
        {
            var (_, error) = await ManagedFestivalAsync(actorId, festivalId, isAdmin);
            if (error != null) return error;
            var entries = (await FestivalAthletesAsync(festivalId)).GroupBy(a => a.UserId).ToDictionary(g => g.Key, g => g.Select(a => a.TournamentId).Distinct().Count());
            var units = await _context.FestivalUnitMembers.AsNoTracking().Where(m => m.FestivalId == festivalId && !m.IsDeleted).ToDictionaryAsync(m => m.AccountId, m => m.UnitName);
            var ids = entries.Keys.ToList();
            var people = await _context.Accounts.AsNoTracking().Where(a => ids.Contains(a.Id)).Select(a => new { a.Id, a.FullName, a.AvatarUrl }).ToListAsync();
            return Res(200, "Success", people.Select(a => new { accountId = a.Id, a.FullName, a.AvatarUrl, unitName = units.GetValueOrDefault(a.Id), tournaments = entries[a.Id] })
                .OrderBy(a => a.unitName == null ? 0 : 1).ThenBy(a => a.unitName).ThenBy(a => a.FullName).ToList());
        }

        /// <summary>Xếp đơn vị cho vận động viên (unitName trống = bỏ đơn vị). Người chưa đăng ký giải nào của ngày hội thì chưa xếp được</summary>
        public async Task<ApiResponse<object?>> SetFestivalUnitsAsync(Guid actorId, Guid festivalId, List<FestivalUnitItem>? members, bool isAdmin = false)
        {
            var (_, error) = await ManagedFestivalAsync(actorId, festivalId, isAdmin);
            if (error != null) return error;
            if (members == null || members.Count == 0) return Res(400, "Danh sách xếp đơn vị đang trống.");
            if (members.Count > 1000) return Res(400, "Mỗi lần xếp tối đa 1000 người.");
            if (members.Select(m => m.AccountId).Distinct().Count() != members.Count) return Res(400, "Có người bị nhập trùng.");
            if (members.Any(m => m.UnitName?.Trim().Length > 100)) return Res(400, "Tên đơn vị tối đa 100 ký tự.");
            var athletes = (await FestivalAthletesAsync(festivalId)).Select(a => a.UserId).ToHashSet();
            if (members.Any(m => !athletes.Contains(m.AccountId))) return Res(400, "Có người chưa đăng ký giải nào của ngày hội.");
            var ids = members.Select(m => m.AccountId).ToList();
            var rows = await _context.FestivalUnitMembers.Where(m => m.FestivalId == festivalId && ids.Contains(m.AccountId)).ToDictionaryAsync(m => m.AccountId);
            // "Khoa CNTT" và "khoa cntt" là 1 đơn vị: dùng cách viết đã có
            var names = (await _context.FestivalUnitMembers.Where(m => m.FestivalId == festivalId).Select(m => m.UnitName).Distinct().ToListAsync()).GroupBy(n => n.ToLowerInvariant()).ToDictionary(g => g.Key, g => g.First());
            foreach (var m in members)
            {
                var unit = m.UnitName?.Trim(); rows.TryGetValue(m.AccountId, out var row);
                if (string.IsNullOrEmpty(unit)) { if (row != null) _context.FestivalUnitMembers.Remove(row); continue; }
                if (!names.TryGetValue(unit.ToLowerInvariant(), out var name)) names[unit.ToLowerInvariant()] = name = unit;
                if (row == null) _context.FestivalUnitMembers.Add(new FestivalUnitMember { Id = Guid.NewGuid(), FestivalId = festivalId, AccountId = m.AccountId, UnitName = name });
                else row.UnitName = name;
            }
            await _context.SaveChangesAsync();
            return Res(200, $"Đã xếp đơn vị cho {members.Count} người.");
        }

        public async Task<ApiResponse<object?>> GetFestivalsAsync(Guid? organizerId = null) => Res(200, "Success", await _context.TournamentFestivals.AsNoTracking()
            .Where(f => !f.IsDeleted && (organizerId == null || f.OrganizerId == organizerId)
                // Khách chỉ thấy ngày hội có giải công khai; Ban tổ chức xem của mình thì thấy hết
                && (organizerId != null || f.Tournaments.Any(t => !t.IsDeleted && !t.IsLocked && t.ApprovalStatus == TournamentApprovalStatuses.Approved && t.Purpose != TournamentPurposes.Internal)))
            .OrderByDescending(f => f.StartDate ?? f.CreatedAt).Take(100)
            .Select(f => new { f.Id, f.Name, f.ImageUrl, f.StartDate, f.EndDate, organizerName = f.Organizer.FullName, tournaments = f.Tournaments.Count(t => !t.IsDeleted && t.ApprovalStatus == TournamentApprovalStatuses.Approved) }).ToListAsync());

        /// <summary>Trang ngày hội: các giải, bảng tổng sắp huy chương theo đơn vị, vận động viên thi đấu nhiều nội dung</summary>
        public async Task<ApiResponse<object?>> GetFestivalAsync(Guid festivalId, Guid? viewerId = null, bool isAdmin = false)
        {
            var festival = await _context.TournamentFestivals.AsNoTracking().Include(f => f.Organizer).FirstOrDefaultAsync(f => f.Id == festivalId && !f.IsDeleted);
            if (festival == null) return Res(404, "Ngày hội không tồn tại.");
            bool manage = isAdmin || festival.OrganizerId == viewerId;
            var tours = await _context.Tournaments.AsNoTracking().Where(t => t.FestivalId == festivalId && !t.IsDeleted
                && (manage || (!t.IsLocked && t.ApprovalStatus == TournamentApprovalStatuses.Approved && t.Purpose != TournamentPurposes.Internal))).OrderBy(t => t.StartDate).ToListAsync();
            var sportIds = tours.Select(t => t.CategoryId).Distinct().ToList();
            var sports = await _context.SportCategories.AsNoTracking().Where(s => sportIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Name);
            var visible = tours.Select(t => t.Id).ToHashSet();
            var athletes = (await FestivalAthletesAsync(festivalId)).Where(a => visible.Contains(a.TournamentId)).ToList();
            var units = await _context.FestivalUnitMembers.AsNoTracking().Where(m => m.FestivalId == festivalId && !m.IsDeleted).ToDictionaryAsync(m => m.AccountId, m => m.UnitName);

            // Huy chương: của người (đánh đơn) hoặc của đội, tính cho đơn vị của người đó / đội trưởng
            var medals = new List<(Tournament Tour, TournamentParticipant Side, int Rank)>();
            foreach (var t in tours.Where(t => t.Status == TournamentStatus.FINISHED))
            {
                var podium = await PodiumAsync(t); var ids = podium.Keys.ToList();
                var sides = await _context.TournamentParticipants.AsNoTracking().Include(p => p.User).Include(p => p.Team).Where(p => ids.Contains(p.Id)).ToListAsync();
                medals.AddRange(sides.Select(p => (t, p, podium[p.Id])));
            }
            string UnitOf(TournamentParticipant p) => (p.Team is { IsAutoGenerated: false } team ? units.GetValueOrDefault(team.CreatedById) : null) ?? (p.UserId is Guid user ? units.GetValueOrDefault(user) : null) ?? NoUnit;
            var table = medals.GroupBy(m => UnitOf(m.Side)).Select(g => new FestivalMedalRow
            {
                UnitName = g.Key, Gold = g.Count(m => m.Rank == 1), Silver = g.Count(m => m.Rank == 2), Bronze = g.Count(m => m.Rank == 3),
                Details = g.OrderBy(m => m.Rank).Select(m => new FestivalMedalItem { TournamentId = m.Tour.Id, TournamentName = m.Tour.Name, Rank = m.Rank, WinnerName = mParticipantDisplayName(m.Side) }).ToList()
            }).ToList();
            // Đơn vị chưa có huy chương vẫn hiện trong bảng
            table.AddRange(units.Values.Distinct().Where(u => table.All(r => r.UnitName != u)).Select(u => new FestivalMedalRow { UnitName = u }));
            table = table.OrderBy(r => r.UnitName == NoUnit).ThenByDescending(r => r.Gold).ThenByDescending(r => r.Silver).ThenByDescending(r => r.Bronze).ThenBy(r => r.UnitName).ToList();
            for (int i = 0; i < table.Count; i++)
                table[i].Rank = i > 0 && (table[i].Gold, table[i].Silver, table[i].Bronze) == (table[i - 1].Gold, table[i - 1].Silver, table[i - 1].Bronze) ? table[i - 1].Rank : i + 1;

            var multi = athletes.GroupBy(a => a.UserId).Select(g => (UserId: g.Key, Entries: g.ToList())).Where(a => a.Entries.Select(e => e.TournamentId).Distinct().Count() > 1).ToList();
            var multiIds = multi.Select(m => m.UserId).ToList();
            var names = await _context.Accounts.AsNoTracking().Where(a => multiIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => new { a.FullName, a.AvatarUrl });
            return Res(200, "Success", new FestivalResponse
            {
                Id = festival.Id, Name = festival.Name, Description = festival.Description, ImageUrl = festival.ImageUrl, StartDate = festival.StartDate, EndDate = festival.EndDate,
                OrganizerId = festival.OrganizerId, OrganizerName = festival.Organizer.FullName, CanManage = manage, Athletes = athletes.Select(a => a.UserId).Distinct().Count(),
                Tournaments = tours.Select(t => new FestivalTournamentItem
                {
                    Id = t.Id, Name = t.Name, SportName = sports.GetValueOrDefault(t.CategoryId), Status = t.Status.ToString(), ApprovalStatus = t.ApprovalStatus, StartDate = t.StartDate, EndDate = t.EndDate,
                    Competitors = athletes.Where(a => a.TournamentId == t.Id).Select(a => a.TeamId ?? a.UserId).Distinct().Count()
                }).ToList(),
                Medals = table,
                MultiSportAthletes = multi.Select(m => new FestivalAthleteItem
                {
                    UserId = m.UserId, FullName = names[m.UserId].FullName, AvatarUrl = names[m.UserId].AvatarUrl, UnitName = units.GetValueOrDefault(m.UserId), Tournaments = m.Entries.Select(e => e.TournamentId).Distinct().Count(),
                    Medals = medals.Count(x => x.Side.UserId == m.UserId || (x.Side.TeamId != null && m.Entries.Any(e => e.TeamId == x.Side.TeamId)))
                }).OrderByDescending(a => a.Tournaments).ThenByDescending(a => a.Medals).ThenBy(a => a.FullName).ToList()
            });
        }
    }
}
