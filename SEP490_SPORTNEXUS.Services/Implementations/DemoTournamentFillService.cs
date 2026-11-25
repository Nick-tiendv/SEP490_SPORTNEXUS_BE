using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Demo / test: lấp suất còn trống của giải đang mở đăng ký bằng tài khoản người chơi có sẵn (giải đội: đội có sẵn cùng môn, đủ số thành viên).
    /// Không tạo tài khoản / đội mới, không trừ ví, không có giao dịch lệ phí (hủy giải không hoàn tiền cho các suất này). Bỏ qua điều kiện Elo của giải
    /// </summary>
    public class DemoTournamentFillService : IDemoTournamentFillService
    {
        private const int MaxPerCall = 128;
        private readonly ApplicationDbContext _context;

        public DemoTournamentFillService(ApplicationDbContext context) => _context = context;

        public async Task<ApiResponse<object?>> FillAsync(Guid tournamentId, int? count)
        {
            var tour = await _context.Tournaments.FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);
            if (tour == null) return Res(404, "Giải đấu không tồn tại.");
            if (tour.Status != TournamentStatus.OPEN || tour.IsLocked || tour.ApprovalStatus != TournamentApprovalStatuses.Approved)
                return Res(400, "Chỉ lấp người cho giải đã duyệt, đang mở đăng ký và không bị khóa.");
            if (count is < 1) return Res(400, "count phải từ 1 trở lên.");

            bool isTeam = tour.CategoryType == TournamentCategoryType.PREMADE_TEAMS;
            var existing = await _context.TournamentParticipants.Where(p => p.TournamentId == tournamentId && !p.IsDeleted)
                .Select(p => new { p.Id, p.UserId, p.TeamId }).ToListAsync();
            int registered = isTeam ? existing.Select(p => p.TeamId ?? p.Id).Distinct().Count() : existing.Count;
            int free = tour.MaxParticipants > 0 ? tour.MaxParticipants - registered : MaxPerCall;
            if (free <= 0) return Res(400, "Giải đã đủ suất.");
            int want = Math.Min(Math.Min(count ?? free, free), MaxPerCall);

            // Không lấy Ban tổ chức, nhân sự giải và người đã đăng ký
            var excluded = existing.Where(p => p.UserId.HasValue).Select(p => p.UserId!.Value).ToHashSet();
            excluded.Add(tour.OrganizerId);
            foreach (var id in await _context.TournamentStaffs.Where(s => s.TournamentId == tournamentId && !s.IsDeleted && s.AccountId != null)
                         .Select(s => s.AccountId!.Value).ToListAsync())
                excluded.Add(id);

            int added = 0, addedUsers = 0;
            if (!isTeam)
            {
                var users = await _context.Accounts.AsNoTracking()
                    .Where(a => a.RoleId == RoleIds.Player && a.IsActive && !excluded.Contains(a.Id))
                    .OrderBy(a => a.Username).Select(a => a.Id).Take(want).ToListAsync();
                foreach (var userId in users) Add(tournamentId, userId, null);
                added = addedUsers = users.Count;
            }
            else
            {
                var registeredTeams = existing.Where(p => p.TeamId.HasValue).Select(p => p.TeamId!.Value).ToHashSet();
                int minSize = Math.Max(1, tour.MinTeamSize ?? 1);
                var teams = await _context.Teams.AsNoTracking()
                    .Where(t => t.SportCategoryId == tour.CategoryId && !t.IsDeleted && !t.IsLocked && !registeredTeams.Contains(t.Id))
                    .OrderBy(t => t.Name)
                    .Select(t => new { t.Id, Members = t.Members.Where(m => !m.IsDeleted && m.Account.IsActive).Select(m => m.AccountId).ToList() })
                    .ToListAsync();
                var used = new HashSet<Guid>(excluded);
                foreach (var team in teams)
                {
                    if (added >= want) break;
                    var members = team.Members.Distinct().ToList();
                    if (members.Count < minSize || members.Any(used.Contains)) continue;
                    if (tour.MaxTeamSize is > 0) members = members.Take(tour.MaxTeamSize.Value).ToList();
                    foreach (var m in members) { Add(tournamentId, m, team.Id); used.Add(m); }
                    added++;
                    addedUsers += members.Count;
                }
            }
            await _context.SaveChangesAsync();

            string unit = isTeam ? "đội" : "người";
            var message = added == 0
                ? $"Không còn {unit} nào phù hợp để thêm (cần tài khoản người chơi" + (isTeam ? " / đội cùng môn đủ thành viên" : "") + " chưa đăng ký giải)."
                : $"Đã thêm {added} {unit} vào giải" + (added < want ? $", còn thiếu {want - added} {unit} vì không đủ " + (isTeam ? "đội phù hợp" : "tài khoản") : "") + ".";
            return Res(added == 0 ? 400 : 200, message,
                new { added, addedUsers, requested = want, registeredBefore = registered, maxParticipants = tour.MaxParticipants });
        }

        private void Add(Guid tournamentId, Guid userId, Guid? teamId) => _context.TournamentParticipants.Add(new TournamentParticipant
        {
            Id = Guid.NewGuid(), TournamentId = tournamentId, UserId = userId, TeamId = teamId,
            PaymentStatus = PaymentStatus.PAID, QrCode = QrTokens.New(QrTokens.TournamentPrefix), IsCheckedIn = false
        });

        private static ApiResponse<object?> Res(int status, string message, object? data = null) => new() { StatusCode = status, Message = message, Data = data };
    }
}
