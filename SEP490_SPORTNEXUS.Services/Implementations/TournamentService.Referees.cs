using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Người thi đấu chấm trọng tài của trận (1 - 5 sao) trong TournamentRules.RefereeRatingHours sau khi trận xong.
    /// Hết hạn, điểm trung bình của trận quy ra điểm Fair Play của trọng tài như phiếu đánh giá người chơi (FairPlayRules.VoteDelta)
    /// </summary>
    public partial class TournamentService
    {
        /// <summary>Trọng tài của trận và phiếu của tôi (dựng màn chấm trọng tài)</summary>
        public async Task<ApiResponse<object?>> GetMatchRefereesAsync(Guid userId, Guid matchId)
        {
            var match = await _context.BracketMatches.AsNoTracking().FirstOrDefaultAsync(m => m.Id == matchId && !m.IsDeleted);
            if (match == null) return Res(404, "Trận đấu không tồn tại.");
            var error = await RefereeRatingErrorAsync(match, userId);
            var referees = await _context.MatchOfficials.AsNoTracking().Where(o => o.BracketMatchId == matchId && !o.IsDeleted)
                .Select(o => new { o.Staff.Id, o.Staff.FullName, o.Staff.AccountId, AvatarUrl = o.Staff.Account != null ? o.Staff.Account.AvatarUrl : null }).ToListAsync();
            var mine = await _context.RefereeRatings.AsNoTracking().Where(r => r.BracketMatchId == matchId && r.RaterId == userId && !r.IsDeleted).ToDictionaryAsync(r => r.TournamentStaffId);
            return Res(200, error ?? "Success", new
            {
                canRate = error == null && referees.Count > 0, rateUntil = match.FinishedAt?.AddHours(TournamentRules.RefereeRatingHours),
                referees = referees.Select(r => new { staffId = r.Id, r.FullName, r.AvatarUrl, myScore = mine.GetValueOrDefault(r.Id)?.Score, myComment = mine.GetValueOrDefault(r.Id)?.Comment }).ToList()
            });
        }

        private async Task<string?> RefereeRatingErrorAsync(BracketMatch match, Guid userId)
        {
            if (match.Status != "FINISHED" || match.FinishedAt == null) return "Chỉ chấm trọng tài khi trận đã kết thúc.";
            if (match.FinishedAt.Value.AddHours(TournamentRules.RefereeRatingHours) <= DateTimeOffset.UtcNow) return $"Đã quá {TournamentRules.RefereeRatingHours} giờ sau trận, không chấm được nữa.";
            var sides = new[] { match.Participant1Id, match.Participant2Id }.Where(x => x.HasValue).Select(x => x!.Value).ToList();
            return (await PlayerSchedule.SidePlayersAsync(_context, sides)).Values.Any(u => u.Contains(userId)) ? null : "Chỉ người thi đấu trận này mới được chấm trọng tài.";
        }

        /// <summary>Chấm / sửa phiếu chấm 1 trọng tài của trận; 1 - 2 sao phải ghi lý do</summary>
        public async Task<ApiResponse<object?>> RateRefereeAsync(Guid userId, Guid matchId, RateRefereeRequest request)
        {
            var match = await _context.BracketMatches.AsNoTracking().FirstOrDefaultAsync(m => m.Id == matchId && !m.IsDeleted);
            if (match == null) return Res(404, "Trận đấu không tồn tại.");
            if (request.Score is < 1 or > 5) return Res(400, "Điểm chấm từ 1 đến 5 sao.");
            var comment = request.Comment?.Trim();
            if (comment?.Length > 500) return Res(400, "Nhận xét tối đa 500 ký tự.");
            if (request.Score <= 2 && string.IsNullOrEmpty(comment)) return Res(400, "Chấm 1 - 2 sao vui lòng ghi lý do.");
            var error = await RefereeRatingErrorAsync(match, userId);
            if (error != null) return Res(400, error);
            if (!await _context.MatchOfficials.AnyAsync(o => o.BracketMatchId == matchId && o.TournamentStaffId == request.StaffId && !o.IsDeleted)) return Res(400, "Người này không bắt chính trận này.");

            var row = await _context.RefereeRatings.FirstOrDefaultAsync(r => r.BracketMatchId == matchId && r.TournamentStaffId == request.StaffId && r.RaterId == userId);
            if (row == null) _context.RefereeRatings.Add(row = new RefereeRating { Id = Guid.NewGuid(), BracketMatchId = matchId, TournamentStaffId = request.StaffId, RaterId = userId });
            row.Score = request.Score;
            row.Comment = string.IsNullOrEmpty(comment) ? null : comment;
            try { await _context.SaveChangesAsync(); }
            catch (DbUpdateException) { return Res(409, "Bạn vừa chấm trọng tài này, vui lòng tải lại."); }
            return Res(200, "Đã ghi nhận đánh giá trọng tài.");
        }

        /// <summary>Job: hết hạn chấm thì tính điểm Fair Play cho trọng tài, mỗi trận 1 lần. Trả về số phiếu đã chốt</summary>
        private async Task<int> ProcessRefereeRatingsAsync(DateTimeOffset now)
        {
            var before = now.AddHours(-TournamentRules.RefereeRatingHours);
            await using var tx = await _context.Database.BeginTransactionAsync();
            // Khóa phiếu: 2 máy chủ chạy job cùng lúc không cộng điểm 2 lần
            var ids = await _context.Database.SqlQuery<Guid>($@"SELECT r.""Id"" AS ""Value"" FROM ""RefereeRatings"" r JOIN ""BracketMatches"" m ON m.""Id"" = r.""BracketMatchId""
                WHERE r.""SettledAt"" IS NULL AND NOT r.""IsDeleted"" AND m.""FinishedAt"" <= {before} ORDER BY r.""Id"" LIMIT 500 FOR UPDATE OF r SKIP LOCKED").ToListAsync();
            if (ids.Count == 0) return 0;
            var rows = await _context.RefereeRatings.Include(r => r.Staff).Include(r => r.BracketMatch).ThenInclude(m => m.Tournament).Where(r => ids.Contains(r.Id)).ToListAsync();
            foreach (var g in rows.GroupBy(r => (r.BracketMatchId, r.TournamentStaffId)))
            {
                var first = g.First();
                double average = g.Average(r => r.Score);
                if (first.Staff.AccountId is Guid account)
                    await FairPlayRules.ApplyAsync(_context, account, FairPlayRules.VoteDelta((int)Math.Round(average, MidpointRounding.AwayFromZero)), FairPlayRules.SourceRating,
                        $"Đánh giá trọng tài trận {first.BracketMatch.RoundName}, giải {first.BracketMatch.Tournament.Name}: {average:0.#} sao ({g.Count()} phiếu)", first.BracketMatchId);
                foreach (var r in g) r.SettledAt = now;
            }
            await _context.SaveChangesAsync();
            await tx.CommitAsync();
            return rows.Count;
        }
    }
}
