using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    public class AdminFacilityReviewService : IAdminFacilityReviewService
    {
        private const int TopFacilitiesCount = 5;

        private readonly ApplicationDbContext _context;
        private readonly INotificationService _notificationService;
        private readonly ILogger<AdminFacilityReviewService> _logger;

        public AdminFacilityReviewService(ApplicationDbContext context, INotificationService notificationService, ILogger<AdminFacilityReviewService> logger)
        {
            _context = context;
            _notificationService = notificationService;
            _logger = logger;
        }

        private Expression<Func<FacilityReview, AdminFacilityReviewResponse>> ToAdminResponse => r => new AdminFacilityReviewResponse
        {
            Id = r.Id,
            UserId = r.UserId,
            UserFullName = r.User.FullName,
            UserAvatarUrl = r.User.AvatarUrl,
            UserEmail = r.User.Email,
            Rating = r.Rating,
            Comment = r.Comment,
            CreatedAt = r.CreatedAt,
            OwnerReply = r.OwnerReply,
            RepliedAt = r.RepliedAt,
            FacilityId = r.FacilityId,
            FacilityName = r.Facility.Name,
            FacilityAddress = r.Facility.StreetAddress,
            FacilityThumbnailUrl = r.Facility.Images.Where(i => !i.IsDeleted).OrderByDescending(i => i.IsThumbnail).Select(i => i.ImageUrl).FirstOrDefault(),
            FacilityOwnerId = r.Facility.OwnerId,
            FacilityOwnerName = r.Facility.Owner.FullName,
            IsHidden = r.IsHidden,
            HiddenReason = r.HiddenReason,
            HiddenAt = r.HiddenAt,
            HiddenById = r.HiddenById,
            HiddenByName = _context.Accounts.Where(a => a.Id == r.HiddenById).Select(a => a.FullName).FirstOrDefault(),
            BookingId = r.BookingId,
            LfgCardId = r.LfgCardId,
            TournamentId = r.TournamentId,
            CourtId = r.CourtId,
            CourtName = r.Court != null ? r.Court.Name : null,
            TournamentName = r.Tournament != null ? r.Tournament.Name : null,
            PlayedAt = r.Booking != null ? r.Booking.CourtSlot.StartTime
                : r.LfgCard != null ? r.LfgCard.Booking.CourtSlot.StartTime
                : r.Tournament != null ? r.Tournament.StartDate : null,
            EditedAt = r.EditedAt
        };

        public async Task<ApiResponse<PagedResponse<AdminFacilityReviewResponse>?>> GetReviewsAsync(AdminReviewFilterRequest filter)
        {
            if (filter.Rating.HasValue && (filter.Rating < 1 || filter.Rating > 5))
                return Fail<PagedResponse<AdminFacilityReviewResponse>?>(400, "Số sao lọc phải từ 1 đến 5.");
            if (filter.FromDate.HasValue && filter.ToDate.HasValue && filter.FromDate > filter.ToDate)
                return Fail<PagedResponse<AdminFacilityReviewResponse>?>(400, "Ngày bắt đầu không được lớn hơn ngày kết thúc.");

            var status = (filter.Status ?? "all").Trim().ToLowerInvariant();
            if (status is not ("all" or "visible" or "hidden"))
                return Fail<PagedResponse<AdminFacilityReviewResponse>?>(400, "status chỉ nhận: all, visible, hidden.");

            int page = filter.Page < 1 ? 1 : filter.Page;
            int pageSize = filter.PageSize < 1 ? 20 : Math.Min(filter.PageSize, 100);

            var query = _context.FacilityReviews.AsNoTracking().Where(r => !r.IsDeleted);
            if (status == "visible") query = query.Where(r => !r.IsHidden);
            if (status == "hidden") query = query.Where(r => r.IsHidden);
            if (filter.FacilityId.HasValue) query = query.Where(r => r.FacilityId == filter.FacilityId.Value);
            if (filter.UserId.HasValue) query = query.Where(r => r.UserId == filter.UserId.Value);
            if (filter.Rating.HasValue) query = query.Where(r => r.Rating == filter.Rating.Value);
            if (filter.Replied == true) query = query.Where(r => r.OwnerReply != null);
            if (filter.Replied == false) query = query.Where(r => r.OwnerReply == null);
            // PostgreSQL (timestamptz) chỉ nhận DateTimeOffset UTC
            if (filter.FromDate.HasValue)
            {
                var from = filter.FromDate.Value.ToUniversalTime();
                query = query.Where(r => r.CreatedAt >= from);
            }
            if (filter.ToDate.HasValue)
            {
                // Chỉ truyền ngày (vd 2026-10-16) => lấy hết cả ngày đó
                var toInput = filter.ToDate.Value;
                if (toInput.TimeOfDay == TimeSpan.Zero)
                {
                    var toExclusive = toInput.AddDays(1).ToUniversalTime();
                    query = query.Where(r => r.CreatedAt < toExclusive);
                }
                else
                {
                    var to = toInput.ToUniversalTime();
                    query = query.Where(r => r.CreatedAt <= to);
                }
            }
            if (!string.IsNullOrWhiteSpace(filter.Keyword))
            {
                var pattern = $"%{filter.Keyword.Trim()}%";
                query = query.Where(r => (r.Comment != null && EF.Functions.ILike(r.Comment, pattern))
                    || EF.Functions.ILike(r.User.FullName, pattern)
                    || EF.Functions.ILike(r.Facility.Name, pattern));
            }

            int total = await query.CountAsync();
            var items = await query
                .OrderByDescending(r => r.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(ToAdminResponse)
                .ToListAsync();

            return new ApiResponse<PagedResponse<AdminFacilityReviewResponse>?>
            {
                StatusCode = 200,
                Message = total == 0 ? "Không có đánh giá nào phù hợp" : "Success",
                Data = new PagedResponse<AdminFacilityReviewResponse> { Page = page, PageSize = pageSize, TotalItems = total, Items = items }
            };
        }

        public async Task<ApiResponse<AdminFacilityReviewResponse?>> GetByIdAsync(Guid reviewId)
        {
            var data = await _context.FacilityReviews.AsNoTracking()
                .Where(r => r.Id == reviewId && !r.IsDeleted)
                .Select(ToAdminResponse)
                .FirstOrDefaultAsync();
            if (data == null) return Fail<AdminFacilityReviewResponse?>(404, "Không tìm thấy đánh giá.");
            return new ApiResponse<AdminFacilityReviewResponse?> { StatusCode = 200, Message = "Success", Data = data };
        }

        public async Task<ApiResponse<AdminReviewStatisticsResponse?>> GetStatisticsAsync()
        {
            var since = DateTimeOffset.UtcNow.AddDays(-30);
            var reviews = _context.FacilityReviews.AsNoTracking().Where(r => !r.IsDeleted);

            int total = await reviews.CountAsync();
            int hidden = await reviews.CountAsync(r => r.IsHidden);
            int recent = await reviews.CountAsync(r => r.CreatedAt >= since);

            var visible = reviews.Where(r => !r.IsHidden);
            var distribution = await visible.GroupBy(r => r.Rating)
                .Select(g => new { Rating = g.Key, Count = g.Count(), Replied = g.Count(r => r.OwnerReply != null) })
                .ToListAsync();
            int visibleCount = distribution.Sum(d => d.Count);

            // Thống kê theo cơ sở (chỉ review đang hiển thị) để lấy top cao/thấp
            var perFacility = await visible
                .Where(r => !r.Facility.IsDeleted)
                .GroupBy(r => new { r.FacilityId, r.Facility.Name })
                .Select(g => new
                {
                    g.Key.FacilityId,
                    g.Key.Name,
                    Total = g.Count(),
                    Average = g.Average(r => (double)r.Rating),
                    Unreplied = g.Count(r => r.OwnerReply == null),
                    R1 = g.Count(r => r.Rating == 1),
                    R2 = g.Count(r => r.Rating == 2),
                    R3 = g.Count(r => r.Rating == 3),
                    R4 = g.Count(r => r.Rating == 4),
                    R5 = g.Count(r => r.Rating == 5)
                })
                .ToListAsync();

            var items = perFacility.Select(f => new FacilityReviewStatisticsItem
            {
                FacilityId = f.FacilityId,
                FacilityName = f.Name,
                TotalReviews = f.Total,
                AverageRating = Math.Round(f.Average, 1),
                UnrepliedCount = f.Unreplied,
                RatingDistribution = new Dictionary<int, int> { [1] = f.R1, [2] = f.R2, [3] = f.R3, [4] = f.R4, [5] = f.R5 }
            }).ToList();

            var data = new AdminReviewStatisticsResponse
            {
                TotalReviews = total,
                VisibleReviews = total - hidden,
                HiddenReviews = hidden,
                AverageRating = visibleCount == 0 ? 0 : Math.Round(distribution.Sum(d => d.Rating * d.Count) / (double)visibleCount, 1),
                NewReviewsLast30Days = recent,
                OwnerReplyRate = visibleCount == 0 ? 0 : Math.Round(distribution.Sum(d => d.Replied) * 100.0 / visibleCount, 1),
                RatingDistribution = Enumerable.Range(1, 5).ToDictionary(s => s, s => distribution.FirstOrDefault(d => d.Rating == s)?.Count ?? 0),
                TopRatedFacilities = items.OrderByDescending(i => i.AverageRating).ThenByDescending(i => i.TotalReviews).Take(TopFacilitiesCount).ToList(),
                LowestRatedFacilities = items.OrderBy(i => i.AverageRating).ThenByDescending(i => i.TotalReviews).Take(TopFacilitiesCount).ToList()
            };

            return new ApiResponse<AdminReviewStatisticsResponse?> { StatusCode = 200, Message = "Success", Data = data };
        }

        public async Task<ApiResponse<AdminFacilityReviewResponse?>> HideAsync(Guid adminId, Guid reviewId, HideFacilityReviewRequest request)
        {
            if (string.IsNullOrWhiteSpace(request?.Reason))
                return Fail<AdminFacilityReviewResponse?>(400, "Vui lòng nhập lý do ẩn đánh giá.");

            var review = await _context.FacilityReviews
                .Include(r => r.Facility)
                .FirstOrDefaultAsync(r => r.Id == reviewId && !r.IsDeleted);
            if (review == null) return Fail<AdminFacilityReviewResponse?>(404, "Không tìm thấy đánh giá.");
            if (review.IsHidden) return Fail<AdminFacilityReviewResponse?>(409, "Đánh giá này đã bị ẩn trước đó.");

            review.IsHidden = true;
            review.HiddenReason = request.Reason.Trim();
            review.HiddenAt = DateTimeOffset.UtcNow;
            review.HiddenById = adminId;

            // Đóng các báo cáo của chủ sân về đánh giá này (đã xử lý bằng việc ẩn), báo chủ sân
            var openReports = await _context.SystemReports
                .Where(r => r.TargetType == ReportTargetType.FACILITY_REVIEW && r.TargetObjectId == reviewId
                    && (r.Status == ReportStatus.PENDING || r.Status == ReportStatus.OWNER_RESPONDED))
                .ToListAsync();
            foreach (var r in openReports)
            {
                r.Status = ReportStatus.RESOLVED_NO_REFUND;
                r.AppliedRefundPercentage = 0;
                r.RefundedAmount = 0m;
                r.AdminNote = $"Đã ẩn đánh giá. Lý do: {review.HiddenReason}";
                r.ResolvedByAdminId = adminId;
                r.ResolvedAt = DateTimeOffset.UtcNow;
                r.UpdatedAt = DateTimeOffset.UtcNow;
            }
            await _context.SaveChangesAsync();
            foreach (var r in openReports)
                await NotifySafelyAsync(r.ReporterId, "Báo cáo đánh giá của bạn đã được xử lý",
                    $"Quản trị viên đã ẩn đánh giá tại \"{review.Facility.Name}\" mà bạn báo cáo. Lý do: {review.HiddenReason}", NotificationReferenceTypes.Report, r.Id);

            await NotifySafelyAsync(review.UserId, "Đánh giá của bạn đã bị ẩn",
                $"Đánh giá của bạn tại \"{review.Facility.Name}\" đã bị Quản trị viên ẩn. Lý do: {review.HiddenReason}", NotificationReferenceTypes.FacilityReview, review.Id);

            return await ReloadAsync(reviewId, "Đã ẩn đánh giá.");
        }

        public async Task<ApiResponse<AdminFacilityReviewResponse?>> UnhideAsync(Guid reviewId)
        {
            var review = await _context.FacilityReviews
                .Include(r => r.Facility)
                .FirstOrDefaultAsync(r => r.Id == reviewId && !r.IsDeleted);
            if (review == null) return Fail<AdminFacilityReviewResponse?>(404, "Không tìm thấy đánh giá.");
            if (!review.IsHidden) return Fail<AdminFacilityReviewResponse?>(409, "Đánh giá này đang hiển thị.");

            review.IsHidden = false;
            review.HiddenReason = null;
            review.HiddenAt = null;
            review.HiddenById = null;
            await _context.SaveChangesAsync();

            await NotifySafelyAsync(review.UserId, "Đánh giá của bạn đã được hiển thị lại",
                $"Đánh giá của bạn tại \"{review.Facility.Name}\" đã được Quản trị viên hiển thị lại.", NotificationReferenceTypes.FacilityReview, review.Id);

            return await ReloadAsync(reviewId, "Đã hiển thị lại đánh giá.");
        }

        private async Task NotifySafelyAsync(Guid userId, string title, string body, string? referenceType = null, Guid? referenceId = null)
        {
            // Thông báo là phụ: lỗi gửi thông báo không làm hỏng thao tác kiểm duyệt
            try
            {
                await _notificationService.SendAndLogNotificationAsync(userId, title, body, "REVIEW_MODERATION", referenceType, referenceId);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Send review moderation notification failed for user {UserId}", userId);
            }
        }

        private async Task<ApiResponse<AdminFacilityReviewResponse?>> ReloadAsync(Guid reviewId, string message)
        {
            var data = await _context.FacilityReviews.AsNoTracking().Where(r => r.Id == reviewId).Select(ToAdminResponse).FirstAsync();
            return new ApiResponse<AdminFacilityReviewResponse?> { StatusCode = 200, Message = message, Data = data };
        }

        private static ApiResponse<T> Fail<T>(int statusCode, string message) => new() { StatusCode = statusCode, Message = message, Data = default };
    }
}
