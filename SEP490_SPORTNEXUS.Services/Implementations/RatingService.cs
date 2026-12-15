using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    public class RatingService : IRatingService
    {
        private readonly ApplicationDbContext _context;
        public RatingService(ApplicationDbContext context) { _context = context; }

        /// <summary>Elo cá nhân của tôi theo môn và Elo các đội tôi đang là thành viên</summary>
        public async Task<ApiResponse<List<RatingResponse>?>> GetMyRatingsAsync(Guid userId)
        {
            var teamIds = await _context.TeamMembers.AsNoTracking().Where(m => m.AccountId == userId && !m.IsDeleted).Select(m => m.TeamId).ToListAsync();
            var rows = await Project(_context.SportRatings.AsNoTracking()
                    .Where(r => (r.OwnerType == EloRules.OwnerUser && r.OwnerId == userId && r.RatingType == EloRules.Personal) || (r.OwnerType == EloRules.OwnerTeam && teamIds.Contains(r.OwnerId))))
                .ToListAsync();
            var data = rows.Select(Finish).OrderBy(r => r.SportName).ThenBy(r => r.RatingType).ToList();
            // Thứ hạng của tôi trên bảng xếp hạng từng môn (kể cả khi không nằm trong top)
            foreach (var r in data.Where(r => r.RatedMatches > 0))
            {
                var board = Board(r.SportCategoryId, r.RatingType);
                r.Position = await board.CountAsync(x => x.Rating > r.Rating || (x.Rating == r.Rating && x.RatedMatches > r.RatedMatches)) + 1;
                r.TotalRanked = await board.CountAsync();
            }
            return new() { StatusCode = 200, Message = data.Count == 0 ? "Bạn chưa có Elo, hãy làm khảo sát toàn diện của môn bạn chơi" : "Success", Data = data };
        }

        public async Task<ApiResponse<PagedResponse<RatingResponse>?>> GetLeaderboardAsync(Guid sportCategoryId, string? ratingType, int page, int pageSize)
        {
            page = Math.Max(1, page);
            pageSize = pageSize < 1 ? 20 : Math.Min(pageSize, 100);
            var type = string.IsNullOrWhiteSpace(ratingType) ? EloRules.Personal : ratingType.Trim().ToUpperInvariant();
            if (type is not (EloRules.Personal or EloRules.Team))
                return new() { StatusCode = 400, Message = "ratingType chỉ nhận: PERSONAL, TEAM" };

            var query = Board(sportCategoryId, type);
            var total = await query.CountAsync();
            var rows = await Project(query.OrderByDescending(r => r.Rating).ThenByDescending(r => r.RatedMatches).Skip((page - 1) * pageSize).Take(pageSize)).ToListAsync();
            // Thứ hạng: bằng Elo và số trận thì cùng hạng (hạng của người đầu trang tính theo số người hơn hẳn)
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                if (i > 0 && rows[i - 1].Rating == r.Rating && rows[i - 1].RatedMatches == r.RatedMatches) r.Position = rows[i - 1].Position;
                else if (i == 0 && page > 1)
                    r.Position = await query.CountAsync(x => x.Rating > r.Rating || (x.Rating == r.Rating && x.RatedMatches > r.RatedMatches)) + 1;
                else r.Position = (page - 1) * pageSize + i + 1;
            }
            return new()
            {
                StatusCode = 200, Message = "Success",
                Data = new PagedResponse<RatingResponse> { Page = page, PageSize = pageSize, TotalItems = total, Items = rows.Select(Finish).ToList() }
            };
        }

        /// <summary>Bảng xếp hạng của môn: người / đội đã có ít nhất 1 trận tính Elo</summary>
        private IQueryable<SportRating> Board(Guid sportCategoryId, string ratingType) =>
            _context.SportRatings.AsNoTracking().Where(r => r.SportCategoryId == sportCategoryId && r.RatingType == ratingType && r.RatedMatches > 0);

        private IQueryable<RatingResponse> Project(IQueryable<SportRating> query) => query.Select(r => new RatingResponse
        {
            OwnerType = r.OwnerType,
            OwnerId = r.OwnerId,
            OwnerName = r.OwnerType == EloRules.OwnerTeam
                ? _context.Teams.Where(t => t.Id == r.OwnerId).Select(t => t.Name).FirstOrDefault()
                : _context.Accounts.Where(a => a.Id == r.OwnerId).Select(a => a.FullName).FirstOrDefault(),
            SportCategoryId = r.SportCategoryId,
            SportName = r.SportCategory.Name,
            RatingType = r.RatingType,
            Rating = r.Rating,
            RatedMatches = r.RatedMatches
        });

        private static RatingResponse Finish(RatingResponse r)
        {
            r.Rank = EloRules.Rank(r.Rating);
            r.IsProvisional = r.RatedMatches < EloRules.ProvisionalMatches;
            return r;
        }
    }
}
