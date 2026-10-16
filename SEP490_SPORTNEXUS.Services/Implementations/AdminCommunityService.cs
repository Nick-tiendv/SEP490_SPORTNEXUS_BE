using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Repositories;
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
    /// <summary>
    /// Admin kiểm duyệt cộng đồng: xem toàn bộ bài viết, ẩn / hiện bài và bình luận vi phạm,
    /// thống kê, cấm đăng bài có thời hạn (không khóa tài khoản)
    /// </summary>
    public class AdminCommunityService : IAdminCommunityService
    {
        private const int TopCount = 5;
        private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

        private readonly ApplicationDbContext _context;
        private readonly INotificationService _notificationService;
        private readonly ILogger<AdminCommunityService> _logger;

        public AdminCommunityService(ApplicationDbContext context, INotificationService notificationService, ILogger<AdminCommunityService> logger)
        {
            _context = context;
            _notificationService = notificationService;
            _logger = logger;
        }

        // =========================================================================
        // BÀI VIẾT
        // =========================================================================

        public async Task<ApiResponse<PagedResponse<AdminPostListItemResponse>?>> GetPostsAsync(AdminCommunityPostFilterRequest f)
        {
            var status = (f.Status ?? "all").Trim().ToLowerInvariant();
            if (status is not ("all" or "visible" or "hidden" or "deleted"))
                return Fail<PagedResponse<AdminPostListItemResponse>?>(400, "status chỉ nhận: all, visible, hidden, deleted.");
            if (f.FromDate.HasValue && f.ToDate.HasValue && f.FromDate > f.ToDate)
                return Fail<PagedResponse<AdminPostListItemResponse>?>(400, "Ngày bắt đầu không được lớn hơn ngày kết thúc.");

            int page = f.Page < 1 ? 1 : f.Page;
            int pageSize = f.PageSize < 1 ? 20 : Math.Min(f.PageSize, 100);
            var now = DateTimeOffset.UtcNow;

            var query = _context.CommunityPosts.AsNoTracking().AsQueryable();
            query = status switch
            {
                "visible" => query.Where(p => !p.IsDeleted && !p.IsHidden),
                "hidden" => query.Where(p => !p.IsDeleted && p.IsHidden),
                "deleted" => query.Where(p => p.IsDeleted),
                _ => query
            };
            if (f.AuthorId.HasValue) query = query.Where(p => p.AuthorId == f.AuthorId.Value);
            if (f.FacilityId.HasValue) query = query.Where(p => p.FacilityId == f.FacilityId.Value);
            if (!string.IsNullOrWhiteSpace(f.Keyword))
            {
                var pattern = $"%{f.Keyword.Trim()}%";
                query = query.Where(p => EF.Functions.ILike(p.Content, pattern) || EF.Functions.ILike(p.Author.FullName, pattern));
            }
            if (f.FromDate.HasValue)
            {
                var from = f.FromDate.Value.ToUniversalTime();
                query = query.Where(p => p.CreatedAt >= from);
            }
            if (f.ToDate.HasValue)
            {
                // Chỉ truyền ngày => lấy trọn ngày (PostgreSQL chỉ nhận UTC)
                var to = f.ToDate.Value.TimeOfDay == TimeSpan.Zero ? f.ToDate.Value.AddDays(1).ToUniversalTime() : f.ToDate.Value.ToUniversalTime();
                query = query.Where(p => p.CreatedAt < to);
            }
            var reports = _context.SystemReports.Where(r => r.TargetType == ReportTargetType.COMMUNITY_POST);
            if (f.Reported == true) query = query.Where(p => reports.Any(r => r.TargetObjectId == p.Id));
            if (f.Reported == false) query = query.Where(p => !reports.Any(r => r.TargetObjectId == p.Id));

            int total = await query.CountAsync();
            var items = await query
                .OrderByDescending(p => p.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(p => new AdminPostListItemResponse
                {
                    Id = p.Id,
                    AuthorId = p.AuthorId,
                    AuthorName = p.Author.FullName,
                    AuthorPhone = p.Author.Phone,
                    Content = p.Content,
                    MediaCount = p.MediaUrls.Count,
                    FacilityId = p.FacilityId,
                    FacilityName = p.Facility != null ? p.Facility.Name : null,
                    CreatedAt = p.CreatedAt,
                    UpdatedAt = p.UpdatedAt,
                    Status = p.IsDeleted ? "DELETED" : p.IsHidden ? "HIDDEN" : "VISIBLE",
                    HiddenReason = p.HiddenReason,
                    HiddenAt = p.HiddenAt,
                    LikeCount = p.Reactions.Count(r => !r.IsDeleted),
                    CommentCount = p.Comments.Count(c => !c.IsDeleted && !c.IsHidden),
                    ReportCount = reports.Count(r => r.TargetObjectId == p.Id),
                    PendingReportCount = reports.Count(r => r.TargetObjectId == p.Id && (r.Status == ReportStatus.PENDING || r.Status == ReportStatus.OWNER_RESPONDED)),
                    AuthorBanned = p.Author.CommunityBannedUntil != null && p.Author.CommunityBannedUntil > now
                })
                .ToListAsync();

            return new ApiResponse<PagedResponse<AdminPostListItemResponse>?>
            {
                StatusCode = 200,
                Message = total == 0 ? "Không có bài viết nào phù hợp" : "Success",
                Data = new PagedResponse<AdminPostListItemResponse> { Page = page, PageSize = pageSize, TotalItems = total, Items = items }
            };
        }

        public async Task<ApiResponse<AdminPostDetailResponse?>> GetPostDetailAsync(Guid postId)
        {
            var now = DateTimeOffset.UtcNow;
            var reports = _context.SystemReports.Where(r => r.TargetType == ReportTargetType.COMMUNITY_POST && r.TargetObjectId == postId);

            var detail = await _context.CommunityPosts.AsNoTracking()
                .Where(p => p.Id == postId)
                .Select(p => new AdminPostDetailResponse
                {
                    Id = p.Id,
                    AuthorId = p.AuthorId,
                    AuthorName = p.Author.FullName,
                    AuthorPhone = p.Author.Phone,
                    AuthorEmail = p.Author.Email,
                    AuthorBannedUntil = p.Author.CommunityBannedUntil,
                    AuthorBanned = p.Author.CommunityBannedUntil != null && p.Author.CommunityBannedUntil > now,
                    Content = p.Content,
                    MediaUrls = p.MediaUrls,
                    MediaCount = p.MediaUrls.Count,
                    FacilityId = p.FacilityId,
                    FacilityName = p.Facility != null ? p.Facility.Name : null,
                    LfgCardId = p.LfgCardId,
                    TournamentId = p.TournamentId,
                    CreatedAt = p.CreatedAt,
                    UpdatedAt = p.UpdatedAt,
                    Status = p.IsDeleted ? "DELETED" : p.IsHidden ? "HIDDEN" : "VISIBLE",
                    HiddenReason = p.HiddenReason,
                    HiddenAt = p.HiddenAt,
                    HiddenById = p.HiddenById,
                    HiddenByName = _context.Accounts.Where(a => a.Id == p.HiddenById).Select(a => a.FullName).FirstOrDefault(),
                    LikeCount = p.Reactions.Count(r => !r.IsDeleted),
                    CommentCount = p.Comments.Count(c => !c.IsDeleted && !c.IsHidden),
                    ReportCount = reports.Count(),
                    PendingReportCount = reports.Count(r => r.Status == ReportStatus.PENDING || r.Status == ReportStatus.OWNER_RESPONDED)
                })
                .FirstOrDefaultAsync();
            if (detail == null) return Fail<AdminPostDetailResponse?>(404, "Không tìm thấy bài viết.");

            detail.Comments = await _context.PostComments.AsNoTracking()
                .Where(c => c.PostId == postId)
                .OrderBy(c => c.CreatedAt)
                .Select(c => new AdminCommentResponse
                {
                    Id = c.Id,
                    ParentCommentId = c.ParentCommentId,
                    UserId = c.UserId,
                    UserName = c.User.FullName,
                    Content = c.Content,
                    CreatedAt = c.CreatedAt,
                    Status = c.IsDeleted ? "DELETED" : c.IsHidden ? "HIDDEN" : "VISIBLE",
                    HiddenReason = c.HiddenReason
                })
                .ToListAsync();

            detail.Reports = await reports.AsNoTracking()
                .OrderByDescending(r => r.CreatedAt)
                .Select(r => new AdminPostReportResponse
                {
                    Id = r.Id,
                    ReporterId = r.ReporterId,
                    ReporterName = r.Reporter.FullName,
                    Reason = r.Reason,
                    Description = r.Description,
                    Status = r.Status.ToString(),
                    CreatedAt = r.CreatedAt
                })
                .ToListAsync();

            return new ApiResponse<AdminPostDetailResponse?> { StatusCode = 200, Message = "Success", Data = detail };
        }

        public async Task<ApiResponse<object?>> HidePostAsync(Guid adminId, Guid postId, HideContentRequest request)
        {
            if (string.IsNullOrWhiteSpace(request?.Reason)) return Fail<object?>(400, "Vui lòng nhập lý do.");

            var post = await _context.CommunityPosts.FirstOrDefaultAsync(p => p.Id == postId && !p.IsDeleted);
            if (post == null) return Fail<object?>(404, "Không tìm thấy bài viết hoặc bài đã bị xóa.");
            if (post.IsHidden) return Fail<object?>(409, "Bài viết đã bị ẩn trước đó.");

            post.IsHidden = true;
            post.HiddenReason = request!.Reason.Trim();
            post.HiddenAt = DateTimeOffset.UtcNow;
            post.HiddenById = adminId;
            await _context.SaveChangesAsync();

            await NotifySafelyAsync(post.AuthorId, "Bài viết của bạn đã bị ẩn",
                $"Bài viết \"{Preview(post.Content)}\" đã bị Quản trị viên ẩn. Lý do: {post.HiddenReason}");
            return new ApiResponse<object?> { StatusCode = 200, Message = "Đã ẩn bài viết." };
        }

        public async Task<ApiResponse<object?>> UnhidePostAsync(Guid postId)
        {
            var post = await _context.CommunityPosts.FirstOrDefaultAsync(p => p.Id == postId && !p.IsDeleted);
            if (post == null) return Fail<object?>(404, "Không tìm thấy bài viết hoặc bài đã bị xóa.");
            if (!post.IsHidden) return Fail<object?>(409, "Bài viết đang hiển thị.");

            post.IsHidden = false;
            post.HiddenReason = null;
            post.HiddenAt = null;
            post.HiddenById = null;
            await _context.SaveChangesAsync();

            await NotifySafelyAsync(post.AuthorId, "Bài viết của bạn đã được hiển thị lại",
                $"Bài viết \"{Preview(post.Content)}\" đã được Quản trị viên hiển thị lại.");
            return new ApiResponse<object?> { StatusCode = 200, Message = "Đã hiển thị lại bài viết." };
        }

        // =========================================================================
        // BÌNH LUẬN
        // =========================================================================

        public async Task<ApiResponse<object?>> HideCommentAsync(Guid adminId, Guid commentId, HideContentRequest request)
        {
            if (string.IsNullOrWhiteSpace(request?.Reason)) return Fail<object?>(400, "Vui lòng nhập lý do.");

            var comment = await _context.PostComments.FirstOrDefaultAsync(c => c.Id == commentId && !c.IsDeleted);
            if (comment == null) return Fail<object?>(404, "Không tìm thấy bình luận hoặc bình luận đã bị xóa.");
            if (comment.IsHidden) return Fail<object?>(409, "Bình luận đã bị ẩn trước đó.");

            comment.IsHidden = true;
            comment.HiddenReason = request!.Reason.Trim();
            comment.HiddenAt = DateTimeOffset.UtcNow;
            comment.HiddenById = adminId;
            await _context.SaveChangesAsync();

            await NotifySafelyAsync(comment.UserId, "Bình luận của bạn đã bị ẩn",
                $"Bình luận \"{Preview(comment.Content)}\" đã bị Quản trị viên ẩn. Lý do: {comment.HiddenReason}");
            return new ApiResponse<object?> { StatusCode = 200, Message = "Đã ẩn bình luận." };
        }

        public async Task<ApiResponse<object?>> UnhideCommentAsync(Guid commentId)
        {
            var comment = await _context.PostComments.FirstOrDefaultAsync(c => c.Id == commentId && !c.IsDeleted);
            if (comment == null) return Fail<object?>(404, "Không tìm thấy bình luận hoặc bình luận đã bị xóa.");
            if (!comment.IsHidden) return Fail<object?>(409, "Bình luận đang hiển thị.");

            comment.IsHidden = false;
            comment.HiddenReason = null;
            comment.HiddenAt = null;
            comment.HiddenById = null;
            await _context.SaveChangesAsync();
            return new ApiResponse<object?> { StatusCode = 200, Message = "Đã hiển thị lại bình luận." };
        }

        // =========================================================================
        // THỐNG KÊ
        // =========================================================================

        public async Task<ApiResponse<AdminCommunityStatisticsResponse?>> GetStatisticsAsync(int days)
        {
            if (days < 1 || days > 90) return Fail<AdminCommunityStatisticsResponse?>(400, "days phải từ 1 đến 90.");

            var now = DateTimeOffset.UtcNow;
            var todayVn = now.ToOffset(VietnamOffset).Date;
            var sinceUtc = new DateTimeOffset(todayVn.AddDays(-(days - 1)), VietnamOffset).ToUniversalTime();

            var posts = _context.CommunityPosts.AsNoTracking();
            var comments = _context.PostComments.AsNoTracking();
            var postReports = _context.SystemReports.AsNoTracking().Where(r => r.TargetType == ReportTargetType.COMMUNITY_POST);

            var data = new AdminCommunityStatisticsResponse
            {
                Days = days,
                TotalPosts = await posts.CountAsync(),
                VisiblePosts = await posts.CountAsync(p => !p.IsDeleted && !p.IsHidden),
                HiddenPosts = await posts.CountAsync(p => !p.IsDeleted && p.IsHidden),
                DeletedPosts = await posts.CountAsync(p => p.IsDeleted),
                TotalComments = await comments.CountAsync(c => !c.IsDeleted),
                HiddenComments = await comments.CountAsync(c => !c.IsDeleted && c.IsHidden),
                TotalLikes = await _context.PostReactions.CountAsync(r => !r.IsDeleted),
                PendingPostReports = await postReports.CountAsync(r => r.Status == ReportStatus.PENDING || r.Status == ReportStatus.OWNER_RESPONDED),
                BannedUsers = await _context.Accounts.CountAsync(a => a.CommunityBannedUntil != null && a.CommunityBannedUntil > now)
            };

            // Theo ngày (giờ Việt Nam): lấy mốc thời gian rồi gom nhóm trong bộ nhớ
            var postTimes = await posts.Where(p => p.CreatedAt >= sinceUtc).Select(p => p.CreatedAt).ToListAsync();
            var commentTimes = await comments.Where(c => c.CreatedAt >= sinceUtc).Select(c => c.CreatedAt).ToListAsync();
            data.Daily = Enumerable.Range(0, days).Select(i =>
            {
                var day = todayVn.AddDays(-(days - 1) + i);
                return new CommunityDailyStatItem
                {
                    Date = day.ToString("yyyy-MM-dd"),
                    Posts = postTimes.Count(t => t.ToOffset(VietnamOffset).Date == day),
                    Comments = commentTimes.Count(t => t.ToOffset(VietnamOffset).Date == day)
                };
            }).ToList();

            var reportCounts = await postReports.Where(r => r.TargetObjectId != null)
                .GroupBy(r => r.TargetObjectId!.Value)
                .Select(g => new { PostId = g.Key, Count = g.Count() })
                .OrderByDescending(x => x.Count)
                .Take(TopCount)
                .ToListAsync();
            var reportedIds = reportCounts.Select(x => x.PostId).ToList();
            var reportedPosts = await posts.Where(p => reportedIds.Contains(p.Id))
                .Select(p => new { p.Id, p.Author.FullName, p.Content, p.IsDeleted, p.IsHidden })
                .ToDictionaryAsync(p => p.Id);
            data.MostReportedPosts = reportCounts.Where(x => reportedPosts.ContainsKey(x.PostId)).Select(x =>
            {
                var p = reportedPosts[x.PostId];
                return new CommunityTopPostItem
                {
                    PostId = x.PostId,
                    AuthorName = p.FullName,
                    ContentPreview = Preview(p.Content),
                    ReportCount = x.Count,
                    Status = p.IsDeleted ? "DELETED" : p.IsHidden ? "HIDDEN" : "VISIBLE"
                };
            }).ToList();

            // Tác giả tích cực trong khoảng thống kê: nhiều bài trước, rồi tới nhiều bình luận
            var postAuthors = await posts.Where(p => p.CreatedAt >= sinceUtc && !p.IsDeleted)
                .GroupBy(p => p.AuthorId).Select(g => new { UserId = g.Key, Count = g.Count() }).ToListAsync();
            var commentAuthors = await comments.Where(c => c.CreatedAt >= sinceUtc && !c.IsDeleted)
                .GroupBy(c => c.UserId).Select(g => new { UserId = g.Key, Count = g.Count() }).ToListAsync();
            var topIds = postAuthors.Select(a => a.UserId).Union(commentAuthors.Select(a => a.UserId))
                .Select(id => new
                {
                    UserId = id,
                    Posts = postAuthors.FirstOrDefault(a => a.UserId == id)?.Count ?? 0,
                    Comments = commentAuthors.FirstOrDefault(a => a.UserId == id)?.Count ?? 0
                })
                .OrderByDescending(a => a.Posts).ThenByDescending(a => a.Comments)
                .Take(TopCount)
                .ToList();
            var ids = topIds.Select(a => a.UserId).ToList();
            var names = await _context.Accounts.Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => a.FullName);
            data.MostActiveAuthors = topIds.Select(a => new CommunityTopAuthorItem
            {
                UserId = a.UserId,
                FullName = names.GetValueOrDefault(a.UserId) ?? "",
                PostCount = a.Posts,
                CommentCount = a.Comments
            }).ToList();

            return new ApiResponse<AdminCommunityStatisticsResponse?> { StatusCode = 200, Message = "Success", Data = data };
        }

        // =========================================================================
        // CẤM ĐĂNG BÀI
        // =========================================================================

        public async Task<ApiResponse<object?>> BanUserAsync(Guid userId, CommunityBanRequest request)
        {
            if (request.Days < 1 || request.Days > 365) return Fail<object?>(400, "Số ngày cấm phải từ 1 đến 365.");
            if (string.IsNullOrWhiteSpace(request.Reason)) return Fail<object?>(400, "Vui lòng nhập lý do cấm.");

            var account = await _context.Accounts.FirstOrDefaultAsync(a => a.Id == userId && !a.IsDeleted);
            if (account == null) return Fail<object?>(404, "Không tìm thấy tài khoản.");
            if (account.RoleId == RoleIdsAdmin) return Fail<object?>(400, "Không thể cấm tài khoản Quản trị viên.");

            account.CommunityBannedUntil = DateTimeOffset.UtcNow.AddDays(request.Days);
            account.CommunityBanReason = request.Reason.Trim();
            await _context.SaveChangesAsync();

            var until = account.CommunityBannedUntil.Value.ToOffset(VietnamOffset);
            await NotifySafelyAsync(userId, "Bạn bị tạm cấm đăng bài cộng đồng",
                $"Bạn không thể đăng bài và bình luận đến {until:HH:mm dd/MM/yyyy}. Lý do: {account.CommunityBanReason}");
            return new ApiResponse<object?>
            {
                StatusCode = 200,
                Message = $"Đã cấm đăng bài {request.Days} ngày (đến {until:HH:mm dd/MM/yyyy}).",
                Data = new { userId, bannedUntil = account.CommunityBannedUntil }
            };
        }

        public async Task<ApiResponse<object?>> UnbanUserAsync(Guid userId)
        {
            var account = await _context.Accounts.FirstOrDefaultAsync(a => a.Id == userId && !a.IsDeleted);
            if (account == null) return Fail<object?>(404, "Không tìm thấy tài khoản.");
            if (account.CommunityBannedUntil == null || account.CommunityBannedUntil <= DateTimeOffset.UtcNow)
                return Fail<object?>(409, "Tài khoản này không bị cấm đăng bài.");

            account.CommunityBannedUntil = null;
            account.CommunityBanReason = null;
            await _context.SaveChangesAsync();

            await NotifySafelyAsync(userId, "Bạn đã được bỏ cấm đăng bài", "Bạn có thể đăng bài và bình luận cộng đồng trở lại.");
            return new ApiResponse<object?> { StatusCode = 200, Message = "Đã bỏ cấm đăng bài." };
        }

        public async Task<ApiResponse<IEnumerable<CommunityBannedUserResponse>>> GetBannedUsersAsync()
        {
            var now = DateTimeOffset.UtcNow;
            var items = await _context.Accounts.AsNoTracking()
                .Where(a => a.CommunityBannedUntil != null && a.CommunityBannedUntil > now)
                .OrderBy(a => a.CommunityBannedUntil)
                .Select(a => new CommunityBannedUserResponse
                {
                    UserId = a.Id,
                    FullName = a.FullName,
                    Phone = a.Phone,
                    BannedUntil = a.CommunityBannedUntil!.Value,
                    Reason = a.CommunityBanReason
                })
                .ToListAsync();
            return new ApiResponse<IEnumerable<CommunityBannedUserResponse>>
            {
                StatusCode = 200,
                Message = items.Count == 0 ? "Không có tài khoản nào đang bị cấm" : "Success",
                Data = items
            };
        }

        // =========================================================================
        // HELPERS
        // =========================================================================

        private static readonly Guid RoleIdsAdmin = SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities.RoleIds.Admin;

        private static string Preview(string content) => content.Length <= 60 ? content : content[..60] + "...";

        private async Task NotifySafelyAsync(Guid userId, string title, string body)
        {
            // Thông báo là phụ: lỗi gửi thông báo không làm hỏng thao tác kiểm duyệt
            try
            {
                await _notificationService.SendAndLogNotificationAsync(userId, title, body, "COMMUNITY_MODERATION");
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Send community moderation notification failed for user {UserId}", userId);
            }
        }

        private static ApiResponse<T> Fail<T>(int statusCode, string message) => new() { StatusCode = statusCode, Message = message, Data = default };
    }
}
