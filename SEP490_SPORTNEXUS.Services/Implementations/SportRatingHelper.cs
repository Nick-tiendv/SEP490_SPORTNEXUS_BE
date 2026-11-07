using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Cập nhật Elo theo kết quả trận giải đấu. Môn đồng đội (bóng đá, bóng rổ): Elo của đội.
    /// Môn cá nhân: đấu thủ đơn dùng Elo Đơn của người; đấu thủ là đội (đôi) dùng Elo Đôi của từng thành viên,
    /// Elo của cặp = trung bình 2 người và cả 2 nhận cùng mức thay đổi.
    /// Không mở transaction, không SaveChanges: gọi trong transaction của luồng nhập tỉ số
    /// </summary>
    internal static class SportRatingHelper
    {
        /// <summary>Tính Elo cho trận vừa có kết quả; trận đã tính trước đó (sửa tỉ số) thì hoàn lại lần tính cũ trước</summary>
        internal static async Task ApplyMatchAsync(ApplicationDbContext context, BracketMatch match, Guid winnerParticipantId)
        {
            // Không ra sân: bên bị xử thua vẫn bị trừ Elo, bên được xử thắng không được cộng
            await RevertMatchAsync(context, match.Id);
            if (!match.Participant1Id.HasValue || !match.Participant2Id.HasValue) return;
            var loserParticipantId = winnerParticipantId == match.Participant1Id ? match.Participant2Id.Value : match.Participant1Id.Value;

            var sportId = match.Tournament.CategoryId;
            var sport = await context.SportCategories.AsNoTracking().Where(c => c.Id == sportId).Select(c => new { c.Name, c.ScoringRule }).FirstOrDefaultAsync();
            bool teamSport = SportScoringRules.EffectiveRule(sport?.ScoringRule, sport?.Name) is "FOOTBALL" or "BASKETBALL";

            var winners = await SideRatingsAsync(context, winnerParticipantId, sportId, teamSport);
            var losers = await SideRatingsAsync(context, loserParticipantId, sportId, teamSport);
            if (winners.Count == 0 || losers.Count == 0) return;

            double winnerExpected = EloRules.Expected(winners.Average(r => r.Rating), losers.Average(r => r.Rating));
            bool isGroup = match.Stage == BracketStages.Group;
            bool isFinal = !isGroup && match.MatchIndex == 1;
            if (match.ResultType != MatchResultTypes.Walkover)
                foreach (var r in winners) AddChange(context, r, match.Id, isFinal, isGroup, winnerExpected, won: true);
            foreach (var r in losers) AddChange(context, r, match.Id, isFinal, isGroup, winnerExpected, won: false);
        }

        /// <summary>Elo hiện tại và số trận đã tính (chưa có thì là Elo khởi đầu theo trình độ, 0 trận); không tạo dòng mới</summary>
        internal static async Task<(int Rating, int Matches)> CurrentAsync(ApplicationDbContext context, string ownerType, Guid ownerId, Guid sportId, string ratingType, string? skillLevel)
        {
            var r = await context.SportRatings.AsNoTracking()
                .Where(x => x.OwnerType == ownerType && x.OwnerId == ownerId && x.SportCategoryId == sportId && x.RatingType == ratingType)
                .Select(x => new { x.Rating, x.RatedMatches }).FirstOrDefaultAsync();
            return r == null ? (EloRules.StartingRating(skillLevel), 0) : (r.Rating, r.RatedMatches);
        }

        /// <summary>Hoàn lại các thay đổi Elo đã tính cho 1 trận</summary>
        internal static async Task RevertMatchAsync(ApplicationDbContext context, Guid matchId)
        {
            var histories = await context.SportRatingHistories.Include(h => h.SportRating)
                .Where(h => h.BracketMatchId == matchId && !h.IsReverted).ToListAsync();
            foreach (var h in histories)
            {
                h.SportRating.Rating -= h.Delta;
                h.SportRating.RatedMatches = Math.Max(0, h.SportRating.RatedMatches - 1);
                h.SportRating.UpdatedAt = DateTimeOffset.UtcNow;
                h.IsReverted = true;
            }
        }

        private static void AddChange(ApplicationDbContext context, SportRating rating, Guid matchId, bool isFinal, bool isGroup, double winnerExpected, bool won)
        {
            int k = EloRules.KFactor(isFinal, rating.RatedMatches, isGroup);
            int delta = EloRules.Delta(k, winnerExpected) * (won ? 1 : -1);
            context.SportRatingHistories.Add(new SportRatingHistory
            {
                Id = Guid.NewGuid(), SportRatingId = rating.Id, BracketMatchId = matchId,
                RatingBefore = rating.Rating, RatingAfter = rating.Rating + delta, Delta = delta, K = k
            });
            rating.Rating += delta;
            rating.RatedMatches++;
            rating.UpdatedAt = DateTimeOffset.UtcNow;
        }

        /// <summary>Các dòng Elo đại diện cho 1 bên của trận (tạo mới với Elo khởi đầu theo trình độ nếu chưa có)</summary>
        private static async Task<List<SportRating>> SideRatingsAsync(ApplicationDbContext context, Guid participantId, Guid sportId, bool teamSport)
        {
            var p = await context.TournamentParticipants.AsNoTracking().Where(x => x.Id == participantId)
                .Select(x => new { x.UserId, x.TeamId, TeamLevel = x.Team != null ? x.Team.SkillLevel : null }).FirstOrDefaultAsync();
            if (p == null) return new();

            if (p.TeamId.HasValue && teamSport)
                return new() { await GetOrCreateAsync(context, EloRules.OwnerTeam, p.TeamId.Value, sportId, EloRules.Team, p.TeamLevel) };

            var userIds = p.TeamId.HasValue
                ? await context.TeamMembers.AsNoTracking().Where(m => m.TeamId == p.TeamId.Value && !m.IsDeleted).Select(m => m.AccountId).ToListAsync()
                : p.UserId.HasValue ? new List<Guid> { p.UserId.Value } : new List<Guid>();
            var type = p.TeamId.HasValue ? EloRules.Doubles : EloRules.Singles;
            var levels = await context.UserSportProfiles.AsNoTracking()
                .Where(s => userIds.Contains(s.UserId) && s.SportCategoryId == sportId && !s.IsDeleted)
                .ToDictionaryAsync(s => s.UserId, s => s.SkillLevel);

            var result = new List<SportRating>();
            foreach (var userId in userIds)
                result.Add(await GetOrCreateAsync(context, EloRules.OwnerUser, userId, sportId, type, levels.GetValueOrDefault(userId)));
            return result;
        }

        private static async Task<SportRating> GetOrCreateAsync(ApplicationDbContext context, string ownerType, Guid ownerId, Guid sportId, string ratingType, string? skillLevel)
        {
            var rating = context.SportRatings.Local.FirstOrDefault(r => r.OwnerType == ownerType && r.OwnerId == ownerId && r.SportCategoryId == sportId && r.RatingType == ratingType)
                ?? await context.SportRatings.FirstOrDefaultAsync(r => r.OwnerType == ownerType && r.OwnerId == ownerId && r.SportCategoryId == sportId && r.RatingType == ratingType);
            if (rating != null) return rating;

            rating = new SportRating
            {
                Id = Guid.NewGuid(), OwnerType = ownerType, OwnerId = ownerId, SportCategoryId = sportId, RatingType = ratingType,
                Rating = EloRules.StartingRating(skillLevel)
            };
            context.SportRatings.Add(rating);
            return rating;
        }
    }
}
