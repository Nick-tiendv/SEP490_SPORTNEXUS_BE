using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>
    /// Lịch thi đấu tính theo con người (tài khoản) trên mọi giải: 1 người đăng ký nhiều giải / nhiều nội dung vẫn được nhận ra là 1 người.
    /// Dùng chung cho xếp lịch tay, xếp lịch tự động, danh sách xung đột và tự điều phối sân
    /// </summary>
    public static class PlayerSchedule
    {
        /// <summary>1 trận của 1 người. Trận chưa xong: khung giờ hiện tại; trận đã xong: kết thúc = lúc nhập kết quả</summary>
        public sealed record Row(Guid UserId, string UserName, Guid MatchId, Guid TournamentId, string TournamentName, string RoundName,
            DateTimeOffset Start, DateTimeOffset End, Guid FacilityId, bool Finished, DateTimeOffset? CalledAt, DateTimeOffset? StartedAt)
        {
            public string Label => $"{RoundName} - {TournamentName}";
        }

        /// <summary>Tài khoản thi đấu của từng bên: đấu thủ đơn = chính người đó, đội = mọi thành viên đã được đăng ký vào giải</summary>
        public static async Task<Dictionary<Guid, List<Guid>>> SidePlayersAsync(ApplicationDbContext context, IEnumerable<Guid> participantIds)
        {
            var ids = participantIds.Distinct().ToList();
            var sides = await context.TournamentParticipants.AsNoTracking().Where(p => ids.Contains(p.Id))
                .Select(p => new { p.Id, p.TournamentId, p.TeamId, p.UserId }).ToListAsync();
            var teamIds = sides.Where(s => s.TeamId.HasValue).Select(s => s.TeamId!.Value).Distinct().ToList();
            var tourIds = sides.Select(s => s.TournamentId).Distinct().ToList();
            var members = teamIds.Count == 0 ? new() : (await context.TournamentParticipants.AsNoTracking()
                    .Where(p => !p.IsDeleted && p.UserId != null && p.TeamId != null && teamIds.Contains(p.TeamId.Value) && tourIds.Contains(p.TournamentId))
                    .Select(p => new { p.TournamentId, TeamId = p.TeamId!.Value, UserId = p.UserId!.Value }).ToListAsync())
                .GroupBy(p => (p.TournamentId, p.TeamId)).ToDictionary(g => g.Key, g => g.Select(x => x.UserId).Distinct().ToList());
            return sides.ToDictionary(s => s.Id, s => s.TeamId.HasValue
                ? members.GetValueOrDefault((s.TournamentId, s.TeamId.Value)) ?? new List<Guid>()
                : s.UserId.HasValue ? new List<Guid> { s.UserId.Value } : new List<Guid>());
        }

        /// <summary>
        /// Các trận đã xếp giờ chưa xong ở mọi giải đang diễn ra, và các trận vừa xong trong 1 ngày (để tính giờ nghỉ), của những người này
        /// </summary>
        public static async Task<List<Row>> LoadAsync(ApplicationDbContext context, IEnumerable<Guid> userIds)
        {
            var users = userIds.Distinct().ToList();
            if (users.Count == 0) return new();
            var since = DateTimeOffset.UtcNow.AddDays(-1);
            var entries = await context.TournamentParticipants.AsNoTracking()
                .Where(p => !p.IsDeleted && p.UserId != null && users.Contains(p.UserId.Value) && !p.Tournament.IsDeleted
                    && (p.Tournament.Status == TournamentStatus.IN_PROGRESS || p.Tournament.Status == TournamentStatus.FINISHED))
                .Select(p => new { p.Id, p.TournamentId, p.TeamId, UserId = p.UserId!.Value, UserName = p.User!.FullName }).ToListAsync();
            if (entries.Count == 0) return new();

            // Trận của đội chỉ ghi 1 dòng đại diện: tìm theo mọi dòng của đội trong giải đó
            var teamIds = entries.Where(e => e.TeamId.HasValue).Select(e => e.TeamId!.Value).Distinct().ToList();
            var tourIds = entries.Select(e => e.TournamentId).Distinct().ToList();
            var ownIds = entries.Where(e => !e.TeamId.HasValue).Select(e => e.Id).ToList();
            var sideRows = await context.TournamentParticipants.AsNoTracking()
                .Where(p => tourIds.Contains(p.TournamentId) && (ownIds.Contains(p.Id) || (p.TeamId != null && teamIds.Contains(p.TeamId.Value))))
                .Select(p => new { p.Id, p.TournamentId, p.TeamId }).ToListAsync();
            var usersOf = sideRows.ToDictionary(s => s.Id, s => entries
                .Where(e => s.TeamId.HasValue ? e.TournamentId == s.TournamentId && e.TeamId == s.TeamId : e.Id == s.Id).ToList());
            var sideIds = sideRows.Select(s => s.Id).ToList();

            var matches = await context.BracketMatches.AsNoTracking()
                .Where(m => !m.IsDeleted
                    && ((m.Participant1Id != null && sideIds.Contains(m.Participant1Id.Value)) || (m.Participant2Id != null && sideIds.Contains(m.Participant2Id.Value)))
                    && (m.Status == "FINISHED" ? m.FinishedAt > since : m.CourtSlot != null && m.Tournament.Status == TournamentStatus.IN_PROGRESS))
                .Select(m => new
                {
                    m.Id, m.TournamentId, TournamentName = m.Tournament.Name, m.RoundName, m.Status, m.FinishedAt, m.CalledAt, m.StartedAt, m.Participant1Id, m.Participant2Id,
                    Start = m.CourtSlot == null ? (DateTimeOffset?)null : m.StartTime ?? m.CourtSlot.StartTime,
                    End = m.CourtSlot == null ? (DateTimeOffset?)null : m.EndTime ?? m.CourtSlot.EndTime,
                    FacilityId = m.CourtSlot == null ? m.Tournament.FacilityId : m.CourtSlot.Court.FacilityId
                }).ToListAsync();

            var now = DateTimeOffset.UtcNow;
            return matches.SelectMany(m =>
            {
                bool finished = m.Status == "FINISHED";
                var start = finished ? m.StartedAt ?? (m.Start < m.FinishedAt ? m.Start!.Value : m.FinishedAt!.Value) : m.Start!.Value;
                // Trận đã tới giờ mà chưa có kết quả thì người đó vẫn đang bận, dù đã qua giờ kết thúc dự kiến
                var end = finished ? m.FinishedAt!.Value : m.Start <= now && m.End < now ? now : m.End!.Value;
                return new[] { m.Participant1Id, m.Participant2Id }.Where(id => id.HasValue && usersOf.ContainsKey(id.Value))
                    .SelectMany(id => usersOf[id!.Value])
                    .Select(u => new Row(u.UserId, u.UserName, m.Id, m.TournamentId, m.TournamentName, m.RoundName, start, end, m.FacilityId, finished, m.CalledAt, m.StartedAt));
            }).DistinctBy(r => (r.UserId, r.MatchId)).ToList();
        }
    }

    /// <summary>Thời gian di chuyển giữa các cơ sở, tính từ tọa độ (đường chim bay × 1,3) và tốc độ Admin đặt. Thiếu tọa độ / cùng cơ sở = 0</summary>
    public sealed class TravelTimes
    {
        private const double RoadFactor = 1.3;
        private readonly Dictionary<Guid, (double Lat, double Lng)> _locations;
        private TravelTimes(Dictionary<Guid, (double, double)> locations) { _locations = locations; }

        public static async Task<TravelTimes> LoadAsync(ApplicationDbContext context, IEnumerable<Guid> facilityIds)
        {
            var ids = facilityIds.Distinct().ToList();
            // Mọi trận cùng 1 cơ sở: khỏi đọc tọa độ
            if (ids.Count < 2) return new TravelTimes(new());
            var rows = await context.Facilities.AsNoTracking().Where(f => ids.Contains(f.Id) && f.Location != null).Select(f => new { f.Id, f.Location }).ToListAsync();
            return new TravelTimes(rows.ToDictionary(r => r.Id, r => (r.Location!.Y, r.Location.X)));
        }

        public double? DistanceKm(Guid a, Guid b)
        {
            if (a == b) return 0;
            if (!_locations.TryGetValue(a, out var p) || !_locations.TryGetValue(b, out var q)) return null;
            double Rad(double d) => d * Math.PI / 180;
            double dLat = Rad(q.Lat - p.Lat), dLng = Rad(q.Lng - p.Lng);
            double h = Math.Pow(Math.Sin(dLat / 2), 2) + Math.Cos(Rad(p.Lat)) * Math.Cos(Rad(q.Lat)) * Math.Pow(Math.Sin(dLng / 2), 2);
            return 2 * 6371 * Math.Asin(Math.Min(1, Math.Sqrt(h)));
        }

        /// <summary>Quãng đường đi ước tính, km; null = thiếu tọa độ</summary>
        public double? RoadKm(Guid a, Guid b) => DistanceKm(a, b) * RoadFactor;

        public TimeSpan Between(Guid a, Guid b) =>
            TimeSpan.FromMinutes(Math.Ceiling((RoadKm(a, b) ?? 0) / TournamentRules.TravelSpeedKmh * 60));
    }
}
