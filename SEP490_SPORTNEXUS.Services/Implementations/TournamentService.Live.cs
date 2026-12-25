using Microsoft.EntityFrameworkCore;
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
    /// Livescore: người ghi điểm bấm từng điểm, mỗi lần bấm là 1 MatchLiveEvent; tỉ số, ván, bên giao cầu tính lại từ các sự kiện nên hoàn tác chỉ là bỏ sự kiện cuối.
    /// Hết trận bấm chốt thì đi vào luồng nhập tỉ số sẵn có (UpdateScoreAndAdvanceAsync)
    /// </summary>
    public partial class TournamentService
    {
        /// <summary>Môn bên ghi điểm được giao cầu lượt sau; môn khác người ghi điểm tự bấm đổi giao cầu (SERVE)</summary>
        private static readonly HashSet<string> RallyServeRules = new() { "BADMINTON", "VOLLEYBALL", "PICKLEBALL" };

        /// <summary>Trạng thái trận dựng lại từ các sự kiện</summary>
        private sealed class LiveFold
        {
            public List<(int P1, int P2)> Periods = new() { (0, 0) };
            /// <summary>Hiệp đang đấu đã có sự kiện ghi điểm</summary>
            public bool CurrentTouched;
            public int? Server;
            public bool MatchOver;
            public int Current => Periods.Count;
            public (int P1, int P2) Sets => (Done.Count(p => p.P1 > p.P2), Done.Count(p => p.P2 > p.P1));
            /// <summary>Các hiệp đã kết thúc</summary>
            public IEnumerable<(int P1, int P2)> Done => MatchOver ? Periods : Periods.Take(Periods.Count - 1);
        }

        private static LiveFold Fold(SportScoringRules.Profile rules, IEnumerable<MatchLiveEvent> events)
        {
            var s = new LiveFold();
            void ClosePeriod()
            {
                // Môn ván: đủ số ván cần thắng (giải không chọn thể thức thì là quá nửa số ván tối đa) hoặc đã đủ số ván tối đa thì hết trận, không mở ván mới
                int w1 = s.Periods.Count(p => p.P1 > p.P2), w2 = s.Periods.Count(p => p.P2 > p.P1);
                if (rules.Mode == SportScoringRules.ScoringMode.Sets && (Math.Max(w1, w2) >= (rules.SetsToWin ?? rules.MaxPeriods / 2 + 1) || s.Periods.Count >= rules.MaxPeriods)) { s.MatchOver = true; return; }
                s.Periods.Add((0, 0));
                s.CurrentTouched = false;
            }
            foreach (var e in events)
                switch (e.Type)
                {
                    case MatchLiveEventTypes.Point:
                        var (a, b) = s.Periods[^1];
                        s.Periods[^1] = e.Side == 1 ? (a + e.Value, b) : (a, b + e.Value);
                        s.CurrentTouched = true;
                        if (RallyServeRules.Contains(rules.Key)) s.Server = e.Side;
                        if (AutoClosesPeriod(rules) && rules.ValidatePeriod(s.Current, s.Periods[^1].P1, s.Periods[^1].P2) == null) ClosePeriod();
                        break;
                    case MatchLiveEventTypes.Serve: s.Server = e.Side; break;
                    case MatchLiveEventTypes.PeriodEnd: ClosePeriod(); break;
                }
            return s;
        }

        /// <summary>Môn ván có mốc điểm: ván tự kết thúc khi đủ điểm; môn khác người ghi điểm bấm hết hiệp</summary>
        private static bool AutoClosesPeriod(SportScoringRules.Profile rules) => rules.Mode == SportScoringRules.ScoringMode.Sets && rules.TargetPoints.HasValue;

        /// <summary>Các hiệp đem đi chốt: hiệp đã xong, và hiệp đang dở nếu đã có điểm hoặc còn trong số hiệp chính (môn tính tổng điểm)</summary>
        private static List<(int P1, int P2)> FinalPeriods(SportScoringRules.Profile rules, LiveFold s)
        {
            if (s.MatchOver) return s.Periods;
            bool keepCurrent = s.CurrentTouched || (rules.Mode == SportScoringRules.ScoringMode.TotalScore && s.Current <= (rules.RegularPeriods ?? 1));
            return keepCurrent ? s.Periods : s.Periods.Take(s.Periods.Count - 1).ToList();
        }

        private async Task<SportScoringRules.Profile> ScoringRulesAsync(Tournament tour)
        {
            var sport = await _context.SportCategories.AsNoTracking().Where(c => c.Id == tour.CategoryId).Select(c => new { c.Name, c.ScoringRule }).FirstOrDefaultAsync();
            return SportFormatRules.ForTournament(tour.SportFormatJson, sport?.ScoringRule, sport?.Name);
        }

        private IQueryable<BracketMatch> LiveMatchQuery() => _context.BracketMatches.AsSplitQuery().Include(m => m.Tournament).Include(m => m.Scores).Include(m => m.CourtSlot).ThenInclude(s => s!.Court)
            .Include(m => m.Participant1).ThenInclude(p => p!.User).Include(m => m.Participant1).ThenInclude(p => p!.Team)
            .Include(m => m.Participant2).ThenInclude(p => p!.User).Include(m => m.Participant2).ThenInclude(p => p!.Team).Where(m => !m.IsDeleted);

        private static LiveScoreResponse ToLiveScore(BracketMatch m, SportScoringRules.Profile rules, List<MatchLiveEvent> events, IReadOnlyDictionary<Guid, string> playerNames)
        {
            var s = Fold(rules, events);
            // Trận đã chốt: hiện đúng tỉ số chính thức (Ban tổ chức có thể đã nhập khác tỉ số trực tiếp)
            bool finished = m.Status == "FINISHED";
            var periods = finished ? m.Scores.Where(x => x.SetNumber != SportScoringRules.TiebreakSetNumber).OrderBy(x => x.SetNumber).Select(x => (P1: x.ScoreP1, P2: x.ScoreP2)).ToList() : s.Periods;
            bool sets = rules.Mode == SportScoringRules.ScoringMode.Sets;
            var done = finished ? periods : s.Done.ToList();
            var final = FinalPeriods(rules, s);
            bool groupDraw = rules.AllowDrawInGroupStage && m.Stage == BracketStages.Group;
            return new LiveScoreResponse
            {
                MatchId = m.Id, TournamentId = m.TournamentId, TournamentName = m.Tournament.Name, RoundName = m.RoundName, Status = m.Status, LiveState = LiveState(m),
                CourtName = m.CourtSlot?.Court?.Name, StartTime = m.EffectiveStart, StartedAt = m.StartedAt, FinishedAt = m.FinishedAt,
                Player1 = mParticipantDisplayName(m.Participant1), Player2 = mParticipantDisplayName(m.Participant2),
                ScoringMode = SportScoringRules.ModeName(rules), PeriodLabel = rules.PeriodLabel, CurrentPeriod = periods.Count,
                Periods = periods.Select((p, i) => new MatchSetScoreResponse { SetNumber = i + 1, ScoreP1 = p.P1, ScoreP2 = p.P2 }).ToList(),
                Score1 = sets ? done.Count(p => p.P1 > p.P2) : periods.Sum(p => p.P1), Score2 = sets ? done.Count(p => p.P2 > p.P1) : periods.Sum(p => p.P2),
                Server = finished || s.MatchOver ? null : s.Server, MatchOver = finished || s.MatchOver,
                CanFinish = !finished && SportScoringRules.Evaluate(rules, final, null, null, groupDraw).Error == null,
                NeedsTiebreak = !finished && !groupDraw && rules.AllowsPenaltyShootout && SportScoringRules.Evaluate(rules, final, 1, 0).Error == null,
                WinnerSide = finished ? (m.WinnerId == null ? null : m.WinnerId == m.Participant1Id ? 1 : 2) : null,
                LastSequence = events.Count == 0 ? 0 : events.Max(e => e.Sequence),
                // Dòng thời gian: thẻ phạt mọi môn, bàn thắng / điểm có tên người ghi
                Timeline = events.Where(e => e.PlayerId != null || e.Type is MatchLiveEventTypes.YellowCard or MatchLiveEventTypes.RedCard).Select(e => new LiveTimelineItem
                { Type = e.Type, Side = e.Side, Period = e.Period, Minute = e.Minute, Value = e.Value, PlayerId = e.PlayerId, PlayerName = e.PlayerId == null ? null : playerNames.GetValueOrDefault(e.PlayerId.Value), CreatedAt = e.CreatedAt }).ToList()
            };
        }

        private async Task<LiveScoreResponse> LoadLiveScoreAsync(BracketMatch match, SportScoringRules.Profile rules)
        {
            var events = await _context.MatchLiveEvents.AsNoTracking().Where(e => e.BracketMatchId == match.Id && !e.IsDeleted).OrderBy(e => e.Sequence).ToListAsync();
            var playerIds = events.Where(e => e.PlayerId != null).Select(e => e.PlayerId!.Value).Distinct().ToList();
            var names = playerIds.Count == 0 ? new() : await _context.Accounts.AsNoTracking().Where(a => playerIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => a.FullName);
            return ToLiveScore(match, rules, events, names);
        }

        /// <summary>Tỉ số trực tiếp của 1 trận. Khách chưa đăng nhập chỉ xem được giải công khai</summary>
        public async Task<ApiResponse<object?>> GetLiveScoreAsync(Guid matchId, Guid? viewerId = null)
        {
            var match = await LiveMatchQuery().AsNoTracking().FirstOrDefaultAsync(m => m.Id == matchId);
            if (match == null || (viewerId == null && !await IsPublicTournamentAsync(match.TournamentId))) return Res(404, "Trận đấu không tồn tại.");
            return Res(200, "Success", await LoadLiveScoreAsync(match, await ScoringRulesAsync(match.Tournament)));
        }

        /// <summary>Các trận đang đá / vừa được gọi ra sân của các giải công khai, trận bắt đầu trước xếp trước</summary>
        public async Task<ApiResponse<object?>> GetLiveMatchesAsync(Guid? tournamentId = null)
        {
            var matches = await LiveMatchQuery().AsNoTracking().Where(m => m.Status != "FINISHED" && (m.StartedAt != null || m.CalledAt != null)
                    && (tournamentId == null || m.TournamentId == tournamentId) && !m.Tournament.IsDeleted && !m.Tournament.IsLocked && m.Tournament.Status == TournamentStatus.IN_PROGRESS
                    && m.Tournament.ApprovalStatus == TournamentApprovalStatuses.Approved && m.Tournament.Purpose != TournamentPurposes.Internal)
                .OrderBy(m => m.StartedAt == null).ThenBy(m => m.StartedAt ?? m.CalledAt).Take(100).ToListAsync();
            var ids = matches.Select(m => m.Id).ToList();
            var events = (await _context.MatchLiveEvents.AsNoTracking().Where(e => ids.Contains(e.BracketMatchId) && !e.IsDeleted).OrderBy(e => e.Sequence).ToListAsync()).ToLookup(e => e.BracketMatchId);
            var rules = new Dictionary<Guid, SportScoringRules.Profile>();
            var items = new List<LiveScoreResponse>();
            foreach (var m in matches)
            {
                if (!rules.TryGetValue(m.TournamentId, out var r)) rules[m.TournamentId] = r = await ScoringRulesAsync(m.Tournament);
                items.Add(ToLiveScore(m, r, events[m.Id].ToList(), new Dictionary<Guid, string>()));
            }
            return Res(200, items.Count == 0 ? "Hiện không có trận nào đang diễn ra." : "Success", items);
        }

        /// <summary>Khóa trận rồi đọc lại: 2 người ghi điểm cùng bấm thì lần lượt từng lượt</summary>
        private async Task<BracketMatch?> LockLiveMatchAsync(Guid matchId)
        {
            await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"BracketMatches\" WHERE \"Id\" = {matchId} FOR UPDATE");
            return await LiveMatchQuery().FirstOrDefaultAsync(m => m.Id == matchId);
        }

        /// <summary>
        /// Ghi 1 sự kiện trực tiếp. lastSequence (không bắt buộc) = số thứ tự cuối máy ghi điểm đang thấy: khác với máy chủ thì trả 409 kèm tỉ số mới,
        /// tránh 2 máy cùng ghi 1 điểm. Sự kiện đầu tiên cũng là lúc trận bắt đầu
        /// </summary>
        public async Task<ApiResponse<object?>> AddLiveEventAsync(Guid actorId, Guid matchId, LiveEventRequest request, bool isAdmin = false)
        {
            await using var tx = await _context.Database.BeginTransactionAsync();
            var match = await LockLiveMatchAsync(matchId);
            var error = await LiveScoreErrorAsync(match, actorId, isAdmin);
            if (error != null) return error;
            var rules = await ScoringRulesAsync(match!.Tournament);
            var events = await _context.MatchLiveEvents.Where(e => e.BracketMatchId == matchId && !e.IsDeleted).OrderBy(e => e.Sequence).ToListAsync();
            if (request.LastSequence.HasValue && request.LastSequence != (events.Count == 0 ? 0 : events[^1].Sequence))
                return Res(409, "Người khác vừa ghi điểm trận này, đã tải lại tỉ số mới nhất.", await LoadLiveScoreAsync(match, rules));

            var state = Fold(rules, events);
            var type = request.Type?.Trim().ToUpperInvariant();
            bool card = type is MatchLiveEventTypes.YellowCard or MatchLiveEventTypes.RedCard;
            if (!card && type is not (MatchLiveEventTypes.Point or MatchLiveEventTypes.Serve or MatchLiveEventTypes.PeriodEnd))
                return Res(400, "Loại sự kiện chỉ nhận: POINT, SERVE, PERIOD_END, YELLOW_CARD, RED_CARD.");
            if (type != MatchLiveEventTypes.PeriodEnd && request.Side is not (1 or 2)) return Res(400, "Vui lòng chọn bên (side = 1 hoặc 2).");
            if (state.MatchOver && !card) return Res(400, "Trận đã đủ điểm kết thúc. Hãy chốt kết quả hoặc hoàn tác lượt vừa bấm.");
            int value = type == MatchLiveEventTypes.Point ? request.Value ?? 1 : 0;
            var label = rules.PeriodLabel.ToLowerInvariant();
            if (type == MatchLiveEventTypes.Point)
            {
                bool multi = rules.Key is "BASKETBALL" or "GENERIC_TOTAL";
                if (value < 1 || value > (multi ? 3 : 1)) return Res(400, multi ? "Mỗi lần ghi từ 1 đến 3 điểm." : "Mỗi lần chỉ ghi 1 điểm.");
                if (state.Current > rules.MaxPeriods) return Res(400, $"Đã hết {rules.MaxPeriods} {label}, không ghi thêm điểm.");
                if ((request.Side == 1 ? state.Periods[^1].P1 : state.Periods[^1].P2) + value > rules.MaxPointsPerPeriod) return Res(400, $"Mỗi {label} tối đa {rules.MaxPointsPerPeriod} điểm.");
            }
            if (type == MatchLiveEventTypes.PeriodEnd)
            {
                if (AutoClosesPeriod(rules)) return Res(400, $"Môn này {label} tự kết thúc khi đủ điểm.");
                if (state.Current > rules.MaxPeriods) return Res(400, $"Trận chỉ có tối đa {rules.MaxPeriods} {label}.");
                var invalid = rules.ValidatePeriod(state.Current, state.Periods[^1].P1, state.Periods[^1].P2);
                if (invalid != null) return Res(400, invalid);
            }
            if (request.Minute is < 0 or > 300) return Res(400, "Phút thi đấu không hợp lệ.");
            if (type == MatchLiveEventTypes.RedCard && request.PlayerId == null) return Res(400, "Vui lòng chọn người nhận thẻ đỏ.");
            if (request.PlayerId.HasValue)
            {
                var side = request.Side == 1 ? match.Participant1Id!.Value : match.Participant2Id!.Value;
                if (!(await PlayerSchedule.SidePlayersAsync(_context, new[] { side })).GetValueOrDefault(side, new()).Contains(request.PlayerId.Value))
                    return Res(400, "Người này không thuộc bên đã chọn.");
            }

            var now = DateTimeOffset.UtcNow;
            bool started = match.StartedAt == null;
            if (started) MarkStarted(match, now);
            int sequence = (await _context.MatchLiveEvents.Where(e => e.BracketMatchId == matchId).MaxAsync(e => (int?)e.Sequence) ?? 0) + 1;
            _context.MatchLiveEvents.Add(new MatchLiveEvent
            {
                Id = Guid.NewGuid(), BracketMatchId = matchId, Sequence = sequence, Type = type!, Side = type == MatchLiveEventTypes.PeriodEnd ? null : request.Side,
                Period = state.Current, Value = value, Minute = request.Minute, PlayerId = request.PlayerId, CreatedById = actorId, CreatedAt = now
            });
            await _context.SaveChangesAsync();
            await tx.CommitAsync();
            if (started) PublishStarted(match);
            return await PublishLiveScoreAsync(match, rules, "Đã ghi.");
        }

        /// <summary>Bỏ sự kiện vừa ghi gần nhất</summary>
        public async Task<ApiResponse<object?>> UndoLiveEventAsync(Guid actorId, Guid matchId, bool isAdmin = false)
        {
            await using var tx = await _context.Database.BeginTransactionAsync();
            var match = await LockLiveMatchAsync(matchId);
            var error = await LiveScoreErrorAsync(match, actorId, isAdmin);
            if (error != null) return error;
            var last = await _context.MatchLiveEvents.Where(e => e.BracketMatchId == matchId && !e.IsDeleted).OrderByDescending(e => e.Sequence).FirstOrDefaultAsync();
            if (last == null) return Res(400, "Chưa có lượt nào để hoàn tác.");
            last.IsDeleted = true;
            await _context.SaveChangesAsync();
            await tx.CommitAsync();
            return await PublishLiveScoreAsync(match!, await ScoringRulesAsync(match!.Tournament), "Đã hoàn tác.");
        }

        /// <summary>
        /// Trừ Fair Play người nhận thẻ đỏ của trận (chưa SaveChanges), trả về người bị trừ và số điểm.
        /// Gọi 1 lần lúc trận có kết quả lần đầu, không trừ ngay lúc bấm thẻ vì trong trận còn hoàn tác được
        /// </summary>
        private async Task<List<(Guid UserId, decimal Points)>> PenalizeRedCardsAsync(BracketMatch match)
        {
            var players = await _context.MatchLiveEvents.Where(e => e.BracketMatchId == match.Id && e.Type == MatchLiveEventTypes.RedCard && e.PlayerId != null && !e.IsDeleted)
                .Select(e => e.PlayerId!.Value).Distinct().ToListAsync();
            var result = new List<(Guid, decimal)>();
            foreach (var player in players)
            {
                var applied = await FairPlayRules.ApplyAsync(_context, player, -TournamentRules.RedCardFairPlayPenalty, FairPlayRules.SourceRedCard, $"Thẻ đỏ trận {match.RoundName}, giải \"{match.Tournament.Name}\"", match.Id);
                if (applied != 0) result.Add((player, -applied));
            }
            return result;
        }

        private async Task<ApiResponse<object?>> PublishLiveScoreAsync(BracketMatch match, SportScoringRules.Profile rules, string message)
        {
            var score = await LoadLiveScoreAsync(match, rules);
            _live.Publish(match.TournamentId, TournamentLiveEvents.LiveScore, score);
            return Res(200, message, score);
        }

        /// <summary>Chốt trận theo tỉ số trực tiếp, đi vào luồng nhập tỉ số như cũ (kiểm tra luật môn, đẩy người thắng, Elo, khiếu nại)</summary>
        public async Task<ApiResponse<object?>> FinishLiveAsync(Guid actorId, Guid matchId, LiveFinishRequest? request = null, bool isAdmin = false)
        {
            var match = await LiveMatchQuery().AsNoTracking().FirstOrDefaultAsync(m => m.Id == matchId);
            var error = await LiveScoreErrorAsync(match, actorId, isAdmin);
            if (error != null) return error;
            var rules = await ScoringRulesAsync(match!.Tournament);
            var events = await _context.MatchLiveEvents.AsNoTracking().Where(e => e.BracketMatchId == matchId && !e.IsDeleted).OrderBy(e => e.Sequence).ToListAsync();
            if (!events.Any(e => e.Type is MatchLiveEventTypes.Point or MatchLiveEventTypes.PeriodEnd)) return Res(400, "Trận chưa ghi điểm trực tiếp. Hãy nhập tỉ số bằng tay.");
            var res = await UpdateScoreAndAdvanceAsync(actorId, matchId, new UpdateMatchScoreRequest
            {
                Sets = FinalPeriods(rules, Fold(rules, events)).Select((p, i) => new MatchSetScoreDto { SetNumber = i + 1, ScoreP1 = p.P1, ScoreP2 = p.P2 }).ToList(),
                TiebreakP1 = request?.TiebreakP1, TiebreakP2 = request?.TiebreakP2
            }, isAdmin);
            if (res.StatusCode == 200)
                _live.Publish(match.TournamentId, TournamentLiveEvents.LiveScore, await LoadLiveScoreAsync(await LiveMatchQuery().AsNoTracking().FirstAsync(m => m.Id == matchId), rules));
            return res;
        }
    }
}
