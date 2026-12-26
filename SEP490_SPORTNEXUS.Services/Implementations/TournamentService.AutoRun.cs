using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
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
    /// Tự điều phối sân (Auto-Run): sân nào trống thì chọn trận kế tiếp đủ điều kiện và gọi ra sân.
    /// AUTO: job tự gọi; SUGGEST: job đề xuất, Ban tổ chức bấm gọi; MANUAL: chỉ xem bảng điều phối và tự gọi.
    /// Gọi trận = đặt giờ trận thành sau CallLeadMinutes phút, nên điểm danh QR và xử thua khi vắng mặt chạy như trận thường.
    /// Giải bật Auto-Run: giờ của trận chưa gọi chỉ là dự kiến; trận đã gọi chiếm sân tới khi có kết quả
    /// </summary>
    public partial class TournamentService
    {
        /// <summary>Thu hồi lượt gọi mà không nhập số phút: Auto-Run không gọi lại trong ngần này phút</summary>
        private static int DefaultHoldMinutes => RuntimeSettings.Int(SettingKeys.TournamentHoldDefaultMinutes);

        private sealed class AutoRunState
        {
            public Tournament Tour = null!;
            public DateTimeOffset Now, CallStart;
            public TimeSpan Duration;
            public List<BracketMatch> Matches = new();
            public List<UsableSlot> Slots = new();
            public List<CourtTime> Courts = new();
            /// <summary>Sân → trận đang chiếm sân (đã gọi / đang đá)</summary>
            public Dictionary<Guid, BracketMatch> Active = new();
            public Dictionary<Guid, List<Guid>> Players = new();
            /// <summary>Người → trận của giải này họ đã được gọi / đang đá</summary>
            public Dictionary<Guid, BracketMatch> Playing = new();
            public ILookup<Guid, PlayerSchedule.Row> Rows = null!;
            public TravelTimes Travel = null!;
            /// <summary>Khung giờ giải khác đang dùng trên các sân này</summary>
            public List<(Guid CourtId, DateTimeOffset Start, DateTimeOffset End)> OtherTournaments = new();

            public DateTimeOffset CallEnd => CallStart + Duration;
            public List<Guid> UsersOf(BracketMatch m) => new[] { m.Participant1Id, m.Participant2Id }.Where(x => x.HasValue).SelectMany(x => Players.GetValueOrDefault(x!.Value) ?? new()).ToList();
        }

        /// <summary>Error = không gọi được; Wait = chưa nên gọi (Auto-Run bỏ qua, Ban tổ chức vẫn gọi tay được); ReadyAt = sẵn sàng từ lúc nào</summary>
        private sealed record Readiness(string? Error, string? Wait, DateTimeOffset? ReadyAt);

        /// <summary>Trận đã được gọi ra sân / đang đá / chờ xác nhận tỉ số</summary>
        private static bool IsOnCourt(BracketMatch m) => m.Status != "FINISHED" && (m.CalledAt != null || m.StartedAt != null || m.Status == MatchStatuses.PendingConfirm);
        /// <summary>Giờ dự kiến ban đầu của trận, trước khi bị gọi sớm / dời theo sân</summary>
        private static DateTimeOffset? PlannedStart(BracketMatch m) => m.PlannedStartTime ?? m.EffectiveStart;
        /// <summary>IN_PLAY (đang đá) | CALLED (đã gọi ra sân) | READY (đủ 2 bên, chờ tới lượt) | null (chưa đủ 2 bên / đã xong)</summary>
        internal static string? LiveState(BracketMatch m) => m.Status == "FINISHED" ? null
            : m.StartedAt != null ? "IN_PLAY" : m.CalledAt != null ? "CALLED" : m.Participant1Id != null && m.Participant2Id != null ? "READY" : null;

        private static string MatchTitle(BracketMatch m) => $"{m.RoundName}: {mParticipantDisplayName(m.Participant1) ?? "?"} - {mParticipantDisplayName(m.Participant2) ?? "?"}";

        private async Task<AutoRunState> LoadAutoRunAsync(Tournament tour, DateTimeOffset now)
        {
            var st = new AutoRunState { Tour = tour, Now = now, CallStart = RoundUpMinutes(now.AddMinutes(TournamentRules.CallLeadMinutes), 1), Duration = TimeSpan.FromMinutes(AutoRunMinutes(tour) ?? 60) };
            st.Matches = await _context.BracketMatches.Include(m => m.CourtSlot).ThenInclude(s => s!.Court)
                .Include(m => m.Participant1).ThenInclude(p => p!.User).Include(m => m.Participant1).ThenInclude(p => p!.Team)
                .Include(m => m.Participant2).ThenInclude(p => p!.User).Include(m => m.Participant2).ThenInclude(p => p!.Team)
                .Where(m => m.TournamentId == tour.Id && !m.IsDeleted).ToListAsync();
            var (slots, courts) = await UsableCourtTimeAsync(tour, now);
            st.Slots = slots; st.Courts = courts.OrderBy(c => c.CourtName).ToList();

            var onCourt = st.Matches.Where(IsOnCourt).ToList();
            st.Active = onCourt.Where(m => m.CourtSlot != null).GroupBy(m => m.CourtSlot!.CourtId).ToDictionary(g => g.Key, g => g.OrderBy(m => m.EffectiveStart).First());
            st.Players = await PlayerSchedule.SidePlayersAsync(_context, st.Matches.SelectMany(m => new[] { m.Participant1Id, m.Participant2Id }).Where(x => x.HasValue).Select(x => x!.Value));
            foreach (var m in onCourt) foreach (var u in st.UsersOf(m)) st.Playing[u] = m;
            var rows = (await PlayerSchedule.LoadAsync(_context, st.Players.Values.SelectMany(x => x)))
                // Trận chưa xong của chính giải này xét theo st.Playing (giờ trận chưa gọi chỉ là dự kiến)
                .Where(r => r.TournamentId != tour.Id || r.Finished).ToList();
            st.Rows = rows.ToLookup(r => r.UserId);
            st.Travel = await TravelTimes.LoadAsync(_context, rows.Select(r => r.FacilityId).Concat(st.Courts.Select(c => c.FacilityId)).Append(tour.FacilityId));
            var courtIds = st.Courts.Select(c => c.CourtId).ToList();
            st.OtherTournaments = (await _context.BracketMatches.AsNoTracking()
                    .Where(m => m.TournamentId != tour.Id && !m.IsDeleted && m.Status != "FINISHED" && m.CourtSlot != null && courtIds.Contains(m.CourtSlot.CourtId)
                        && !m.Tournament.IsDeleted && m.Tournament.Status == TournamentStatus.IN_PROGRESS && (m.EndTime ?? m.CourtSlot.EndTime) > now)
                    .Select(m => new { m.CourtSlot!.CourtId, Start = m.StartTime ?? m.CourtSlot.StartTime, End = m.EndTime ?? m.CourtSlot.EndTime }).ToListAsync())
                .Select(x => (x.CourtId, x.Start, x.End)).ToList();
            return st;
        }

        private static int? AutoRunMinutes(Tournament tour) => tour.AutoRunMatchMinutes ?? SportFormatRules.Parse(tour.SportFormatJson)?.EstimatedMatchMinutes;

        /// <summary>Trận chưa gọi, đủ 2 bên; chờ lâu nhất trước (theo giờ dự kiến ban đầu, chưa có giờ thì theo lúc biết đủ 2 bên), rồi tới vòng sớm hơn</summary>
        private static List<BracketMatch> AutoRunQueue(AutoRunState st)
        {
            // Trận chưa có giờ: coi như chờ từ lúc trận nhánh dưới sau cùng có kết quả
            DateTimeOffset Since(BracketMatch m) => PlannedStart(m) ?? st.Matches.Where(c => m.Stage == BracketStages.Knockout && c.Stage == BracketStages.Knockout && c.MatchIndex / 2 == m.MatchIndex && c.MatchIndex > 1)
                .Select(c => c.FinishedAt).Max() ?? DateTimeOffset.MinValue;
            return st.Matches.Where(m => m.Status == "SCHEDULED" && !IsOnCourt(m) && m.Participant1Id.HasValue && m.Participant2Id.HasValue)
                .OrderBy(Since).ThenBy(m => m.Stage == BracketStages.Group ? 0 : 1).ThenBy(m => m.Stage == BracketStages.Group ? m.MatchIndex : -m.MatchIndex).ToList();
        }

        /// <summary>Vì sao sân chưa nhận trận kế tiếp được; null = sân trống và còn đủ giờ cho 1 trận</summary>
        private static string? CourtClosedReason(AutoRunState st, CourtTime court)
        {
            if (st.Active.TryGetValue(court.CourtId, out var active)) return $"{court.CourtName} đang có trận {active.RoundName}";
            if (!court.Covers(st.CallStart, st.CallEnd)) return $"{court.CourtName} không còn đủ {st.Duration.TotalMinutes:0} phút sân đã giữ từ {VietnamTime.Format(st.CallStart)}";
            return st.OtherTournaments.Any(o => o.CourtId == court.CourtId && o.Start < st.CallEnd && st.CallStart < o.End) ? $"{court.CourtName} đang được giải khác dùng" : null;
        }

        private static Readiness CheckReady(AutoRunState st, BracketMatch m, Guid facilityId)
        {
            var users = st.UsersOf(m);
            var playing = users.Where(st.Playing.ContainsKey).Select(u => st.Playing[u]).FirstOrDefault();
            if (playing != null) return new Readiness($"Đấu thủ đang có trận {playing.RoundName} trên sân", null, null);
            var rest = MinRestBetweenMatches;
            DateTimeOffset readyAt = DateTimeOffset.MinValue;
            string? wait = null;
            foreach (var r in users.SelectMany(u => st.Rows[u]))
            {
                var need = rest + st.Travel.Between(r.FacilityId, facilityId);
                if (!r.Finished && r.Start < st.CallEnd && st.CallStart < r.End) return new Readiness($"{r.UserName} có trận {r.Label} cùng giờ", null, null);
                if (r.End + need <= st.CallStart || st.CallEnd + need <= r.Start) continue;
                wait ??= ShortRestMessage(r.UserName, r.End <= st.CallStart ? st.CallStart - r.End : r.Start - st.CallEnd, need, r.Label);
                if (r.End + need > readyAt) readyAt = r.End + need;
            }
            if (m.AutoRunHoldUntil > st.CallStart)
            {
                wait ??= $"Ban tổ chức tạm hoãn tới {VietnamTime.Format(m.AutoRunHoldUntil.Value)}";
                if (m.AutoRunHoldUntil > readyAt) readyAt = m.AutoRunHoldUntil.Value;
            }
            var earliest = PlannedStart(m)?.AddMinutes(-TournamentRules.AutoRunEarlyMinutes);
            if (earliest > st.CallStart)
            {
                wait ??= $"Chưa tới giờ: dự kiến {VietnamTime.Format(PlannedStart(m)!.Value)}, gọi sớm tối đa {TournamentRules.AutoRunEarlyMinutes} phút";
                if (earliest > readyAt) readyAt = earliest.Value;
            }
            return new Readiness(null, wait, readyAt > st.Now ? readyAt : null);
        }

        /// <summary>Ghép sân trống với trận kế tiếp đủ điều kiện (1 người không được gọi 2 trận); trận ưu tiên sân đã dự kiến của nó</summary>
        private static List<(BracketMatch Match, CourtTime Court)> NextCalls(AutoRunState st)
        {
            var free = st.Courts.Where(c => CourtClosedReason(st, c) == null).ToList();
            var taken = new HashSet<Guid>();
            var calls = new List<(BracketMatch, CourtTime)>();
            foreach (var m in AutoRunQueue(st))
            {
                if (free.Count == 0) break;
                var users = st.UsersOf(m);
                if (users.Any(taken.Contains)) continue;
                var court = free.OrderByDescending(c => c.CourtId == m.CourtSlot?.CourtId).FirstOrDefault(c => CheckReady(st, m, c.FacilityId) is { Error: null, Wait: null });
                if (court == null) continue;
                calls.Add((m, court));
                free.Remove(court);
                taken.UnionWith(users);
            }
            return calls;
        }

        private sealed record CalledMatch(BracketMatch Match, CourtTime Court, DateTimeOffset Start);

        /// <summary>Gọi trận lên sân (đã khóa giải, đã kiểm tra; có SaveChanges): đặt giờ, dời các trận dự kiến bị chiếm chỗ, đổi trọng tài nếu trọng tài cũ bận</summary>
        private async Task<CalledMatch> CallCoreAsync(AutoRunState st, BracketMatch match, CourtTime court)
        {
            await KeepPrivateSlotAsync(st.Tour.Id, match.CourtSlotId);
            match.PlannedStartTime ??= match.EffectiveStart;
            var slotId = st.Slots.First(s => s.CourtId == court.CourtId && s.Start <= st.CallStart && st.CallStart < s.End).Id;
            match.CourtSlotId = slotId;
            match.CourtSlot = await _context.CourtSlots.Include(s => s.Court).FirstAsync(s => s.Id == slotId);
            match.StartTime = st.CallStart;
            match.EndTime = st.CallEnd;
            match.CalledAt = st.Now;
            // Đã báo giờ trận khi gọi: job không nhắc lại lần nữa
            match.CheckInRemindedAt = st.Now;
            match.SuggestedCourtId = null;
            match.AutoRunHoldUntil = null;
            await AdoptCoveredSlotsAsync(st.Tour.Id, court.CourtId, st.CallStart, st.CallEnd);
            st.Active[court.CourtId] = match;
            foreach (var u in st.UsersOf(match)) st.Playing[u] = match;
            await ShiftCourtQueueAsync(st, court, st.CallEnd);
            await _context.SaveChangesAsync();
            await AssignRefereesAsync(st.Tour, new List<PlacedMatch> { new(match, st.CallStart, st.CallEnd) });
            await _context.SaveChangesAsync();
            return new CalledMatch(match, court, st.CallStart);
        }

        /// <summary>Ca giữ riêng cho trận (chưa thuộc khung giờ giải) mà trận rời đi: đưa vào khung giờ của giải để không bị nhả ra cho khách</summary>
        private Task KeepPrivateSlotAsync(Guid tournamentId, Guid? slotId) => slotId == null ? Task.CompletedTask
            : _context.CourtSlots.Where(s => s.Id == slotId && s.Status == CourtSlotStatus.Reserved && s.TournamentId == null)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.TournamentId, (Guid?)tournamentId));

        /// <summary>
        /// Sân bận tới busyUntil: các trận chưa gọi trên sân đó lùi dần, giữ nguyên thứ tự và thời lượng (chưa SaveChanges).
        /// Trận không còn chỗ trên sân thì tìm chỗ trống ở sân khác; vẫn không có thì bỏ giờ, chờ trong hàng đợi. Trả về (số trận đổi giờ, số trận mất giờ)
        /// </summary>
        private async Task<(int Moved, int Unplaced)> ShiftCourtQueueAsync(AutoRunState st, CourtTime court, DateTimeOffset busyUntil)
        {
            var cursor = busyUntil;
            int moved = 0;
            var dropped = new List<BracketMatch>();
            foreach (var m in st.Matches.Where(m => m.Status is "SCHEDULED" or "PENDING" && !IsOnCourt(m) && m.CourtSlot?.CourtId == court.CourtId).OrderBy(m => m.EffectiveStart).ToList())
            {
                var start = m.EffectiveStart!.Value; var duration = m.EffectiveEnd!.Value - start;
                if (start >= cursor && court.Covers(start, start + duration)) { cursor = start + duration; continue; }
                await KeepPrivateSlotAsync(st.Tour.Id, m.CourtSlotId);
                m.PlannedStartTime ??= start;
                var next = court.Segments.Select(s => s.Start > cursor ? s.Start : cursor).Zip(court.Segments, (t, s) => (Start: t, s.End)).Where(x => x.Start + duration <= x.End).Select(x => (DateTimeOffset?)x.Start).FirstOrDefault();
                moved++;
                if (next == null) { ClearCourt(m); dropped.Add(m); continue; }
                m.CourtSlotId = st.Slots.First(s => s.CourtId == court.CourtId && s.Start <= next && next < s.End).Id;
                m.CourtSlot = await _context.CourtSlots.FindAsync(m.CourtSlotId);
                m.StartTime = next;
                m.EndTime = next + duration;
                cursor = next.Value + duration;
            }
            if (dropped.Count == 0) return (moved, 0);
            await _context.SaveChangesAsync();
            var placed = await PlaceMatchesAsync(st.Tour, st.Matches, dropped, (int)st.Duration.TotalMinutes, RoundUpMinutes(st.CallStart, 5), TimeSpan.Zero, MinRestBetweenMatches, court.CourtId);
            return (moved, dropped.Count - placed.Count);
        }

        private static void ClearCourt(BracketMatch m)
        {
            m.CourtSlotId = null; m.CourtSlot = null; m.StartTime = null; m.EndTime = null; m.SuggestedCourtId = null;
        }

        /// <summary>Báo 2 bên và trọng tài ra sân, đẩy sự kiện matchCalled (sau khi đã commit)</summary>
        private async Task AnnounceCallAsync(Tournament tour, CalledMatch call)
        {
            var m = call.Match;
            _live.Publish(tour.Id, TournamentLiveEvents.MatchCalled, new
            {
                tournamentId = tour.Id, matchId = m.Id, roundName = m.RoundName, courtId = call.Court.CourtId, courtName = call.Court.CourtName, startTime = call.Start,
                player1 = mParticipantDisplayName(m.Participant1), player2 = mParticipantDisplayName(m.Participant2)
            });
            await NotifyTournamentAsync(await GetParticipantUserIdsAsync(new[] { m.Participant1Id!.Value, m.Participant2Id!.Value }), "Mời ra sân thi đấu",
                $"{tour.Name} - {MatchTitle(m)}: mời ra {call.Court.CourtName}, trận bắt đầu lúc {VietnamTime.Format(call.Start)}. Mở mã QR của trận để điểm danh; vắng quá {SportFormatRules.NoShowWait(tour.SportFormatJson).TotalMinutes:0} phút sau giờ trận sẽ bị xử thua.", tour.Id, m.Id);
            var referees = await _context.MatchOfficials.AsNoTracking().Where(o => o.BracketMatchId == m.Id && !o.IsDeleted && o.Staff.AccountId != null).Select(o => o.Staff.AccountId!.Value).ToListAsync();
            await NotifyTournamentAsync(referees, "Trận bạn bắt chính sắp bắt đầu", $"{tour.Name} - {MatchTitle(m)}: {call.Court.CourtName}, lúc {VietnamTime.Format(call.Start)}.", tour.Id, m.Id);
        }

        private Task LockTournamentAsync(Guid tournamentId) => _context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Tournaments\" WHERE \"Id\" = {tournamentId} FOR UPDATE");

        /// <summary>Khóa các sân của giải: gọi trận không chen giữa lúc Ban tổ chức đang đặt giờ tay trên cùng sân</summary>
        private Task LockCourtsAsync(IEnumerable<Guid> courtIds)
        {
            var ids = courtIds.OrderBy(x => x).ToArray();
            return _context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Courts\" WHERE \"Id\" = ANY({ids}) ORDER BY \"Id\" FOR UPDATE");
        }

        /// <summary>Job Auto-Run (30 giây / lần, và ngay khi có trận vừa xong): AUTO gọi trận, SUGGEST đề xuất. Trả về số trận đã gọi / đề xuất mới</summary>
        public async Task<int> ProcessAutoRunAsync(DateTimeOffset now)
        {
            var ids = await _context.Tournaments.AsNoTracking().Where(t => !t.IsDeleted && !t.IsLocked && t.Status == TournamentStatus.IN_PROGRESS
                && (t.AutoRunMode == AutoRunModes.Auto || t.AutoRunMode == AutoRunModes.Suggest)).Select(t => t.Id).ToListAsync();
            int done = 0;
            foreach (var id in ids)
            {
                // 1 giải lỗi không làm dừng các giải khác
                try { done += await AutoRunTournamentAsync(id, now); }
                catch (Exception ex) { _logger.LogError(ex, "Auto-run failed for tournament {TournamentId}", id); }
            }
            return done;
        }

        private async Task<int> AutoRunTournamentAsync(Guid tournamentId, DateTimeOffset now)
        {
            _context.ChangeTracker.Clear();
            await using var tx = await _context.Database.BeginTransactionAsync();
            await LockTournamentAsync(tournamentId);
            var tour = await _context.Tournaments.FirstAsync(t => t.Id == tournamentId);
            if (tour.Status != TournamentStatus.IN_PROGRESS || tour.IsLocked) return 0;
            var st = await LoadAutoRunAsync(tour, now);
            await LockCourtsAsync(st.Courts.Select(c => c.CourtId));
            var next = NextCalls(st);

            if (tour.AutoRunMode == AutoRunModes.Auto)
            {
                var called = new List<CalledMatch>();
                foreach (var (match, court) in next) called.Add(await CallCoreAsync(st, match, court));
                await tx.CommitAsync();
                foreach (var c in called) await AnnounceCallAsync(tour, c);
                return called.Count;
            }

            var suggested = next.ToDictionary(x => x.Match.Id, x => x.Court);
            var fresh = next.Where(x => x.Match.SuggestedCourtId != x.Court.CourtId).ToList();
            foreach (var m in st.Matches.Where(m => m.SuggestedCourtId != null || suggested.ContainsKey(m.Id))) m.SuggestedCourtId = suggested.GetValueOrDefault(m.Id)?.CourtId;
            await _context.SaveChangesAsync();
            await tx.CommitAsync();
            foreach (var (m, court) in fresh)
            {
                _live.Publish(tour.Id, TournamentLiveEvents.MatchSuggested, new { tournamentId = tour.Id, matchId = m.Id, roundName = m.RoundName, courtId = court.CourtId, courtName = court.CourtName });
                await NotifyTournamentAsync(new[] { tour.OrganizerId }, "Đề xuất gọi trận", $"{tour.Name}: {court.CourtName} đang trống, nên gọi {MatchTitle(m)}.", tour.Id, m.Id);
            }
            return fresh.Count;
        }

        /// <summary>Bật / đổi / tắt Auto-Run. mode: AUTO | SUGGEST | MANUAL | OFF. matchMinutes bỏ trống = giữ số cũ / thời lượng ước tính của thể thức</summary>
        public async Task<ApiResponse<object?>> SetAutoRunAsync(Guid actorId, Guid tournamentId, string? mode, int? matchMinutes, bool isAdmin = false)
        {
            var tour = await _context.Tournaments.FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);
            var error = ManageError(tour, actorId, isAdmin);
            if (error != null) return error;
            var normalized = mode?.Trim().ToUpperInvariant();
            if (normalized is not (AutoRunModes.Auto or AutoRunModes.Suggest or AutoRunModes.Manual or "OFF")) return Res(400, "Chế độ điều phối chỉ nhận: AUTO, SUGGEST, MANUAL, OFF.");
            if (matchMinutes is < MinMatchMinutes or > MaxMatchMinutes) return Res(400, $"Thời lượng mỗi trận (matchMinutes) phải từ {MinMatchMinutes} đến {MaxMatchMinutes} phút.");

            bool turningOn = tour!.AutoRunMode == null && normalized != "OFF";
            if (matchMinutes.HasValue) tour.AutoRunMatchMinutes = matchMinutes;
            if (normalized != "OFF" && AutoRunMinutes(tour) == null) return Res(400, "Vui lòng nhập thời lượng mỗi trận (matchMinutes) để tự điều phối sân.");
            tour.AutoRunMode = normalized == "OFF" ? null : normalized;
            var open = await _context.BracketMatches.Include(m => m.CourtSlot).Where(m => m.TournamentId == tournamentId && !m.IsDeleted && m.Status != "FINISHED").ToListAsync();
            foreach (var m in open) m.SuggestedCourtId = null;
            if (turningOn && tour.Status == TournamentStatus.IN_PROGRESS)
            {
                // Bật giữa giải: trận đã tới giờ trên mỗi sân coi như đã gọi, Auto-Run không gọi đè lên
                var now = DateTimeOffset.UtcNow;
                foreach (var g in open.Where(m => m.CourtSlot != null && m.Participant1Id.HasValue && m.Participant2Id.HasValue
                    && m.EffectiveStart <= now.AddMinutes(TournamentRules.CallLeadMinutes) && m.EffectiveStart > now.AddDays(-1)).GroupBy(m => m.CourtSlot!.CourtId))
                    if (!g.Any(m => m.CalledAt != null)) g.OrderBy(m => m.EffectiveStart).First().CalledAt = now;
            }
            await _context.SaveChangesAsync();
            if (tour.AutoRunMode != null) AutoRunSignal.Wake();
            return Res(200, tour.AutoRunMode switch
            {
                AutoRunModes.Auto => "Đã bật tự động gọi trận khi có sân trống.",
                AutoRunModes.Suggest => "Đã bật đề xuất trận kế tiếp, Ban tổ chức bấm gọi.",
                AutoRunModes.Manual => "Đã bật bảng điều phối, Ban tổ chức tự gọi trận.",
                _ => "Đã tắt điều phối sân."
            }, new { mode = tour.AutoRunMode ?? "OFF", matchMinutes = AutoRunMinutes(tour) });
        }

        /// <summary>Lỗi chung khi quản lý giải đang chạy: không tồn tại, không có quyền, đã đóng, đang bị khóa. null = được phép</summary>
        private static ApiResponse<object?>? ManageError(Tournament? tour, Guid actorId, bool isAdmin)
        {
            if (tour == null) return Res(404, "Giải đấu không tồn tại.");
            if (tour.OrganizerId != actorId && !isAdmin) return Res(403, "Bạn không có quyền quản lý giải đấu này.");
            if (IsClosed(tour)) return Res(400, "Giải đấu đã kết thúc hoặc đã bị hủy.");
            return tour.IsLocked && !isAdmin ? Res(403, "Giải đấu đang bị Quản trị viên tạm khóa.") : null;
        }

        /// <summary>Bảng điều phối: từng sân đang trống / có trận gì, hàng chờ kèm lý do chưa gọi được, giờ dự kiến từng trận và giờ xong giải</summary>
        public async Task<ApiResponse<object?>> GetAutoRunBoardAsync(Guid actorId, Guid tournamentId, bool isAdmin = false)
        {
            var tour = await _context.Tournaments.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);
            if (tour == null) return Res(404, "Giải đấu không tồn tại.");
            if (tour.OrganizerId != actorId && !isAdmin) return Res(403, "Bạn không có quyền quản lý giải đấu này.");
            if (tour.Status != TournamentStatus.IN_PROGRESS) return Res(400, "Bảng điều phối chỉ dùng khi giải đang diễn ra.");
            var st = await LoadAutoRunAsync(tour, DateTimeOffset.UtcNow);
            var predicted = PredictStarts(st);
            var queue = AutoRunQueue(st);
            var names = st.Courts.ToDictionary(c => c.CourtId, c => c.CourtName);
            var planned = st.Matches.Where(m => m.Status != "FINISHED" && PlannedStart(m) != null).Select(m => PlannedStart(m)!.Value + st.Duration).ToList();
            DateTimeOffset? plannedFinish = planned.Count == 0 ? null : planned.Max(), predictedFinish = predicted.Count == 0 ? null : predicted.Values.Max() + st.Duration;
            AutoRunMatchItem Item(BracketMatch m) => new()
            {
                MatchId = m.Id, RoundName = m.RoundName, Player1 = mParticipantDisplayName(m.Participant1), Player2 = mParticipantDisplayName(m.Participant2), LiveState = LiveState(m),
                PlannedStart = PlannedStart(m), CalledAt = m.CalledAt, StartedAt = m.StartedAt
            };
            var board = new AutoRunBoardResponse
            {
                Mode = tour.AutoRunMode ?? "OFF", MatchMinutes = (int)st.Duration.TotalMinutes, CallLeadMinutes = TournamentRules.CallLeadMinutes, EarlyMinutes = TournamentRules.AutoRunEarlyMinutes,
                MinRestMinutes = TournamentRules.MinRestBetweenMatchesMinutes, ServerTime = st.Now,
                Courts = st.Courts.Select(c =>
                {
                    var active = st.Active.GetValueOrDefault(c.CourtId);
                    var item = active == null ? null : Item(active);
                    if (item != null) item.PredictedStart = active!.StartedAt ?? active.EffectiveStart;
                    var closed = CourtClosedReason(st, c);
                    return new AutoRunCourtItem
                    {
                        CourtId = c.CourtId, CourtName = c.CourtName, FacilityId = c.FacilityId, State = active != null ? "BUSY" : closed == null ? "FREE" : "CLOSED",
                        Reason = active == null ? closed : null, Match = item, ExpectedFreeAt = active == null ? null : ExpectedEnd(st, active),
                        SuggestedMatchId = queue.FirstOrDefault(m => m.SuggestedCourtId == c.CourtId)?.Id
                    };
                }).ToList(),
                Queue = queue.Select(m =>
                {
                    var ready = CheckReady(st, m, m.CourtSlot?.Court.FacilityId ?? tour.FacilityId);
                    var item = Item(m);
                    item.CourtName = m.CourtSlot?.Court.Name;
                    item.Ready = ready.Error == null && ready.Wait == null;
                    item.Reason = ready.Error ?? ready.Wait;
                    item.ReadyAt = ready.ReadyAt;
                    item.PredictedStart = predicted.TryGetValue(m.Id, out var p) ? p : null;
                    item.DelayMinutes = item is { PredictedStart: not null, PlannedStart: not null } ? (int)Math.Round((item.PredictedStart.Value - item.PlannedStart.Value).TotalMinutes) : null;
                    item.SuggestedCourtId = m.SuggestedCourtId;
                    item.SuggestedCourtName = m.SuggestedCourtId.HasValue ? names.GetValueOrDefault(m.SuggestedCourtId.Value) : null;
                    return item;
                }).ToList(),
                RemainingMatches = st.Matches.Count(m => m.Status != "FINISHED"), PlannedFinish = plannedFinish, PredictedFinish = predictedFinish,
                DelayMinutes = plannedFinish.HasValue && predictedFinish.HasValue ? (int)Math.Round((predictedFinish.Value - plannedFinish.Value).TotalMinutes) : null,
                UnplacedMatches = st.Matches.Count(m => m.Status != "FINISHED") - predicted.Count
            };
            return Res(200, "Success", board);
        }

        private static DateTimeOffset ExpectedEnd(AutoRunState st, BracketMatch active)
        {
            var end = (active.StartedAt ?? active.EffectiveStart ?? st.Now) + st.Duration;
            return end > st.Now ? end : st.Now;
        }

        /// <summary>Ước tính giờ bắt đầu của các trận chưa xong (kể cả vòng sau chưa đủ 2 bên) nếu các sân chạy liên tục từ bây giờ. Trận không có trong kết quả = hết giờ sân</summary>
        private static Dictionary<Guid, DateTimeOffset> PredictStarts(AutoRunState st)
        {
            var result = new Dictionary<Guid, DateTimeOffset>();
            var courtFree = st.Courts.ToDictionary(c => c.CourtId, c => st.Active.TryGetValue(c.CourtId, out var a) ? ExpectedEnd(st, a) : st.Now);
            var sideFree = new Dictionary<Guid, DateTimeOffset>();
            var ends = new Dictionary<int, DateTimeOffset>();
            void Done(BracketMatch m, DateTimeOffset end)
            {
                foreach (var side in new[] { m.Participant1Id, m.Participant2Id }.Where(x => x.HasValue).Select(x => x!.Value))
                    if (sideFree.GetValueOrDefault(side) < end) sideFree[side] = end;
                if (m.Stage == BracketStages.Knockout) ends[m.MatchIndex] = end;
            }
            foreach (var m in st.Matches.Where(m => m.Status == "FINISHED")) Done(m, m.FinishedAt ?? DateTimeOffset.MinValue);
            foreach (var m in st.Matches.Where(IsOnCourt)) { result[m.Id] = m.StartedAt ?? m.EffectiveStart ?? st.Now; Done(m, ExpectedEnd(st, m)); }

            var queue = AutoRunQueue(st);
            var later = st.Matches.Where(m => m.Status == "PENDING").OrderByDescending(m => m.MatchIndex);
            foreach (var m in queue.Concat(later))
            {
                var earliest = st.CallStart;
                void After(DateTimeOffset end) { if (end > DateTimeOffset.MinValue && end + MinRestBetweenMatches > earliest) earliest = end + MinRestBetweenMatches; }
                bool known = true;
                foreach (var (side, child) in new[] { (m.Participant1Id, m.MatchIndex * 2), (m.Participant2Id, m.MatchIndex * 2 + 1) })
                    if (side.HasValue) After(sideFree.GetValueOrDefault(side.Value));
                    else if (ends.TryGetValue(child, out var e)) After(e);
                    else known = false;
                if (!known) continue;
                var best = st.Courts.SelectMany(c => c.Segments.Select(s => (c.CourtId, Start: new[] { s.Start, courtFree[c.CourtId], earliest }.Max(), s.End)))
                    .Where(x => x.Start + st.Duration <= x.End).OrderBy(x => x.Start).Select(x => ((Guid CourtId, DateTimeOffset Start)?)(x.CourtId, x.Start)).FirstOrDefault();
                if (best == null) continue;
                result[m.Id] = best.Value.Start;
                courtFree[best.Value.CourtId] = best.Value.Start + st.Duration;
                Done(m, best.Value.Start + st.Duration);
            }
            return result;
        }

        /// <summary>Ban tổ chức gọi 1 trận ra sân. courtId bỏ trống = sân dự kiến của trận nếu đang trống, không thì sân trống đầu tiên</summary>
        public async Task<ApiResponse<object?>> CallMatchAsync(Guid actorId, Guid matchId, Guid? courtId = null, bool isAdmin = false)
        {
            var tournamentId = await _context.BracketMatches.Where(m => m.Id == matchId && !m.IsDeleted).Select(m => (Guid?)m.TournamentId).FirstOrDefaultAsync();
            if (tournamentId == null) return Res(404, "Trận đấu không tồn tại.");
            await using var tx = await _context.Database.BeginTransactionAsync();
            await LockTournamentAsync(tournamentId.Value);
            var tour = await _context.Tournaments.FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);
            var error = ManageError(tour, actorId, isAdmin);
            if (error != null) return error;
            if (tour!.Status != TournamentStatus.IN_PROGRESS || tour.AutoRunMode == null) return Res(400, "Hãy bật điều phối sân cho giải trước khi gọi trận.");
            var st = await LoadAutoRunAsync(tour, DateTimeOffset.UtcNow);
            await LockCourtsAsync(st.Courts.Select(c => c.CourtId));
            var match = st.Matches.First(m => m.Id == matchId);
            if (match.Status == "FINISHED") return Res(400, "Trận đấu đã kết thúc.");
            if (IsOnCourt(match)) return Res(400, "Trận đã được gọi ra sân.");
            if (match.Participant1Id == null || match.Participant2Id == null) return Res(400, "Trận chưa đủ 2 bên, chưa gọi được.");

            CourtTime? court;
            if (courtId.HasValue)
            {
                court = st.Courts.FirstOrDefault(c => c.CourtId == courtId);
                if (court == null) return Res(400, "Sân này không nằm trong các sân đang giữ cho giải.");
                var closed = CourtClosedReason(st, court);
                if (closed != null) return Res(400, closed + ".");
            }
            else court = st.Courts.Where(c => CourtClosedReason(st, c) == null).OrderByDescending(c => c.CourtId == match.CourtSlot?.CourtId).FirstOrDefault();
            if (court == null) return Res(400, "Không còn sân trống đủ giờ cho trận này.");
            var ready = CheckReady(st, match, court.FacilityId);
            if (ready.Error != null) return Res(400, ready.Error + ".");

            var called = await CallCoreAsync(st, match, court);
            await tx.CommitAsync();
            await AnnounceCallAsync(tour, called);
            return Res(200, $"Đã gọi trận ra {court.CourtName}, bắt đầu lúc {VietnamTime.Format(called.Start)}." + (ready.Wait == null ? "" : $" Lưu ý: {ready.Wait}."), new
            { matchId, courtId = court.CourtId, courtName = court.CourtName, startTime = called.Start, endTime = st.CallEnd, warning = ready.Wait });
        }

        /// <summary>Thu hồi lượt gọi (trận chưa bắt đầu): trận về hàng chờ, sân trống cho trận khác; Auto-Run không gọi lại trong holdMinutes phút</summary>
        public async Task<ApiResponse<object?>> UncallMatchAsync(Guid actorId, Guid matchId, int? holdMinutes = null, bool isAdmin = false)
        {
            var match = await _context.BracketMatches.Include(m => m.Tournament).Include(m => m.CourtSlot).FirstOrDefaultAsync(m => m.Id == matchId && !m.IsDeleted);
            if (match == null) return Res(404, "Trận đấu không tồn tại.");
            var error = ManageError(match.Tournament, actorId, isAdmin);
            if (error != null) return error;
            if (holdMinutes is < 0 or > MaxBreakMinutes) return Res(400, $"Số phút tạm hoãn phải từ 0 đến {MaxBreakMinutes}.");
            await using var tx = await _context.Database.BeginTransactionAsync();
            await LockTournamentAsync(match.TournamentId);
            await _context.Entry(match).ReloadAsync();
            if (match.Status != "SCHEDULED" || match.StartedAt != null) return Res(400, "Trận đã bắt đầu hoặc đã có kết quả, không thu hồi được.");
            if (match.CalledAt == null) return Res(400, "Trận chưa được gọi ra sân.");
            await KeepPrivateSlotAsync(match.TournamentId, match.CourtSlotId);
            match.PlannedStartTime ??= match.EffectiveStart;
            ClearCourt(match);
            match.CalledAt = null;
            match.AutoRunHoldUntil = DateTimeOffset.UtcNow.AddMinutes(holdMinutes ?? DefaultHoldMinutes);
            await _context.SaveChangesAsync();
            await tx.CommitAsync();
            AutoRunSignal.Wake();
            await NotifyTournamentAsync(await GetParticipantUserIdsAsync(new[] { match.Participant1Id!.Value, match.Participant2Id!.Value }), "Trận đấu tạm hoãn",
                $"{match.Tournament.Name} - {match.RoundName}: Ban tổ chức tạm hoãn trận, bạn sẽ được mời ra sân lại sau.", match.TournamentId, match.Id);
            return Res(200, "Đã đưa trận về hàng chờ.", new { matchId, holdUntil = match.AutoRunHoldUntil });
        }

        /// <summary>Trọng tài của trận / Ban tổ chức bấm bắt đầu trận (tính giờ thực tế, độ trễ)</summary>
        public async Task<ApiResponse<object?>> StartMatchAsync(Guid actorId, Guid matchId, bool isAdmin = false)
        {
            var match = await _context.BracketMatches.Include(m => m.Tournament).FirstOrDefaultAsync(m => m.Id == matchId && !m.IsDeleted);
            var error = await LiveScoreErrorAsync(match, actorId, isAdmin);
            if (error != null) return error;
            if (match!.StartedAt != null) return Res(400, "Trận đã bắt đầu.");
            MarkStarted(match, DateTimeOffset.UtcNow);
            await _context.SaveChangesAsync();
            PublishStarted(match);
            return Res(200, "Trận đã bắt đầu.", new { matchId, startedAt = match.StartedAt });
        }

        private static void MarkStarted(BracketMatch match, DateTimeOffset now)
        {
            match.StartedAt = now;
            match.CalledAt ??= now;
        }

        private void PublishStarted(BracketMatch match) =>
            _live.Publish(match.TournamentId, TournamentLiveEvents.MatchStarted, new { tournamentId = match.TournamentId, matchId = match.Id, roundName = match.RoundName, startedAt = match.StartedAt });

        /// <summary>Ghi điểm trực tiếp / bấm bắt đầu: trận đủ 2 bên, chưa có kết quả, người ghi là Ban tổ chức / trọng tài của trận / Admin</summary>
        private async Task<ApiResponse<object?>?> LiveScoreErrorAsync(BracketMatch? match, Guid actorId, bool isAdmin)
        {
            if (match == null) return Res(404, "Trận đấu không tồn tại.");
            if (!isAdmin && !await CanScoreAsync(match, actorId)) return Res(403, "Chỉ Ban tổ chức và trọng tài được phân công trận này mới được ghi điểm.");
            if (match.Tournament.Status != TournamentStatus.IN_PROGRESS) return Res(400, "Giải đấu không ở trạng thái đang diễn ra.");
            if (match.Tournament.IsLocked && !isAdmin) return Res(403, "Giải đấu đang bị Quản trị viên tạm khóa.");
            if (match.Participant1Id == null || match.Participant2Id == null) return Res(400, "Trận chưa đủ 2 bên.");
            return match.Status == "SCHEDULED" ? null : Res(400, match.Status == "FINISHED" ? "Trận đấu đã kết thúc." : "Trận đang chờ xác nhận tỉ số 2 bên tự báo, không ghi điểm trực tiếp được.");
        }

        /// <summary>Trận vừa có kết quả lần đầu: báo sân trống và đánh thức job điều phối</summary>
        private async Task OnCourtFreedAsync(BracketMatch match)
        {
            var court = await _context.CourtSlots.AsNoTracking().Where(s => s.Id == match.CourtSlotId).Select(s => new { s.CourtId, s.Court.Name }).FirstOrDefaultAsync();
            _live.Publish(match.TournamentId, TournamentLiveEvents.CourtFreed, new { tournamentId = match.TournamentId, matchId = match.Id, winnerId = match.WinnerId, courtId = court?.CourtId, courtName = court?.Name });
            if (match.Tournament.AutoRunMode != null) AutoRunSignal.Wake();
        }

        /// <summary>Giải ai cũng xem được: đã duyệt, không khóa, không phải giải nội bộ</summary>
        public Task<bool> IsPublicTournamentAsync(Guid tournamentId) => _context.Tournaments.AnyAsync(t => t.Id == tournamentId && !t.IsDeleted && !t.IsLocked
            && t.ApprovalStatus == TournamentApprovalStatuses.Approved && t.Purpose != TournamentPurposes.Internal);
    }
}
