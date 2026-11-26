using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    public class FacilityReviewService : IFacilityReviewService
    {
        private const int MaxCommentLength = 1000;
        /// <summary>Đã xóa từ chừng này đánh giá tại 1 cơ sở thì không được đánh giá lại cơ sở đó</summary>
        public const int MaxDeletedReviewsPerFacility = 2;

        private readonly ApplicationDbContext _context;
        private readonly INotificationService _notificationService;

        public FacilityReviewService(ApplicationDbContext context, INotificationService notificationService)
        {
            _context = context;
            _notificationService = notificationService;
        }

        internal static readonly Expression<Func<FacilityReview, MyFacilityReviewResponse>> ToResponse = r => new MyFacilityReviewResponse
        {
            Id = r.Id,
            UserId = r.UserId,
            UserFullName = r.User.FullName,
            UserAvatarUrl = r.User.AvatarUrl,
            Rating = r.Rating,
            Comment = r.Comment,
            CreatedAt = r.CreatedAt,
            OwnerReply = r.OwnerReply,
            RepliedAt = r.RepliedAt,
            FacilityId = r.FacilityId,
            FacilityName = r.Facility.Name,
            FacilityAddress = r.Facility.StreetAddress,
            FacilityThumbnailUrl = r.Facility.Images.Where(i => !i.IsDeleted).OrderByDescending(i => i.IsThumbnail).Select(i => i.ImageUrl).FirstOrDefault(),
            IsHidden = r.IsHidden,
            HiddenReason = r.HiddenReason
        };

        public async Task<ApiResponse<FacilityReviewEligibilityResponse?>> CheckEligibilityAsync(Guid userId, Guid facilityId)
        {
            var (canReview, reason, existingId, _) = await EvaluateEligibilityAsync(userId, facilityId);
            return new ApiResponse<FacilityReviewEligibilityResponse?>
            {
                StatusCode = 200,
                Message = "Success",
                Data = new FacilityReviewEligibilityResponse { CanReview = canReview, Reason = reason, ExistingReviewId = existingId }
            };
        }

        public async Task<ApiResponse<MyFacilityReviewResponse?>> CreateAsync(Guid userId, CreateFacilityReviewRequest request)
        {
            var error = ValidateContent(request.Rating, request.Comment);
            if (error != null) return Fail<MyFacilityReviewResponse?>(400, error);

            var (canReview, reason, _, statusCode) = await EvaluateEligibilityAsync(userId, request.FacilityId);
            if (!canReview) return Fail<MyFacilityReviewResponse?>(statusCode, reason!);

            var review = new FacilityReview
            {
                Id = Guid.NewGuid(),
                FacilityId = request.FacilityId,
                UserId = userId,
                Rating = request.Rating,
                Comment = NormalizeComment(request.Comment),
                CreatedAt = DateTimeOffset.UtcNow
            };
            _context.FacilityReviews.Add(review);
            await _context.SaveChangesAsync();

            // Báo chủ sân có đánh giá mới
            var facility = await _context.Facilities.AsNoTracking().Where(f => f.Id == request.FacilityId).Select(f => new { f.OwnerId, f.Name }).FirstOrDefaultAsync();
            if (facility != null)
            {
                try
                {
                    var reviewerName = await _context.Accounts.Where(a => a.Id == userId).Select(a => a.FullName).FirstOrDefaultAsync();
                    await _notificationService.SendAndLogNotificationAsync(facility.OwnerId, "Sân của bạn có đánh giá mới",
                        $"{reviewerName} đã đánh giá {review.Rating} sao cho {facility.Name}.", NotificationTypes.Review, NotificationReferenceTypes.FacilityReview, review.Id);
                }
                catch
                {
                    // Thông báo là phụ
                }
            }

            var data = await _context.FacilityReviews.AsNoTracking().Where(r => r.Id == review.Id).Select(ToResponse).FirstAsync();
            return new ApiResponse<MyFacilityReviewResponse?> { StatusCode = 201, Message = "Cảm ơn bạn đã đánh giá sân!", Data = data };
        }

        public async Task<ApiResponse<MyFacilityReviewResponse?>> UpdateAsync(Guid userId, Guid reviewId, UpdateFacilityReviewRequest request)
        {
            if (!request.Rating.HasValue && request.Comment == null)
                return Fail<MyFacilityReviewResponse?>(400, "Vui lòng nhập số sao hoặc nội dung cần sửa.");

            var error = ValidateContent(request.Rating ?? 1, request.Comment);
            if (error != null) return Fail<MyFacilityReviewResponse?>(400, error);

            var review = await _context.FacilityReviews.FirstOrDefaultAsync(r => r.Id == reviewId && !r.IsDeleted);
            if (review == null) return Fail<MyFacilityReviewResponse?>(404, "Không tìm thấy đánh giá.");
            if (review.UserId != userId) return Fail<MyFacilityReviewResponse?>(403, "Bạn chỉ có thể sửa đánh giá của chính mình.");

            bool changed = (request.Rating.HasValue && request.Rating.Value != review.Rating)
                || (request.Comment != null && NormalizeComment(request.Comment) != review.Comment);
            if (request.Rating.HasValue) review.Rating = request.Rating.Value;
            if (request.Comment != null) review.Comment = NormalizeComment(request.Comment);
            await _context.SaveChangesAsync();

            // Đánh giá đã được chủ sân phản hồi mà khách sửa: báo chủ sân để xem lại phản hồi
            if (changed && review.OwnerReply != null)
            {
                try
                {
                    var facility = await _context.Facilities.AsNoTracking().Where(f => f.Id == review.FacilityId).Select(f => new { f.OwnerId, f.Name }).FirstAsync();
                    await _notificationService.SendAndLogNotificationAsync(facility.OwnerId, "Khách đã sửa đánh giá bạn đã phản hồi",
                        $"Một đánh giá tại {facility.Name} (bạn đã phản hồi) vừa được khách sửa thành {review.Rating} sao. Hãy xem lại phản hồi của bạn.",
                        NotificationTypes.Review, NotificationReferenceTypes.FacilityReview, review.Id);
                }
                catch { /* Thông báo là phụ */ }
            }

            var data = await _context.FacilityReviews.AsNoTracking().Where(r => r.Id == reviewId).Select(ToResponse).FirstAsync();
            return new ApiResponse<MyFacilityReviewResponse?> { StatusCode = 200, Message = "Cập nhật đánh giá thành công.", Data = data };
        }

        public async Task<ApiResponse<object?>> DeleteAsync(Guid userId, Guid reviewId, bool isAdmin = false)
        {
            var review = await _context.FacilityReviews.FirstOrDefaultAsync(r => r.Id == reviewId && !r.IsDeleted);
            if (review == null) return Fail<object?>(404, "Không tìm thấy đánh giá.");
            if (review.UserId != userId && !isAdmin) return Fail<object?>(403, "Bạn chỉ có thể xóa đánh giá của chính mình.");

            // Xóa mềm để còn đối soát khi có khiếu nại; user có thể đánh giá lại sân sau khi xóa
            review.IsDeleted = true;
            await _context.SaveChangesAsync();

            return new ApiResponse<object?> { StatusCode = 200, Message = "Đã xóa đánh giá.", Data = null };
        }

        public async Task<ApiResponse<MyFacilityReviewResponse?>> GetByIdAsync(Guid reviewId)
        {
            var data = await _context.FacilityReviews.AsNoTracking()
                .Where(r => r.Id == reviewId && !r.IsDeleted && !r.IsHidden)
                .Select(ToResponse)
                .FirstOrDefaultAsync();
            if (data == null) return Fail<MyFacilityReviewResponse?>(404, "Không tìm thấy đánh giá.");
            return new ApiResponse<MyFacilityReviewResponse?> { StatusCode = 200, Message = "Success", Data = data };
        }

        public async Task<ApiResponse<PagedResponse<MyFacilityReviewResponse>?>> GetMyReviewsAsync(Guid userId, int page, int pageSize)
        {
            page = page < 1 ? 1 : page;
            pageSize = pageSize < 1 ? 10 : Math.Min(pageSize, 50);

            var query = _context.FacilityReviews.AsNoTracking().Where(r => r.UserId == userId && !r.IsDeleted);
            int total = await query.CountAsync();
            var items = await query
                .OrderByDescending(r => r.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(ToResponse)
                .ToListAsync();

            return new ApiResponse<PagedResponse<MyFacilityReviewResponse>?>
            {
                StatusCode = 200,
                Message = total == 0 ? "Bạn chưa đánh giá sân nào" : "Success",
                Data = new PagedResponse<MyFacilityReviewResponse> { Page = page, PageSize = pageSize, TotalItems = total, Items = items }
            };
        }

        /// <summary>
        /// Điều kiện đánh giá: sân tồn tại, không phải chủ sân, đã từng check-in tại sân, và chưa có đánh giá nào còn hiệu lực
        /// </summary>
        private async Task<(bool CanReview, string? Reason, Guid? ExistingReviewId, int StatusCode)> EvaluateEligibilityAsync(Guid userId, Guid facilityId)
        {
            var facility = await _context.Facilities.AsNoTracking()
                .Where(f => f.Id == facilityId && !f.IsDeleted)
                .Select(f => new { f.OwnerId })
                .FirstOrDefaultAsync();
            if (facility == null) return (false, "Không tìm thấy cơ sở thể thao.", null, 404);

            if (facility.OwnerId == userId) return (false, "Bạn không thể tự đánh giá cơ sở của mình.", null, 403);

            var existingId = await _context.FacilityReviews
                .Where(r => r.FacilityId == facilityId && r.UserId == userId && !r.IsDeleted)
                .Select(r => (Guid?)r.Id)
                .FirstOrDefaultAsync();
            if (existingId.HasValue) return (false, "Bạn đã đánh giá sân này rồi. Bạn có thể sửa đánh giá cũ.", existingId, 409);
            // Chống xóa rồi đánh giá lại liên tục (spam thông báo / thao túng số sao)
            int deletedCount = await _context.FacilityReviews.CountAsync(r => r.FacilityId == facilityId && r.UserId == userId && r.IsDeleted);
            if (deletedCount >= MaxDeletedReviewsPerFacility)
                return (false, $"Bạn đã xóa đánh giá sân này {deletedCount} lần nên không thể đánh giá lại.", null, 400);

            bool hasCheckedIn = await _context.CheckInLogs.AnyAsync(c => c.FacilityId == facilityId &&
                    ((c.BookingParticipant != null && c.BookingParticipant.UserId == userId) ||
                     (c.LfgParticipant != null && c.LfgParticipant.UserId == userId) ||
                     (c.TournamentParticipant != null && c.TournamentParticipant.UserId == userId)))
                || await _context.Bookings.AnyAsync(b => !b.IsDeleted && b.Status == BookingStatus.CHECKED_IN &&
                    b.CourtSlot.Court.FacilityId == facilityId &&
                    (b.HostId == userId || b.Participants.Any(p => p.UserId == userId && p.IsCheckedIn)));
            if (!hasCheckedIn) return (false, "Bạn cần check-in chơi tại sân này ít nhất 1 lần trước khi đánh giá.", null, 403);

            return (true, null, null, 200);
        }

        private static string? ValidateContent(int rating, string? comment)
        {
            if (rating < 1 || rating > 5) return "Số sao phải từ 1 đến 5.";
            if (comment != null && comment.Trim().Length > MaxCommentLength) return $"Nội dung đánh giá tối đa {MaxCommentLength} ký tự.";
            return null;
        }

        private static string? NormalizeComment(string? comment) => string.IsNullOrWhiteSpace(comment) ? null : comment.Trim();

        private static ApiResponse<T> Fail<T>(int statusCode, string message) => new() { StatusCode = statusCode, Message = message, Data = default };
    }
}
