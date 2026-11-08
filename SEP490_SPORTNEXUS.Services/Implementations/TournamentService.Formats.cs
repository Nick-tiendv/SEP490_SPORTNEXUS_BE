using Microsoft.EntityFrameworkCore;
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
    /// Thể thức giải: loại trực tiếp (khung lũy thừa 2, hạt giống cao được miễn đấu vòng 1), vòng tròn 1 bảng,
    /// vòng bảng → loại trực tiếp. Bốc thăm: ao làng ngẫu nhiên, bán chuyên / chuyên nghiệp xếp hạt giống theo Elo.
    /// Trận vòng bảng: Stage = GROUP, MatchIndex từ 1000 (không trùng chỉ số cây nhị phân của vòng loại trực tiếp)
    /// </summary>
    public partial class TournamentService
    {
        public const string FormatKnockout = "Knockout";
        public const string FormatRoundRobin = "RoundRobin";
        public const string FormatGroupKnockout = "GroupKnockout";
        private const int GroupMatchIndexBase = 1000;
        private const int MaxRoundRobinCompetitors = 8;
        private const int MinGroupKnockoutCompetitors = 6;

        /// <summary>Gợi ý thể thức theo số đấu thủ: tới 8 → loại trực tiếp; từ 9 → vòng bảng rồi loại trực tiếp</summary>
        public static string SuggestFormat(int competitors) => competitors <= 8 ? FormatKnockout : FormatGroupKnockout;

        /// <summary>KNOCKOUT | ROUND_ROBIN | GROUP_KNOCKOUT (không phân biệt hoa thường); null = chưa chọn, "" = không hợp lệ</summary>
        private static string? NormalizeFormat(string? format) => format?.Trim().Replace("_", "").ToUpperInvariant() switch
        {
            null or "" => null,
            "KNOCKOUT" => FormatKnockout,
            "ROUNDROBIN" => FormatRoundRobin,
            "GROUPKNOCKOUT" => FormatGroupKnockout,
            _ => ""
        };

        /// <summary>Kiểm tra số đấu thủ có hợp với thể thức không; trả về thông báo lỗi hoặc null</summary>
        private static string? ValidateFormat(string format, int competitors) => format switch
        {
            FormatRoundRobin when competitors < 3 || competitors > MaxRoundRobinCompetitors =>
                $"Thể thức vòng tròn cần từ 3 đến {MaxRoundRobinCompetitors} đấu thủ / đội.",
            FormatGroupKnockout when competitors < MinGroupKnockoutCompetitors =>
                $"Thể thức vòng bảng → loại trực tiếp cần ít nhất {MinGroupKnockoutCompetitors} đấu thủ / đội.",
            _ => null
        };

        /// <summary>Thứ tự bốc thăm: ao làng ngẫu nhiên; bán chuyên / chuyên nghiệp theo Elo giảm dần (hạt giống 1 = Elo cao nhất)</summary>
        private async Task<List<TournamentParticipant>> OrderCompetitorsAsync(Tournament tour, List<TournamentParticipant> competitors)
        {
            if (tour.Tier == TournamentTiers.Amateur) return competitors.OrderBy(_ => Random.Shared.Next()).ToList();
            var scored = new List<(TournamentParticipant P, double Rating)>();
            foreach (var c in competitors)
            {
                var values = await CompetitorRatingsAsync(tour, c.UserId ?? Guid.Empty, c.TeamId);
                scored.Add((c, values.Count == 0 ? 0 : values.Average(v => v.Rating)));
            }
            return scored.OrderByDescending(x => x.Rating).ThenBy(_ => Random.Shared.Next()).Select(x => x.P).ToList();
        }

        /// <summary>Thứ tự vị trí hạt giống trên nhánh kích thước size (1 gặp size, 2 gặp size-1..., 1 và 2 ở hai nửa nhánh)</summary>
        private static List<int> SeedOrder(int size)
        {
            var order = new List<int> { 1 };
            while (order.Count < size)
            {
                int m = order.Count * 2;
                order = order.SelectMany(s => new[] { s, m + 1 - s }).ToList();
            }
            return order;
        }

        private static string KnockoutRoundName(int matchIndex)
        {
            int depth = (int)Math.Floor(Math.Log2(matchIndex));
            int players = 1 << (depth + 1);
            return players switch { 2 => "Chung kết", 4 => "Bán kết", 8 => "Tứ kết", _ => $"Vòng 1/{players / 2}" };
        }

        /// <summary>
        /// Sinh nhánh loại trực tiếp từ danh sách đã xếp hạt giống: khung = lũy thừa 2 nhỏ nhất ≥ số đấu thủ,
        /// vị trí trống (bye) đặt cạnh hạt giống cao → đấu thủ đó vào thẳng vòng sau
        /// </summary>
        private static List<BracketMatch> BuildKnockout(Guid tournamentId, List<Guid> seeded)
        {
            int n = seeded.Count;
            int size = 1;
            while (size < n) size *= 2;
            var order = SeedOrder(size);
            var matches = new Dictionary<int, BracketMatch>();
            for (int i = 1; i < size; i++)
                matches[i] = new BracketMatch
                {
                    Id = Guid.NewGuid(), TournamentId = tournamentId, MatchIndex = i, Stage = BracketStages.Knockout,
                    RoundName = KnockoutRoundName(i), Status = "PENDING"
                };

            for (int j = 0; j < size / 2; j++)
            {
                var m = matches[size / 2 + j];
                int s1 = order[2 * j], s2 = order[2 * j + 1];
                m.Participant1Id = s1 <= n ? seeded[s1 - 1] : null;
                m.Participant2Id = s2 <= n ? seeded[s2 - 1] : null;
                if (m.Participant1Id.HasValue && m.Participant2Id.HasValue)
                {
                    m.Status = "SCHEDULED";
                    continue;
                }
                // Miễn đấu: đấu thủ còn lại thắng luôn, vào thẳng vòng sau
                var winner = m.Participant1Id ?? m.Participant2Id;
                if (winner == null) continue;
                m.WinnerId = winner;
                m.Status = "FINISHED";
                m.RoundName += " (miễn đấu)";
                if (m.MatchIndex > 1)
                {
                    var parent = matches[m.MatchIndex / 2];
                    if (m.MatchIndex % 2 == 0) parent.Participant1Id = winner; else parent.Participant2Id = winner;
                    if (parent.Participant1Id.HasValue && parent.Participant2Id.HasValue) parent.Status = "SCHEDULED";
                }
            }
            return matches.Values.ToList();
        }

        /// <summary>
        /// Chia bảng theo nhóm hạt giống (rắn: A B C ... C B A) rồi xếp lịch vòng tròn trong từng bảng (circle method)
        /// </summary>
        private static List<BracketMatch> BuildGroups(Guid tournamentId, List<Guid> seeded, int groupCount)
        {
            var groups = Enumerable.Range(0, groupCount).Select(_ => new List<Guid>()).ToList();
            for (int k = 0; k < seeded.Count; k++)
            {
                int pot = k / groupCount, pos = k % groupCount;
                groups[pot % 2 == 0 ? pos : groupCount - 1 - pos].Add(seeded[k]);
            }

            var matches = new List<BracketMatch>();
            int seq = 0;
            for (int g = 0; g < groupCount; g++)
            {
                string name = ((char)('A' + g)).ToString();
                var ring = groups[g].Select(id => (Guid?)id).ToList();
                if (ring.Count % 2 == 1) ring.Add(null);
                int count = ring.Count;
                for (int round = 0; round < count - 1; round++)
                {
                    for (int i = 0; i < count / 2; i++)
                    {
                        var a = ring[i]; var b = ring[count - 1 - i];
                        if (a == null || b == null) continue;
                        matches.Add(new BracketMatch
                        {
                            Id = Guid.NewGuid(), TournamentId = tournamentId, MatchIndex = GroupMatchIndexBase + seq++,
                            Stage = BracketStages.Group, GroupName = name,
                            RoundName = groupCount == 1 ? $"Vòng tròn - Lượt {round + 1}" : $"Bảng {name} - Lượt {round + 1}",
                            Participant1Id = a, Participant2Id = b, Status = "SCHEDULED"
                        });
                    }
                    // Giữ vị trí đầu, xoay các vị trí còn lại
                    var last = ring[count - 1];
                    ring.RemoveAt(count - 1);
                    ring.Insert(1, last);
                }
            }
            return matches;
        }

        internal record StandingRow(Guid ParticipantId, string Name, int Played, int Won, int Drawn, int Lost, int Points, int Diff, int Scored);

        /// <summary>
        /// Bảng xếp hạng vòng bảng: điểm (thắng 3 với bóng đá, 2 với bóng rổ, 1 với môn khác; hòa 1 - chỉ bóng đá) → đối đầu (nếu 2 bên bằng điểm)
        /// → hiệu số ván / bàn → số điểm / bàn ghi được → tên
        /// </summary>
        private async Task<Dictionary<string, List<StandingRow>>> ComputeStandingsAsync(Guid tournamentId)
        {
            var tour = await _context.Tournaments.AsNoTracking().FirstAsync(t => t.Id == tournamentId);
            var sport = await _context.SportCategories.AsNoTracking().Where(c => c.Id == tour.CategoryId).Select(c => new { c.Name, c.ScoringRule }).FirstOrDefaultAsync();
            var rules = SportScoringRules.Resolve(sport?.ScoringRule, sport?.Name);
            var rule = SportScoringRules.EffectiveRule(sport?.ScoringRule, sport?.Name);
            int winPoints = rule == "FOOTBALL" ? 3 : rule == "BASKETBALL" ? 2 : 1;

            var matches = await _context.BracketMatches.AsNoTracking()
                .Include(m => m.Scores)
                .Include(m => m.Participant1!).ThenInclude(p => p.User)
                .Include(m => m.Participant1!).ThenInclude(p => p.Team)
                .Include(m => m.Participant2!).ThenInclude(p => p.User)
                .Include(m => m.Participant2!).ThenInclude(p => p.Team)
                .Where(m => m.TournamentId == tournamentId && m.Stage == BracketStages.Group && !m.IsDeleted)
                .ToListAsync();
            // Kết quả mới nhất trong context (trận vừa nhập tỉ số, chưa lưu)
            foreach (var m in matches)
            {
                var tracked = _context.BracketMatches.Local.FirstOrDefault(x => x.Id == m.Id);
                if (tracked != null) { m.Status = tracked.Status; m.WinnerId = tracked.WinnerId; }
                var localScores = _context.MatchScoreDetails.Local.Where(s => s.BracketMatchId == m.Id && _context.Entry(s).State != EntityState.Deleted).ToList();
                if (localScores.Count > 0) m.Scores = localScores;
            }

            var result = new Dictionary<string, List<StandingRow>>();
            foreach (var group in matches.GroupBy(m => m.GroupName ?? "A").OrderBy(g => g.Key))
            {
                var stats = new Dictionary<Guid, (string Name, int P, int W, int D, int L, int Diff, int Scored)>();
                void Ensure(Guid id, TournamentParticipant? p)
                {
                    if (!stats.ContainsKey(id)) stats[id] = (p?.Team?.Name ?? p?.User?.FullName ?? "", 0, 0, 0, 0, 0, 0);
                }
                foreach (var m in group)
                {
                    Ensure(m.Participant1Id!.Value, m.Participant1); Ensure(m.Participant2Id!.Value, m.Participant2);
                    if (m.Status != "FINISHED") continue;
                    var periods = m.Scores.Where(s => s.SetNumber != SportScoringRules.TiebreakSetNumber).ToList();
                    int a, b, ptsA = periods.Sum(s => s.ScoreP1), ptsB = periods.Sum(s => s.ScoreP2);
                    if (rules.Mode == SportScoringRules.ScoringMode.Sets) { a = periods.Count(s => s.ScoreP1 > s.ScoreP2); b = periods.Count(s => s.ScoreP2 > s.ScoreP1); }
                    else { a = ptsA; b = ptsB; }
                    foreach (var (id, mine, theirs, scored) in new[] { (m.Participant1Id.Value, a, b, ptsA), (m.Participant2Id.Value, b, a, ptsB) })
                    {
                        var s = stats[id];
                        bool won = m.WinnerId == id, drawn = m.WinnerId == null;
                        stats[id] = (s.Name, s.P + 1, s.W + (won ? 1 : 0), s.D + (drawn ? 1 : 0), s.L + (won || drawn ? 0 : 1), s.Diff + mine - theirs, s.Scored + scored);
                    }
                }

                var rows = stats.Select(kv => new StandingRow(kv.Key, kv.Value.Name, kv.Value.P, kv.Value.W, kv.Value.D, kv.Value.L, kv.Value.W * winPoints + kv.Value.D, kv.Value.Diff, kv.Value.Scored)).ToList();
                var ordered = new List<StandingRow>();
                foreach (var bucket in rows.GroupBy(r => r.Points).OrderByDescending(g => g.Key))
                {
                    var list = bucket.ToList();
                    if (list.Count == 2)
                    {
                        var h2h = group.FirstOrDefault(m => m.Status == "FINISHED"
                            && ((m.Participant1Id == list[0].ParticipantId && m.Participant2Id == list[1].ParticipantId)
                                || (m.Participant1Id == list[1].ParticipantId && m.Participant2Id == list[0].ParticipantId)));
                        if (h2h?.WinnerId != null)
                        {
                            ordered.AddRange(list.OrderByDescending(r => r.ParticipantId == h2h.WinnerId));
                            continue;
                        }
                    }
                    ordered.AddRange(list.OrderByDescending(r => r.Diff).ThenByDescending(r => r.Scored).ThenBy(r => r.Name));
                }
                result[group.Key] = ordered;
            }
            return result;
        }

        /// <summary>
        /// Trận vòng bảng vừa có kết quả: hết vòng bảng thì vòng tròn kết thúc giải (vô địch = nhất bảng),
        /// vòng bảng → loại trực tiếp thì lấy đội vào vòng trong và sinh nhánh loại trực tiếp; người bị loại được check-out
        /// </summary>
        private async Task<(bool Finished, string? Champion)> OnGroupMatchFinishedAsync(BracketMatch match)
        {
            var groupMatches = await _context.BracketMatches.Where(m => m.TournamentId == match.TournamentId && m.Stage == BracketStages.Group && !m.IsDeleted).ToListAsync();
            if (groupMatches.Any(m => m.Status != "FINISHED")) return (false, null);

            var tour = await _context.Tournaments.FirstAsync(t => t.Id == match.TournamentId);
            var standings = await ComputeStandingsAsync(match.TournamentId);
            if (tour.Format == FormatRoundRobin)
            {
                tour.Status = TournamentStatus.FINISHED;
                return (true, standings.Values.First().FirstOrDefault()?.Name);
            }

            // Số đấu thủ vào vòng trong = lũy thừa 2 lớn nhất ≤ 2 × số bảng; ưu tiên nhất bảng, rồi nhì bảng tốt nhất...
            int qualifiers = 2;
            while (qualifiers * 2 <= standings.Count * 2) qualifiers *= 2;
            var ranked = new List<StandingRow>();
            for (int pos = 0; ranked.Count < qualifiers && standings.Values.Any(g => g.Count > pos); pos++)
                ranked.AddRange(standings.Values.Where(g => g.Count > pos).Select(g => g[pos])
                    .OrderByDescending(r => r.Points).ThenByDescending(r => r.Diff).ThenByDescending(r => r.Scored)
                    .Take(qualifiers - ranked.Count));

            _context.BracketMatches.AddRange(BuildKnockout(match.TournamentId, ranked.Select(r => r.ParticipantId).ToList()));
            var qualified = ranked.Select(r => r.ParticipantId).ToHashSet();
            var now = DateTimeOffset.UtcNow;
            foreach (var eliminated in standings.Values.SelectMany(g => g).Where(r => !qualified.Contains(r.ParticipantId)))
                await CheckInService.CheckOutTournamentAsync(_context, match.TournamentId, eliminated.ParticipantId, null, now);
            return (false, null);
        }

        public async Task<ApiResponse<object?>> GetStandingsAsync(Guid tournamentId)
        {
            if (!await _context.Tournaments.AnyAsync(t => t.Id == tournamentId && !t.IsDeleted))
                return new ApiResponse<object?> { StatusCode = 404, Message = "Giải đấu không tồn tại." };
            var standings = await ComputeStandingsAsync(tournamentId);
            var data = standings.Select(g => new
            {
                group = g.Key,
                rows = g.Value.Select((r, i) => new { rank = i + 1, r.ParticipantId, r.Name, r.Played, r.Won, r.Drawn, r.Lost, r.Points, r.Diff, r.Scored })
            }).ToList();
            return new ApiResponse<object?> { StatusCode = 200, Message = data.Count == 0 ? "Giải không có vòng bảng" : "Success", Data = data };
        }
    }
}
