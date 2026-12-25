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
    /// <summary>Báo cáo sau giải: thẻ thành tích của từng vận động viên và báo cáo vận hành cho Ban tổ chức</summary>
    public partial class TournamentService
    {
        /// <summary>Thứ hạng của giải đã xong: 1 vô địch, 2 á quân, 3 hạng ba (loại trực tiếp: cả 2 người thua bán kết; vòng tròn: người thứ ba)</summary>
        private async Task<Dictionary<Guid, int>> PodiumAsync(Tournament tour)
        {
            var podium = new Dictionary<Guid, int>();
            if (tour.Status != TournamentStatus.FINISHED) return podium;
            if (tour.Format == FormatRoundRobin)
            {
                var rows = (await ComputeStandingsAsync(tour.Id)).Values.FirstOrDefault() ?? new();
                for (int i = 0; i < Math.Min(3, rows.Count); i++) podium[rows[i].ParticipantId] = i + 1;
                return podium;
            }
            var last = await _context.BracketMatches.AsNoTracking().Where(m => m.TournamentId == tour.Id && !m.IsDeleted && m.Stage == BracketStages.Knockout && m.MatchIndex <= 3 && m.Status == "FINISHED" && m.WinnerId != null)
                .OrderBy(m => m.MatchIndex).Select(m => new { m.MatchIndex, Winner = m.WinnerId!.Value, Loser = m.WinnerId == m.Participant1Id ? m.Participant2Id : m.Participant1Id }).ToListAsync();
            foreach (var m in last)
            {
                if (m.MatchIndex == 1) podium[m.Winner] = 1;
                if (m.Loser is Guid loser) podium.TryAdd(loser, m.MatchIndex == 1 ? 2 : 3);
            }
            return podium;
        }

        /// <summary>Thẻ thành tích của 1 vận động viên trong giải: kết quả từng trận, Elo trước / sau, trận thắng bất ngờ nhất. Dùng để chia sẻ</summary>
        public async Task<ApiResponse<object?>> GetAthleteCardAsync(Guid tournamentId, Guid userId, Guid? viewerId = null)
        {
            var tour = await _context.Tournaments.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);
            if (tour == null || (viewerId == null && !await IsPublicTournamentAsync(tournamentId))) return Res(404, "Giải đấu không tồn tại.");
            var me = await _context.TournamentParticipants.AsNoTracking().Include(p => p.User).Include(p => p.Team).FirstOrDefaultAsync(p => p.TournamentId == tournamentId && p.UserId == userId && !p.IsDeleted);
            if (me == null) return Res(404, "Người này không tham gia giải.");
            var side = me.TeamId == null ? new List<Guid> { me.Id }
                : await _context.TournamentParticipants.Where(p => p.TournamentId == tournamentId && p.TeamId == me.TeamId && !p.IsDeleted).Select(p => p.Id).ToListAsync();
            var matches = await _context.BracketMatches.AsNoTracking().Include(m => m.Scores)
                .Include(m => m.Participant1).ThenInclude(p => p!.User).Include(m => m.Participant1).ThenInclude(p => p!.Team)
                .Include(m => m.Participant2).ThenInclude(p => p!.User).Include(m => m.Participant2).ThenInclude(p => p!.Team)
                .Where(m => m.TournamentId == tournamentId && !m.IsDeleted && m.Status == "FINISHED" && m.Participant1Id != null && m.Participant2Id != null
                    && (side.Contains(m.Participant1Id.Value) || side.Contains(m.Participant2Id.Value)))
                .OrderBy(m => m.FinishedAt).ToListAsync();
            var ids = matches.Select(m => m.Id).ToList();
            var history = (await _context.SportRatingHistories.AsNoTracking().Where(h => h.BracketMatchId != null && ids.Contains(h.BracketMatchId.Value) && !h.IsReverted && !h.IsDeleted)
                .OrderBy(h => h.CreatedAt).Select(h => new { Match = h.BracketMatchId!.Value, h.SportRating.OwnerType, h.SportRating.OwnerId, h.RatingBefore, h.RatingAfter }).ToListAsync());
            var players = await PlayerSchedule.SidePlayersAsync(_context, matches.SelectMany(m => new[] { m.Participant1Id!.Value, m.Participant2Id!.Value }));
            var rules = await ScoringRulesAsync(tour);

            // Elo cá nhân; giải chỉ tính Elo đội thì lấy Elo đội
            var elo = history.Where(h => h.OwnerType == EloRules.OwnerUser && h.OwnerId == userId).ToList();
            if (elo.Count == 0) elo = history.Where(h => h.OwnerType == EloRules.OwnerTeam && h.OwnerId == me.TeamId).ToList();
            var items = matches.Select(m =>
            {
                bool first = side.Contains(m.Participant1Id!.Value);
                var opponent = first ? m.Participant2! : m.Participant1!;
                var periods = m.Scores.Where(s => s.SetNumber != SportScoringRules.TiebreakSetNumber).OrderBy(s => s.SetNumber).Select(s => first ? (Mine: s.ScoreP1, Theirs: s.ScoreP2) : (Mine: s.ScoreP2, Theirs: s.ScoreP1)).ToList();
                bool sets = rules.Mode == SportScoringRules.ScoringMode.Sets;
                // Chênh lệch Elo trước trận: trung bình các thành viên 2 bên
                double? Before(Guid participant, Guid? team) => history.Where(h => h.Match == m.Id && (h.OwnerType == EloRules.OwnerUser ? players[participant].Contains(h.OwnerId) : h.OwnerId == team))
                    .GroupBy(h => h.OwnerType).OrderByDescending(g => g.Key == EloRules.OwnerUser).Select(g => (double?)g.Average(h => h.RatingBefore)).FirstOrDefault();
                var gap = Before(opponent.Id, opponent.TeamId) - Before(first ? m.Participant1Id.Value : m.Participant2Id!.Value, me.TeamId);
                return new AthleteMatchItem
                {
                    MatchId = m.Id, RoundName = m.RoundName, OpponentName = mParticipantDisplayName(opponent), FinishedAt = m.FinishedAt, ResultType = m.ResultType,
                    Result = m.WinnerId == null ? "DRAW" : side.Contains(m.WinnerId.Value) ? "WIN" : "LOSS",
                    MyScore = sets ? periods.Count(p => p.Mine > p.Theirs) : periods.Sum(p => p.Mine), OpponentScore = sets ? periods.Count(p => p.Theirs > p.Mine) : periods.Sum(p => p.Theirs),
                    OpponentEloGap = gap == null ? null : (int)Math.Round(gap.Value), EloChange = elo.Where(h => h.Match == m.Id).Select(h => (int?)(h.RatingAfter - h.RatingBefore)).FirstOrDefault()
                };
            }).ToList();

            var podium = await PodiumAsync(tour);
            int? rank = side.Where(podium.ContainsKey).Select(id => (int?)podium[id]).FirstOrDefault();
            var lastMatch = items.LastOrDefault();
            return Res(200, "Success", new AthleteCardResponse
            {
                TournamentId = tour.Id, TournamentName = tour.Name, TournamentStatus = tour.Status.ToString(), UserId = userId, FullName = me.User?.FullName ?? "", AvatarUrl = me.User?.AvatarUrl, TeamName = me.Team?.Name, Rank = rank,
                Achievement = rank switch { 1 => "Vô địch", 2 => "Á quân", 3 => "Hạng ba", _ => tour.Status == TournamentStatus.FINISHED && lastMatch != null ? $"Dừng bước ở {lastMatch.RoundName}" : null },
                Played = items.Count, Won = items.Count(i => i.Result == "WIN"), Drawn = items.Count(i => i.Result == "DRAW"), Lost = items.Count(i => i.Result == "LOSS"),
                EloBefore = elo.FirstOrDefault()?.RatingBefore, EloAfter = elo.LastOrDefault()?.RatingAfter,
                // Elo chỉ tính sau hạn khiếu nại của trận
                EloPending = items.Any(i => i.EloChange == null && i.ResultType != MatchResultTypes.Walkover) && tour.Status != TournamentStatus.CANCELLED,
                BestUpset = items.Where(i => i.Result == "WIN" && i.OpponentEloGap > 0).OrderByDescending(i => i.OpponentEloGap).FirstOrDefault(), Matches = items
            });
        }

        /// <summary>
        /// Báo cáo vận hành: trễ giờ, hiệu suất sân, sự cố, trọng tài; kèm giải cùng môn liền trước của Ban tổ chức để so sánh.
        /// Chủ cơ sở chính / cơ sở phụ đã đồng ý chỉ nhận phần của cơ sở mình: các trận, sân và tiền thuê ở đó
        /// </summary>
        public async Task<ApiResponse<object?>> GetOperationsReportAsync(Guid actorId, Guid tournamentId, bool isAdmin = false)
        {
            var tour = await _context.Tournaments.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);
            if (tour == null) return Res(404, "Giải đấu không tồn tại.");
            if (tour.OrganizerId != actorId && !isAdmin)
            {
                var owned = await _context.Facilities.AsNoTracking().Where(f => f.OwnerId == actorId && !f.IsDeleted && (f.Id == tour.FacilityId
                    || _context.TournamentFacilities.Any(x => x.TournamentId == tour.Id && x.FacilityId == f.Id && !x.IsDeleted && x.Status == TournamentFacilityStatuses.Approved))).Select(f => f.Id).ToListAsync();
                return owned.Count == 0 ? Res(403, "Bạn không có quyền xem báo cáo của giải này.") : Res(200, "Success", await BuildReportAsync(tour, owned));
            }
            var report = await BuildReportAsync(tour);
            var previous = await _context.Tournaments.AsNoTracking().Where(t => t.OrganizerId == tour.OrganizerId && t.CategoryId == tour.CategoryId && t.Id != tour.Id && !t.IsDeleted && t.Status == TournamentStatus.FINISHED
                && t.StartDate != null && t.StartDate < tour.StartDate).OrderByDescending(t => t.StartDate).FirstOrDefaultAsync();
            if (previous != null) report.Previous = (await BuildReportAsync(previous)).Summary;

            report.Incidents = (await _context.TournamentIncidents.AsNoTracking().Where(i => i.TournamentId == tour.Id && !i.IsDeleted).Select(i => new { i.Type, i.CreatedAt, i.ResolvedAt }).ToListAsync())
                .GroupBy(i => i.Type).Select(g => new ReportIncidentItem
                {
                    Type = g.Key, Count = g.Count(), Open = g.Count(i => i.ResolvedAt == null),
                    AverageMinutesToResolve = g.Any(i => i.ResolvedAt != null) ? Math.Round(g.Where(i => i.ResolvedAt != null).Average(i => (i.ResolvedAt!.Value - i.CreatedAt).TotalMinutes), 1) : null
                }).OrderByDescending(i => i.Count).ToList();
            report.Referees = await _context.TournamentStaffs.AsNoTracking().Where(s => s.TournamentId == tour.Id && !s.IsDeleted && s.Role == TournamentStaffRoles.Referee).Select(s => new ReportRefereeItem
            {
                StaffId = s.Id, FullName = s.FullName, Matches = _context.MatchOfficials.Count(o => o.TournamentStaffId == s.Id && !o.IsDeleted && o.BracketMatch.Status == "FINISHED"),
                Ratings = _context.RefereeRatings.Count(r => r.TournamentStaffId == s.Id && !r.IsDeleted), AverageScore = _context.RefereeRatings.Where(r => r.TournamentStaffId == s.Id && !r.IsDeleted).Average(r => (double?)r.Score)
            }).OrderByDescending(r => r.Matches).ToListAsync();
            return Res(200, "Success", report);
        }

        /// <summary>facilityIds: chỉ tính các trận, ca và tiền thuê ở những cơ sở này; null = cả giải</summary>
        private async Task<OperationsReportResponse> BuildReportAsync(Tournament tour, List<Guid>? facilityIds = null)
        {
            var tourMatches = _context.BracketMatches.AsNoTracking().Where(m => m.TournamentId == tour.Id);
            var tourSlots = _context.CourtSlots.AsNoTracking().Where(s => s.TournamentId == tour.Id || _context.TournamentCourtRentals.Any(r => r.CourtSlotId == s.Id && r.TournamentId == tour.Id && !r.IsDeleted && r.Amount > r.RefundedAmount)
                || _context.BracketMatches.Any(m => m.CourtSlotId == s.Id && m.TournamentId == tour.Id && !m.IsDeleted));
            if (facilityIds != null)
            {
                tourMatches = tourMatches.Where(m => m.CourtSlot != null && facilityIds.Contains(m.CourtSlot.Court.FacilityId));
                tourSlots = tourSlots.Where(s => facilityIds.Contains(s.Court.FacilityId));
            }
            var matches = await tourMatches.Include(m => m.CourtSlot).Where(m => !m.IsDeleted).ToListAsync();
            var played = matches.Where(m => m.Status == "FINISHED" && m.ResultType != MatchResultTypes.Walkover && m.Participant1Id != null && m.Participant2Id != null).ToList();
            // Thời gian đá thật; trận không ghi giờ bắt đầu (hoặc nhập tỉ số trễ hơn 3 lần lịch) thì lấy theo lịch
            double Minutes(BracketMatch m)
            {
                double planned = m.CourtSlot == null ? 0 : (m.EffectiveEnd!.Value - m.EffectiveStart!.Value).TotalMinutes;
                double real = m.StartedAt != null && m.FinishedAt != null ? (m.FinishedAt.Value - m.StartedAt.Value).TotalMinutes : 0;
                return real > 0 && (planned == 0 || real <= planned * 3) ? real : planned;
            }
            var delays = played.Where(m => m.StartedAt != null && (m.PlannedStartTime ?? m.EffectiveStart) != null).Select(m => Math.Max(0, (m.StartedAt!.Value - (m.PlannedStartTime ?? m.EffectiveStart)!.Value).TotalMinutes)).ToList();

            // Ca giải đã dùng: đang giữ, đã thuê hoặc có trận (giải xong thì ca chưa dùng đã trả lại, không tính)
            var slots = await tourSlots.Select(s => new { s.CourtId, CourtName = s.Court.Name, s.Court.FacilityId, FacilityName = s.Court.Facility.Name, s.StartTime, s.EndTime }).ToListAsync();
            var rent = (await _context.TournamentCourtRentals.AsNoTracking().Where(r => r.TournamentId == tour.Id && !r.IsDeleted)
                .GroupBy(r => r.CourtSlot.Court.FacilityId).Select(g => new { g.Key, Amount = g.Sum(r => r.Amount - r.RefundedAmount), Received = g.Sum(r => r.OwnerEarning) }).ToListAsync())
                .Where(g => facilityIds == null || facilityIds.Contains(g.Key)).ToDictionary(g => g.Key);
            var used = played.Where(m => m.CourtSlot != null).GroupBy(m => m.CourtSlot!.CourtId).ToDictionary(g => g.Key, g => (Count: g.Count(), Minutes: g.Sum(Minutes)));
            double Percent(double u, double held) => held <= 0 ? 0 : Math.Round(Math.Min(100, u / held * 100), 1);
            var courts = slots.GroupBy(s => new { s.CourtId, s.CourtName, s.FacilityId, s.FacilityName }).Select(g =>
            {
                double held = g.Sum(s => (s.EndTime - s.StartTime).TotalMinutes); var u = used.GetValueOrDefault(g.Key.CourtId);
                return new ReportCourtItem { CourtId = g.Key.CourtId, CourtName = g.Key.CourtName, FacilityId = g.Key.FacilityId, FacilityName = g.Key.FacilityName, HeldMinutes = (int)held, UsedMinutes = (int)Math.Round(u.Minutes), Matches = u.Count, UsePercent = Percent(u.Minutes, held) };
            }).OrderBy(c => c.FacilityName).ThenBy(c => c.CourtName).ToList();

            return new OperationsReportResponse
            {
                Summary = new ReportSummary
                {
                    TournamentId = tour.Id, TournamentName = tour.Name, StartDate = tour.StartDate,
                    Competitors = await _context.TournamentParticipants.Where(p => p.TournamentId == tour.Id && !p.IsDeleted).Select(p => p.TeamId ?? p.Id).Distinct().CountAsync(),
                    TotalMatches = matches.Count(m => m.Participant1Id != null && m.Participant2Id != null), PlayedMatches = played.Count, Walkovers = matches.Count(m => m.ResultType == MatchResultTypes.Walkover && m.Participant1Id != null && m.Participant2Id != null),
                    AverageMatchMinutes = played.Count == 0 ? null : Math.Round(played.Average(Minutes), 1),
                    AverageDelayMinutes = delays.Count == 0 ? null : Math.Round(delays.Average(), 1), MaxDelayMinutes = delays.Count == 0 ? null : Math.Round(delays.Max(), 1),
                    CourtUsePercent = Percent(courts.Sum(c => c.UsedMinutes), courts.Sum(c => c.HeldMinutes)), RentPaid = rent.Values.Sum(r => r.Amount),
                    Complaints = await _context.SystemReports.CountAsync(r => r.TargetType == ReportTargetType.MATCH && tourMatches.Any(m => m.Id == r.TargetObjectId))
                },
                Courts = courts,
                Facilities = courts.GroupBy(c => new { c.FacilityId, c.FacilityName }).Select(g => new ReportFacilityItem
                {
                    FacilityId = g.Key.FacilityId, FacilityName = g.Key.FacilityName, HeldMinutes = g.Sum(c => c.HeldMinutes), UsedMinutes = g.Sum(c => c.UsedMinutes), Matches = g.Sum(c => c.Matches),
                    UsePercent = Percent(g.Sum(c => c.UsedMinutes), g.Sum(c => c.HeldMinutes)), RentPaid = rent.GetValueOrDefault(g.Key.FacilityId)?.Amount ?? 0,
                    RentReceived = facilityIds == null ? null : rent.GetValueOrDefault(g.Key.FacilityId)?.Received ?? 0
                }).ToList()
            };
        }
    }
}
