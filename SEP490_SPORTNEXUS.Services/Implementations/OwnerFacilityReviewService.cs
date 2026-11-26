using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    public class OwnerFacilityReviewService : IOwnerFacilityReviewService
    {
        private const int MaxReplyLength = 1000;

        private readonly ApplicationDbContext _context;
        private readonly INotificationService _notificationService;

        public OwnerFacilityReviewService(ApplicationDbContext context, INotificationService notificationService)
        {
            _context = context;
            _notificationService = notificationService;
        }

        /// <summary>Báo người viết đánh giá khi chủ sân phản hồi / sửa phản hồi (lỗi gửi không ảnh hưởng)</summary>
        private async Task NotifyReviewerAsync(FacilityReview review, bool updated)
        {
            try
            {
                await _notificationService.SendAndLogNotificationAsync(review.UserId,
                    updated ? "Chủ sân đã sửa phản hồi đánh giá của bạn" : "Chủ sân đã phản hồi đánh giá của bạn",
                    $"\"{review.Facility.Name}\": {Truncate(review.OwnerReply!, 200)}",
                    NotificationTypes.Review, NotificationReferenceTypes.FacilityReview, review.Id);
            }
            catch { /* Thông báo là phụ */ }
        }

        private static string Truncate(string v, int max) => v.Length <= max ? v : v[..max] + "...";

        /// <summary>Review còn hiệu lực thuộc các cơ sở (chưa xóa) của chủ sân</summary>
        private IQueryable<FacilityReview> OwnerReviews(Guid ownerId) =>
            _context.FacilityReviews.Where(r => !r.IsDeleted && !r.IsHidden && !r.Facility.IsDeleted && r.Facility.OwnerId == ownerId);

        public async Task<ApiResponse<PagedResponse<MyFacilityReviewResponse>?>> GetReviewsAsync(Guid ownerId, OwnerReviewFilterRequest filter)
        {
            if (filter.Rating.HasValue && (filter.Rating < 1 || filter.Rating > 5))
                return Fail<PagedResponse<MyFacilityReviewResponse>?>(400, "Số sao lọc phải từ 1 đến 5.");

            if (filter.FacilityId.HasValue)
            {
                var error = await CheckFacilityOwnershipAsync(ownerId, filter.FacilityId.Value);
                if (error != null) return Fail<PagedResponse<MyFacilityReviewResponse>?>(error.Value.StatusCode, error.Value.Message);
            }

            int page = filter.Page < 1 ? 1 : filter.Page;
            int pageSize = filter.PageSize < 1 ? 10 : Math.Min(filter.PageSize, 50);

            var query = OwnerReviews(ownerId).AsNoTracking();
            if (filter.FacilityId.HasValue) query = query.Where(r => r.FacilityId == filter.FacilityId.Value);
            if (filter.Rating.HasValue) query = query.Where(r => r.Rating == filter.Rating.Value);
            if (filter.Replied == true) query = query.Where(r => r.OwnerReply != null);
            if (filter.Replied == false) query = query.Where(r => r.OwnerReply == null);

            int total = await query.CountAsync();
            var items = await query
                .OrderByDescending(r => r.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(FacilityReviewService.ToResponse)
                .ToListAsync();

            return new ApiResponse<PagedResponse<MyFacilityReviewResponse>?>
            {
                StatusCode = 200,
                Message = total == 0 ? "Chưa có đánh giá nào phù hợp" : "Success",
                Data = new PagedResponse<MyFacilityReviewResponse> { Page = page, PageSize = pageSize, TotalItems = total, Items = items }
            };
        }

        public async Task<ApiResponse<OwnerReviewStatisticsResponse?>> GetStatisticsAsync(Guid ownerId, Guid? facilityId)
        {
            if (facilityId.HasValue)
            {
                var error = await CheckFacilityOwnershipAsync(ownerId, facilityId.Value);
                if (error != null) return Fail<OwnerReviewStatisticsResponse?>(error.Value.StatusCode, error.Value.Message);
            }

            // Lấy danh sách cơ sở để cả cơ sở chưa có review cũng xuất hiện trong thống kê
            var facilities = await _context.Facilities.AsNoTracking()
                .Where(f => f.OwnerId == ownerId && !f.IsDeleted && (facilityId == null || f.Id == facilityId))
                .Select(f => new { f.Id, f.Name })
                .ToListAsync();

            var since = DateTimeOffset.UtcNow.AddDays(-30);
            var groups = await OwnerReviews(ownerId).AsNoTracking()
                .Where(r => facilityId == null || r.FacilityId == facilityId)
                .GroupBy(r => new { r.FacilityId, r.Rating })
                .Select(g => new
                {
                    g.Key.FacilityId,
                    g.Key.Rating,
                    Count = g.Count(),
                    Replied = g.Count(r => r.OwnerReply != null),
                    Recent = g.Count(r => r.CreatedAt >= since)
                })
                .ToListAsync();

            int total = groups.Sum(g => g.Count);
            int replied = groups.Sum(g => g.Replied);

            var data = new OwnerReviewStatisticsResponse
            {
                TotalReviews = total,
                AverageRating = total == 0 ? 0 : Math.Round(groups.Sum(g => g.Rating * g.Count) / (double)total, 1),
                RepliedCount = replied,
                UnrepliedCount = total - replied,
                ReplyRate = total == 0 ? 0 : Math.Round(replied * 100.0 / total, 1),
                NewReviewsLast30Days = groups.Sum(g => g.Recent),
                RatingDistribution = BuildDistribution(groups.Select(g => (g.Rating, g.Count))),
                Facilities = facilities.Select(f =>
                {
                    var fg = groups.Where(g => g.FacilityId == f.Id).ToList();
                    int fTotal = fg.Sum(g => g.Count);
                    return new FacilityReviewStatisticsItem
                    {
                        FacilityId = f.Id,
                        FacilityName = f.Name,
                        TotalReviews = fTotal,
                        AverageRating = fTotal == 0 ? 0 : Math.Round(fg.Sum(g => g.Rating * g.Count) / (double)fTotal, 1),
                        UnrepliedCount = fTotal - fg.Sum(g => g.Replied),
                        RatingDistribution = BuildDistribution(fg.Select(g => (g.Rating, g.Count)))
                    };
                })
                .OrderByDescending(f => f.TotalReviews)
                .ToList()
            };

            return new ApiResponse<OwnerReviewStatisticsResponse?> { StatusCode = 200, Message = "Success", Data = data };
        }

        public async Task<ApiResponse<MyFacilityReviewResponse?>> ReplyAsync(Guid ownerId, Guid reviewId, ReplyFacilityReviewRequest request)
        {
            var (review, error) = await LoadOwnedReviewAsync(ownerId, reviewId);
            if (error != null) return Fail<MyFacilityReviewResponse?>(error.Value.StatusCode, error.Value.Message);

            if (review!.OwnerReply != null)
                return Fail<MyFacilityReviewResponse?>(409, "Bạn đã phản hồi đánh giá này. Vui lòng dùng chức năng sửa phản hồi.");

            var replyError = ValidateReply(request?.Reply);
            if (replyError != null) return Fail<MyFacilityReviewResponse?>(400, replyError);

            review.OwnerReply = request!.Reply.Trim();
            review.RepliedAt = DateTimeOffset.UtcNow;
            await _context.SaveChangesAsync();
            await NotifyReviewerAsync(review, false);

            return await ReloadAsync(reviewId, 201, "Đã phản hồi đánh giá.");
        }

        public async Task<ApiResponse<MyFacilityReviewResponse?>> UpdateReplyAsync(Guid ownerId, Guid reviewId, ReplyFacilityReviewRequest request)
        {
            var (review, error) = await LoadOwnedReviewAsync(ownerId, reviewId);
            if (error != null) return Fail<MyFacilityReviewResponse?>(error.Value.StatusCode, error.Value.Message);

            if (review!.OwnerReply == null)
                return Fail<MyFacilityReviewResponse?>(404, "Đánh giá này chưa có phản hồi để sửa.");

            var replyError = ValidateReply(request?.Reply);
            if (replyError != null) return Fail<MyFacilityReviewResponse?>(400, replyError);

            review.OwnerReply = request!.Reply.Trim();
            review.RepliedAt = DateTimeOffset.UtcNow;
            await _context.SaveChangesAsync();
            await NotifyReviewerAsync(review, true);

            return await ReloadAsync(reviewId, 200, "Đã cập nhật phản hồi.");
        }

        public async Task<ApiResponse<object?>> DeleteReplyAsync(Guid ownerId, Guid reviewId)
        {
            var (review, error) = await LoadOwnedReviewAsync(ownerId, reviewId);
            if (error != null) return Fail<object?>(error.Value.StatusCode, error.Value.Message);

            if (review!.OwnerReply == null)
                return Fail<object?>(404, "Đánh giá này chưa có phản hồi để xóa.");

            review.OwnerReply = null;
            review.RepliedAt = null;
            await _context.SaveChangesAsync();

            return new ApiResponse<object?> { StatusCode = 200, Message = "Đã xóa phản hồi.", Data = null };
        }

        private async Task<(FacilityReview? Review, (int StatusCode, string Message)? Error)> LoadOwnedReviewAsync(Guid ownerId, Guid reviewId)
        {
            var review = await _context.FacilityReviews
                .Include(r => r.Facility)
                .FirstOrDefaultAsync(r => r.Id == reviewId && !r.IsDeleted && !r.IsHidden && !r.Facility.IsDeleted);
            if (review == null) return (null, (404, "Không tìm thấy đánh giá."));
            if (review.Facility.OwnerId != ownerId) return (null, (403, "Bạn chỉ có thể phản hồi đánh giá thuộc cơ sở của mình."));
            return (review, null);
        }

        private async Task<(int StatusCode, string Message)?> CheckFacilityOwnershipAsync(Guid ownerId, Guid facilityId)
        {
            var ownerOfFacility = await _context.Facilities.AsNoTracking()
                .Where(f => f.Id == facilityId && !f.IsDeleted)
                .Select(f => (Guid?)f.OwnerId)
                .FirstOrDefaultAsync();
            if (ownerOfFacility == null) return (404, "Không tìm thấy cơ sở thể thao.");
            if (ownerOfFacility != ownerId) return (403, "Bạn không có quyền quản lý cơ sở này.");
            return null;
        }

        private async Task<ApiResponse<MyFacilityReviewResponse?>> ReloadAsync(Guid reviewId, int statusCode, string message)
        {
            var data = await _context.FacilityReviews.AsNoTracking()
                .Where(r => r.Id == reviewId)
                .Select(FacilityReviewService.ToResponse)
                .FirstAsync();
            return new ApiResponse<MyFacilityReviewResponse?> { StatusCode = statusCode, Message = message, Data = data };
        }

        private static string? ValidateReply(string? reply)
        {
            if (string.IsNullOrWhiteSpace(reply)) return "Vui lòng nhập nội dung phản hồi.";
            if (reply.Trim().Length > MaxReplyLength) return $"Nội dung phản hồi tối đa {MaxReplyLength} ký tự.";
            return null;
        }

        private static Dictionary<int, int> BuildDistribution(IEnumerable<(int Rating, int Count)> items)
        {
            var list = items.ToList();
            return Enumerable.Range(1, 5).ToDictionary(s => s, s => list.Where(i => i.Rating == s).Sum(i => i.Count));
        }

        private static ApiResponse<T> Fail<T>(int statusCode, string message) => new() { StatusCode = statusCode, Message = message, Data = default };
    }
}
