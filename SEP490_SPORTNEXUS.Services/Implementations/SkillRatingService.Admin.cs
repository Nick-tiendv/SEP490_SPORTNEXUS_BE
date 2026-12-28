using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>Admin xem và đặt tay Elo của từng người chơi / đội (không phải phạt: không trừ Fair Play, không khóa khảo sát)</summary>
    public partial class SkillRatingService
    {
        public const string SetRatingAction = "SET_RATING";

        /// <summary>Elo đang dùng (bỏ dữ liệu cũ SINGLES / DOUBLES)</summary>
        private IQueryable<SportRating> CurrentRatings => _context.SportRatings.Where(r => r.RatingType == EloRules.Personal || r.RatingType == EloRules.Team);

        private IQueryable<AdminRatingResponse> ProjectAdmin(IQueryable<SportRating> query) => query.AsNoTracking().Select(r => new AdminRatingResponse
        {
            RatingId = r.Id, OwnerType = r.OwnerType, OwnerId = r.OwnerId, SportCategoryId = r.SportCategoryId, SportName = r.SportCategory.Name,
            OwnerName = r.OwnerType == EloRules.OwnerTeam
                ? _context.Teams.Where(t => t.Id == r.OwnerId).Select(t => t.Name).FirstOrDefault()
                : _context.Accounts.Where(a => a.Id == r.OwnerId).Select(a => a.FullName).FirstOrDefault(),
            OwnerEmail = r.OwnerType == EloRules.OwnerTeam ? null : _context.Accounts.Where(a => a.Id == r.OwnerId).Select(a => a.Email).FirstOrDefault(),
            RatingType = r.RatingType, Rating = r.Rating, RatedMatches = r.RatedMatches, IsFlagged = r.IsFlagged, FlagReason = r.FlagReason,
            IsAssessmentLocked = r.IsAssessmentLocked, UpdatedAt = r.UpdatedAt
        });

        private static AdminRatingResponse Finish(AdminRatingResponse r)
        {
            r.Rank = EloRules.Rank(r.Rating);
            r.IsProvisional = r.RatedMatches < EloRules.ProvisionalMatches;
            return r;
        }

        /// <param name="search">Tên / email người chơi hoặc tên đội</param>
        /// <param name="ownerType">USER | TEAM, bỏ trống = cả 2</param>
        public async Task<ApiResponse<PagedResponse<AdminRatingResponse>?>> GetRatingsAsync(string? search, Guid? sportCategoryId, string? ownerType, int page = 1, int pageSize = 20)
        {
            page = Math.Max(1, page);
            pageSize = pageSize < 1 ? 20 : Math.Min(pageSize, 100);
            var type = string.IsNullOrWhiteSpace(ownerType) ? null : ownerType.Trim().ToUpperInvariant();
            if (type is not (null or EloRules.OwnerUser or EloRules.OwnerTeam))
                return Res<PagedResponse<AdminRatingResponse>?>(400, "ownerType chỉ nhận: USER, TEAM", null);

            var query = CurrentRatings.Where(r => (type == null || r.OwnerType == type) && (sportCategoryId == null || r.SportCategoryId == sportCategoryId));
            if (!string.IsNullOrWhiteSpace(search))
            {
                var like = $"%{search.Trim()}%";
                query = query.Where(r => r.OwnerType == EloRules.OwnerTeam
                    ? _context.Teams.Any(t => t.Id == r.OwnerId && EF.Functions.ILike(t.Name, like))
                    : _context.Accounts.Any(a => a.Id == r.OwnerId && (EF.Functions.ILike(a.FullName, like) || EF.Functions.ILike(a.Email!, like))));
            }
            var total = await query.CountAsync();
            var items = await ProjectAdmin(query.OrderByDescending(r => r.Rating).ThenBy(r => r.Id).Skip((page - 1) * pageSize).Take(pageSize)).ToListAsync();
            return Res<PagedResponse<AdminRatingResponse>?>(200, total == 0 ? "Không có hồ sơ Elo nào phù hợp" : "Success",
                new() { Page = page, PageSize = pageSize, TotalItems = total, Items = items.Select(Finish).ToList() });
        }

        /// <summary>Các lần đổi Elo của 1 hồ sơ, mới nhất trước</summary>
        public async Task<ApiResponse<PagedResponse<RatingHistoryResponse>?>> GetRatingHistoryAsync(Guid ratingId, int page = 1, int pageSize = 20)
        {
            page = Math.Max(1, page);
            pageSize = pageSize < 1 ? 20 : Math.Min(pageSize, 100);
            if (!await CurrentRatings.AnyAsync(r => r.Id == ratingId)) return Res<PagedResponse<RatingHistoryResponse>?>(404, "Không tìm thấy hồ sơ Elo.", null);
            var query = _context.SportRatingHistories.AsNoTracking().Where(h => h.SportRatingId == ratingId);
            var total = await query.CountAsync();
            var items = await query.OrderByDescending(h => h.CreatedAt).ThenBy(h => h.Id).Skip((page - 1) * pageSize).Take(pageSize)
                .Select(h => new RatingHistoryResponse
                {
                    Id = h.Id, Source = h.Source, Reason = h.Reason, BracketMatchId = h.BracketMatchId,
                    TournamentId = h.BracketMatch == null ? null : h.BracketMatch.TournamentId, TournamentName = h.BracketMatch == null ? null : h.BracketMatch.Tournament.Name,
                    RatingBefore = h.RatingBefore, RatingAfter = h.RatingAfter, Delta = h.Delta, K = h.K, IsReverted = h.IsReverted, CreatedAt = h.CreatedAt
                }).ToListAsync();
            return Res<PagedResponse<RatingHistoryResponse>?>(200, total == 0 ? "Elo này chưa thay đổi lần nào" : "Success",
                new() { Page = page, PageSize = pageSize, TotalItems = total, Items = items });
        }

        public async Task<ApiResponse<AdminRatingResponse?>> SetRatingAsync(Guid adminId, Guid ratingId, SetRatingRequest? request)
        {
            var reason = request?.Reason?.Trim();
            if (string.IsNullOrEmpty(reason) || reason.Length > 500) return Res<AdminRatingResponse?>(400, "Vui lòng nhập lý do (tối đa 500 ký tự).", null);
            if (request!.Rating is not int rating || rating < EloRules.Floor || rating > EloRules.MaxRating)
                return Res<AdminRatingResponse?>(400, $"Elo mới phải từ {EloRules.Floor} đến {EloRules.MaxRating}.", null);

            await using var tx = await _context.Database.BeginTransactionAsync();
            // Khóa dòng Elo: trận giải tính Elo cùng lúc không bị ghi đè
            await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"SportRatings\" WHERE \"Id\" = {ratingId} FOR UPDATE");
            var r = await CurrentRatings.FirstOrDefaultAsync(x => x.Id == ratingId);
            if (r == null) return Res<AdminRatingResponse?>(404, "Không tìm thấy hồ sơ Elo.", null);
            if (r.Rating == rating) return Res<AdminRatingResponse?>(400, $"Elo hiện tại đã là {rating}.", null);

            int before = r.Rating;
            SportRatingHelper.Adjust(_context, r, rating, EloRules.SourceAdmin, reason);
            var receivers = new List<Guid> { r.OwnerId };
            string subject = "Elo của bạn";
            if (r.OwnerType == EloRules.OwnerTeam)
            {
                var team = await _context.Teams.FirstOrDefaultAsync(t => t.Id == r.OwnerId);
                if (team != null) { team.SkillLevel = EloRules.LevelOf(rating); subject = $"Elo đội {team.Name}"; }
                receivers = await _context.TeamMembers.Where(m => m.TeamId == r.OwnerId && !m.IsDeleted).Select(m => m.AccountId).ToListAsync();
            }
            else await SyncSkillLevelAsync(r.OwnerId, r.SportCategoryId, rating);
            Audit(adminId, SetRatingAction, new { RatingId = r.Id, r.OwnerType, r.OwnerId, Before = before, After = rating, Reason = reason });
            await _context.SaveChangesAsync();
            await tx.CommitAsync();

            var data = Finish(await ProjectAdmin(_context.SportRatings.Where(x => x.Id == ratingId)).FirstAsync());
            foreach (var userId in receivers)
                await NotifyRatingAsync(userId, r.SportCategoryId, "Elo được quản trị viên điều chỉnh", $"{subject} môn {data.SportName}: {before} → {rating}. Lý do: {reason}");
            return Res<AdminRatingResponse?>(200, $"Đã đổi Elo {before} → {rating}."
                + (r.OwnerType == EloRules.OwnerTeam ? " Khi đội đổi thành viên, Elo đội sẽ tính lại theo trung bình Elo cá nhân." : ""), data);
        }
    }
}
