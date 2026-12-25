using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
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
    /// Trung tâm sự cố: hệ thống tự phát hiện (chưa điểm danh, mất sân, trận kéo dài, tranh chấp tỉ số, khiếu nại), báo Ban tổ chức 1 lần,
    /// hết điều kiện thì tự đóng. Kèm 2 thao tác xử lý nhanh: ngưng 1 sân và chuyển hết trận sang sân khác, lùi các trận sau trên 1 sân
    /// </summary>
    public partial class TournamentService
    {
        private sealed record IncidentFact(string Type, Guid? MatchId, Guid? CourtId, string Message);

        private async Task<List<IncidentFact>> DetectIncidentsAsync(Tournament tour, DateTimeOffset now)
        {
            var facts = new List<IncidentFact>();
            var open = await _context.BracketMatches.AsNoTracking().Include(m => m.CourtSlot).ThenInclude(s => s!.Court)
                .Include(m => m.Participant1).ThenInclude(p => p!.User).Include(m => m.Participant1).ThenInclude(p => p!.Team)
                .Include(m => m.Participant2).ThenInclude(p => p!.User).Include(m => m.Participant2).ThenInclude(p => p!.Team)
                .Where(m => m.TournamentId == tour.Id && !m.IsDeleted && m.Status != "FINISHED").ToListAsync();

            // Trận đã tới giờ thật: giải tự điều phối thì phải được gọi rồi (chưa gọi mới chỉ có giờ dự kiến)
            var due = open.Where(m => m.Participant1Id != null && m.Participant2Id != null && m.CourtSlot != null && m.EffectiveStart <= now && m.EffectiveStart > now.AddDays(-1)
                && (tour.AutoRunMode == null || IsOnCourt(m))).ToList();
            var presence = await TournamentMatchTickets.PresenceAsync(_context, due.Select(m => new TournamentMatchTickets.MatchSides(m.Id, m.Participant1Id, m.Participant1!.TeamId, m.Participant2Id, m.Participant2!.TeamId,
                SportFormatRules.MinPresent(tour.SportFormatJson))).ToList());
            foreach (var m in due)
            {
                var late = now - m.EffectiveStart!.Value;
                var (p1, p2) = presence.GetValueOrDefault(m.Id);
                if (m.Status == "SCHEDULED" && m.StartedAt == null && !(p1 && p2) && late.TotalMinutes >= TournamentRules.LateCheckInMinutes)
                {
                    var absent = string.Join(" và ", new[] { p1 ? null : mParticipantDisplayName(m.Participant1), p2 ? null : mParticipantDisplayName(m.Participant2) }.Where(x => x != null));
                    facts.Add(new(TournamentIncidentTypes.LateCheckIn, m.Id, m.CourtSlot!.CourtId, $"{m.RoundName}: quá giờ trận mà {absent} chưa điểm danh"));
                    continue;
                }
                var duration = AutoRunMinutes(tour) is int minutes ? TimeSpan.FromMinutes(minutes) : m.EffectiveEnd!.Value - m.EffectiveStart.Value;
                if (m.Status == "SCHEDULED" && now - (m.StartedAt ?? m.EffectiveStart.Value) > duration * (TournamentRules.OverrunPercent / 100.0))
                    facts.Add(new(TournamentIncidentTypes.Overrun, m.Id, m.CourtSlot!.CourtId, $"{m.RoundName} trên {m.CourtSlot.Court.Name}: đã quá {TournamentRules.OverrunPercent}% thời lượng dự kiến mà chưa có kết quả"));
            }

            // Sân của trận sắp / đang đá không dùng được nữa: 1 sự cố cho mỗi sân
            var (_, usable) = await UsableCourtTimeAsync(tour, DateTimeOffset.MinValue);
            foreach (var g in open.Where(m => m.CourtSlot != null && m.EffectiveEnd > now).GroupBy(m => m.CourtSlot!.CourtId))
            {
                var court = usable.FirstOrDefault(c => c.CourtId == g.Key);
                int lost = g.Count(m => court == null || !court.Covers(m.EffectiveStart!.Value, m.EffectiveEnd!.Value));
                if (lost > 0) facts.Add(new(TournamentIncidentTypes.CourtLost, null, g.Key, $"{g.First().CourtSlot!.Court.Name} không dùng được trong giờ của {lost} trận"));
            }

            var openIds = open.Select(m => m.Id).ToList();
            var disputed = await _context.MatchScoreSubmissions.AsNoTracking().Where(s => openIds.Contains(s.BracketMatchId) && (s.Status == ScoreSubmissionStatuses.Disputed || s.Status == ScoreSubmissionStatuses.Expired))
                .Select(s => s.BracketMatchId).Distinct().ToListAsync();
            facts.AddRange(open.Where(m => disputed.Contains(m.Id)).Select(m => new IncidentFact(TournamentIncidentTypes.ScoreDispute, m.Id, null, $"{m.RoundName}: 2 bên chưa thống nhất tỉ số, chờ Ban tổ chức nhập")));

            var complaints = await (from r in _context.SystemReports.AsNoTracking()
                                    join m in _context.BracketMatches on r.TargetObjectId equals m.Id
                                    where r.TargetType == ReportTargetType.MATCH && m.TournamentId == tour.Id && !m.IsDeleted
                                        && (r.Status == ReportStatus.PENDING || r.Status == ReportStatus.OWNER_RESPONDED)
                                    select new { m.Id, m.RoundName }).Distinct().ToListAsync();
            facts.AddRange(complaints.Select(c => new IncidentFact(TournamentIncidentTypes.Complaint, c.Id, null, $"{c.RoundName}: có khiếu nại chưa xử lý")));
            return facts;
        }

        /// <summary>So sự cố đang có với lần trước: thêm cái mới (báo Ban tổ chức), đóng cái đã hết. Trả về số sự cố mới</summary>
        private async Task<int> SyncIncidentsAsync(Tournament tour, DateTimeOffset now)
        {
            await using var tx = await _context.Database.BeginTransactionAsync();
            // 2 lượt quét cùng lúc không tạo trùng sự cố
            await LockTournamentAsync(tour.Id);
            // Giải vừa xong vẫn còn hạn khiếu nại trận cuối
            var facts = tour.Status is TournamentStatus.IN_PROGRESS or TournamentStatus.FINISHED ? await DetectIncidentsAsync(tour, now) : new();
            var known = await _context.TournamentIncidents.Where(i => i.TournamentId == tour.Id && !i.IsDeleted && i.ResolvedAt == null).ToListAsync();
            // Khóa của sự cố theo trận; mất sân theo sân
            bool Same(TournamentIncident i, IncidentFact f) => i.Type == f.Type && i.BracketMatchId == f.MatchId && (f.MatchId != null || i.CourtId == f.CourtId);
            int closed = 0;
            foreach (var i in known)
            {
                var fact = facts.FirstOrDefault(f => Same(i, f));
                if (fact == null) { i.ResolvedAt = now; closed++; }
                else i.Message = fact.Message;
            }
            var fresh = facts.Where(f => !known.Any(i => Same(i, f))).ToList();
            _context.TournamentIncidents.AddRange(fresh.Select(f => new TournamentIncident { Id = Guid.NewGuid(), TournamentId = tour.Id, Type = f.Type, BracketMatchId = f.MatchId, CourtId = f.CourtId, Message = f.Message, CreatedAt = now }));
            await _context.SaveChangesAsync();
            await tx.CommitAsync();
            if (fresh.Count + closed > 0) _live.Publish(tour.Id, TournamentLiveEvents.IncidentsChanged, new { tournamentId = tour.Id, opened = fresh.Count, resolved = closed });
            if (fresh.Count > 0) await NotifyTournamentAsync(new[] { tour.OrganizerId }, "Sự cố giải đấu", $"{tour.Name}: {string.Join("; ", fresh.Take(3).Select(f => f.Message))}{(fresh.Count > 3 ? $" và {fresh.Count - 3} sự cố khác" : "")}.", tour.Id, fresh.Count == 1 ? fresh[0].MatchId : null);
            return fresh.Count;
        }

        /// <summary>Job: quét sự cố của các giải có trận trong hôm nay (trong 1 ngày trước / sau) hoặc còn sự cố đang mở</summary>
        public async Task<int> ProcessIncidentsAsync(DateTimeOffset now)
        {
            DateTimeOffset from = now.AddDays(-1), to = now.AddDays(1);
            var ids = await _context.Tournaments.AsNoTracking().Where(t => !t.IsDeleted && (_context.TournamentIncidents.Any(i => i.TournamentId == t.Id && !i.IsDeleted && i.ResolvedAt == null)
                    || ((t.Status == TournamentStatus.IN_PROGRESS || t.Status == TournamentStatus.FINISHED) && _context.BracketMatches.Any(m => m.TournamentId == t.Id && !m.IsDeleted && m.CourtSlot != null
                        && (m.StartTime ?? m.CourtSlot.StartTime) > from && (m.StartTime ?? m.CourtSlot.StartTime) < to))))
                .Select(t => t.Id).ToListAsync();
            int opened = 0;
            foreach (var id in ids)
            {
                try
                {
                    _context.ChangeTracker.Clear();
                    opened += await SyncIncidentsAsync(await _context.Tournaments.AsNoTracking().FirstAsync(t => t.Id == id), now);
                }
                catch (Exception ex) { _logger.LogError(ex, "Incident scan failed for tournament {TournamentId}", id); }
            }
            return opened;
        }

        /// <summary>Danh sách sự cố đang mở (quét lại lúc gọi), khiếu nại và tỉ số không khớp lên đầu, rồi mới nhất trước; includeResolved = kèm 50 sự cố đã xử lý gần nhất</summary>
        public async Task<ApiResponse<object?>> GetIncidentsAsync(Guid actorId, Guid tournamentId, bool includeResolved = false, bool isAdmin = false)
        {
            var tour = await _context.Tournaments.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);
            if (tour == null) return Res(404, "Giải đấu không tồn tại.");
            if (tour.OrganizerId != actorId && !isAdmin) return Res(403, "Bạn không có quyền quản lý giải đấu này.");
            await SyncIncidentsAsync(tour, DateTimeOffset.UtcNow);
            var rows = await _context.TournamentIncidents.AsNoTracking().Include(i => i.BracketMatch).Where(i => i.TournamentId == tournamentId && !i.IsDeleted && (includeResolved || i.ResolvedAt == null))
                .OrderBy(i => i.ResolvedAt != null).ThenByDescending(i => i.ResolvedAt == null && (i.Type == TournamentIncidentTypes.Complaint || i.Type == TournamentIncidentTypes.ScoreDispute))
                .ThenByDescending(i => i.CreatedAt).Take(includeResolved ? 50 : 200).ToListAsync();
            var courtIds = rows.Where(i => i.CourtId != null).Select(i => i.CourtId!.Value).Distinct().ToList();
            var courts = await _context.Courts.AsNoTracking().Where(c => courtIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name);
            return Res(200, rows.Any(i => i.ResolvedAt == null) ? "Success" : "Không có sự cố nào.", rows.Select(i => new TournamentIncidentResponse
            {
                Id = i.Id, Type = i.Type, Message = i.Message, MatchId = i.BracketMatchId, RoundName = i.BracketMatch?.RoundName, CourtId = i.CourtId, CourtName = i.CourtId == null ? null : courts.GetValueOrDefault(i.CourtId.Value),
                CreatedAt = i.CreatedAt, ResolvedAt = i.ResolvedAt,
                Actions = i.ResolvedAt != null ? new() : i.Type switch
                {
                    TournamentIncidentTypes.LateCheckIn => new() { "WALKOVER", "UNCALL", "RESCHEDULE" },
                    TournamentIncidentTypes.CourtLost => new() { "CLOSE_COURT", "RESCHEDULE" },
                    TournamentIncidentTypes.Overrun => new() { "ENTER_SCORE", "SHIFT_COURT" },
                    TournamentIncidentTypes.ScoreDispute => new() { "ENTER_SCORE" },
                    _ => new() { "RESOLVE_COMPLAINT" }
                }
            }).ToList());
        }

        /// <summary>
        /// Ngưng dùng 1 sân cho giải này (hỏng, ngập, mất điện): mọi trận chưa bắt đầu trên sân được chuyển sang chỗ trống sớm nhất ở các sân khác, báo 2 bên.
        /// Trận không còn chỗ thì bỏ giờ, chờ Ban tổ chức xếp / Auto-Run gọi
        /// </summary>
        public Task<ApiResponse<object?>> CloseCourtAsync(Guid actorId, Guid tournamentId, Guid courtId, bool isAdmin = false) => ChangeCourtAsync(actorId, tournamentId, courtId, isAdmin, async (tour, st) =>
        {
            if (!tour.ClosedCourtIds.Contains(courtId)) tour.ClosedCourtIds = tour.ClosedCourtIds.Append(courtId).ToList();
            var moving = st.Matches.Where(m => m.Status is "SCHEDULED" or "PENDING" && m.StartedAt == null && m.CourtSlot?.CourtId == courtId
                // Giải không tự điều phối: trận đã tới giờ coi như đang đá, Ban tổ chức tự xử lý
                && (tour.AutoRunMode != null || m.EffectiveStart > st.Now)).OrderBy(m => m.EffectiveStart).ToList();
            var old = moving.ToDictionary(m => m.Id, m => m.EffectiveEnd!.Value - m.EffectiveStart!.Value);
            foreach (var m in moving)
            {
                await KeepPrivateSlotAsync(tour.Id, m.CourtSlotId);
                m.PlannedStartTime ??= m.EffectiveStart;
                m.CalledAt = null;
                ClearCourt(m);
            }
            await _context.SaveChangesAsync();
            // Mỗi trận giữ thời lượng cũ của nó (các trận cùng giải thường dài bằng nhau: xếp theo trận dài nhất)
            int minutes = moving.Count == 0 ? 0 : (int)Math.Ceiling(old.Values.Max().TotalMinutes);
            var placed = moving.Count == 0 ? new() : await PlaceMatchesAsync(tour, st.Matches, moving, minutes, RoundUpMinutes(st.CallStart, 5), TimeSpan.Zero, MinRestBetweenMatches);
            await _context.SaveChangesAsync();
            await AssignRefereesAsync(tour, placed);
            return (placed.Select(p => p.Match).ToList(), moving.Count - placed.Count, "Đã ngưng dùng sân cho giải này.");
        });

        /// <summary>Dùng lại sân đã ngưng</summary>
        public async Task<ApiResponse<object?>> ReopenCourtAsync(Guid actorId, Guid tournamentId, Guid courtId, bool isAdmin = false)
        {
            var tour = await _context.Tournaments.FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);
            var error = ManageError(tour, actorId, isAdmin);
            if (error != null) return error;
            if (!tour!.ClosedCourtIds.Contains(courtId)) return Res(400, "Sân này không bị ngưng.");
            tour.ClosedCourtIds = tour.ClosedCourtIds.Where(id => id != courtId).ToList();
            await _context.SaveChangesAsync();
            if (tour.AutoRunMode != null) AutoRunSignal.Wake();
            return Res(200, "Đã dùng lại sân.");
        }

        /// <summary>
        /// Sân bị trễ: lùi các trận chưa bắt đầu trên sân này ra sau resumeAt, giữ thứ tự; trận không còn chỗ thì tìm sân khác. Báo 2 bên của các trận đổi giờ.
        /// resumeAt bỏ trống = giờ dự kiến xong của trận đang đá trên sân
        /// </summary>
        public Task<ApiResponse<object?>> ShiftCourtAsync(Guid actorId, Guid tournamentId, Guid courtId, DateTimeOffset? resumeAt = null, bool isAdmin = false) => ChangeCourtAsync(actorId, tournamentId, courtId, isAdmin, async (tour, st) =>
        {
            var court = st.Courts.FirstOrDefault(c => c.CourtId == courtId);
            if (court == null) return (null, 0, "Sân này không còn giờ giữ cho giải. Hãy ngưng sân để chuyển các trận sang sân khác.");
            // Giải không tự điều phối: trận đã tới giờ trên sân coi như đang đá
            if (tour.AutoRunMode == null && st.Matches.Where(m => m.Status == "SCHEDULED" && m.CourtSlot?.CourtId == courtId && m.EffectiveStart <= st.Now && m.EffectiveStart > st.Now.AddDays(-1)).OrderByDescending(m => m.EffectiveStart).FirstOrDefault() is { } running)
                st.Active.TryAdd(courtId, running);
            var until = resumeAt ?? (st.Active.TryGetValue(courtId, out var active) ? RoundUpMinutes(ExpectedEnd(st, active), 5) : st.Now);
            if (until < st.Now) return (null, 0, "Giờ dùng lại sân phải ở tương lai.");
            var before = st.Matches.ToDictionary(m => m.Id, m => (m.CourtSlotId, Start: m.EffectiveStart));
            var (_, unplaced) = await ShiftCourtQueueAsync(st, court, until);
            await _context.SaveChangesAsync();
            var changed = st.Matches.Where(m => m.CourtSlotId != null && m.EffectiveStart != before[m.Id].Start).ToList();
            await AssignRefereesAsync(tour, changed.Select(m => new PlacedMatch(m, m.EffectiveStart!.Value, m.EffectiveEnd!.Value)).ToList());
            return (changed, unplaced, "Đã lùi lịch trên sân.");
        });

        /// <summary>Khung chung của 2 thao tác trên sân: kiểm tra quyền, khóa giải và sân, chạy change (Moved = null là lỗi 400), lưu rồi báo các trận đổi lịch</summary>
        private async Task<ApiResponse<object?>> ChangeCourtAsync(Guid actorId, Guid tournamentId, Guid courtId, bool isAdmin,
            Func<Tournament, AutoRunState, Task<(List<BracketMatch>? Moved, int Unplaced, string Message)>> change)
        {
            await using var tx = await _context.Database.BeginTransactionAsync();
            await LockTournamentAsync(tournamentId);
            var tour = await _context.Tournaments.FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);
            var error = ManageError(tour, actorId, isAdmin);
            if (error != null) return error;
            if (tour!.Status != TournamentStatus.IN_PROGRESS) return Res(400, "Chỉ dùng khi giải đang diễn ra.");
            if (!(await TournamentCourtIdsAsync(tour)).Contains(courtId)) return Res(400, "Sân này không nằm trong các sân của giải.");
            var st = await LoadAutoRunAsync(tour, DateTimeOffset.UtcNow);
            await LockCourtsAsync(st.Courts.Select(c => c.CourtId).Append(courtId));
            var (moved, unplaced, message) = await change(tour, st);
            if (moved == null) return Res(400, message);
            await _context.SaveChangesAsync();
            await tx.CommitAsync();
            var courtNames = await _context.CourtSlots.AsNoTracking().Where(s => moved.Select(m => m.CourtSlotId).Contains(s.Id)).Select(s => new { s.Id, s.Court.Name }).ToDictionaryAsync(s => s.Id, s => s.Name);
            foreach (var m in moved) await NotifyMatchScheduleAsync(m, true, m.EffectiveStart!.Value, courtNames[m.CourtSlotId!.Value]);
            if (tour.AutoRunMode != null) AutoRunSignal.Wake();
            await SyncIncidentsAsync(tour, DateTimeOffset.UtcNow);
            return Res(200, message + $" {moved.Count} trận đổi lịch" + (unplaced > 0 ? $", {unplaced} trận chưa có chỗ (hãy giữ thêm ca sân)." : "."), new
            { courtId, unplaced, moved = moved.Select(m => new { matchId = m.Id, m.RoundName, startTime = m.EffectiveStart, endTime = m.EffectiveEnd, courtName = courtNames[m.CourtSlotId!.Value] }).ToList() });
        }
    }
}
