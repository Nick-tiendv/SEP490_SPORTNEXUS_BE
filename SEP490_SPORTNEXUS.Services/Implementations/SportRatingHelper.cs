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
    /// Elo theo môn. Mỗi người 1 Elo cá nhân / môn (khởi đầu từ khảo sát toàn diện). Mỗi đội 1 Elo đội, khởi đầu = trung bình Elo cá nhân
    /// của thành viên và tính lại (về Elo tạm tính) mỗi khi đổi thành viên. Trận theo đội: Elo đội đủ K, Elo cá nhân thành viên nửa K.
    /// Không mở transaction, không SaveChanges: gọi trong transaction của luồng gọi
    /// </summary>
    internal static class SportRatingHelper
    {
        public const string MissingRatingMessage = "Vui lòng làm khảo sát toàn diện môn này để có Elo trước khi tham gia (GET /api/v1/ratings/assessments/questions/{sportId}).";

        /// <summary>Những người chưa có Elo cá nhân của môn (chưa làm khảo sát toàn diện)</summary>
        internal static async Task<List<Guid>> MissingPersonalAsync(ApplicationDbContext context, IEnumerable<Guid> userIds, Guid sportId)
        {
            var ids = userIds.Distinct().ToList();
            var rated = await context.SportRatings.AsNoTracking()
                .Where(r => r.OwnerType == EloRules.OwnerUser && ids.Contains(r.OwnerId) && r.SportCategoryId == sportId && r.RatingType == EloRules.Personal)
                .Select(r => r.OwnerId).ToListAsync();
            return ids.Except(rated).ToList();
        }

        /// <summary>Elo cá nhân hiện tại và số trận (chưa có thì lấy theo trình độ tự khai cũ, 0 trận); không tạo dòng mới</summary>
        internal static async Task<(int Rating, int Matches)> PersonalAsync(ApplicationDbContext context, Guid userId, Guid sportId)
        {
            var r = await context.SportRatings.AsNoTracking()
                .Where(x => x.OwnerType == EloRules.OwnerUser && x.OwnerId == userId && x.SportCategoryId == sportId && x.RatingType == EloRules.Personal)
                .Select(x => new { x.Rating, x.RatedMatches }).FirstOrDefaultAsync();
            if (r != null) return (r.Rating, r.RatedMatches);
            return (EloRules.StartingRating(await LevelAsync(context, userId, sportId)), 0);
        }

        /// <summary>Elo đội hiện tại và số trận (chưa có thì = trung bình Elo cá nhân thành viên, 0 trận); không tạo dòng mới</summary>
        internal static async Task<(int Rating, int Matches)> TeamAsync(ApplicationDbContext context, Guid teamId, Guid sportId)
        {
            var r = await context.SportRatings.AsNoTracking()
                .Where(x => x.OwnerType == EloRules.OwnerTeam && x.OwnerId == teamId && x.SportCategoryId == sportId && x.RatingType == EloRules.Team)
                .Select(x => new { x.Rating, x.RatedMatches }).FirstOrDefaultAsync();
            return r != null ? (r.Rating, r.RatedMatches) : (await MembersAverageAsync(context, teamId, sportId), 0);
        }

        /// <summary>
        /// Đội đổi thành viên (vào / rời / bị xóa): Elo đội = trung bình Elo cá nhân thành viên hiện tại, số trận về 0 (Elo tạm tính lại).
        /// Trình độ hiển thị của đội cập nhật theo Elo mới. Đội cũ chưa khai môn thì bỏ qua
        /// </summary>
        internal static async Task RecalculateTeamAsync(ApplicationDbContext context, Guid teamId)
        {
            var team = context.Teams.Local.FirstOrDefault(t => t.Id == teamId) ?? await context.Teams.FirstOrDefaultAsync(t => t.Id == teamId);
            if (team?.SportCategoryId == null) return;
            var sportId = team.SportCategoryId.Value;
            int average = await MembersAverageAsync(context, teamId, sportId);

            var rating = await FindAsync(context, EloRules.OwnerTeam, teamId, sportId, EloRules.Team);
            if (rating == null)
            {
                rating = new SportRating { Id = Guid.NewGuid(), OwnerType = EloRules.OwnerTeam, OwnerId = teamId, SportCategoryId = sportId, RatingType = EloRules.Team };
                context.SportRatings.Add(rating);
            }
            rating.Rating = average;
            rating.RatedMatches = 0;
            rating.UpdatedAt = DateTimeOffset.UtcNow;
            team.SkillLevel = EloRules.LevelOf(average);
        }

        /// <summary>Tính Elo cho trận vừa có kết quả; trận đã tính trước đó (sửa tỉ số) thì hoàn lại lần tính cũ trước</summary>
        internal static async Task ApplyMatchAsync(ApplicationDbContext context, BracketMatch match, Guid winnerParticipantId)
        {
            await RevertMatchAsync(context, match.Id);
            if (!match.Participant1Id.HasValue || !match.Participant2Id.HasValue) return;
            var loserParticipantId = winnerParticipantId == match.Participant1Id ? match.Participant2Id.Value : match.Participant1Id.Value;
            var sportId = match.Tournament.CategoryId;

            var winner = await SideAsync(context, winnerParticipantId, sportId);
            var loser = await SideAsync(context, loserParticipantId, sportId);
            if (winner == null || loser == null) return;

            bool isGroup = match.Stage == BracketStages.Group;
            bool isFinal = !isGroup && match.MatchIndex == 1;
            // Không ra sân: bên bị xử thua vẫn bị trừ Elo, bên được xử thắng không được cộng
            bool walkover = match.ResultType == MatchResultTypes.Walkover;

            double winnerAvg = winner.Main.Average(r => r.Rating), loserAvg = loser.Main.Average(r => r.Rating);
            double expected = EloRules.Expected(winnerAvg, loserAvg);
            bool provisional = winner.Main.Any(r => r.RatedMatches < EloRules.ProvisionalMatches);
            bool upset = !walkover && provisional && loserAvg - winnerAvg >= EloRules.UpsetGap;
            double winnerScale = upset ? 1.5 : 1;

            if (!walkover)
                foreach (var r in winner.Main) AddChange(context, r, match.Id, isFinal, isGroup, expected, won: true, winnerScale);
            foreach (var r in loser.Main) AddChange(context, r, match.Id, isFinal, isGroup, expected, won: false, 1);

            // Trận theo đội: Elo cá nhân của từng thành viên đổi nửa K, kỳ vọng tính theo Elo cá nhân 2 bên
            if (winner.Members.Count > 0 && loser.Members.Count > 0 && (winner.IsTeam || loser.IsTeam))
            {
                double memberExpected = EloRules.Expected(winner.Members.Average(r => r.Rating), loser.Members.Average(r => r.Rating));
                if (winner.IsTeam && !walkover)
                    foreach (var r in winner.Members) AddChange(context, r, match.Id, isFinal, isGroup, memberExpected, won: true, 0.5 * winnerScale);
                if (loser.IsTeam)
                    foreach (var r in loser.Members) AddChange(context, r, match.Id, isFinal, isGroup, memberExpected, won: false, 0.5);
            }

            if (upset)
                foreach (var r in winner.Main) Flag(r, $"Còn Elo tạm tính nhưng thắng đối thủ hơn {loserAvg - winnerAvg:0} Elo (trận {match.Id})");
            else if (isFinal && provisional && match.Tournament.Tier == TournamentTiers.Amateur)
                foreach (var r in winner.Main) Flag(r, $"Còn Elo tạm tính nhưng vô địch giải ao làng (trận {match.Id})");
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

        /// <summary>Đổi Elo ngoài trận (đánh giá trình độ, Admin), ghi lịch sử; không đổi số trận</summary>
        internal static void Adjust(ApplicationDbContext context, SportRating rating, int newRating, string source, string reason)
        {
            newRating = Math.Max(0, newRating);
            context.SportRatingHistories.Add(new SportRatingHistory
            {
                Id = Guid.NewGuid(), SportRatingId = rating.Id, Source = source, Reason = reason.Length > 500 ? reason[..500] : reason,
                RatingBefore = rating.Rating, RatingAfter = newRating, Delta = newRating - rating.Rating
            });
            rating.Rating = newRating;
            rating.UpdatedAt = DateTimeOffset.UtcNow;
        }

        internal static void Flag(SportRating rating, string reason)
        {
            rating.IsFlagged = true;
            rating.FlagReason = reason.Length > 500 ? reason[..500] : reason;
            rating.FlaggedAt = DateTimeOffset.UtcNow;
        }

        internal static async Task<SportRating?> FindAsync(ApplicationDbContext context, string ownerType, Guid ownerId, Guid sportId, string ratingType) =>
            context.SportRatings.Local.FirstOrDefault(r => r.OwnerType == ownerType && r.OwnerId == ownerId && r.SportCategoryId == sportId && r.RatingType == ratingType)
            ?? await context.SportRatings.FirstOrDefaultAsync(r => r.OwnerType == ownerType && r.OwnerId == ownerId && r.SportCategoryId == sportId && r.RatingType == ratingType);

        private static void AddChange(ApplicationDbContext context, SportRating rating, Guid matchId, bool isFinal, bool isGroup, double winnerExpected, bool won, double kScale)
        {
            int k = (int)Math.Round(EloRules.KFactor(isFinal, rating.RatedMatches, isGroup) * kScale);
            int delta = EloRules.Delta(k, winnerExpected) * (won ? 1 : -1);
            context.SportRatingHistories.Add(new SportRatingHistory
            {
                Id = Guid.NewGuid(), SportRatingId = rating.Id, BracketMatchId = matchId, Source = EloRules.SourceMatch,
                RatingBefore = rating.Rating, RatingAfter = rating.Rating + delta, Delta = delta, K = k
            });
            rating.Rating += delta;
            rating.RatedMatches++;
            rating.UpdatedAt = DateTimeOffset.UtcNow;
        }

        /// <summary>Main: Elo quyết định kết quả (Elo đội, hoặc Elo cá nhân khi đăng ký cá nhân). Members: Elo cá nhân thành viên đội</summary>
        private sealed record Side(bool IsTeam, List<SportRating> Main, List<SportRating> Members);

        private static async Task<Side?> SideAsync(ApplicationDbContext context, Guid participantId, Guid sportId)
        {
            var p = await context.TournamentParticipants.AsNoTracking().Where(x => x.Id == participantId)
                .Select(x => new { x.UserId, x.TeamId }).FirstOrDefaultAsync();
            if (p == null) return null;

            if (p.TeamId.HasValue)
            {
                var userIds = await context.TeamMembers.AsNoTracking().Where(m => m.TeamId == p.TeamId.Value && !m.IsDeleted).Select(m => m.AccountId).ToListAsync();
                var members = new List<SportRating>();
                foreach (var id in userIds) members.Add(await GetOrCreatePersonalAsync(context, id, sportId));
                var team = await FindAsync(context, EloRules.OwnerTeam, p.TeamId.Value, sportId, EloRules.Team);
                if (team == null)
                {
                    team = new SportRating
                    {
                        Id = Guid.NewGuid(), OwnerType = EloRules.OwnerTeam, OwnerId = p.TeamId.Value, SportCategoryId = sportId, RatingType = EloRules.Team,
                        Rating = members.Count == 0 ? EloRules.MinRating : (int)Math.Round(members.Average(m => m.Rating))
                    };
                    context.SportRatings.Add(team);
                }
                return new Side(true, new() { team }, members);
            }
            if (!p.UserId.HasValue) return null;
            var personal = await GetOrCreatePersonalAsync(context, p.UserId.Value, sportId);
            return new Side(false, new() { personal }, new() { personal });
        }

        private static async Task<SportRating> GetOrCreatePersonalAsync(ApplicationDbContext context, Guid userId, Guid sportId)
        {
            var rating = await FindAsync(context, EloRules.OwnerUser, userId, sportId, EloRules.Personal);
            if (rating != null) return rating;
            rating = new SportRating
            {
                Id = Guid.NewGuid(), OwnerType = EloRules.OwnerUser, OwnerId = userId, SportCategoryId = sportId, RatingType = EloRules.Personal,
                Rating = EloRules.StartingRating(await LevelAsync(context, userId, sportId))
            };
            context.SportRatings.Add(rating);
            return rating;
        }

        private static Task<string?> LevelAsync(ApplicationDbContext context, Guid userId, Guid sportId) =>
            context.UserSportProfiles.AsNoTracking().Where(s => s.UserId == userId && s.SportCategoryId == sportId && !s.IsDeleted)
                .Select(s => s.SkillLevel).FirstOrDefaultAsync();

        private static async Task<int> MembersAverageAsync(ApplicationDbContext context, Guid teamId, Guid sportId)
        {
            var ids = await context.TeamMembers.AsNoTracking().Where(m => m.TeamId == teamId && !m.IsDeleted).Select(m => m.AccountId).ToListAsync();
            if (ids.Count == 0) return EloRules.MinRating;
            var values = new List<int>();
            foreach (var id in ids) values.Add((await PersonalAsync(context, id, sportId)).Rating);
            return (int)Math.Round(values.Average());
        }
    }
}
