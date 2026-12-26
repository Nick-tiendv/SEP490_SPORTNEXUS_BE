using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Socials;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Admin quản lý điểm Fair Play: xem người chơi theo điểm, lịch sử đánh giá / điều chỉnh,
    /// cộng trừ điểm có lý do, ẩn đánh giá ác ý, cấm nhận suất Flash Claim, cấu hình ngưỡng điểm tối thiểu
    /// </summary>
    public class AdminFairPlayService : IAdminFairPlayService
    {
        private const decimal MaxDelta = 100m;
        private readonly ApplicationDbContext _context;
        private readonly INotificationService _notificationService;

        public AdminFairPlayService(ApplicationDbContext context, INotificationService notificationService)
        {
            _context = context;
            _notificationService = notificationService;
        }

        public async Task<ApiResponse<PagedResponse<FairPlayUserItemResponse>?>> GetUsersAsync(string? keyword, decimal? maxScore, bool? claimBlocked, string? sortBy, int page, int pageSize)
        {
            (page, pageSize) = Normalize(page, pageSize);
            var min = await FairPlayRules.GetMinClaimScoreAsync(_context);
            var now = DateTimeOffset.UtcNow;
            var query = _context.Accounts.AsNoTracking().Where(a => !a.IsDeleted && a.RoleId != RoleIds.Admin);

            if (!string.IsNullOrWhiteSpace(keyword))
            {
                var k = keyword.Trim().ToLower();
                query = query.Where(a => a.FullName.ToLower().Contains(k) || a.Username.ToLower().Contains(k) || a.Phone.Contains(k) || a.Email.ToLower().Contains(k));
            }
            if (maxScore.HasValue) query = query.Where(a => a.FairPlayScore <= maxScore.Value);
            if (claimBlocked == true)
                query = query.Where(a => a.FairPlayScore < min || (a.IsClaimBanned && (a.ClaimBannedUntil == null || a.ClaimBannedUntil > now)));
            else if (claimBlocked == false)
                query = query.Where(a => a.FairPlayScore >= min && !(a.IsClaimBanned && (a.ClaimBannedUntil == null || a.ClaimBannedUntil > now)));

            query = (sortBy ?? "score_asc").ToLower() switch
            {
                "score_desc" => query.OrderByDescending(a => a.FairPlayScore).ThenBy(a => a.FullName),
                "ratings_desc" => query.OrderByDescending(a => _context.FairPlayRatings.Count(r => r.RevieweeId == a.Id && !r.IsHidden && !r.IsDeleted)),
                "name" => query.OrderBy(a => a.FullName),
                _ => query.OrderBy(a => a.FairPlayScore).ThenBy(a => a.FullName)
            };

            var total = await query.CountAsync();
            var items = await query.Skip((page - 1) * pageSize).Take(pageSize)
                .Select(a => new FairPlayUserItemResponse
                {
                    UserId = a.Id,
                    FullName = a.FullName,
                    Username = a.Username,
                    AvatarUrl = a.AvatarUrl,
                    Role = a.Role.Name,
                    FairPlayScore = a.FairPlayScore,
                    RatingCount = _context.FairPlayRatings.Count(r => r.RevieweeId == a.Id && !r.IsHidden && !r.IsDeleted),
                    LowRatingCount = _context.FairPlayRatings.Count(r => r.RevieweeId == a.Id && !r.IsHidden && !r.IsDeleted && r.Score <= 2),
                    IsClaimBanned = a.IsClaimBanned && (a.ClaimBannedUntil == null || a.ClaimBannedUntil > now),
                    ClaimBanReason = a.ClaimBanReason,
                    ClaimBannedUntil = a.ClaimBannedUntil,
                    IsActive = a.IsActive
                })
                .ToListAsync();
            foreach (var i in items) i.IsClaimBlocked = i.IsClaimBanned || i.FairPlayScore < min;

            return Ok(new PagedResponse<FairPlayUserItemResponse> { Page = page, PageSize = pageSize, TotalItems = total, Items = items });
        }

        public async Task<ApiResponse<FairPlayUserDetailResponse?>> GetUserDetailAsync(Guid userId)
        {
            var a = await _context.Accounts.AsNoTracking().Include(x => x.Role).FirstOrDefaultAsync(x => x.Id == userId && !x.IsDeleted);
            if (a == null) return Fail<FairPlayUserDetailResponse?>(404, "Không tìm thấy tài khoản");
            var min = await FairPlayRules.GetMinClaimScoreAsync(_context);
            var now = DateTimeOffset.UtcNow;

            var ratings = await RatingQuery().Where(r => r.RevieweeId == userId).OrderByDescending(r => r.CreatedAt).ToListAsync();
            var visible = ratings.Where(r => !r.IsHidden).ToList();
            var adjustments = await _context.FairPlayAdjustments.AsNoTracking()
                .Where(x => x.UserId == userId && !x.IsDeleted)
                .OrderByDescending(x => x.CreatedAt)
                .Select(x => new FairPlayAdjustmentItemResponse
                {
                    Id = x.Id, Delta = x.Delta, Reason = x.Reason, Source = x.Source, ReferenceId = x.ReferenceId, CreatedById = x.CreatedById,
                    CreatedByName = _context.Accounts.Where(c => c.Id == x.CreatedById).Select(c => c.FullName).FirstOrDefault(),
                    CreatedAt = x.CreatedAt
                })
                .ToListAsync();

            decimal? avg = visible.Count == 0 ? null : Math.Round((decimal)visible.Average(r => r.Score), 2);
            var banned = a.IsClaimBanned && (a.ClaimBannedUntil == null || a.ClaimBannedUntil > now);
            return Ok(new FairPlayUserDetailResponse
            {
                UserId = a.Id,
                FullName = a.FullName,
                Username = a.Username,
                AvatarUrl = a.AvatarUrl,
                Role = a.Role?.Name,
                FairPlayScore = a.FairPlayScore,
                RatingCount = visible.Count,
                LowRatingCount = visible.Count(r => r.Score <= 2),
                IsClaimBanned = banned,
                ClaimBanReason = a.ClaimBanReason,
                ClaimBannedUntil = a.ClaimBannedUntil,
                IsClaimBlocked = banned || a.FairPlayScore < min,
                IsActive = a.IsActive,
                AverageRating = avg,
                RatingScore = avg.HasValue ? Math.Round(avg.Value * 20m, 2) : FairPlayRules.MaxScore,
                TotalAdjustment = adjustments.Sum(x => x.Delta),
                MinClaimScore = min,
                RatingsGiven = await _context.FairPlayRatings.CountAsync(r => r.ReviewerId == userId && !r.IsDeleted),
                Ratings = ratings,
                Adjustments = adjustments
            });
        }

        public async Task<ApiResponse<PagedResponse<FairPlayRatingItemResponse>?>> GetRatingsAsync(Guid? userId, int? maxStars, bool? hidden, int page, int pageSize)
        {
            (page, pageSize) = Normalize(page, pageSize);
            var query = RatingQuery();
            if (userId.HasValue) query = query.Where(r => r.RevieweeId == userId.Value || r.ReviewerId == userId.Value);
            if (maxStars.HasValue) query = query.Where(r => r.Score <= maxStars.Value);
            if (hidden.HasValue) query = query.Where(r => r.IsHidden == hidden.Value);
            var total = await query.CountAsync();
            var items = await query.OrderByDescending(r => r.CreatedAt).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
            return Ok(new PagedResponse<FairPlayRatingItemResponse> { Page = page, PageSize = pageSize, TotalItems = total, Items = items });
        }

        public async Task<ApiResponse<FairPlayUserDetailResponse?>> AdjustAsync(Guid adminId, Guid userId, AdjustFairPlayRequest request)
        {
            if (request == null || request.Delta == 0) return Fail<FairPlayUserDetailResponse?>(400, "Số điểm điều chỉnh phải khác 0");
            if (Math.Abs(request.Delta) > MaxDelta) return Fail<FairPlayUserDetailResponse?>(400, $"Mỗi lần chỉ điều chỉnh tối đa {MaxDelta:0} điểm");
            var reason = request.Reason?.Trim();
            if (string.IsNullOrEmpty(reason)) return Fail<FairPlayUserDetailResponse?>(400, "Vui lòng nhập lý do điều chỉnh");
            if (reason.Length > 500) return Fail<FairPlayUserDetailResponse?>(400, "Lý do tối đa 500 ký tự");

            var account = await _context.Accounts.FirstOrDefaultAsync(a => a.Id == userId && !a.IsDeleted);
            if (account == null) return Fail<FairPlayUserDetailResponse?>(404, "Không tìm thấy tài khoản");
            if (account.RoleId == RoleIds.Admin) return Fail<FairPlayUserDetailResponse?>(400, "Không áp dụng điểm Fair Play cho Quản trị viên");

            var old = account.FairPlayScore;
            var applied = await FairPlayRules.ApplyAsync(_context, userId, request.Delta, FairPlayRules.SourceAdmin, reason, createdById: adminId);
            if (applied == 0) return Fail<FairPlayUserDetailResponse?>(400, $"Điểm đã ở mức {(request.Delta > 0 ? "tối đa" : "tối thiểu")}, không thể điều chỉnh thêm");
            await _context.SaveChangesAsync();

            await NotifyAsync(userId, "Điểm Fair Play được điều chỉnh",
                $"Quản trị viên đã {(request.Delta > 0 ? "cộng" : "trừ")} {Math.Abs(request.Delta):0.##} điểm Fair Play của bạn ({old:0.##} → {account.FairPlayScore:0.##}). Lý do: {reason}");
            return await GetUserDetailAsync(userId);
        }

        public async Task<ApiResponse<FairPlayRatingItemResponse?>> SetRatingHiddenAsync(Guid adminId, Guid ratingId, bool hidden, string? reason)
        {
            var rating = await _context.FairPlayRatings.FirstOrDefaultAsync(r => r.Id == ratingId && !r.IsDeleted);
            if (rating == null) return Fail<FairPlayRatingItemResponse?>(404, "Không tìm thấy đánh giá");
            reason = reason?.Trim();
            if (hidden && string.IsNullOrEmpty(reason)) return Fail<FairPlayRatingItemResponse?>(400, "Vui lòng nhập lý do ẩn đánh giá");
            if (rating.IsHidden == hidden) return Fail<FairPlayRatingItemResponse?>(400, hidden ? "Đánh giá đã bị ẩn" : "Đánh giá đang hiển thị");

            // Đánh giá bị ẩn không được tính khi chốt điểm của trận (hết hạn đánh giá). Trận đã chốt điểm thì dùng chức năng điều chỉnh điểm nếu cần
            rating.IsHidden = hidden;
            rating.HiddenReason = hidden ? reason : null;
            rating.HiddenAt = hidden ? DateTimeOffset.UtcNow : null;
            rating.HiddenById = hidden ? adminId : null;
            await _context.SaveChangesAsync();

            bool settled = await _context.FairPlayContextSettlements.AnyAsync(s => s.ContextId == rating.ContextId && s.RatingsSettledAt != null);
            var item = await RatingQuery().FirstAsync(r => r.Id == ratingId);
            item.ContextSettled = settled;
            try
            {
                await _notificationService.SendAndLogNotificationAsync(rating.ReviewerId,
                    hidden ? "Đánh giá Fair Play của bạn đã bị ẩn" : "Đánh giá Fair Play của bạn đã được hiển thị lại",
                    hidden ? $"Quản trị viên đã ẩn đánh giá Fair Play bạn gửi cho {item.RevieweeName}. Lý do: {reason}"
                           : $"Quản trị viên đã hiển thị lại đánh giá Fair Play bạn gửi cho {item.RevieweeName}.",
                    NotificationTypes.Review, null, null);
            }
            catch
            {
                // Lỗi gửi thông báo không làm hỏng thao tác
            }
            return Ok(item, (hidden ? "Đã ẩn đánh giá." : "Đã hiện lại đánh giá.")
                + (settled ? " Trận này đã chốt điểm Fair Play, hãy điều chỉnh điểm thủ công nếu cần." : " Thay đổi sẽ được tính khi chốt điểm của trận."));
        }

        public async Task<ApiResponse<FairPlayUserDetailResponse?>> SetClaimBanAsync(Guid adminId, Guid userId, bool ban, ClaimBanRequest? request)
        {
            var account = await _context.Accounts.FirstOrDefaultAsync(a => a.Id == userId && !a.IsDeleted);
            if (account == null) return Fail<FairPlayUserDetailResponse?>(404, "Không tìm thấy tài khoản");
            if (ban)
            {
                var reason = request?.Reason?.Trim();
                if (string.IsNullOrEmpty(reason)) return Fail<FairPlayUserDetailResponse?>(400, "Vui lòng nhập lý do cấm");
                if (reason.Length > 500) return Fail<FairPlayUserDetailResponse?>(400, "Lý do tối đa 500 ký tự");
                if (request!.Days.HasValue && (request.Days < 1 || request.Days > 365)) return Fail<FairPlayUserDetailResponse?>(400, "Số ngày cấm từ 1 đến 365 (bỏ trống = vô thời hạn)");
                account.IsClaimBanned = true;
                account.ClaimBanReason = reason;
                account.ClaimBannedUntil = request.Days.HasValue ? DateTimeOffset.UtcNow.AddDays(request.Days.Value) : null;
                await _context.SaveChangesAsync();
                var until = account.ClaimBannedUntil.HasValue ? $" đến {VietnamTime.ToVietnam(account.ClaimBannedUntil.Value):dd/MM/yyyy HH:mm}" : " vô thời hạn";
                await NotifyAsync(userId, "Bạn bị cấm nhận suất ghép kèo", $"Bạn không thể nhận suất Flash Claim{until}. Lý do: {reason}");
            }
            else
            {
                if (!account.IsClaimBanned) return Fail<FairPlayUserDetailResponse?>(400, "Tài khoản không bị cấm nhận suất");
                account.IsClaimBanned = false;
                account.ClaimBanReason = null;
                account.ClaimBannedUntil = null;
                await _context.SaveChangesAsync();
                await NotifyAsync(userId, "Đã gỡ cấm nhận suất ghép kèo", "Bạn đã có thể nhận suất Flash Claim trở lại.");
            }
            return await GetUserDetailAsync(userId);
        }

        public async Task<ApiResponse<FairPlayStatisticsResponse?>> GetStatisticsAsync()
        {
            var min = await FairPlayRules.GetMinClaimScoreAsync(_context);
            var now = DateTimeOffset.UtcNow;
            var users = _context.Accounts.AsNoTracking().Where(a => !a.IsDeleted && a.RoleId != RoleIds.Admin);
            var ratings = _context.FairPlayRatings.AsNoTracking().Where(r => !r.IsDeleted);
            return Ok(new FairPlayStatisticsResponse
            {
                MinClaimScore = min,
                TotalUsers = await users.CountAsync(),
                AverageScore = Math.Round(await users.AverageAsync(a => (decimal?)a.FairPlayScore) ?? 0, 2),
                BelowThresholdUsers = await users.CountAsync(a => a.FairPlayScore < min),
                ClaimBannedUsers = await users.CountAsync(a => a.IsClaimBanned && (a.ClaimBannedUntil == null || a.ClaimBannedUntil > now)),
                TotalRatings = await ratings.CountAsync(),
                HiddenRatings = await ratings.CountAsync(r => r.IsHidden),
                RatingsLast30Days = await ratings.CountAsync(r => r.CreatedAt >= now.AddDays(-30)),
                ScoreDistribution = new Dictionary<string, int>
                {
                    ["0-49"] = await users.CountAsync(a => a.FairPlayScore < 50),
                    ["50-69"] = await users.CountAsync(a => a.FairPlayScore >= 50 && a.FairPlayScore < 70),
                    ["70-89"] = await users.CountAsync(a => a.FairPlayScore >= 70 && a.FairPlayScore < 90),
                    ["90-100"] = await users.CountAsync(a => a.FairPlayScore >= 90)
                }
            });
        }

        public async Task<ApiResponse<FairPlaySettingsRequest?>> GetSettingsAsync() =>
            Ok<FairPlaySettingsRequest?>(new FairPlaySettingsRequest
            {
                MinClaimScore = await FairPlayRules.GetMinClaimScoreAsync(_context),
                CheckInOpenBeforeMinutes = await PlatformSettings.GetCheckInOpenBeforeMinutesAsync(_context)
            });

        /// <summary>
        /// Cập nhật ngưỡng Fair Play và / hoặc giờ mở check-in. Trường bỏ trống (null) = giữ nguyên, nên FE đổi 1 ô không làm đổi ô kia.
        /// Mỗi lần đổi ghi AuditLogs (giá trị cũ / mới)
        /// </summary>
        public async Task<ApiResponse<FairPlaySettingsRequest?>> UpdateSettingsAsync(Guid adminId, FairPlaySettingsRequest request)
        {
            if (request == null || (request.MinClaimScore == null && request.CheckInOpenBeforeMinutes == null))
                return Fail<FairPlaySettingsRequest?>(400, "Vui lòng nhập minClaimScore hoặc checkInOpenBeforeMinutes");
            if (request.MinClaimScore is decimal s && (s < 0 || s > FairPlayRules.MaxScore))
                return Fail<FairPlaySettingsRequest?>(400, "Điểm tối thiểu phải từ 0 đến 100 (0 = không chặn)");
            if (request.CheckInOpenBeforeMinutes is int m && (m < 0 || m > PlatformSettings.MaxCheckInOpenBeforeMinutes))
                return Fail<FairPlaySettingsRequest?>(400, $"Thời gian mở check-in trước giờ chơi phải từ 0 đến {PlatformSettings.MaxCheckInOpenBeforeMinutes} phút");

            var before = new FairPlaySettingsRequest
            {
                MinClaimScore = await FairPlayRules.GetMinClaimScoreAsync(_context),
                CheckInOpenBeforeMinutes = await PlatformSettings.GetCheckInOpenBeforeMinutesAsync(_context)
            };
            var after = new FairPlaySettingsRequest
            {
                MinClaimScore = request.MinClaimScore ?? before.MinClaimScore,
                CheckInOpenBeforeMinutes = request.CheckInOpenBeforeMinutes ?? before.CheckInOpenBeforeMinutes
            };
            // SetAsync lưu luôn AuditLog và thông báo vừa thêm
            AuditTrail.Add(_context, adminId, AuditTrail.UpdateFairPlaySettings, "SystemSettings", before, after);
            PolicyNotice.AddSettings(_context, adminId,
                (FairPlayRules.MinClaimScoreKey, before.MinClaimScore.Value, after.MinClaimScore.Value),
                (PlatformSettings.CheckInOpenBeforeKey, before.CheckInOpenBeforeMinutes.Value, after.CheckInOpenBeforeMinutes.Value));
            if (request.MinClaimScore is decimal score)
                await PlatformSettings.SetAsync(_context, FairPlayRules.MinClaimScoreKey, score.ToString(CultureInfo.InvariantCulture), adminId);
            if (request.CheckInOpenBeforeMinutes is int minutes)
                await PlatformSettings.SetAsync(_context, PlatformSettings.CheckInOpenBeforeKey, minutes.ToString(CultureInfo.InvariantCulture), adminId);

            var message = "Đã cập nhật cài đặt Fair Play / check-in";
            if (after.MinClaimScore > FairPlayRules.RecoveryCap)
                message += $". Lưu ý: ngưỡng {after.MinClaimScore:0.##} cao hơn mức điểm tự hồi tối đa ({FairPlayRules.RecoveryCap:0}), người bị phạt xuống dưới ngưỡng sẽ không tự được mở chặn mà phải lên điểm qua đánh giá tốt";
            return Ok<FairPlaySettingsRequest?>(after, message);
        }

        private IQueryable<FairPlayRatingItemResponse> RatingQuery() =>
            _context.FairPlayRatings.AsNoTracking().Where(r => !r.IsDeleted).Select(r => new FairPlayRatingItemResponse
            {
                Id = r.Id,
                ReviewerId = r.ReviewerId,
                ReviewerName = r.Reviewer.FullName,
                RevieweeId = r.RevieweeId,
                RevieweeName = r.Reviewee.FullName,
                ContextId = r.ContextId,
                Score = r.Score,
                Comment = r.Comment,
                ReasonId = r.ReasonId,
                IsHidden = r.IsHidden,
                HiddenReason = r.HiddenReason,
                HiddenAt = r.HiddenAt,
                HiddenByName = _context.Accounts.Where(a => a.Id == r.HiddenById).Select(a => a.FullName).FirstOrDefault(),
                CreatedAt = r.CreatedAt
            });

        private async Task NotifyAsync(Guid userId, string title, string body)
        {
            try { await _notificationService.SendAndLogNotificationAsync(userId, title, body, NotificationTypes.System); }
            catch { /* Thông báo là phụ */ }
        }

        private static (int, int) Normalize(int page, int pageSize) => (Math.Max(1, page), pageSize < 1 ? 20 : Math.Min(pageSize, 100));
        private static ApiResponse<T> Ok<T>(T data, string message = "Success") => new() { StatusCode = 200, Message = message, Data = data };
        private static ApiResponse<T> Fail<T>(int statusCode, string message) => new() { StatusCode = statusCode, Message = message, Data = default };
    }
}
