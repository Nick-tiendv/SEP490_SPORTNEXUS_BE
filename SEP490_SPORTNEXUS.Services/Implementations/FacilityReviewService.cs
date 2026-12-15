using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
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
        /// <summary>Đánh giá chỉ được sửa 1 lần, trong khoảng này tính từ lúc đánh giá</summary>
        public static TimeSpan EditWindow => RuntimeSettings.Hours(SettingKeys.FacilityReviewEditHours);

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
            HiddenReason = r.HiddenReason,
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

        /// <summary>Lượt chơi được đánh giá (đã xác định cơ sở và sân con)</summary>
        private sealed record ReviewTarget(Guid FacilityId, Guid? CourtId, Guid? BookingId, Guid? LfgCardId, Guid? TournamentId);

        public async Task<ApiResponse<FacilityReviewEligibilityResponse?>> CheckEligibilityAsync(Guid userId, FacilityReviewTargetRequest request)
        {
            var (target, reason, existingId, _) = await EvaluateEligibilityAsync(userId, request);
            bool canReview = target != null;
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

            var (target, reason, _, statusCode) = await EvaluateEligibilityAsync(userId, request);
            if (target == null) return Fail<MyFacilityReviewResponse?>(statusCode, reason!);

            var review = new FacilityReview
            {
                Id = Guid.NewGuid(),
                FacilityId = target.FacilityId,
                CourtId = target.CourtId,
                BookingId = target.BookingId,
                LfgCardId = target.LfgCardId,
                TournamentId = target.TournamentId,
                UserId = userId,
                Rating = request.Rating,
                Comment = NormalizeComment(request.Comment),
                CreatedAt = DateTimeOffset.UtcNow
            };
            _context.FacilityReviews.Add(review);
            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                // Gửi 2 lần cùng lúc: chỉ mục duy nhất theo lượt chơi chặn bản thứ 2
                return Fail<MyFacilityReviewResponse?>(409, AlreadyReviewedMessage);
            }

            // Báo chủ sân có đánh giá mới
            var facility = await _context.Facilities.AsNoTracking().Where(f => f.Id == target.FacilityId).Select(f => new { f.OwnerId, f.Name }).FirstOrDefaultAsync();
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
            if (review.EditedAt != null) return Fail<MyFacilityReviewResponse?>(400, "Bạn đã sửa đánh giá này 1 lần, không thể sửa thêm.");
            if (DateTimeOffset.UtcNow > review.CreatedAt + EditWindow)
                return Fail<MyFacilityReviewResponse?>(400, $"Chỉ được sửa đánh giá trong {EditWindow.TotalHours:0} giờ kể từ lúc đánh giá.");

            bool changed = (request.Rating.HasValue && request.Rating.Value != review.Rating)
                || (request.Comment != null && NormalizeComment(request.Comment) != review.Comment);
            if (request.Rating.HasValue) review.Rating = request.Rating.Value;
            if (request.Comment != null) review.Comment = NormalizeComment(request.Comment);
            // Gửi lại y nguyên thì không tính là lượt sửa
            if (changed) review.EditedAt = DateTimeOffset.UtcNow;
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

            // Xóa mềm để còn đối soát khi có khiếu nại; lượt chơi của đánh giá đã xóa không được đánh giá lại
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

        private const string AlreadyReviewedMessage = "Bạn đã đánh giá lượt chơi này rồi.";

        /// <summary>
        /// Điều kiện đánh giá 1 lượt chơi (đơn đặt sân / kèo LFG / giải đấu, đúng 1 trong 3): lượt chơi tồn tại, cơ sở còn hoạt động,
        /// không phải chủ sân, người dùng đã check-in VÀ đã check-out ở lượt chơi đó, lượt chơi chưa từng được đánh giá (kể cả đánh giá đã xóa).
        /// Chủ kèo LFG đánh giá theo đơn đặt sân của kèo; người nhận suất đánh giá theo kèo
        /// </summary>
        private async Task<(ReviewTarget? Target, string? Reason, Guid? ExistingReviewId, int StatusCode)> EvaluateEligibilityAsync(Guid userId, FacilityReviewTargetRequest request)
        {
            int sources = (request.BookingId.HasValue ? 1 : 0) + (request.LfgCardId.HasValue ? 1 : 0) + (request.TournamentId.HasValue ? 1 : 0);
            if (sources != 1) return (null, "Vui lòng chọn đúng 1 lượt chơi cần đánh giá (bookingId, lfgCardId hoặc tournamentId).", null, 400);

            ReviewTarget? target;
            IQueryable<CheckInLog> logs;
            IQueryable<FacilityReview> previous;
            string notFound;
            if (request.BookingId is Guid bookingId)
            {
                target = await _context.Bookings.AsNoTracking().Where(b => b.Id == bookingId && !b.IsDeleted)
                    .Select(b => new ReviewTarget(b.CourtSlot.Court.FacilityId, b.CourtSlot.CourtId, b.Id, null, null)).FirstOrDefaultAsync();
                logs = _context.CheckInLogs.Where(c => c.BookingParticipant != null && c.BookingParticipant.BookingId == bookingId && c.BookingParticipant.UserId == userId);
                previous = _context.FacilityReviews.Where(r => r.UserId == userId && r.BookingId == bookingId);
                notFound = "Không tìm thấy đơn đặt sân.";
            }
            else if (request.LfgCardId is Guid cardId)
            {
                target = await _context.LfgCards.AsNoTracking().Where(c => c.Id == cardId && !c.IsDeleted)
                    .Select(c => new ReviewTarget(c.Booking.CourtSlot.Court.FacilityId, c.Booking.CourtSlot.CourtId, null, c.Id, null)).FirstOrDefaultAsync();
                logs = _context.CheckInLogs.Where(c => c.LfgParticipant != null && c.LfgParticipant.LfgCardId == cardId && c.LfgParticipant.UserId == userId);
                previous = _context.FacilityReviews.Where(r => r.UserId == userId && r.LfgCardId == cardId);
                notFound = "Không tìm thấy kèo.";
            }
            else
            {
                var tournamentId = request.TournamentId!.Value;
                target = await _context.Tournaments.AsNoTracking().Where(t => t.Id == tournamentId && !t.IsDeleted)
                    .Select(t => new ReviewTarget(t.FacilityId, null, null, null, t.Id)).FirstOrDefaultAsync();
                logs = _context.CheckInLogs.Where(c => c.TournamentParticipant != null && c.TournamentParticipant.TournamentId == tournamentId && c.TournamentParticipant.UserId == userId);
                previous = _context.FacilityReviews.Where(r => r.UserId == userId && r.TournamentId == tournamentId);
                notFound = "Không tìm thấy giải đấu.";
            }
            if (target == null) return (null, notFound, null, 404);

            var facility = await _context.Facilities.AsNoTracking()
                .Where(f => f.Id == target.FacilityId && !f.IsDeleted)
                .Select(f => new { f.OwnerId })
                .FirstOrDefaultAsync();
            if (facility == null) return (null, "Không tìm thấy cơ sở thể thao.", null, 404);
            if (facility.OwnerId == userId) return (null, "Bạn không thể tự đánh giá cơ sở của mình.", null, 403);

            var old = await previous.Select(r => new { r.Id, r.IsDeleted }).FirstOrDefaultAsync();
            if (old != null && !old.IsDeleted) return (null, AlreadyReviewedMessage, old.Id, 409);
            // Xóa rồi đánh giá lại sẽ lách được luật chỉ sửa 1 lần
            if (old != null) return (null, "Bạn đã xóa đánh giá của lượt chơi này nên không thể đánh giá lại.", null, 400);

            if (!await logs.AnyAsync(c => !c.IsDeleted))
                return (null, "Bạn cần check-in chơi lượt này trước khi đánh giá.", null, 403);
            if (!await logs.AnyAsync(c => !c.IsDeleted && c.CheckedOutAt != null))
                return (null, "Bạn chỉ được đánh giá sau khi đã check-out (kết thúc lượt chơi).", null, 403);

            return (target, null, null, 200);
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
