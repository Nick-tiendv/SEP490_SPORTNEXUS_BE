using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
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
    /// Điểm danh giải theo từng trận: mã QR của từng trận trên vé (TM-...), trạng thái điểm danh từng trận của vé
    /// và có mặt của 2 bên trong trận (cho Ban tổ chức / nhân sự điểm danh)
    /// </summary>
    internal static class TournamentMatchTickets
    {
        /// <summary>1 vé giải (1 dòng người tham gia; thành viên đội mỗi người 1 vé)</summary>
        internal sealed record TicketOwner(Guid ParticipantId, Guid TournamentId, Guid? TeamId, string? QrCode, PaymentStatus PaymentStatus, TournamentStatus TournamentStatus);

        /// <summary>
        /// Các trận đã đủ 2 bên của đấu thủ / đội trên từng vé (theo participantId), sắp theo giờ (chưa xếp ca nằm cuối).
        /// Mỗi trận 1 mã QR riêng; mã null khi trận đã xong, giải bị hủy hoặc vé chưa / không còn thanh toán
        /// </summary>
        internal static async Task<Dictionary<Guid, List<MyTicketMatchResponse>>> LoadAsync(ApplicationDbContext context, IReadOnlyCollection<TicketOwner> owners, string signingKey)
        {
            var result = owners.Select(o => o.ParticipantId).Distinct().ToDictionary(id => id, _ => new List<MyTicketMatchResponse>());
            if (owners.Count == 0) return result;

            var tourIds = owners.Select(o => o.TournamentId).Distinct().ToList();
            var rows = await context.TournamentParticipants.AsNoTracking()
                .Where(x => tourIds.Contains(x.TournamentId) && !x.IsDeleted).Select(x => new { x.Id, x.TournamentId, x.TeamId }).ToListAsync();
            var matches = await context.BracketMatches.AsNoTracking()
                .Where(m => tourIds.Contains(m.TournamentId) && !m.IsDeleted && m.Participant1Id != null && m.Participant2Id != null)
                .Select(m => new
                {
                    m.Id, m.TournamentId, m.RoundName, m.GroupName, m.Status, P1 = m.Participant1Id!.Value, P2 = m.Participant2Id!.Value,
                    P1Name = m.Participant1!.Team != null ? m.Participant1.Team.Name : m.Participant1.User!.FullName,
                    P2Name = m.Participant2!.Team != null ? m.Participant2.Team.Name : m.Participant2.User!.FullName,
                    Court = m.CourtSlot != null ? m.CourtSlot.Court.Name : null, Facility = m.CourtSlot != null ? m.CourtSlot.Court.Facility.Name : null,
                    Start = m.CourtSlot != null ? (DateTimeOffset?)(m.StartTime ?? m.CourtSlot.StartTime) : null,
                    End = m.CourtSlot != null ? (DateTimeOffset?)(m.EndTime ?? m.CourtSlot.EndTime) : null
                }).ToListAsync();
            var ownerIds = result.Keys.ToList();
            var checkIns = (await context.CheckInLogs.AsNoTracking()
                    .Where(c => !c.IsDeleted && c.BracketMatchId != null && c.TournamentParticipantId != null && ownerIds.Contains(c.TournamentParticipantId.Value))
                    .Select(c => new { Pid = c.TournamentParticipantId!.Value, Mid = c.BracketMatchId!.Value }).ToListAsync())
                .Select(x => (x.Pid, x.Mid)).ToHashSet();

            foreach (var o in owners)
            {
                var side = rows.Where(r => r.TournamentId == o.TournamentId && (r.Id == o.ParticipantId || (o.TeamId != null && r.TeamId == o.TeamId)))
                    .Select(r => r.Id).ToHashSet();
                bool usable = o.QrCode != null && o.PaymentStatus is PaymentStatus.PAID or PaymentStatus.CHECKED_IN;
                result[o.ParticipantId] = matches.Where(m => m.TournamentId == o.TournamentId && (side.Contains(m.P1) || side.Contains(m.P2)))
                    .OrderBy(m => m.Start ?? DateTimeOffset.MaxValue)
                    .Select(m =>
                    {
                        bool checkedIn = checkIns.Contains((o.ParticipantId, m.Id));
                        var status = o.TournamentStatus == TournamentStatus.CANCELLED ? "CANCELLED" : m.Status == "FINISHED" ? "FINISHED" : checkedIn ? "CHECKED_IN" : "ACTIVE";
                        return new MyTicketMatchResponse
                        {
                            MatchId = m.Id, RoundName = m.RoundName, GroupName = m.GroupName, OpponentName = side.Contains(m.P1) ? m.P2Name : m.P1Name,
                            CourtName = m.Court, FacilityName = m.Facility, StartTime = m.Start == null ? null : VietnamTime.ToVietnam(m.Start.Value),
                            EndTime = m.End == null ? null : VietnamTime.ToVietnam(m.End.Value),
                            QrCode = usable && status is "ACTIVE" or "CHECKED_IN" ? QrTokens.MatchTicket(m.Id, o.ParticipantId, o.QrCode!, signingKey) : null,
                            IsCheckedIn = checkedIn, Status = status
                        };
                    }).ToList();
            }
            return result;
        }

        /// <summary>
        /// Vé đã điểm danh trận hiện tại (trận chưa xong sớm nhất đã xếp ca). Dùng cho cờ isCheckedIn của vé giải:
        /// làm mờ mã khi đã điểm danh trận đang tới, trận đó xong thì mã dùng lại được cho trận sau
        /// </summary>
        internal static bool CurrentMatchCheckedIn(IEnumerable<MyTicketMatchResponse> matches) =>
            matches.Where(m => m.StartTime != null && m.Status is "ACTIVE" or "CHECKED_IN").OrderBy(m => m.StartTime).FirstOrDefault()?.IsCheckedIn ?? false;

        /// <summary>2 bên của 1 trận (dòng đại diện và đội nếu là giải đội)</summary>
        /// <param name="MinPresent">Số thành viên tối thiểu của đội phải điểm danh (theo thể thức của giải, mặc định 1)</param>
        internal sealed record MatchSides(Guid MatchId, Guid? P1, Guid? P1Team, Guid? P2, Guid? P2Team, int MinPresent = 1);

        /// <summary>Có mặt của từng bên trong trận: đấu thủ đơn đã điểm danh trận, hoặc đội có đủ MinPresent thành viên đã điểm danh trận</summary>
        internal static async Task<Dictionary<Guid, (bool P1, bool P2)>> PresenceAsync(ApplicationDbContext context, IReadOnlyCollection<MatchSides> matches)
        {
            var ids = matches.Select(m => m.MatchId).Distinct().ToList();
            if (ids.Count == 0) return new();
            var logs = await context.CheckInLogs.AsNoTracking()
                .Where(c => !c.IsDeleted && c.BracketMatchId != null && ids.Contains(c.BracketMatchId.Value) && c.TournamentParticipantId != null)
                .Select(c => new { Mid = c.BracketMatchId!.Value, Pid = c.TournamentParticipantId!.Value, c.TournamentParticipant!.TeamId }).ToListAsync();
            static bool Present(Guid? side, Guid? team, Guid pid, Guid? logTeam) =>
                side.HasValue && (pid == side.Value || (team.HasValue && logTeam == team));
            return matches.GroupBy(m => m.MatchId).ToDictionary(g => g.Key, g =>
            {
                var m = g.First();
                var mine = logs.Where(l => l.Mid == m.MatchId).ToList();
                bool SidePresent(Guid? side, Guid? team)
                {
                    int count = mine.Where(l => Present(side, team, l.Pid, l.TeamId)).Select(l => l.Pid).Distinct().Count();
                    return count >= (team.HasValue ? Math.Max(1, m.MinPresent) : 1);
                }
                return (SidePresent(m.P1, m.P1Team), SidePresent(m.P2, m.P2Team));
            });
        }
    }
}
