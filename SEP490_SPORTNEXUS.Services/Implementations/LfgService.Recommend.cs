using Microsoft.Extensions.Logging;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Socials;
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
    /// Gợi ý kèo theo khảo sát người chơi + hành vi (không phát cho toàn hệ thống, không dùng Elo):
    /// - Người chơi xem danh sách kèo phù hợp nhất kèm lý do
    /// - Tạo kèo xong chỉ gửi thông báo cho tối đa 20 người phù hợp nhất
    /// </summary>
    public partial class LfgService
    {
        public const int RecommendNotifyLimit = 20;
        public const int RecommendNotifyMinScore = 50;
        private static readonly TimeSpan RecommendHorizon = TimeSpan.FromDays(30);

        private async Task<LfgMatchScore.PlayerInfo> LoadPlayerAsync(Guid userId)
        {
            var sports = await _context.UserSportProfiles.AsNoTracking().Where(p => p.UserId == userId && !p.IsDeleted)
                .ToDictionaryAsync(p => p.SportCategoryId, p => (p.SkillLevel, p.PreferredFormats));
            var free = (await _context.UserAvailabilities.AsNoTracking().Where(a => a.UserId == userId && !a.IsDeleted).ToListAsync())
                .Select(a => (a.DayOfWeek, a.StartTime, a.EndTime)).ToList();
            var pref = await _context.UserPreferences.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == userId && !p.IsDeleted);
            var played = (await _context.UserActivityLogs.AsNoTracking().Where(l => l.UserId == userId && l.FacilityId != null)
                .Select(l => l.FacilityId!.Value).Distinct().ToListAsync()).ToHashSet();
            return new LfgMatchScore.PlayerInfo(sports, free, pref?.Latitude, pref?.Longitude, pref?.RadiusKm, played);
        }

        private IQueryable<LfgMatchScore.CardInfo> CardInfos(IQueryable<LfgCard> cards) => cards.Select(c => new LfgMatchScore.CardInfo(
            c.Booking.CourtSlot.Court.CategoryId, c.SkillLevelTag, c.Booking.CourtSlot.StartTime, c.Booking.CourtSlot.EndTime,
            c.SideSize, c.Host.FairPlayScore, c.Booking.CourtSlot.Court.FacilityId, null));

        /// <summary>Kèo đang mở phù hợp nhất với người chơi (theo môn, trình độ, lịch rảnh, khoảng cách...), kèm lý do gợi ý</summary>
        public async Task<ApiResponse<List<LfgRecommendationResponse>?>> GetRecommendedAsync(Guid userId, int limit = 20)
        {
            limit = Math.Clamp(limit, 1, 50);
            var player = await LoadPlayerAsync(userId);
            if (player.Sports.Count == 0)
                return new() { StatusCode = 200, Message = OnboardingRules.NotCompletedMessage, Data = new() };

            var now = DateTimeOffset.UtcNow;
            var sportIds = player.Sports.Keys.ToList();
            var open = _context.LfgCards.AsNoTracking().Where(c => !c.IsDeleted && c.Status == LfgCardStatus.PENDING && c.SlotsNeeded > 0
                && c.HostId != userId && c.Booking.CourtSlot.StartTime > now && c.Booking.CourtSlot.StartTime <= now + RecommendHorizon
                && sportIds.Contains(c.Booking.CourtSlot.Court.CategoryId)
                && !c.Booking.CourtSlot.Court.Facility.IsLocked && !c.Booking.CourtSlot.Court.Facility.IsSuspended
                && c.Booking.CourtSlot.Court.Facility.Owner.IsActive
                && !c.Participants.Any(p => p.UserId == userId && !p.IsDeleted));
            // Khoảng cách tính trong PostGIS (ST_Distance trên geography, mét) từ vị trí khảo sát của người chơi tới cơ sở của kèo
            var playerPoint = player.Latitude.HasValue && player.Longitude.HasValue
                ? new Point(player.Longitude.Value, player.Latitude.Value) { SRID = 4326 } : null;
            var candidates = await open.OrderBy(c => c.Booking.CourtSlot.StartTime).Take(300)
                .Select(c => new { c.Id, Info = new LfgMatchScore.CardInfo(
                    c.Booking.CourtSlot.Court.CategoryId, c.SkillLevelTag, c.Booking.CourtSlot.StartTime, c.Booking.CourtSlot.EndTime,
                    c.SideSize, c.Host.FairPlayScore, c.Booking.CourtSlot.Court.FacilityId,
                    playerPoint != null && c.Booking.CourtSlot.Court.Facility.Location != null
                        ? EF.Functions.Distance(c.Booking.CourtSlot.Court.Facility.Location, playerPoint, true) / 1000 : (double?)null) })
                .ToListAsync();

            var top = candidates.Select(c => (c.Id, Result: LfgMatchScore.Score(c.Info, player)))
                .Where(x => x.Result.Score > 0)
                .OrderByDescending(x => x.Result.Score).Take(limit).ToList();
            var ids = top.Select(x => x.Id).ToList();
            var summaries = await _context.LfgCards.AsNoTracking().Where(c => ids.Contains(c.Id)).Select(ToSummary).ToDictionaryAsync(s => s.Id);
            var data = top.Where(x => summaries.ContainsKey(x.Id))
                .Select(x => new LfgRecommendationResponse { Card = summaries[x.Id], Score = x.Result.Score, Reasons = x.Result.Reasons }).ToList();
            return new() { StatusCode = 200, Message = data.Count == 0 ? "Chưa có kèo phù hợp với bạn" : "Success", Data = data };
        }

        /// <summary>
        /// Kèo mới tạo: gửi thông báo cho tối đa 20 người phù hợp nhất (cùng môn, đã làm khảo sát, rảnh đúng thứ của kèo, đủ Fair Play),
        /// điểm phù hợp ≥ 50. Lỗi gửi thông báo không làm hỏng việc tạo kèo
        /// </summary>
        private async Task NotifyMatchingPlayersAsync(Guid cardId, IEnumerable<Guid> excludeUserIds)
        {
            try
            {
                var card = await CardInfos(_context.LfgCards.AsNoTracking().Where(c => c.Id == cardId)).FirstOrDefaultAsync();
                if (card == null) return;
                var exclude = excludeUserIds.ToHashSet();
                int day = (int)VietnamTime.ToVietnam(card.Start).DayOfWeek;
                decimal minScore = await FairPlayRules.GetMinClaimScoreAsync(_context);
                var userIds = await _context.UserSportProfiles.AsNoTracking()
                    .Where(p => p.SportCategoryId == card.SportCategoryId && !p.IsDeleted
                        && p.User.RoleId == RoleIds.Player && p.User.IsActive && !p.User.IsDeleted && p.User.OnboardingCompletedAt != null
                        && p.User.FairPlayScore >= minScore
                        && _context.UserAvailabilities.Any(a => a.UserId == p.UserId && a.DayOfWeek == day && !a.IsDeleted))
                    .Select(p => p.UserId).Take(300).ToListAsync();

                // Khoảng cách từ cơ sở của kèo tới vị trí khảo sát của từng người chơi: 1 truy vấn PostGIS (ST_Distance trên geography)
                var distances = await (from p in _context.UserPreferences.AsNoTracking()
                                       from f in _context.Facilities.AsNoTracking()
                                       where userIds.Contains(p.UserId) && !p.IsDeleted && p.Latitude != null && p.Longitude != null
                                           && f.Id == card.FacilityId && f.Location != null
                                       select new { p.UserId, Meters = GeoSql.DistanceMeters(f.Location, p.Latitude, p.Longitude) })
                    .ToListAsync();
                var kmByUser = distances.GroupBy(d => d.UserId).ToDictionary(g => g.Key, g => g.First().Meters / 1000);

                var scored = new List<(Guid UserId, int Score, List<string> Reasons)>();
                foreach (var id in userIds.Where(id => !exclude.Contains(id)))
                {
                    var (score, reasons) = LfgMatchScore.Score(card with { DistanceKm = kmByUser.GetValueOrDefault(id) }, await LoadPlayerAsync(id));
                    if (score >= RecommendNotifyMinScore) scored.Add((id, score, reasons));
                }
                foreach (var (id, _, reasons) in scored.OrderByDescending(x => x.Score).Take(RecommendNotifyLimit))
                    await NotifySafelyAsync(id, "Có kèo phù hợp với bạn",
                        $"Kèo lúc {VietnamTime.Format(card.Start)}: {string.Join(", ", reasons.Take(3))}.", NotificationReferenceTypes.LfgCard, cardId);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Notify matching players for LFG card {CardId} failed", cardId);
            }
        }
    }
}
