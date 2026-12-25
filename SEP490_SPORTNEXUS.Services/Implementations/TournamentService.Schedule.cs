using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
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
    /// Ràng buộc lịch thi đấu: trùng giờ và giờ nghỉ tính theo tài khoản trên mọi giải (PlayerSchedule), thời gian di chuyển giữa 2 cơ sở,
    /// xếp trận vào chỗ trống sớm nhất, chọn trọng tài đều việc và không dính xung đột lợi ích, danh sách xung đột, sức chứa sân
    /// </summary>
    public partial class TournamentService
    {
        private const string ConflictError = "ERROR", ConflictWarning = "WARNING";

        private sealed record PlacedMatch(BracketMatch Match, DateTimeOffset Start, DateTimeOffset End);
        private sealed record UsableSlot(Guid Id, Guid CourtId, Guid FacilityId, string CourtName, DateTimeOffset Start, DateTimeOffset End);
        /// <summary>Giờ dùng được của 1 sân: các ca liền nhau đã gộp</summary>
        private sealed record CourtTime(Guid CourtId, Guid FacilityId, string CourtName, List<(DateTimeOffset Start, DateTimeOffset End)> Segments)
        {
            public bool Covers(DateTimeOffset start, DateTimeOffset end) => Segments.Any(s => s.Start <= start && end <= s.End);
        }

        /// <summary>Cơ sở giải được dùng: cơ sở chính, hoặc cơ sở phụ chủ sân đã đồng ý</summary>
        private async Task<bool> IsTournamentFacilityAsync(Tournament tour, Guid facilityId) => facilityId == tour.FacilityId
            || await _context.TournamentFacilities.AnyAsync(f => f.TournamentId == tour.Id && f.FacilityId == facilityId && !f.IsDeleted && f.Status == TournamentFacilityStatuses.Approved);

        /// <summary>Ca giải dùng được (sân đang hoạt động) còn giờ sau mốc from, và giờ dùng được gộp theo sân</summary>
        private async Task<(List<UsableSlot> Slots, List<CourtTime> Courts)> UsableCourtTimeAsync(Tournament tour, DateTimeOffset from)
        {
            var closed = tour.ClosedCourtIds;
            var slots = await MatchUsableSlots(tour).Where(s => s.EndTime > from && s.Court.Status == CourtStatuses.Active && !closed.Contains(s.CourtId))
                .OrderBy(s => s.StartTime).ThenBy(s => s.CourtId)
                .Select(s => new UsableSlot(s.Id, s.CourtId, s.Court.FacilityId, s.Court.Name, s.StartTime, s.EndTime)).ToListAsync();
            var courts = slots.GroupBy(s => s.CourtId).Select(g =>
            {
                var list = new List<(DateTimeOffset Start, DateTimeOffset End)>();
                foreach (var s in g)
                {
                    if (list.Count > 0 && s.Start <= list[^1].End) list[^1] = (list[^1].Start, s.End > list[^1].End ? s.End : list[^1].End);
                    else list.Add((s.Start, s.End));
                }
                return new CourtTime(g.Key, g.First().FacilityId, g.First().CourtName, list);
            }).ToList();
            return (slots, courts);
        }

        /// <summary>
        /// Xếp các trận chưa có giờ vào chỗ trống sớm nhất từ mốc from (chưa SaveChanges). matchMinutes = null: mỗi trận chiếm trọn 1 ca.
        /// Không trùng trận khác trên sân (mọi giải); mỗi người nghỉ tối thiểu minRest, khác cơ sở thì cộng thời gian di chuyển.
        /// Trận vòng sau chưa đủ 2 bên: đặt giờ dự kiến sau khi các trận nhánh dưới (trong allMatches) xong và nghỉ đủ
        /// </summary>
        private async Task<List<PlacedMatch>> PlaceMatchesAsync(Tournament tour, List<BracketMatch> allMatches, List<BracketMatch> pending,
            int? matchMinutes, DateTimeOffset from, TimeSpan gap, TimeSpan minRest, Guid? exceptCourtId = null)
        {
            var (slots, courts) = await UsableCourtTimeAsync(tour, from);
            slots = slots.Where(s => s.CourtId != exceptCourtId).ToList();
            courts = courts.Where(c => c.CourtId != exceptCourtId).ToList();
            var pendingIds = pending.Select(m => m.Id).ToHashSet();

            // Khung giờ đang bị trận chưa kết thúc chiếm trên từng sân (mọi giải, theo giờ thực tế của trận)
            var courtIds = courts.Select(c => c.CourtId).ToList();
            var courtBusy = (await _context.BracketMatches.AsNoTracking()
                    .Where(m => !m.IsDeleted && m.Status != "FINISHED" && m.CourtSlot != null && courtIds.Contains(m.CourtSlot.CourtId) && !pendingIds.Contains(m.Id)
                        && !m.Tournament.IsDeleted && m.Tournament.Status != TournamentStatus.FINISHED && m.Tournament.Status != TournamentStatus.CANCELLED)
                    .Select(m => new { m.CourtSlot!.CourtId, Start = m.StartTime ?? m.CourtSlot.StartTime, End = m.EndTime ?? m.CourtSlot.EndTime })
                    .ToListAsync())
                .GroupBy(x => x.CourtId).ToDictionary(g => g.Key, g => g.Select(x => (x.Start, x.End)).ToList());
            List<(DateTimeOffset Start, DateTimeOffset End)> BusyOf(Guid courtId) =>
                courtBusy.TryGetValue(courtId, out var l) ? l : courtBusy[courtId] = new();

            // Lịch của từng người trên mọi giải
            var sides = pending.SelectMany(m => new[] { m.Participant1Id, m.Participant2Id }).Where(x => x.HasValue).Select(x => x!.Value);
            var players = await PlayerSchedule.SidePlayersAsync(_context, sides);
            var rows = (await PlayerSchedule.LoadAsync(_context, players.Values.SelectMany(x => x))).Where(r => !pendingIds.Contains(r.MatchId)).ToList();
            var busy = rows.GroupBy(r => r.UserId).ToDictionary(g => g.Key, g => g.Select(r => (r.Start, r.End, r.FacilityId)).ToList());
            var travel = await TravelTimes.LoadAsync(_context, courts.Select(c => c.FacilityId).Concat(rows.Select(r => r.FacilityId)));
            List<Guid> PlayersOf(BracketMatch m) => new[] { m.Participant1Id, m.Participant2Id }.Where(x => x.HasValue)
                .SelectMany(x => players.GetValueOrDefault(x!.Value) ?? new()).ToList();
            void Mark(List<Guid> users, Guid facilityId, DateTimeOffset s, DateTimeOffset e)
            {
                foreach (var u in users) { if (!busy.TryGetValue(u, out var l)) busy[u] = l = new(); l.Add((s, e, facilityId)); }
            }
            // Có người bận trong [s, e) tính cả giờ nghỉ và di chuyển: trả về giờ sớm nhất người đó rảnh trở lại, null = rảnh cả
            DateTimeOffset? PlayersBusyUntil(List<Guid> users, Guid facilityId, DateTimeOffset s, DateTimeOffset e) =>
                users.Where(busy.ContainsKey).SelectMany(u => busy[u]).Select(x => (x.Start, x.End, Need: minRest + travel.Between(x.FacilityId, facilityId)))
                    .Where(x => x.End + x.Need > s && e + x.Need > x.Start).Select(x => (DateTimeOffset?)(x.End + x.Need)).Max();

            // Trận nhánh dưới của 1 bên chưa xác định: trận sau không sớm hơn giờ xong của trận đó + nghỉ. null = nhánh dưới chưa có giờ, chưa xếp được
            var byIndex = allMatches.Where(m => m.Stage == BracketStages.Knockout).ToDictionary(m => m.MatchIndex);
            DateTimeOffset? NotBefore(BracketMatch m)
            {
                var earliest = from;
                foreach (var (known, childIndex) in new[] { (m.Participant1Id.HasValue, m.MatchIndex * 2), (m.Participant2Id.HasValue, m.MatchIndex * 2 + 1) })
                {
                    if (known) continue;
                    if (!byIndex.TryGetValue(childIndex, out var child) || child.EffectiveEnd == null) return null;
                    if (child.EffectiveEnd.Value + minRest > earliest) earliest = child.EffectiveEnd.Value + minRest;
                }
                return earliest;
            }

            var placed = new List<PlacedMatch>();
            var duration = TimeSpan.FromMinutes(matchMinutes ?? 0);
            foreach (var m in pending)
            {
                if (NotBefore(m) is not DateTimeOffset earliest) continue;
                var users = PlayersOf(m);
                (CourtTime Court, UsableSlot Slot, DateTimeOffset Start, DateTimeOffset End)? best = null;
                if (matchMinutes == null)
                {
                    var slot = slots.FirstOrDefault(s => s.Start >= earliest && !BusyOf(s.CourtId).Any(b => b.Start < s.End && s.Start < b.End)
                        && PlayersBusyUntil(users, s.FacilityId, s.Start, s.End) == null);
                    if (slot != null) best = (courts.First(c => c.CourtId == slot.CourtId), slot, slot.Start, slot.End);
                }
                else
                    foreach (var court in courts)
                        foreach (var seg in court.Segments)
                        {
                            var t = seg.Start > earliest ? seg.Start : earliest;
                            while (t + duration <= seg.End && (best == null || t < best.Value.Start))
                            {
                                var e = t + duration;
                                // Trận khác trên sân (tính cả giờ nghỉ trước / sau trận đó): dời tới sau giờ nghỉ
                                var courtClash = BusyOf(court.CourtId).Where(b => b.Start - gap < e && t < b.End + gap).Select(b => (DateTimeOffset?)(b.End + gap)).Max();
                                var next = new[] { courtClash, PlayersBusyUntil(users, court.FacilityId, t, e) }.Max();
                                if (next == null)
                                {
                                    best = (court, slots.First(s => s.CourtId == court.CourtId && s.Start <= t && t < s.End), t, e);
                                    break;
                                }
                                t = next.Value;
                            }
                        }
                if (best == null) continue;
                var (bestCourt, bestSlot, start, end) = best.Value;
                m.CourtSlotId = bestSlot.Id;
                m.StartTime = matchMinutes == null ? null : start;
                m.EndTime = matchMinutes == null ? null : end;
                if (matchMinutes != null) await AdoptCoveredSlotsAsync(tour.Id, bestCourt.CourtId, start, end);
                // Nạp ca để EffectiveEnd dùng được khi xếp vòng sau
                m.CourtSlot = await _context.CourtSlots.FindAsync(bestSlot.Id);
                BusyOf(bestCourt.CourtId).Add((start, end));
                Mark(users, bestCourt.FacilityId, start, end);
                placed.Add(new PlacedMatch(m, start, end));
            }
            return placed;
        }

        /// <summary>
        /// Phân trọng tài cho các trận vừa có giờ (chưa SaveChanges): rảnh trong giờ trận, không thi đấu cùng lúc, không cùng đội với bên nào;
        /// ưu tiên người ít phút bắt chính nhất, rồi ít trận nhất. Trận đã có trọng tài còn phù hợp thì giữ nguyên
        /// </summary>
        private async Task<(int Assigned, int Missing, int Referees)> AssignRefereesAsync(Tournament tour, List<PlacedMatch> placed)
        {
            var referees = await _context.TournamentStaffs.AsNoTracking().Where(s => s.TournamentId == tour.Id && s.Role == TournamentStaffRoles.Referee && !s.IsDeleted)
                .Select(s => new { s.Id, s.AccountId }).ToListAsync();
            if (referees.Count == 0 || placed.Count == 0) return (0, 0, referees.Count);
            var refIds = referees.Select(r => r.Id).ToList();
            var placedIds = placed.Select(p => p.Match.Id).ToHashSet();
            var current = await _context.MatchOfficials.Where(o => placedIds.Contains(o.BracketMatchId) && !o.IsDeleted).ToListAsync();
            // Trận đã gọi / đang đá mà chưa có kết quả: trọng tài còn bận dù đã qua giờ kết thúc dự kiến
            var busyUntil = DateTimeOffset.UtcNow.AddMinutes(TournamentRules.CallLeadMinutes + 2);
            var work = (await _context.MatchOfficials.AsNoTracking()
                    .Where(o => refIds.Contains(o.TournamentStaffId) && !o.IsDeleted && !o.BracketMatch.IsDeleted && !placedIds.Contains(o.BracketMatchId) && o.BracketMatch.CourtSlot != null)
                    .Select(o => new { o.TournamentStaffId, Start = o.BracketMatch.StartTime ?? o.BracketMatch.CourtSlot!.StartTime, End = o.BracketMatch.EndTime ?? o.BracketMatch.CourtSlot!.EndTime, Done = o.BracketMatch.Status == "FINISHED",
                        OnCourt = o.BracketMatch.CalledAt != null || o.BracketMatch.StartedAt != null })
                    .ToListAsync())
                .GroupBy(x => x.TournamentStaffId).ToDictionary(g => g.Key, g => g.Select(x => (x.Start, End: !x.Done && x.OnCourt && x.End < busyUntil ? busyUntil : x.End, x.Done)).ToList());
            List<(DateTimeOffset Start, DateTimeOffset End, bool Done)> WorkOf(Guid id) => work.TryGetValue(id, out var l) ? l : work[id] = new();

            var accounts = referees.Where(r => r.AccountId.HasValue).Select(r => r.AccountId!.Value).ToList();
            var interests = await RefereeInterestsAsync(accounts, placed.SelectMany(p => new[] { p.Match.Participant1Id, p.Match.Participant2Id }).Where(x => x.HasValue).Select(x => x!.Value));
            var playing = (await PlayerSchedule.LoadAsync(_context, accounts)).Where(r => !r.Finished && !placedIds.Contains(r.MatchId)).ToList();
            bool Fits(Guid staffId, Guid? accountId, PlacedMatch p) =>
                WorkOf(staffId).All(x => x.Done || x.End <= p.Start || p.End <= x.Start)
                && (accountId == null || (!playing.Any(r => r.UserId == accountId && r.Start < p.End && p.Start < r.End)
                    && !new[] { p.Match.Participant1Id, p.Match.Participant2Id }.Any(side => side.HasValue && interests.Contains((accountId.Value, side.Value)))));

            int assigned = 0, missing = 0;
            foreach (var p in placed)
            {
                var kept = current.Where(o => o.BracketMatchId == p.Match.Id).ToList();
                if (kept.Count > 0 && kept.All(o => referees.FirstOrDefault(r => r.Id == o.TournamentStaffId) is { } r && Fits(r.Id, r.AccountId, p)))
                {
                    foreach (var o in kept) WorkOf(o.TournamentStaffId).Add((p.Start, p.End, false));
                    continue;
                }
                var pick = referees.Where(r => Fits(r.Id, r.AccountId, p))
                    .OrderBy(r => WorkOf(r.Id).Sum(x => (x.End - x.Start).TotalMinutes)).ThenBy(r => WorkOf(r.Id).Count).FirstOrDefault();
                if (pick == null) { missing++; continue; }
                _context.MatchOfficials.RemoveRange(kept);
                _context.MatchOfficials.Add(new MatchOfficial { Id = Guid.NewGuid(), BracketMatchId = p.Match.Id, TournamentStaffId = pick.Id });
                WorkOf(pick.Id).Add((p.Start, p.End, false));
                assigned++;
            }
            return (assigned, missing, referees.Count);
        }

        /// <summary>Các cặp (tài khoản trọng tài, bên thi đấu) dính xung đột lợi ích: trọng tài thi đấu cho bên đó, hoặc cùng đội với người của bên đó</summary>
        private async Task<HashSet<(Guid AccountId, Guid ParticipantId)>> RefereeInterestsAsync(ICollection<Guid> accountIds, IEnumerable<Guid> participantIds)
        {
            var result = new HashSet<(Guid, Guid)>();
            if (accountIds.Count == 0) return result;
            var players = await PlayerSchedule.SidePlayersAsync(_context, participantIds);
            var users = accountIds.Concat(players.Values.SelectMany(x => x)).Distinct().ToList();
            var teams = (await _context.TeamMembers.AsNoTracking()
                    .Where(m => !m.IsDeleted && users.Contains(m.AccountId) && !m.Team.IsDeleted && !m.Team.IsAutoGenerated).Select(m => new { UserId = m.AccountId, m.TeamId }).ToListAsync())
                .ToLookup(x => x.UserId, x => x.TeamId);
            foreach (var account in accountIds)
                foreach (var (side, members) in players)
                    if (members.Contains(account) || members.Any(u => teams[u].Intersect(teams[account]).Any()))
                        result.Add((account, side));
            return result;
        }

        /// <summary>
        /// Người của trận có trận khác (mọi giải) chồng giờ [start, end) thì trả lỗi; nghỉ / di chuyển không đủ thì chỉ cảnh báo
        /// (Ban tổ chức xếp tay được quyền quyết định)
        /// </summary>
        private async Task<(string? Error, List<string> Warnings)> PlayerClashAsync(BracketMatch match, Guid facilityId, DateTimeOffset start, DateTimeOffset end)
        {
            var warnings = new List<string>();
            var sides = new[] { match.Participant1Id, match.Participant2Id }.Where(x => x.HasValue).Select(x => x!.Value).ToList();
            var players = await PlayerSchedule.SidePlayersAsync(_context, sides);
            var rows = (await PlayerSchedule.LoadAsync(_context, players.Values.SelectMany(x => x))).Where(r => r.MatchId != match.Id).ToList();
            var travel = await TravelTimes.LoadAsync(_context, rows.Select(r => r.FacilityId).Append(facilityId));
            var overlaps = new List<string>();
            foreach (var g in rows.GroupBy(r => r.MatchId))
            {
                var r = g.First();
                string names = string.Join(", ", g.Select(x => x.UserName).Distinct());
                if (!r.Finished && r.Start < end && start < r.End) { overlaps.Add($"{names} ({r.Label})"); continue; }
                var need = MinRestBetweenMatches + travel.Between(r.FacilityId, facilityId);
                var rest = r.End <= start ? start - r.End : r.Start - end;
                if (rest < need) warnings.Add(ShortRestMessage(names, rest, need, r.Label));
            }
            return (overlaps.Count == 0 ? null
                : $"Đấu thủ / đội của trận đã có trận khác trong khung {VietnamTime.Format(start)} - {VietnamTime.ToVietnam(end):HH:mm}: {string.Join("; ", overlaps)}.", warnings);
        }

        private static string ShortRestMessage(string names, TimeSpan rest, TimeSpan need, string otherMatch) =>
            $"{names} chỉ nghỉ {Math.Max(0, Math.Floor(rest.TotalMinutes)):0} phút so với trận {otherMatch}, cần tối thiểu {need.TotalMinutes:0} phút (gồm di chuyển nếu khác cơ sở)";

        /// <summary>Danh sách xung đột của lịch hiện tại (các trận chưa xong đã có giờ). FE tô đỏ ERROR, vàng WARNING; sửa giờ xong gọi lại để kiểm tra</summary>
        public async Task<ApiResponse<object?>> GetScheduleConflictsAsync(Guid actorId, Guid tournamentId, bool isAdmin = false)
        {
            var tour = await FindTournamentAsync(tournamentId);
            if (tour == null) return Res(404, "Giải đấu không tồn tại.");
            if (tour.OrganizerId != actorId && !isAdmin) return Res(403, "Bạn không có quyền quản lý giải đấu này.");
            var conflicts = await FindConflictsAsync(tour);
            int errors = conflicts.Count(c => c.Severity == ConflictError);
            return Res(200, conflicts.Count == 0 ? "Lịch không có xung đột." : $"Lịch có {errors} lỗi và {conflicts.Count - errors} cảnh báo.", conflicts);
        }

        private async Task<List<TournamentConflictResponse>> FindConflictsAsync(Tournament tour)
        {
            var all = await _context.BracketMatches.AsNoTracking().Include(m => m.CourtSlot).ThenInclude(s => s!.Court)
                .Where(m => m.TournamentId == tour.Id && !m.IsDeleted).ToListAsync();
            var matches = all.Where(m => m.Status != "FINISHED" && m.CourtSlot != null).OrderBy(m => m.EffectiveStart).ToList();
            var result = new List<TournamentConflictResponse>();
            if (matches.Count == 0) return result;
            void Add(string type, string severity, BracketMatch m, Guid? related, string message) => result.Add(new TournamentConflictResponse
            { Type = type, Severity = severity, MatchId = m.Id, RoundName = m.RoundName, RelatedMatchId = related, Message = message });

            // Người thi đấu: trùng giờ / nghỉ không đủ, kể cả với trận ở giải khác
            var sideIds = matches.SelectMany(m => new[] { m.Participant1Id, m.Participant2Id }).Where(x => x.HasValue).Select(x => x!.Value).ToList();
            var players = await PlayerSchedule.SidePlayersAsync(_context, sideIds);
            var rows = await PlayerSchedule.LoadAsync(_context, players.Values.SelectMany(x => x));
            var rowsOf = rows.ToLookup(r => r.UserId);
            var travel = await TravelTimes.LoadAsync(_context, rows.Select(r => r.FacilityId).Concat(matches.Select(m => m.CourtSlot!.Court.FacilityId)));
            var order = matches.Select((m, i) => (m.Id, i)).ToDictionary(x => x.Id, x => x.i);
            foreach (var m in matches)
            {
                var start = m.EffectiveStart!.Value; var end = m.EffectiveEnd!.Value;
                var users = new[] { m.Participant1Id, m.Participant2Id }.Where(x => x.HasValue).SelectMany(x => players.GetValueOrDefault(x!.Value) ?? new()).ToList();
                foreach (var g in users.SelectMany(u => rowsOf[u]).Where(r => r.MatchId != m.Id && !(order.TryGetValue(r.MatchId, out var i) && i < order[m.Id])).GroupBy(r => r.MatchId))
                {
                    var r = g.First();
                    string names = string.Join(", ", g.Select(x => x.UserName).Distinct());
                    if (!r.Finished && r.Start < end && start < r.End) { Add("PLAYER_OVERLAP", ConflictError, m, r.MatchId, $"{names} có 2 trận cùng giờ: {m.RoundName} và {r.Label}"); continue; }
                    var need = MinRestBetweenMatches + travel.Between(r.FacilityId, m.CourtSlot!.Court.FacilityId);
                    var rest = r.End <= start ? start - r.End : r.Start - end;
                    if (rest < need) Add("SHORT_REST", ConflictWarning, m, r.MatchId, ShortRestMessage(names, rest, need, r.Label));
                }
            }

            // Sân: 2 trận chồng giờ (mọi giải), ca không còn giữ cho giải / sân ngưng hoạt động
            var courtIds = matches.Select(m => m.CourtSlot!.CourtId).Distinct().ToList();
            var onCourts = await _context.BracketMatches.AsNoTracking()
                .Where(m => !m.IsDeleted && m.Status != "FINISHED" && m.CourtSlot != null && courtIds.Contains(m.CourtSlot.CourtId)
                    && !m.Tournament.IsDeleted && m.Tournament.Status == TournamentStatus.IN_PROGRESS)
                .Select(m => new { m.Id, m.CourtSlot!.CourtId, Label = m.RoundName + " - " + m.Tournament.Name, Start = m.StartTime ?? m.CourtSlot.StartTime, End = m.EndTime ?? m.CourtSlot.EndTime }).ToListAsync();
            var (_, usable) = await UsableCourtTimeAsync(tour, DateTimeOffset.MinValue);
            var usableOf = usable.ToDictionary(c => c.CourtId);
            foreach (var m in matches)
            {
                var start = m.EffectiveStart!.Value; var end = m.EffectiveEnd!.Value;
                foreach (var o in onCourts.Where(o => o.CourtId == m.CourtSlot!.CourtId && o.Id != m.Id && o.Start < end && start < o.End
                    && !(order.TryGetValue(o.Id, out var i) && i < order[m.Id])))
                    Add("COURT_OVERLAP", ConflictError, m, o.Id, $"{m.CourtSlot!.Court.Name} có 2 trận chồng giờ: {m.RoundName} và {o.Label}");
                if (!usableOf.TryGetValue(m.CourtSlot!.CourtId, out var court) || !court.Covers(start, end))
                    Add("COURT_NOT_HELD", ConflictError, m, null, $"{m.CourtSlot.Court.Name} không còn giữ cho giải hoặc đang ngưng hoạt động trong giờ trận {m.RoundName}");
            }

            // Vòng sau đá trước khi vòng trước xong
            var byIndex = all.Where(m => m.Stage == BracketStages.Knockout).ToDictionary(m => m.MatchIndex);
            foreach (var m in matches.Where(m => m.Stage == BracketStages.Knockout))
                foreach (var index in new[] { m.MatchIndex * 2, m.MatchIndex * 2 + 1 })
                    if (byIndex.TryGetValue(index, out var child) && child.Status != "FINISHED" && child.EffectiveEnd > m.EffectiveStart)
                        Add("ROUND_ORDER", ConflictError, m, child.Id, $"{m.RoundName} bắt đầu trước khi {child.RoundName} xong");

            // Trọng tài: 2 trận cùng giờ, cùng đội / đang thi đấu với 1 bên
            var matchIds = matches.Select(m => m.Id).ToList();
            var officials = await _context.MatchOfficials.AsNoTracking().Where(o => matchIds.Contains(o.BracketMatchId) && !o.IsDeleted && !o.Staff.IsDeleted)
                .Select(o => new { o.BracketMatchId, o.TournamentStaffId, o.Staff.FullName, o.Staff.AccountId }).ToListAsync();
            var interests = await RefereeInterestsAsync(officials.Where(o => o.AccountId.HasValue).Select(o => o.AccountId!.Value).Distinct().ToList(), sideIds);
            foreach (var m in matches)
                foreach (var o in officials.Where(o => o.BracketMatchId == m.Id))
                {
                    foreach (var other in matches.Where(x => order[x.Id] > order[m.Id] && x.EffectiveStart < m.EffectiveEnd && m.EffectiveStart < x.EffectiveEnd
                        && officials.Any(y => y.BracketMatchId == x.Id && y.TournamentStaffId == o.TournamentStaffId)))
                        Add("REFEREE_OVERLAP", ConflictError, m, other.Id, $"Trọng tài {o.FullName} được phân 2 trận cùng giờ: {m.RoundName} và {other.RoundName}");
                    if (o.AccountId.HasValue && new[] { m.Participant1Id, m.Participant2Id }.Any(s => s.HasValue && interests.Contains((o.AccountId.Value, s.Value))))
                        Add("REFEREE_CONFLICT", ConflictWarning, m, null, $"Trọng tài {o.FullName} cùng đội với 1 bên của trận {m.RoundName}");
                }
            return result;
        }

        /// <summary>
        /// So số trận cần đá với giờ sân giải đang giữ. competitors bỏ trống = số suất tối đa khi còn mở đăng ký, số đấu thủ thực tế khi đã chốt.
        /// Được xem: Ban tổ chức, chủ cơ sở, Admin (lúc duyệt giải)
        /// </summary>
        public async Task<ApiResponse<object?>> GetCapacityAsync(Guid actorId, Guid tournamentId, int? competitors = null, int? matchMinutes = null, string? format = null, bool isAdmin = false)
        {
            var tour = await _context.Tournaments.Include(t => t.Facility).FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);
            if (tour == null) return Res(404, "Giải đấu không tồn tại.");
            if (tour.OrganizerId != actorId && tour.Facility.OwnerId != actorId && !isAdmin) return Res(403, "Bạn không có quyền quản lý giải đấu này.");
            int n = competitors ?? (tour.Status == TournamentStatus.OPEN && tour.MaxParticipants > 0 ? tour.MaxParticipants : await CompetitorCountAsync(tour.Id));
            matchMinutes ??= SportFormatRules.Parse(tour.SportFormatJson)?.EstimatedMatchMinutes;
            var (_, courts) = await UsableCourtTimeAsync(tour, DateTimeOffset.MinValue);
            int held = (int)courts.Sum(c => c.Segments.Sum(s => (s.End - s.Start).TotalMinutes));
            // Giải đã sinh sơ đồ thì thể thức là Format; chưa sinh thì thể thức chốt lúc tạo (nếu có)
            return EstimateCapacity(n, matchMinutes, held, format ?? (tour.Status == TournamentStatus.OPEN ? tour.DefaultBracketFormat : tour.Format));
        }

        /// <summary>Tính sức chứa khi chưa có giải (màn tạo giải): số đấu thủ, phút / trận, tổng phút sân đang chọn</summary>
        public ApiResponse<object?> EstimateCapacity(int competitors, int? matchMinutes, int heldMinutes, string? format = null)
        {
            if (competitors is < 2 or > 1024) return Res(400, "Số đấu thủ / đội phải từ 2 đến 1024.");
            if (matchMinutes is not (>= MinMatchMinutes and <= MaxMatchMinutes)) return Res(400, $"Vui lòng nhập thời lượng mỗi trận (matchMinutes) từ {MinMatchMinutes} đến {MaxMatchMinutes} phút.");
            if (heldMinutes < 0) return Res(400, "Tổng phút sân không được âm.");
            var chosen = NormalizeFormat(format);
            if (chosen == "") return Res(400, "Thể thức chỉ nhận: KNOCKOUT, ROUND_ROBIN, GROUP_KNOCKOUT.");
            chosen ??= SuggestFormat(competitors);
            var formatError = ValidateFormat(chosen, competitors);
            if (formatError != null) return Res(400, formatError);

            int MatchCount(string f) => f switch
            {
                FormatRoundRobin => TournamentCapacity.RoundRobinMatches(competitors),
                FormatGroupKnockout => TournamentCapacity.GroupKnockoutMatches(competitors),
                _ => TournamentCapacity.KnockoutMatches(competitors)
            };
            int count = MatchCount(chosen), required = count * matchMinutes.Value, missing = Math.Max(0, required - heldMinutes);
            return Res(200, "Success", new TournamentCapacityResponse
            {
                Competitors = competitors, Format = chosen, MatchCount = count, MatchMinutes = matchMinutes.Value, RequiredMinutes = required,
                HeldMinutes = heldMinutes, Enough = missing == 0, MissingMinutes = missing,
                Message = $"Cần {count} trận × {matchMinutes} phút = {TournamentCapacity.Hours(required)} sân. Đang giữ {TournamentCapacity.Hours(heldMinutes)}"
                    + (missing == 0 ? ", đủ sân." : $", thiếu {TournamentCapacity.Hours(missing)}."),
                Alternatives = new[] { FormatKnockout, FormatRoundRobin, FormatGroupKnockout }.Where(f => f != chosen && ValidateFormat(f, competitors) == null)
                    .Select(f => new TournamentCapacityOption { Format = f, MatchCount = MatchCount(f), RequiredMinutes = MatchCount(f) * matchMinutes.Value, Enough = MatchCount(f) * matchMinutes.Value <= heldMinutes })
                    .OrderBy(o => o.RequiredMinutes).ToList()
            });
        }
    }
}
