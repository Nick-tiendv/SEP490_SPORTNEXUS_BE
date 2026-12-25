using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Hạt giống và bốc thăm:
    /// - RANDOM (mặc định của giải ao làng): xếp theo mã SHA-256 của "chuỗi bí mật:mã đấu thủ". Trước khi bốc chỉ công bố mã SHA-256 của chuỗi bí mật,
    ///   bốc xong công bố chuỗi: ai cũng tính lại được thứ tự, Ban tổ chức không chọn được kết quả.
    /// - ELO (mặc định của giải bán chuyên / chuyên nghiệp): Elo cao xếp trước. - MANUAL: Ban tổ chức xếp hạt giống, còn lại theo quy tắc của cấp giải.
    /// Sau đó đổi chỗ các vị trí không phải hạt giống để người cùng câu lạc bộ / cùng đơn vị không gặp nhau ở vòng 1 (hoặc cùng bảng), nếu tránh được
    /// </summary>
    public partial class TournamentService
    {
        private const string SeedingRandom = "RANDOM", SeedingElo = "ELO", SeedingManual = "MANUAL";

        private static string CompetitorKey(TournamentParticipant p) => (p.TeamId ?? p.Id).ToString("D");
        private static string Sha256Hex(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
        private static string NewDrawSecret() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();

        /// <summary>Thứ tự bốc thăm của các đấu thủ (đã đổi chỗ tránh gặp sớm) và biên bản bốc thăm để công bố</summary>
        private async Task<(List<Guid> Order, TournamentDrawResult Result)> DrawAsync(Tournament tour, List<TournamentParticipant> competitors, string seeding, string format)
        {
            tour.DrawSecret ??= NewDrawSecret();
            var hash = competitors.ToDictionary(c => c.Id, c => Sha256Hex($"{tour.DrawSecret}:{CompetitorKey(c)}"));
            var elo = new Dictionary<Guid, int>();
            if (seeding == SeedingElo || (seeding == SeedingManual && tour.Tier != TournamentTiers.Amateur))
                foreach (var c in competitors) elo[c.Id] = await CompetitorEloAsync(tour, c);

            int n = competitors.Count;
            bool groups = format != FormatKnockout;
            int groupCount = format == FormatRoundRobin ? 1 : Helpers.TournamentCapacity.GroupCount(n), size = 1;
            while (size < n) size *= 2;
            var order = competitors.OrderBy(c => seeding == SeedingManual ? c.Seed ?? int.MaxValue : 0)
                .ThenByDescending(c => elo.GetValueOrDefault(c.Id)).ThenBy(c => hash[c.Id], StringComparer.Ordinal).ToList();
            // Số hạt giống giữ nguyên vị trí khi đổi chỗ: loại trực tiếp 1/4 số nhánh (ít nhất 2), vòng bảng mỗi bảng 1 hạt giống
            int seeded = seeding switch { SeedingManual => competitors.Count(c => c.Seed.HasValue), SeedingElo => Math.Min(n, groups ? groupCount : Math.Max(2, size / 4)), _ => 0 };

            var ids = competitors.Select(c => c.Id).ToList();
            var names = await _context.TournamentParticipants.AsNoTracking().Where(p => ids.Contains(p.Id)).Select(p => new { p.Id, Name = p.Team != null ? p.Team.Name : p.User!.FullName }).ToDictionaryAsync(x => x.Id, x => x.Name);
            var result = new TournamentDrawResult
            {
                Seeding = seeding, Format = format, SeededCount = seeded, DrawnAt = DateTimeOffset.UtcNow,
                Order = order.Select((c, i) => new TournamentDrawEntry { Position = i + 1, ParticipantId = c.Id, CompetitorKey = CompetitorKey(c), Name = names[c.Id], Elo = elo.TryGetValue(c.Id, out var e) ? e : null, Seed = i < seeded ? i + 1 : null, Hash = hash[c.Id] }).ToList()
            };

            var final = order.Select(c => c.Id).ToList();
            var clubs = await CompetitorClubsAsync(tour, competitors);
            int GroupOf(int i) => i / groupCount % 2 == 0 ? i % groupCount : groupCount - 1 - i % groupCount;
            bool Meet(int i, int j) => i != j && (groups ? GroupOf(i) == GroupOf(j) : i + j + 2 == size + 1);
            bool Clash(int i, int j) => Meet(i, j) && clubs[final[i]].Overlaps(clubs[final[j]]);
            int Cost(int i) => Enumerable.Range(0, n).Count(j => Clash(i, j));
            // Vòng tròn: ai cũng gặp nhau nên không cần tránh
            for (bool improved = format != FormatRoundRobin; improved;)
            {
                improved = false;
                for (int i = seeded; i < n; i++)
                {
                    if (Cost(i) == 0) continue;
                    // Đổi với vị trí gần nhất (vòng bảng: cùng nhóm hạt giống) mà số cặp gặp sớm giảm đi
                    foreach (var j in Enumerable.Range(seeded, n - seeded).Where(j => j != i && (!groups || j / groupCount == i / groupCount)).OrderBy(j => Math.Abs(j - i)).ToList())
                    {
                        int before = Cost(i) + Cost(j);
                        (final[i], final[j]) = (final[j], final[i]);
                        if (Cost(i) + Cost(j) < before)
                        {
                            result.Swaps.Add(new TournamentDrawSwap { PositionA = i + 1, NameA = names[final[j]], PositionB = j + 1, NameB = names[final[i]] });
                            improved = true;
                            break;
                        }
                        (final[i], final[j]) = (final[j], final[i]);
                    }
                }
            }
            if (format != FormatRoundRobin)
                for (int i = 0; i < n; i++)
                    for (int j = i + 1; j < n; j++)
                        if (Clash(i, j)) result.Unavoidable.Add($"{names[final[i]]} - {names[final[j]]}");
            result.FinalOrder = final.Select(id => names[id]).ToList();
            return (final, result);
        }

        private async Task<int> CompetitorEloAsync(Tournament tour, TournamentParticipant c)
        {
            var values = await CompetitorRatingsAsync(tour, c.UserId ?? Guid.Empty, c.TeamId);
            return values.Count == 0 ? 0 : (int)Math.Round(values.Average(v => v.Rating));
        }

        /// <summary>Câu lạc bộ / đơn vị của từng đấu thủ: đội cùng môn mà họ là thành viên (trừ giải đấu đội), và đơn vị trong ngày hội đa môn</summary>
        private async Task<Dictionary<Guid, HashSet<string>>> CompetitorClubsAsync(Tournament tour, List<TournamentParticipant> competitors)
        {
            var players = await Helpers.PlayerSchedule.SidePlayersAsync(_context, competitors.Select(c => c.Id));
            var users = players.Values.SelectMany(x => x).Distinct().ToList();
            var clubs = tour.CategoryType == TournamentCategoryType.PREMADE_TEAMS ? new() : await _context.TeamMembers.AsNoTracking()
                .Where(m => !m.IsDeleted && users.Contains(m.AccountId) && !m.Team.IsDeleted && !m.Team.IsAutoGenerated && m.Team.SportCategoryId == tour.CategoryId)
                .Select(m => new KeyValuePair<Guid, string>(m.AccountId, "team:" + m.TeamId)).ToListAsync();
            if (tour.FestivalId.HasValue)
                clubs.AddRange((await _context.FestivalUnitMembers.AsNoTracking().Where(m => m.FestivalId == tour.FestivalId && !m.IsDeleted && users.Contains(m.AccountId))
                    .Select(m => new { m.AccountId, m.UnitName }).ToListAsync()).Select(m => new KeyValuePair<Guid, string>(m.AccountId, "unit:" + m.UnitName)));
            var byUser = clubs.ToLookup(x => x.Key, x => x.Value);
            return competitors.ToDictionary(c => c.Id, c => players[c.Id].SelectMany(u => byUser[u]).ToHashSet());
        }

        /// <summary>Cách xếp hạt giống: null = đã xếp tay thì MANUAL, chưa thì theo cấp giải; "" = giá trị không hợp lệ</summary>
        private static string ResolveSeeding(Tournament tour, IEnumerable<TournamentParticipant> competitors, string? seeding)
        {
            if (string.IsNullOrWhiteSpace(seeding))
                return competitors.Any(c => c.Seed.HasValue) ? SeedingManual : tour.Tier == TournamentTiers.Amateur ? SeedingRandom : SeedingElo;
            var s = seeding.Trim().ToUpperInvariant();
            return s is SeedingRandom or SeedingElo or SeedingManual ? s : "";
        }

        /// <summary>Danh sách đấu thủ để Ban tổ chức kéo thả hạt giống: đã xếp tay trước, còn lại Elo cao trước</summary>
        public async Task<ApiResponse<object?>> GetSeedsAsync(Guid actorId, Guid tournamentId, bool isAdmin = false)
        {
            var tour = await FindTournamentAsync(tournamentId);
            if (tour == null) return Res(404, "Giải đấu không tồn tại.");
            if (tour.OrganizerId != actorId && !isAdmin) return Res(403, "Bạn không có quyền quản lý giải đấu này.");
            var participants = await _context.TournamentParticipants.AsNoTracking().Include(p => p.User).Include(p => p.Team)
                .Where(p => p.TournamentId == tournamentId && !p.IsDeleted).ToListAsync();
            var competitors = participants.GroupBy(p => p.TeamId ?? p.Id).Select(g => g.First()).ToList();
            var clubs = await CompetitorClubsAsync(tour, competitors);
            var clubIds = clubs.Values.SelectMany(x => x).Where(x => x.StartsWith("team:")).Select(x => Guid.Parse(x[5..])).Distinct().ToList();
            var clubNames = await _context.Teams.Where(t => clubIds.Contains(t.Id)).ToDictionaryAsync(t => "team:" + t.Id, t => t.Name);
            var items = new List<TournamentSeedItem>();
            foreach (var c in competitors)
                items.Add(new TournamentSeedItem
                {
                    ParticipantId = c.Id, Name = mParticipantDisplayName(c) ?? "", AvatarUrl = c.Team?.LogoUrl ?? c.User?.AvatarUrl, Elo = await CompetitorEloAsync(tour, c), Seed = c.Seed,
                    Clubs = clubs[c.Id].Select(k => clubNames.GetValueOrDefault(k) ?? k[5..]).OrderBy(x => x).ToList()
                });
            return Res(200, "Success", new
            {
                canEdit = tour.Status == TournamentStatus.OPEN, defaultSeeding = ResolveSeeding(tour, competitors, null), maxSeeds = competitors.Count / 2,
                competitors = items.OrderBy(i => i.Seed ?? int.MaxValue).ThenByDescending(i => i.Elo).ThenBy(i => i.Name).ToList()
            });
        }

        /// <summary>Ban tổ chức xếp hạt giống bằng tay, theo thứ tự participantIds (1 = hạt giống số 1); danh sách rỗng = bỏ xếp tay</summary>
        public async Task<ApiResponse<object?>> SetSeedsAsync(Guid actorId, Guid tournamentId, List<Guid>? participantIds, bool isAdmin = false)
        {
            var tour = await _context.Tournaments.FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);
            var error = ManageError(tour, actorId, isAdmin);
            if (error != null) return error;
            if (tour!.Status != TournamentStatus.OPEN) return Res(400, "Giải đã sinh sơ đồ thi đấu, không đổi hạt giống được nữa.");
            var participants = await _context.TournamentParticipants.Where(p => p.TournamentId == tournamentId && !p.IsDeleted).ToListAsync();
            var ids = participantIds ?? new();
            var keys = ids.Select(id => participants.FirstOrDefault(p => p.Id == id)).Select(p => p == null ? (Guid?)null : p.TeamId ?? p.Id).ToList();
            if (keys.Any(k => k == null)) return Res(400, "Có người không nằm trong danh sách tham gia giải.");
            if (keys.Distinct().Count() != keys.Count) return Res(400, "Mỗi đấu thủ / đội chỉ được xếp 1 hạt giống.");
            int max = participants.Select(p => p.TeamId ?? p.Id).Distinct().Count() / 2;
            if (keys.Count > max) return Res(400, $"Chỉ xếp tối đa {max} hạt giống (một nửa số đấu thủ / đội).");
            // Đội: mọi dòng thành viên cùng số hạt giống
            foreach (var p in participants) p.Seed = keys.IndexOf(p.TeamId ?? p.Id) is var i and >= 0 ? i + 1 : null;
            await _context.SaveChangesAsync();
            return Res(200, keys.Count == 0 ? "Đã bỏ hạt giống xếp tay." : $"Đã xếp {keys.Count} hạt giống.");
        }

        /// <summary>Công khai bốc thăm: trước khi bốc chỉ có mã SHA-256 của chuỗi bí mật; bốc xong có chuỗi bí mật, thứ tự và các lượt đổi chỗ</summary>
        public async Task<ApiResponse<object?>> GetDrawAsync(Guid tournamentId, Guid? viewerId = null)
        {
            var tour = await _context.Tournaments.FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);
            if (tour == null || (viewerId == null && !await IsPublicTournamentAsync(tournamentId))) return Res(404, "Giải đấu không tồn tại.");
            if (tour.DrawSecret == null && tour.Status == TournamentStatus.OPEN)
            {
                // Giải tạo trước khi có tính năng này: tạo chuỗi bí mật 1 lần (2 người xem cùng lúc vẫn chỉ có 1 chuỗi)
                var secret = NewDrawSecret();
                await _context.Tournaments.Where(t => t.Id == tournamentId && t.DrawSecret == null).ExecuteUpdateAsync(s => s.SetProperty(t => t.DrawSecret, secret));
                await _context.Entry(tour).ReloadAsync();
            }
            var result = tour.DrawResultJson == null ? null : JsonSerializer.Deserialize<TournamentDrawResult>(tour.DrawResultJson);
            return Res(200, result != null ? "Success" : tour.Status == TournamentStatus.OPEN ? "Giải chưa bốc thăm." : "Giải không có biên bản bốc thăm.", new
            {
                tournamentId, drawn = result != null,
                commitment = tour.DrawSecret == null ? null : Sha256Hex(tour.DrawSecret),
                secret = result == null ? null : tour.DrawSecret,
                verify = "commitment = SHA256(secret). Thứ tự RANDOM: sắp xếp tăng dần theo SHA256(secret + \":\" + competitorKey); ELO / MANUAL dùng mã này khi bằng điểm. Sau đó đổi chỗ theo swaps để ra finalOrder.",
                result
            });
        }
    }
}
