using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using SEP490_SPORTNEXUS_BE.Repositories;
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
    /// Gợi ý trên trang chủ theo khảo sát người chơi:
    /// - Sân: ca trống 7 ngày tới, đúng môn hay chơi, trong khung giờ rảnh, trong bán kính và mức giá đã khai
    ///   (bán kính / khoảng cách tính trong PostGIS trên cột geography Facilities.Location)
    /// - Giải: giải đang mở đăng ký đúng môn, cấp độ hợp với Elo hiện tại (ao làng luôn hợp)
    /// </summary>
    public class RecommendationService : IRecommendationService
    {
        private static readonly TimeSpan CourtHorizon = TimeSpan.FromDays(7);
        private readonly ApplicationDbContext _context;
        public RecommendationService(ApplicationDbContext context) { _context = context; }

        public async Task<ApiResponse<List<CourtSuggestionResponse>?>> GetCourtSuggestionsAsync(Guid userId, int limit = 10)
        {
            limit = Math.Clamp(limit, 1, 30);
            var sports = await _context.UserSportProfiles.AsNoTracking().Where(p => p.UserId == userId && !p.IsDeleted).Select(p => p.SportCategoryId).ToListAsync();
            if (sports.Count == 0) return new() { StatusCode = 200, Message = OnboardingRules.NotCompletedMessage, Data = new() };
            var free = await _context.UserAvailabilities.AsNoTracking().Where(a => a.UserId == userId && !a.IsDeleted).ToListAsync();
            var pref = await _context.UserPreferences.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == userId && !p.IsDeleted);

            var now = DateTimeOffset.UtcNow;
            int radius = pref?.RadiusKm ?? LfgMatchScore.DefaultRadiusKm;
            // Vị trí khảo sát của người chơi: lọc bán kính (ST_DWithin, dùng GIST index) và tính khoảng cách (ST_Distance) ngay trong PostGIS.
            // Cơ sở chưa có tọa độ vẫn được gợi ý (không có khoảng cách)
            var userPoint = pref?.Latitude != null && pref.Longitude != null ? new Point(pref.Longitude.Value, pref.Latitude.Value) { SRID = 4326 } : null;
            double radiusMeters = radius * 1000.0;
            var courtIds = await _context.Courts.AsNoTracking().Where(FacilityRules.IsBookable).Where(c => sports.Contains(c.CategoryId)).Select(c => c.Id).ToListAsync();
            var query = _context.CourtSlots.AsNoTracking()
                .Where(s => !s.IsDeleted && s.Status == CourtSlotStatus.Available && courtIds.Contains(s.CourtId)
                    && s.StartTime > now && s.StartTime <= now + CourtHorizon && (pref == null || pref.MaxPricePerHour == null || s.Price <= pref.MaxPricePerHour));
            if (userPoint != null)
                query = query.Where(s => s.Court.Facility.Location == null || EF.Functions.IsWithinDistance(s.Court.Facility.Location, userPoint, radiusMeters, true));
            var slots = await query
                .OrderBy(s => s.StartTime).Take(1000)
                .Select(s => new
                {
                    s.Id, s.StartTime, s.EndTime, s.Price, s.CourtId, CourtName = s.Court.Name, SportName = s.Court.Category.Name,
                    s.Court.FacilityId, FacilityName = s.Court.Facility.Name, s.Court.Facility.StreetAddress,
                    Km = userPoint != null && s.Court.Facility.Location != null ? EF.Functions.Distance(s.Court.Facility.Location, userPoint, true) / 1000 : (double?)null
                })
                .ToListAsync();

            bool InFreeTime(DateTimeOffset start, DateTimeOffset end)
            {
                if (free.Count == 0) return true;
                return free.Any(f => LfgMatchScore.FitsFreeTime(start, end, f.DayOfWeek, f.StartTime, f.EndTime));
            }

            var data = slots.Where(s => InFreeTime(s.StartTime, s.EndTime))
                .Select(s => new { Slot = s, s.Km })
                .GroupBy(x => x.Slot.FacilityId)
                .Select(g => g.OrderBy(x => x.Slot.StartTime).First())
                .OrderBy(x => x.Km ?? double.MaxValue).ThenBy(x => x.Slot.StartTime)
                .Take(limit)
                .Select(x => new CourtSuggestionResponse
                {
                    FacilityId = x.Slot.FacilityId, FacilityName = x.Slot.FacilityName, Address = x.Slot.StreetAddress, SportName = x.Slot.SportName,
                    DistanceKm = x.Km.HasValue ? Math.Round(x.Km.Value, 1) : null,
                    CourtSlotId = x.Slot.Id, CourtId = x.Slot.CourtId, CourtName = x.Slot.CourtName,
                    StartTime = x.Slot.StartTime, EndTime = x.Slot.EndTime, Price = x.Slot.Price
                }).ToList();
            return new() { StatusCode = 200, Message = data.Count == 0 ? "Chưa có ca trống phù hợp với lịch rảnh của bạn" : "Success", Data = data };
        }

        public async Task<ApiResponse<List<TournamentSuggestionResponse>?>> GetTournamentSuggestionsAsync(Guid userId, int limit = 10)
        {
            limit = Math.Clamp(limit, 1, 30);
            var profiles = await _context.UserSportProfiles.AsNoTracking().Where(p => p.UserId == userId && !p.IsDeleted)
                .ToDictionaryAsync(p => p.SportCategoryId, p => p.SkillLevel);
            if (profiles.Count == 0) return new() { StatusCode = 200, Message = OnboardingRules.NotCompletedMessage, Data = new() };
            var ratings = await _context.SportRatings.AsNoTracking()
                .Where(r => r.OwnerType == EloRules.OwnerUser && r.OwnerId == userId && r.RatingType == EloRules.Personal)
                .ToDictionaryAsync(r => r.SportCategoryId, r => (r.Rating, r.RatedMatches));

            var now = DateTimeOffset.UtcNow;
            var sportIds = profiles.Keys.ToList();
            var rows = await _context.Tournaments.AsNoTracking()
                .Where(t => t.ParentTournamentId == null && !t.IsDeleted && !t.IsLocked && t.ApprovalStatus == TournamentApprovalStatuses.Approved && t.Purpose != TournamentPurposes.Internal
                    && sportIds.Contains(t.CategoryId)
                    && _context.Tournaments.Any(c => c.ParentTournamentId == t.Id && !c.IsDeleted && c.Status == TournamentStatus.OPEN
                        && (c.RegistrationDeadline == null || c.RegistrationDeadline > now)))
                .OrderBy(t => t.StartDate).Take(100)
                .Select(t => new
                {
                    t.Id, t.Name, t.CategoryId, t.Tier, t.Purpose, t.MinRating, t.MaxRating, t.MinRatedMatches, t.StartDate, t.RegistrationDeadline,
                    FacilityName = t.Facility.Name,
                    SportName = _context.SportCategories.Where(c => c.Id == t.CategoryId).Select(c => c.Name).FirstOrDefault()
                })
                .ToListAsync();

            var data = new List<TournamentSuggestionResponse>();
            foreach (var t in rows)
            {
                var (rating, matches) = ratings.TryGetValue(t.CategoryId, out var r) ? r : (EloRules.StartingRating(profiles[t.CategoryId]), 0);
                bool eligible = t.Tier == TournamentTiers.Amateur
                    || ((t.MinRating == null || rating >= t.MinRating) && (t.MaxRating == null || rating <= t.MaxRating) && (t.MinRatedMatches == null || matches >= t.MinRatedMatches));
                if (!eligible) continue;
                data.Add(new TournamentSuggestionResponse
                {
                    TournamentId = t.Id, Name = t.Name, SportName = t.SportName, FacilityName = t.FacilityName, Tier = t.Tier, Purpose = t.Purpose,
                    StartDate = t.StartDate, RegistrationDeadline = t.RegistrationDeadline,
                    Reason = t.Tier == TournamentTiers.Amateur ? "Giải ao làng, ai cũng tham gia được" : $"Elo của bạn ({rating}) đủ điều kiện cấp này"
                });
                if (data.Count >= limit) break;
            }
            return new() { StatusCode = 200, Message = data.Count == 0 ? "Chưa có giải phù hợp với bạn" : "Success", Data = data };
        }
    }
}
