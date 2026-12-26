using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Socials;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Cộng đồng: bài viết, bình luận (lồng 1 cấp), lượt thích; bài có thể chia sẻ kèo LFG hoặc giải đấu.
    /// Bài / bình luận bị xóa (IsDeleted) hoặc bị Admin ẩn (IsHidden) không hiển thị và không tương tác được.
    /// </summary>
    public class CommunityService : ICommunityService
    {
        private const int MaxMediaPerPost = 10;
        private static int HotWindowDays => RuntimeSettings.Int(SettingKeys.CommunityHotWindowDays);
        /// <summary>Bình luận chỉ sửa được trong 15 phút sau khi đăng</summary>
        public static TimeSpan CommentEditWindow => RuntimeSettings.Minutes(SettingKeys.CommentEditMinutes);
        private const long MaxImageBytes = 5 * 1024 * 1024;
        private static readonly string[] AllowedImageTypes = { "image/jpeg", "image/png", "image/webp" };
        /// <summary>Ảnh bài viết phải nằm trong kho ảnh của hệ thống (tải qua POST /api/v1/community/posts/images)</summary>
        private static readonly string[] AllowedMediaHosts = { "res.cloudinary.com" };

        private readonly ApplicationDbContext _context;
        private readonly IFileStorageService _fileStorage;
        private readonly INotificationService _notificationService;
        private readonly ILogger<CommunityService> _logger;

        public CommunityService(ApplicationDbContext context, IFileStorageService fileStorage,
            INotificationService notificationService, ILogger<CommunityService> logger)
        {
            _context = context;
            _fileStorage = fileStorage;
            _notificationService = notificationService;
            _logger = logger;
        }

        /// <summary>Bài đang hiển thị: chưa xóa, không bị ẩn</summary>
        private IQueryable<CommunityPost> VisiblePosts => _context.CommunityPosts.Where(p => !p.IsDeleted && !p.IsHidden);

        private Expression<Func<CommunityPost, PostResponse>> ToPostResponse(Guid? currentUserId)
        {
            var now = DateTimeOffset.UtcNow;
            return p => new PostResponse
            {
                Status = p.IsDeleted ? "DELETED" : p.IsHidden ? "HIDDEN" : "ACTIVE",
                HiddenReason = currentUserId != null && p.AuthorId == currentUserId ? p.HiddenReason : null,
                IsEdited = _context.ContentEditHistories.Any(h => h.TargetType == ContentEditTargets.Post && h.TargetId == p.Id),
                Id = p.Id,
                AuthorId = p.AuthorId,
                AuthorName = p.Author.FullName,
                AuthorAvatarUrl = p.Author.AvatarUrl,
                Content = p.Content,
                MediaUrls = p.MediaUrls,
                SportCategoryId = p.SportCategoryId,
                SportName = p.SportCategory != null ? p.SportCategory.Name : null,
                CreatedAt = p.CreatedAt,
                UpdatedAt = p.UpdatedAt,
                LikeCount = p.Reactions.Count(r => !r.IsDeleted),
                // Câu trả lời của bình luận gốc đã xóa / bị ẩn không hiện nên không đếm
                CommentCount = p.Comments.Count(c => !c.IsDeleted && !c.IsHidden
                    && (c.ParentComment == null || (!c.ParentComment.IsDeleted && !c.ParentComment.IsHidden))),
                IsLikedByMe = currentUserId != null && p.Reactions.Any(r => !r.IsDeleted && r.UserId == currentUserId),
                IsMine = currentUserId != null && p.AuthorId == currentUserId,
                SharedLfg = p.LfgCard == null || p.LfgCard.IsDeleted ? null : new SharedLfgCardResponse
                {
                    Id = p.LfgCard.Id,
                    FacilityName = p.LfgCard.Booking.CourtSlot.Court.Facility.Name,
                    CourtName = p.LfgCard.Booking.CourtSlot.Court.Name,
                    SportName = p.LfgCard.Booking.CourtSlot.Court.Category.Name,
                    StartTime = p.LfgCard.Booking.CourtSlot.StartTime,
                    EndTime = p.LfgCard.Booking.CourtSlot.EndTime,
                    TotalSlots = p.LfgCard.TotalSlots,
                    RemainingSlots = p.LfgCard.SlotsNeeded,
                    PricePerPerson = p.LfgCard.PricePerPerson,
                    SkillLevelTag = p.LfgCard.SkillLevelTag,
                    Status = p.LfgCard.Status.ToString(),
                    IsJoinable = p.LfgCard.Status == LfgCardStatus.PENDING && p.LfgCard.SlotsNeeded > 0 && p.LfgCard.Booking.CourtSlot.StartTime > now
                },
                SharedTournament = p.Tournament == null || p.Tournament.IsDeleted ? null : new SharedTournamentResponse
                {
                    Id = p.Tournament.Id,
                    Name = p.Tournament.Name,
                    FacilityName = p.Tournament.Facility.Name,
                    Status = p.Tournament.Status.ToString(),
                    EntryFee = p.Tournament.EntryFee,
                    MaxParticipants = p.Tournament.MaxParticipants,
                    StartDate = p.Tournament.StartDate,
                    RegistrationDeadline = p.Tournament.RegistrationDeadline,
                    // Giống TournamentService.IsRegistrationOpen (chưa xét đủ suất)
                    IsJoinable = p.Tournament.Status == TournamentStatus.OPEN && !p.Tournament.IsLocked
                        && p.Tournament.ApprovalStatus == TournamentApprovalStatuses.Approved
                        && (p.Tournament.RegistrationDeadline != null ? now <= p.Tournament.RegistrationDeadline : (p.Tournament.StartDate == null || now < p.Tournament.StartDate))
                }
            };
        }

        // =========================================================================
        // BÀI VIẾT
        // =========================================================================

        public async Task<ApiResponse<PagedResponse<PostResponse>?>> GetFeedAsync(CommunityFeedRequest r, Guid? currentUserId)
        {
            var sort = (r.SortBy ?? "newest").Trim().ToLowerInvariant();
            if (sort is not ("newest" or "hot"))
                return Fail<PagedResponse<PostResponse>?>(400, "sortBy chỉ nhận: newest, hot.");

            int page = r.Page < 1 ? 1 : r.Page;
            int pageSize = r.PageSize < 1 ? 10 : Math.Min(r.PageSize, 50);

            // Bài viết của tôi: includeRemoved = true thì gồm cả bài đã xóa / bị Admin ẩn (xem trạng thái)
            bool removedToo = r.IncludeRemoved && r.AuthorId.HasValue && r.AuthorId == currentUserId;
            var query = (removedToo ? _context.CommunityPosts : VisiblePosts).AsNoTracking();
            if (r.SportCategoryId.HasValue) query = query.Where(p => p.SportCategoryId == r.SportCategoryId.Value);
            if (r.AuthorId.HasValue) query = query.Where(p => p.AuthorId == r.AuthorId.Value);
            if (!string.IsNullOrWhiteSpace(r.Keyword))
            {
                // Escape ký tự đại diện: gõ "%" hoặc "_" thì tìm đúng ký tự đó
                var escaped = r.Keyword.Trim().Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");
                var pattern = $"%{escaped}%";
                query = query.Where(p => EF.Functions.ILike(p.Content, pattern, @"\") || EF.Functions.ILike(p.Author.FullName, pattern, @"\"));
            }

            IQueryable<CommunityPost> ordered;
            if (sort == "hot")
            {
                // Nổi bật: bài trong 7 ngày gần nhất, nhiều tương tác (bình luận tính gấp đôi lượt thích)
                var since = DateTimeOffset.UtcNow.AddDays(-HotWindowDays);
                query = query.Where(p => p.CreatedAt >= since);
                ordered = query
                    .OrderByDescending(p => p.Reactions.Count(x => !x.IsDeleted) + 2 * p.Comments.Count(c => !c.IsDeleted && !c.IsHidden
                        && (c.ParentComment == null || (!c.ParentComment.IsDeleted && !c.ParentComment.IsHidden))))
                    .ThenByDescending(p => p.CreatedAt);
            }
            else
            {
                ordered = query.OrderByDescending(p => p.CreatedAt);
            }

            int total = await query.CountAsync();
            var items = await ordered.Skip((page - 1) * pageSize).Take(pageSize).Select(ToPostResponse(currentUserId)).ToListAsync();

            return new ApiResponse<PagedResponse<PostResponse>?>
            {
                StatusCode = 200,
                Message = total == 0 ? "Chưa có bài viết nào" : "Success",
                Data = new PagedResponse<PostResponse> { Page = page, PageSize = pageSize, TotalItems = total, Items = items }
            };
        }

        public async Task<ApiResponse<PostResponse?>> GetPostAsync(Guid postId, Guid? currentUserId)
        {
            // Tác giả xem được bài của mình cả khi đã xóa / bị ẩn (chỉ đọc, xem status); người khác chỉ thấy bài đang hiển thị
            var post = await _context.CommunityPosts.AsNoTracking()
                .Where(p => p.Id == postId && ((!p.IsDeleted && !p.IsHidden) || (currentUserId != null && p.AuthorId == currentUserId)))
                .Select(ToPostResponse(currentUserId)).FirstOrDefaultAsync();
            if (post == null) return Fail<PostResponse?>(404, "Không tìm thấy bài viết hoặc bài đã bị gỡ.");
            return new ApiResponse<PostResponse?> { StatusCode = 200, Message = "Success", Data = post };
        }

        public async Task<ApiResponse<PostResponse?>> CreatePostAsync(Guid authorId, CreatePostRequest request)
        {
            var (media, mediaError) = NormalizeMedia(request.MediaUrls, null);
            if (mediaError != null) return Fail<PostResponse?>(400, mediaError);
            if (request.LfgCardId.HasValue && request.TournamentId.HasValue)
                return Fail<PostResponse?>(400, "Mỗi bài viết chỉ chia sẻ được 1 kèo hoặc 1 giải đấu.");
            if (string.IsNullOrWhiteSpace(request.Content)) return Fail<PostResponse?>(400, "Nội dung bài viết không được để trống.");
            if (request.Content.Trim().Length > 5000) return Fail<PostResponse?>(400, "Nội dung bài viết tối đa 5000 ký tự.");

            if (request.SportCategoryId.HasValue && !await _context.SportCategories.AnyAsync(c => c.Id == request.SportCategoryId.Value && !c.IsDeleted))
                return Fail<PostResponse?>(404, "Không tìm thấy môn thể thao.");

            if (request.LfgCardId.HasValue)
            {
                var card = await _context.LfgCards.AsNoTracking()
                    .Where(c => c.Id == request.LfgCardId.Value && !c.IsDeleted)
                    .Select(c => new { c.Status, c.SlotsNeeded, c.Booking.CourtSlot.StartTime })
                    .FirstOrDefaultAsync();
                if (card == null) return Fail<PostResponse?>(404, "Không tìm thấy kèo LFG.");
                if (card.Status != LfgCardStatus.PENDING || card.SlotsNeeded <= 0 || card.StartTime <= DateTimeOffset.UtcNow)
                    return Fail<PostResponse?>(400, "Chỉ chia sẻ được kèo đang mở, còn suất và chưa tới giờ chơi.");
            }

            if (request.TournamentId.HasValue)
            {
                var tour = await _context.Tournaments.AsNoTracking()
                    .Where(t => t.Id == request.TournamentId.Value && !t.IsDeleted)
                    .Select(t => new { t.Status, t.IsLocked, t.ApprovalStatus })
                    .FirstOrDefaultAsync();
                if (tour == null) return Fail<PostResponse?>(404, "Không tìm thấy giải đấu.");
                if (tour.Status != TournamentStatus.OPEN || tour.IsLocked || tour.ApprovalStatus != TournamentApprovalStatuses.Approved)
                    return Fail<PostResponse?>(400, "Chỉ chia sẻ được giải đấu đang mở.");
            }

            var post = new CommunityPost
            {
                Id = Guid.NewGuid(),
                AuthorId = authorId,
                Content = request.Content.Trim(),
                MediaUrls = media,
                SportCategoryId = request.SportCategoryId,
                LfgCardId = request.LfgCardId,
                TournamentId = request.TournamentId,
                CreatedAt = DateTimeOffset.UtcNow
            };
            _context.CommunityPosts.Add(post);
            await _context.SaveChangesAsync();

            var res = await GetPostAsync(post.Id, authorId);
            res.StatusCode = 201;
            res.Message = "Đăng bài thành công.";
            return res;
        }

        public async Task<ApiResponse<PostResponse?>> UpdatePostAsync(Guid userId, Guid postId, UpdatePostRequest request)
        {
            var post = await VisiblePosts.FirstOrDefaultAsync(p => p.Id == postId);
            if (post == null) return Fail<PostResponse?>(404, "Không tìm thấy bài viết hoặc bài đã bị gỡ.");
            if (post.AuthorId != userId) return Fail<PostResponse?>(403, "Bạn chỉ có thể sửa bài viết của chính mình.");
            if (request.Content == null && request.MediaUrls == null && request.SportCategoryId == null && !request.ClearSportCategory)
                return Fail<PostResponse?>(400, "Vui lòng nhập thông tin cần sửa.");

            // Lưu nội dung / ảnh cũ để người khác biết bài đã bị chỉnh
            var history = new ContentEditHistory { Id = Guid.NewGuid(), TargetType = ContentEditTargets.Post, TargetId = post.Id, EditorId = userId,
                OldContent = post.Content, OldMediaUrls = post.MediaUrls.ToList() };
            if (request.Content != null)
            {
                if (string.IsNullOrWhiteSpace(request.Content)) return Fail<PostResponse?>(400, "Nội dung bài viết không được để trống.");
                post.Content = request.Content.Trim();
            }
            if (request.MediaUrls != null)
            {
                // Ảnh cũ của bài (kể cả link ngoài từ trước) được giữ lại khi sửa
                var (media, mediaError) = NormalizeMedia(request.MediaUrls, post.MediaUrls);
                if (mediaError != null) return Fail<PostResponse?>(400, mediaError);
                post.MediaUrls = media;
            }
            if (request.ClearSportCategory) post.SportCategoryId = null;
            else if (request.SportCategoryId.HasValue)
            {
                if (!await _context.SportCategories.AnyAsync(c => c.Id == request.SportCategoryId.Value && !c.IsDeleted))
                    return Fail<PostResponse?>(404, "Không tìm thấy môn thể thao.");
                post.SportCategoryId = request.SportCategoryId;
            }

            if (post.Content != history.OldContent || !post.MediaUrls.SequenceEqual(history.OldMediaUrls!)) _context.ContentEditHistories.Add(history);
            post.UpdatedAt = DateTimeOffset.UtcNow;
            await _context.SaveChangesAsync();

            var res = await GetPostAsync(postId, userId);
            res.Message = "Cập nhật bài viết thành công.";
            return res;
        }

        public async Task<ApiResponse<object?>> DeletePostAsync(Guid userId, Guid postId)
        {
            var post = await _context.CommunityPosts.FirstOrDefaultAsync(p => p.Id == postId && !p.IsDeleted);
            if (post == null) return Fail<object?>(404, "Không tìm thấy bài viết.");
            if (post.AuthorId != userId) return Fail<object?>(403, "Bạn chỉ có thể xóa bài viết của chính mình.");

            post.IsDeleted = true;
            post.UpdatedAt = DateTimeOffset.UtcNow;
            await _context.SaveChangesAsync();
            return new ApiResponse<object?> { StatusCode = 200, Message = "Đã xóa bài viết." };
        }

        public Task<ApiResponse<UploadImageResponse?>> UploadImageAsync(Guid userId, Stream stream, string fileName, string contentType, long length) =>
            UploadImagesAsync(userId, new List<UploadFileRequest> { new(stream, fileName, contentType, length) });

        /// <summary>Tải nhiều ảnh bài viết 1 lần (tối đa bằng số ảnh mỗi bài): kiểm tra hết trước, có ảnh lỗi thì không tải ảnh nào</summary>
        public async Task<ApiResponse<UploadImageResponse?>> UploadImagesAsync(Guid userId, List<UploadFileRequest> files)
        {
            if (files == null || files.Count == 0) return Fail<UploadImageResponse?>(400, "Vui lòng chọn ảnh để tải lên.");
            if (files.Count > MaxMediaPerPost) return Fail<UploadImageResponse?>(400, $"Mỗi lần tải tối đa {MaxMediaPerPost} ảnh.");
            foreach (var f in files)
            {
                var label = files.Count > 1 ? $"Ảnh \"{f.FileName}\"" : "Ảnh";
                if (f.Length <= 0) return Fail<UploadImageResponse?>(400, files.Count > 1 ? $"{label} bị rỗng." : "Vui lòng chọn ảnh để tải lên.");
                if (f.Length > MaxImageBytes) return Fail<UploadImageResponse?>(400, $"{label} không được vượt quá 5MB.");
                if (!AllowedImageTypes.Contains(f.ContentType?.ToLowerInvariant()))
                    return Fail<UploadImageResponse?>(400, "Chỉ hỗ trợ ảnh định dạng JPG, PNG hoặc WEBP.");
            }

            try
            {
                var urls = new List<string>();
                foreach (var f in files)
                    urls.Add(await _fileStorage.UploadImageAsync(f.Stream, f.FileName, $"sportnexus/community/{userId}", squareCrop: false));
                return new ApiResponse<UploadImageResponse?> { StatusCode = 201, Message = "Tải ảnh lên thành công.", Data = new UploadImageResponse { Url = urls[0], Urls = urls } };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Upload community image failed for user {UserId}", userId);
                return Fail<UploadImageResponse?>(500, "Tải ảnh lên thất bại, vui lòng thử lại sau.");
            }
        }

        // =========================================================================
        // LƯỢT THÍCH
        // =========================================================================

        public async Task<ApiResponse<object?>> LikeAsync(Guid userId, Guid postId)
        {
            var post = await VisiblePosts.AsNoTracking().Select(p => new { p.Id, p.AuthorId }).FirstOrDefaultAsync(p => p.Id == postId);
            if (post == null) return Fail<object?>(404, "Không tìm thấy bài viết hoặc bài đã bị gỡ.");

            var reaction = await _context.PostReactions.FirstOrDefaultAsync(r => r.PostId == postId && r.UserId == userId);
            if (reaction != null && !reaction.IsDeleted)
                return Fail<object?>(409, "Bạn đã thích bài viết này.");

            if (reaction == null)
                _context.PostReactions.Add(new PostReaction { Id = Guid.NewGuid(), PostId = postId, UserId = userId, CreatedAt = DateTimeOffset.UtcNow });
            else
            {
                // Thích lại sau khi đã bỏ thích: dùng lại bản ghi cũ (unique PostId + UserId)
                reaction.IsDeleted = false;
                reaction.CreatedAt = DateTimeOffset.UtcNow;
            }

            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                // 2 request thích cùng lúc: bản ghi đã được tạo bởi request kia
                return Fail<object?>(409, "Bạn đã thích bài viết này.");
            }

            if (post.AuthorId != userId && reaction == null)
                await NotifySafelyAsync(post.AuthorId, "Có người thích bài viết của bạn", $"{await GetNameAsync(userId)} đã thích bài viết của bạn.", NotificationReferenceTypes.CommunityPost, postId);

            return new ApiResponse<object?> { StatusCode = 200, Message = "Đã thích bài viết.", Data = new { likeCount = await CountLikesAsync(postId) } };
        }

        public async Task<ApiResponse<object?>> UnlikeAsync(Guid userId, Guid postId)
        {
            var reaction = await _context.PostReactions.FirstOrDefaultAsync(r => r.PostId == postId && r.UserId == userId && !r.IsDeleted);
            if (reaction == null) return Fail<object?>(404, "Bạn chưa thích bài viết này.");

            reaction.IsDeleted = true;
            await _context.SaveChangesAsync();
            return new ApiResponse<object?> { StatusCode = 200, Message = "Đã bỏ thích bài viết.", Data = new { likeCount = await CountLikesAsync(postId) } };
        }

        // =========================================================================
        // BÌNH LUẬN
        // =========================================================================

        public async Task<ApiResponse<PagedResponse<CommentResponse>?>> GetCommentsAsync(Guid postId, Guid? currentUserId, int page, int pageSize)
        {
            // Tác giả xem được bình luận của bài mình cả khi bài đã xóa / bị ẩn (chỉ đọc)
            if (!await _context.CommunityPosts.AnyAsync(p => p.Id == postId && ((!p.IsDeleted && !p.IsHidden) || (currentUserId != null && p.AuthorId == currentUserId))))
                return Fail<PagedResponse<CommentResponse>?>(404, "Không tìm thấy bài viết hoặc bài đã bị gỡ.");

            page = page < 1 ? 1 : page;
            pageSize = pageSize < 1 ? 20 : Math.Min(pageSize, 50);

            // Phân trang theo bình luận gốc (cũ trước), trả kèm toàn bộ câu trả lời của từng bình luận
            // Bình luận bị Admin ẩn: chỉ người viết thấy (status = HIDDEN + lý do), người khác không thấy
            var roots = _context.PostComments.AsNoTracking().Where(c => c.PostId == postId && c.ParentCommentId == null && !c.IsDeleted
                && (!c.IsHidden || (currentUserId != null && c.UserId == currentUserId)));
            int total = await roots.CountAsync();
            var items = await roots.OrderBy(c => c.CreatedAt).Skip((page - 1) * pageSize).Take(pageSize)
                .Select(ToCommentResponse(currentUserId)).ToListAsync();

            var rootIds = items.Select(i => i.Id).ToList();
            var replies = await _context.PostComments.AsNoTracking()
                .Where(c => c.ParentCommentId != null && rootIds.Contains(c.ParentCommentId.Value) && !c.IsDeleted
                    && (!c.IsHidden || (currentUserId != null && c.UserId == currentUserId)))
                .OrderBy(c => c.CreatedAt)
                .Select(ToCommentResponse(currentUserId))
                .ToListAsync();
            foreach (var item in items)
                item.Replies = replies.Where(r => r.ParentCommentId == item.Id).ToList();

            return new ApiResponse<PagedResponse<CommentResponse>?>
            {
                StatusCode = 200,
                Message = total == 0 ? "Chưa có bình luận nào" : "Success",
                Data = new PagedResponse<CommentResponse> { Page = page, PageSize = pageSize, TotalItems = total, Items = items }
            };
        }

        public async Task<ApiResponse<CommentResponse?>> CreateCommentAsync(Guid userId, Guid postId, CreateCommentRequest request)
        {
            if (string.IsNullOrWhiteSpace(request?.Content)) return Fail<CommentResponse?>(400, "Nội dung bình luận không được để trống.");
            if (request!.Content.Trim().Length > 1000) return Fail<CommentResponse?>(400, "Bình luận tối đa 1000 ký tự.");

            var post = await VisiblePosts.AsNoTracking().Select(p => new { p.Id, p.AuthorId }).FirstOrDefaultAsync(p => p.Id == postId);
            if (post == null) return Fail<CommentResponse?>(404, "Không tìm thấy bài viết hoặc bài đã bị gỡ.");

            Guid? parentAuthorId = null;
            Guid? parentId = request.ParentCommentId;
            if (parentId.HasValue)
            {
                var parent = await _context.PostComments.AsNoTracking()
                    .Where(c => c.Id == parentId.Value && c.PostId == postId && !c.IsDeleted && !c.IsHidden)
                    .Select(c => new { c.Id, c.UserId, c.ParentCommentId })
                    .FirstOrDefaultAsync();
                if (parent == null) return Fail<CommentResponse?>(404, "Không tìm thấy bình luận cần trả lời.");
                // Chỉ lồng 1 cấp: trả lời một câu trả lời thì gắn vào bình luận gốc
                parentId = parent.ParentCommentId ?? parent.Id;
                parentAuthorId = parent.UserId;
            }

            var comment = new PostComment
            {
                Id = Guid.NewGuid(),
                PostId = postId,
                UserId = userId,
                ParentCommentId = parentId,
                Content = request.Content.Trim(),
                CreatedAt = DateTimeOffset.UtcNow
            };
            _context.PostComments.Add(comment);
            await _context.SaveChangesAsync();

            var name = await GetNameAsync(userId);
            if (post.AuthorId != userId)
                await NotifySafelyAsync(post.AuthorId, "Bình luận mới", $"{name} đã bình luận bài viết của bạn.", NotificationReferenceTypes.CommunityPost, postId);
            if (parentAuthorId.HasValue && parentAuthorId != userId && parentAuthorId != post.AuthorId)
                await NotifySafelyAsync(parentAuthorId.Value, "Có người trả lời bình luận", $"{name} đã trả lời bình luận của bạn.", NotificationReferenceTypes.CommunityPost, postId);

            var data = await _context.PostComments.AsNoTracking().Where(c => c.Id == comment.Id).Select(ToCommentResponse(userId)).FirstAsync();
            return new ApiResponse<CommentResponse?> { StatusCode = 201, Message = "Đã bình luận.", Data = data };
        }

        public async Task<ApiResponse<CommentResponse?>> UpdateCommentAsync(Guid userId, Guid commentId, UpdateCommentRequest request)
        {
            if (string.IsNullOrWhiteSpace(request?.Content)) return Fail<CommentResponse?>(400, "Nội dung bình luận không được để trống.");
            if (request!.Content.Trim().Length > 1000) return Fail<CommentResponse?>(400, "Bình luận tối đa 1000 ký tự.");

            var comment = await _context.PostComments.FirstOrDefaultAsync(c => c.Id == commentId && !c.IsDeleted && !c.IsHidden
                && !c.Post.IsDeleted && !c.Post.IsHidden);
            if (comment == null) return Fail<CommentResponse?>(404, "Không tìm thấy bình luận.");
            if (comment.UserId != userId) return Fail<CommentResponse?>(403, "Bạn chỉ có thể sửa bình luận của chính mình.");
            if (DateTimeOffset.UtcNow > comment.CreatedAt + CommentEditWindow)
                return Fail<CommentResponse?>(400, $"Chỉ sửa được bình luận trong {CommentEditWindow.TotalMinutes:0} phút sau khi đăng.");

            var newContent = request.Content.Trim();
            if (newContent != comment.Content)
                _context.ContentEditHistories.Add(new ContentEditHistory { Id = Guid.NewGuid(), TargetType = ContentEditTargets.Comment, TargetId = comment.Id, EditorId = userId, OldContent = comment.Content });
            comment.Content = newContent;
            comment.UpdatedAt = DateTimeOffset.UtcNow;
            await _context.SaveChangesAsync();

            var data = await _context.PostComments.AsNoTracking().Where(c => c.Id == commentId).Select(ToCommentResponse(userId)).FirstAsync();
            return new ApiResponse<CommentResponse?> { StatusCode = 200, Message = "Đã sửa bình luận.", Data = data };
        }

        public async Task<ApiResponse<object?>> DeleteCommentAsync(Guid userId, Guid commentId)
        {
            var comment = await _context.PostComments.Include(c => c.Post).FirstOrDefaultAsync(c => c.Id == commentId && !c.IsDeleted);
            if (comment == null) return Fail<object?>(404, "Không tìm thấy bình luận.");

            // Người viết bình luận, hoặc chủ bài viết (dọn bình luận trong bài của mình)
            if (comment.UserId != userId && comment.Post.AuthorId != userId)
                return Fail<object?>(403, "Bạn chỉ có thể xóa bình luận của mình hoặc bình luận trong bài viết của mình.");

            var now = DateTimeOffset.UtcNow;
            comment.IsDeleted = true;
            comment.UpdatedAt = now;

            // Xóa bình luận gốc thì xóa luôn các câu trả lời
            var replies = await _context.PostComments.Where(c => c.ParentCommentId == commentId && !c.IsDeleted).ToListAsync();
            foreach (var reply in replies)
            {
                reply.IsDeleted = true;
                reply.UpdatedAt = now;
            }
            await _context.SaveChangesAsync();

            return new ApiResponse<object?>
            {
                StatusCode = 200,
                Message = replies.Count > 0 ? $"Đã xóa bình luận và {replies.Count} câu trả lời." : "Đã xóa bình luận."
            };
        }

        // =========================================================================
        // HELPERS
        // =========================================================================

        private Expression<Func<PostComment, CommentResponse>> ToCommentResponse(Guid? currentUserId)
        {
            var editableFrom = DateTimeOffset.UtcNow - CommentEditWindow;
            return c => new CommentResponse
        {
            Status = c.IsHidden ? "HIDDEN" : "ACTIVE",
            HiddenReason = c.IsHidden && currentUserId != null && c.UserId == currentUserId ? c.HiddenReason : null,
            IsEdited = _context.ContentEditHistories.Any(h => h.TargetType == ContentEditTargets.Comment && h.TargetId == c.Id),
            CanEdit = currentUserId != null && c.UserId == currentUserId && !c.IsHidden && c.CreatedAt >= editableFrom,
            Id = c.Id,
            PostId = c.PostId,
            ParentCommentId = c.ParentCommentId,
            UserId = c.UserId,
            UserName = c.User.FullName,
            UserAvatarUrl = c.User.AvatarUrl,
            Content = c.Content,
            CreatedAt = c.CreatedAt,
            UpdatedAt = c.UpdatedAt,
            IsMine = currentUserId != null && c.UserId == currentUserId
        };
        }

        /// <summary>Lịch sử sửa bài viết / bình luận (mới nhất trước): ai xem được bài / bình luận thì xem được lịch sử; tác giả xem được cả khi đã xóa</summary>
        public async Task<ApiResponse<List<ContentEditResponse>?>> GetEditHistoryAsync(string targetType, Guid targetId, Guid? currentUserId)
        {
            bool visible = targetType == ContentEditTargets.Post
                ? await _context.CommunityPosts.AnyAsync(p => p.Id == targetId && ((!p.IsDeleted && !p.IsHidden) || p.AuthorId == currentUserId))
                : await _context.PostComments.AnyAsync(c => c.Id == targetId && ((!c.IsDeleted && !c.IsHidden && !c.Post.IsDeleted && !c.Post.IsHidden) || c.UserId == currentUserId));
            if (!visible) return Fail<List<ContentEditResponse>?>(404, targetType == ContentEditTargets.Post ? "Không tìm thấy bài viết." : "Không tìm thấy bình luận.");
            var data = await _context.ContentEditHistories.AsNoTracking().Where(h => h.TargetType == targetType && h.TargetId == targetId)
                .OrderByDescending(h => h.EditedAt)
                .Select(h => new ContentEditResponse { OldContent = h.OldContent, OldMediaUrls = h.OldMediaUrls, EditedAt = h.EditedAt }).ToListAsync();
            return new ApiResponse<List<ContentEditResponse>?> { StatusCode = 200, Message = data.Count == 0 ? "Chưa chỉnh sửa lần nào" : "Success", Data = data };
        }

        /// <summary>Chuẩn hóa ảnh: bỏ rỗng / trùng, tối đa 10, phải là ảnh trong kho của hệ thống (trừ ảnh bài đang có sẵn)</summary>
        private static (List<string> Media, string? Error) NormalizeMedia(List<string>? urls, List<string>? existing)
        {
            var media = (urls ?? new List<string>()).Where(u => !string.IsNullOrWhiteSpace(u)).Select(u => u.Trim()).Distinct().ToList();
            if (media.Count > MaxMediaPerPost) return (media, $"Mỗi bài viết tối đa {MaxMediaPerPost} ảnh.");
            if (media.Any(u => !Uri.TryCreate(u, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)))
                return (media, "Link ảnh không hợp lệ (phải là http/https).");
            if (media.Any(u => existing?.Contains(u) != true && !AllowedMediaHosts.Contains(new Uri(u).Host.ToLowerInvariant())))
                return (media, "Ảnh phải được tải lên qua hệ thống, không dùng link ảnh bên ngoài.");
            return (media, null);
        }

        private Task<int> CountLikesAsync(Guid postId) => _context.PostReactions.CountAsync(r => r.PostId == postId && !r.IsDeleted);

        private Task<string?> GetNameAsync(Guid userId) =>
            _context.Accounts.Where(a => a.Id == userId).Select(a => (string?)a.FullName).FirstOrDefaultAsync();

        private async Task NotifySafelyAsync(Guid userId, string title, string body, string? referenceType = null, Guid? referenceId = null)
        {
            // Thông báo là phụ: lỗi gửi thông báo không làm hỏng thao tác chính
            try
            {
                await _notificationService.SendAndLogNotificationAsync(userId, title, body, "COMMUNITY", referenceType, referenceId);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Send community notification failed for user {UserId}", userId);
            }
        }

        private static ApiResponse<T> Fail<T>(int statusCode, string message) => new() { StatusCode = statusCode, Message = message, Data = default };
    }
}
