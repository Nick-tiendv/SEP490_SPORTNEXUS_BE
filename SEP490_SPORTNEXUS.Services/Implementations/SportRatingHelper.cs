using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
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
        /// Elo 2 bên và % thắng dự đoán của các trận đã đủ 2 đấu thủ (cùng 1 môn; cần nạp Participant1 / Participant2). Giải đội dùng Elo đội.
        /// Trận đã tính Elo thì lấy Elo trước trận để % không đổi sau khi có kết quả. Trận xử thua không ra sân: không có dự đoán
        /// </summary>
        internal static async Task<Dictionary<Guid, MatchPredictionResponse>> PredictAsync(ApplicationDbContext context, IEnumerable<BracketMatch> matches, Guid sportId)
        {
            static (string Type, Guid Id) OwnerOf(TournamentParticipant p) => p.TeamId.HasValue ? (EloRules.OwnerTeam, p.TeamId.Value) : (EloRules.OwnerUser, p.UserId ?? Guid.Empty);
            var list = matches.Where(m => m.Participant1 != null && m.Participant2 != null && m.ResultType != MatchResultTypes.Walkover).ToList();
            if (list.Count == 0) return new();

            var owners = list.SelectMany(m => new[] { OwnerOf(m.Participant1!), OwnerOf(m.Participant2!) }).Distinct().ToList();
            var ownerIds = owners.Select(o => o.Id).ToList();
            var current = (await context.SportRatings.AsNoTracking()
                    .Where(r => r.SportCategoryId == sportId && ownerIds.Contains(r.OwnerId) && (r.RatingType == EloRules.Personal || r.RatingType == EloRules.Team))
                    .Select(r => new { r.OwnerType, r.OwnerId, r.Rating, r.RatedMatches }).ToListAsync())
                .ToDictionary(r => (r.OwnerType, r.OwnerId), r => (r.Rating, r.RatedMatches));
            foreach (var o in owners.Where(o => !current.ContainsKey(o)))
                current[o] = o.Type == EloRules.OwnerTeam ? await TeamAsync(context, o.Id, sportId) : await PersonalAsync(context, o.Id, sportId);

            var ratedIds = list.Where(m => m.RatingAppliedAt != null).Select(m => m.Id).ToList();
            var before = (await context.SportRatingHistories.AsNoTracking()
                    .Where(h => h.BracketMatchId != null && ratedIds.Contains(h.BracketMatchId.Value) && !h.IsReverted)
                    .Select(h => new { MatchId = h.BracketMatchId!.Value, h.SportRating.OwnerType, h.SportRating.OwnerId, h.RatingBefore }).ToListAsync())
                .ToDictionary(h => (h.MatchId, h.OwnerType, h.OwnerId), h => h.RatingBefore);

            return list.ToDictionary(m => m.Id, m =>
            {
                var (o1, o2) = (OwnerOf(m.Participant1!), OwnerOf(m.Participant2!));
                int elo1 = before.TryGetValue((m.Id, o1.Type, o1.Id), out var b1) ? b1 : current[o1].Rating;
                int elo2 = before.TryGetValue((m.Id, o2.Type, o2.Id), out var b2) ? b2 : current[o2].Rating;
                int percent1 = Math.Clamp((int)Math.Round(100 * EloRules.Expected(elo1, elo2)), 1, 99);
                int matches1 = current[o1].RatedMatches, matches2 = current[o2].RatedMatches;
                return new MatchPredictionResponse
                {
                    Participant1Elo = elo1, Participant1RatedMatches = matches1, Participant1WinPercent = percent1,
                    Participant2Elo = elo2, Participant2RatedMatches = matches2, Participant2WinPercent = 100 - percent1,
                    IsLowConfidence = Math.Min(matches1, matches2) < EloRules.ProvisionalMatches
                };
            });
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

        /// <summary>
        /// Tính Elo cho kết quả hiện tại của trận (WinnerId = null là hòa); trận đã tính trước đó thì hoàn lại lần tính cũ trước.
        /// Gọi khi hết hạn khiếu nại kết quả (TournamentService.ProcessPendingRatingsAsync)
        /// </summary>
        internal static async Task ApplyMatchAsync(ApplicationDbContext context, BracketMatch match)
        {
            await RevertMatchAsync(context, match.Id);
            if (!match.Participant1Id.HasValue || !match.Participant2Id.HasValue) return;
            var sportId = match.Tournament.CategoryId;

            var a = await SideAsync(context, match.Participant1Id.Value, sportId, match.Id);
            var b = await SideAsync(context, match.Participant2Id.Value, sportId, match.Id);
            if (a == null || b == null) return;

            bool isGroup = match.Stage == BracketStages.Group;
            bool isFinal = !isGroup && match.MatchIndex == 1;
            // Không ra sân (mặc định): bên bị xử thua vẫn bị trừ Elo, bên được xử thắng không được cộng
            bool walkover = match.ResultType == MatchResultTypes.Walkover;
            double scoreA = match.WinnerId == match.Participant1Id ? 1 : match.WinnerId == match.Participant2Id ? 0 : 0.5;

            double avgA = a.Main.Average(r => r.Rating), avgB = b.Main.Average(r => r.Rating);
            double expectedA = EloRules.Expected(avgA, avgB);
            var winner = scoreA == 1 ? a : scoreA == 0 ? b : null;
            double winnerGap = winner == a ? avgB - avgA : avgA - avgB;
            bool provisional = winner?.Main.Any(r => r.RatedMatches < EloRules.ProvisionalMatches) == true;
            bool upset = winner != null && !walkover && provisional && winnerGap >= EloRules.UpsetGap;

            double ScaleOf(Side side) => walkover && winner != null ? (side == winner ? EloRules.WalkoverWinnerScale : EloRules.WalkoverLoserScale)
                : upset && side == winner ? EloRules.UpsetMultiplier : 1;
            bool Skip(Side side) => ScaleOf(side) == 0;

            foreach (var (side, score, expected) in new[] { (a, scoreA, expectedA), (b, 1 - scoreA, 1 - expectedA) })
                if (!Skip(side))
                    foreach (var r in side.Main) AddChange(context, r, match.Id, isFinal, isGroup, score - expected, ScaleOf(side));

            // Trận theo đội: Elo cá nhân của thành viên đã check-in đổi nửa K, kỳ vọng tính theo Elo cá nhân trung bình cả đội 2 bên
            if (a.MembersAverage.HasValue && b.MembersAverage.HasValue && (a.IsTeam || b.IsTeam))
            {
                double memberExpectedA = EloRules.Expected(a.MembersAverage.Value, b.MembersAverage.Value);
                foreach (var (side, score, expected) in new[] { (a, scoreA, memberExpectedA), (b, 1 - scoreA, 1 - memberExpectedA) })
                    if (side.IsTeam && !Skip(side))
                        foreach (var r in side.Members) AddChange(context, r, match.Id, isFinal, isGroup, score - expected, EloRules.TeamMemberScale * ScaleOf(side));
            }

            if (upset)
                foreach (var r in winner!.Main) Flag(r, $"Còn Elo tạm tính nhưng thắng đối thủ hơn {winnerGap:0} Elo (trận {match.Id})");
            else if (winner != null && isFinal && provisional && match.Tournament.Tier == TournamentTiers.Amateur)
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
            newRating = AboveFloor(rating.Rating, newRating);
            context.SportRatingHistories.Add(new SportRatingHistory
            {
                Id = Guid.NewGuid(), SportRatingId = rating.Id, Source = source, Reason = reason.Length > 500 ? reason[..500] : reason,
                RatingBefore = rating.Rating, RatingAfter = newRating, Delta = newRating - rating.Rating
            });
            rating.Rating = newRating;
            rating.UpdatedAt = DateTimeOffset.UtcNow;
        }

        /// <summary>Không trừ xuống dưới mức Elo thấp nhất; người đang dưới mức đó sẵn (Admin mới nâng mức) thì giữ nguyên, không tự nâng lên</summary>
        private static int AboveFloor(int before, int after) => Math.Max(after, Math.Min(EloRules.Floor, before));

        internal static void Flag(SportRating rating, string reason)
        {
            rating.IsFlagged = true;
            rating.FlagReason = reason.Length > 500 ? reason[..500] : reason;
            rating.FlaggedAt = DateTimeOffset.UtcNow;
        }

        internal static async Task<SportRating?> FindAsync(ApplicationDbContext context, string ownerType, Guid ownerId, Guid sportId, string ratingType) =>
            context.SportRatings.Local.FirstOrDefault(r => r.OwnerType == ownerType && r.OwnerId == ownerId && r.SportCategoryId == sportId && r.RatingType == ratingType)
            ?? await context.SportRatings.FirstOrDefaultAsync(r => r.OwnerType == ownerType && r.OwnerId == ownerId && r.SportCategoryId == sportId && r.RatingType == ratingType);

        /// <summary>Δ = K × (kết quả - kỳ vọng), kết quả: thắng 1, hòa 0.5, thua 0</summary>
        private static void AddChange(ApplicationDbContext context, SportRating rating, Guid matchId, bool isFinal, bool isGroup, double scoreMinusExpected, double kScale)
        {
            int k = (int)Math.Round(EloRules.KFactor(isFinal, rating.RatedMatches, isGroup) * kScale);
            int delta = AboveFloor(rating.Rating, rating.Rating + (int)Math.Round(k * scoreMinusExpected)) - rating.Rating;
            context.SportRatingHistories.Add(new SportRatingHistory
            {
                Id = Guid.NewGuid(), SportRatingId = rating.Id, BracketMatchId = matchId, Source = EloRules.SourceMatch,
                RatingBefore = rating.Rating, RatingAfter = rating.Rating + delta, Delta = delta, K = k
            });
            rating.Rating += delta;
            rating.RatedMatches++;
            rating.UpdatedAt = DateTimeOffset.UtcNow;
        }

        /// <summary>
        /// Main: Elo quyết định kết quả (Elo đội, hoặc Elo cá nhân khi đăng ký cá nhân). Members: Elo cá nhân được đổi
        /// (đội: thành viên đã check-in; không ai check-in thì cả đội). MembersAverage: Elo cá nhân trung bình cả đội (tính kỳ vọng), null = đội không có thành viên
        /// </summary>
        private sealed record Side(bool IsTeam, List<SportRating> Main, List<SportRating> Members, double? MembersAverage);

        private static async Task<Side?> SideAsync(ApplicationDbContext context, Guid participantId, Guid sportId, Guid matchId)
        {
            var p = await context.TournamentParticipants.AsNoTracking().Where(x => x.Id == participantId)
                .Select(x => new { x.UserId, x.TeamId, x.TournamentId }).FirstOrDefaultAsync();
            if (p == null) return null;

            if (p.TeamId.HasValue)
            {
                var userIds = await context.TeamMembers.AsNoTracking().Where(m => m.TeamId == p.TeamId.Value && !m.IsDeleted).Select(m => m.AccountId).ToListAsync();
                // Thành viên thật sự ra sân: đã điểm danh trận này bằng vé của mình
                var checkedIn = (await context.CheckInLogs.AsNoTracking()
                    .Where(c => !c.IsDeleted && c.BracketMatchId == matchId && c.TournamentParticipant!.TeamId == p.TeamId
                        && c.TournamentParticipant.TournamentId == p.TournamentId && c.TournamentParticipant.UserId != null)
                    .Select(c => c.TournamentParticipant!.UserId!.Value).ToListAsync()).ToHashSet();
                var all = new List<(Guid UserId, SportRating Rating)>();
                foreach (var id in userIds) all.Add((id, await GetOrCreatePersonalAsync(context, id, sportId)));
                double? average = all.Count == 0 ? null : all.Average(x => x.Rating.Rating);
                var team = await FindAsync(context, EloRules.OwnerTeam, p.TeamId.Value, sportId, EloRules.Team);
                if (team == null)
                {
                    team = new SportRating
                    {
                        Id = Guid.NewGuid(), OwnerType = EloRules.OwnerTeam, OwnerId = p.TeamId.Value, SportCategoryId = sportId, RatingType = EloRules.Team,
                        Rating = average.HasValue ? (int)Math.Round(average.Value) : EloRules.MinRating
                    };
                    context.SportRatings.Add(team);
                }
                // Có người check-in: chỉ đổi Elo cá nhân người đó. Không ai check-in (BTC không dùng điểm danh QR): đổi cho cả đội
                var played = all.Where(x => checkedIn.Contains(x.UserId)).ToList();
                return new Side(true, new() { team }, (played.Count > 0 ? played : all).Select(x => x.Rating).ToList(), average);
            }
            if (!p.UserId.HasValue) return null;
            var personal = await GetOrCreatePersonalAsync(context, p.UserId.Value, sportId);
            return new Side(false, new() { personal }, new() { personal }, personal.Rating);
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
