using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.System;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Admin xử lý vi phạm cộng đồng trực tiếp (không cần có báo cáo): ẩn / bỏ ẩn bài viết, bình luận kèm lý do.
    /// Nội dung bị ẩn không hiện với người khác; tác giả thấy trạng thái và lý do, nhận thông báo (realtime).
    /// Mỗi lần ẩn / bỏ ẩn ghi AuditLogs (Admin nào, lúc nào, lý do).
    /// </summary>
    public class AdminCommunityService : IAdminCommunityService
    {
        private readonly ApplicationDbContext _context;
        private readonly INotificationPusher _pusher;
        public AdminCommunityService(ApplicationDbContext context, INotificationPusher pusher) { _context = context; _pusher = pusher; }

        public async Task<ApiResponse<object?>> SetPostHiddenAsync(Guid adminId, Guid postId, bool hidden, string? reason)
        {
            var post = await _context.CommunityPosts.FirstOrDefaultAsync(p => p.Id == postId && !p.IsDeleted);
            if (post == null) return Res(404, "Không tìm thấy bài viết.");
            var (status, error, cleanReason) = Check(post.IsHidden, hidden, reason);
            if (error != null) return Res(status, error);
            var old = new { post.Id, post.IsHidden, post.HiddenReason };
            post.IsHidden = hidden;
            post.HiddenReason = cleanReason;
            AuditTrail.Add(_context, adminId, hidden ? AuditTrail.HideCommunityPost : AuditTrail.UnhideCommunityPost, "CommunityPosts",
                old, new { post.Id, post.IsHidden, post.HiddenReason });
            var log = Notify(post.AuthorId, hidden ? "Bài viết của bạn đã bị ẩn" : "Bài viết của bạn đã được hiển thị lại",
                hidden ? $"Bài viết của bạn bị Quản trị viên ẩn do vi phạm tiêu chuẩn cộng đồng. Lý do: {cleanReason}" : "Quản trị viên đã bỏ ẩn bài viết của bạn.",
                "COMMUNITY_POST", post.Id);
            await _context.SaveChangesAsync();
            await NotificationPush.PushAsync(_context, _pusher, new[] { log });
            return Res(200, hidden ? "Đã ẩn bài viết." : "Đã bỏ ẩn bài viết.");
        }

        public async Task<ApiResponse<object?>> SetCommentHiddenAsync(Guid adminId, Guid commentId, bool hidden, string? reason)
        {
            var comment = await _context.PostComments.FirstOrDefaultAsync(c => c.Id == commentId && !c.IsDeleted);
            if (comment == null) return Res(404, "Không tìm thấy bình luận.");
            var (status, error, cleanReason) = Check(comment.IsHidden, hidden, reason);
            if (error != null) return Res(status, error);
            var old = new { comment.Id, comment.IsHidden, comment.HiddenReason };
            comment.IsHidden = hidden;
            comment.HiddenReason = cleanReason;
            AuditTrail.Add(_context, adminId, hidden ? AuditTrail.HideCommunityComment : AuditTrail.UnhideCommunityComment, "PostComments",
                old, new { comment.Id, comment.IsHidden, comment.HiddenReason });
            var log = Notify(comment.UserId, hidden ? "Bình luận của bạn đã bị ẩn" : "Bình luận của bạn đã được hiển thị lại",
                hidden ? $"Bình luận của bạn bị Quản trị viên ẩn do vi phạm tiêu chuẩn cộng đồng. Lý do: {cleanReason}" : "Quản trị viên đã bỏ ẩn bình luận của bạn.",
                "COMMUNITY_POST", comment.PostId);
            await _context.SaveChangesAsync();
            await NotificationPush.PushAsync(_context, _pusher, new[] { log });
            return Res(200, hidden ? "Đã ẩn bình luận." : "Đã bỏ ẩn bình luận.");
        }

        public async Task<ApiResponse<object?>> GetHiddenContentAsync()
        {
            var posts = await _context.CommunityPosts.AsNoTracking().Where(p => p.IsHidden && !p.IsDeleted)
                .OrderByDescending(p => p.UpdatedAt ?? p.CreatedAt).Take(200)
                .Select(p => new { p.Id, p.AuthorId, AuthorName = p.Author.FullName, p.Content, p.HiddenReason, p.CreatedAt }).ToListAsync();
            var comments = await _context.PostComments.AsNoTracking().Where(c => c.IsHidden && !c.IsDeleted)
                .OrderByDescending(c => c.UpdatedAt ?? c.CreatedAt).Take(200)
                .Select(c => new { c.Id, c.PostId, c.UserId, UserName = c.User.FullName, c.Content, c.HiddenReason, c.CreatedAt }).ToListAsync();
            return new ApiResponse<object?> { StatusCode = 200, Message = "Success", Data = new { posts, comments } };
        }

        /// <summary>Lý do sai: 400. Nội dung đã ở đúng trạng thái cần đổi (ẩn lần 2, bỏ ẩn nội dung đang hiện): 409</summary>
        private static (int Status, string? Error, string? Reason) Check(bool isHidden, bool hide, string? reason)
        {
            if (hide)
            {
                if (isHidden) return (409, "Nội dung đã bị ẩn trước đó.", null);
                var r = reason?.Trim();
                if (string.IsNullOrEmpty(r)) return (400, "Vui lòng nhập lý do ẩn.", null);
                if (r.Length > 500) return (400, "Lý do tối đa 500 ký tự.", null);
                return (200, null, r);
            }
            return isHidden ? (200, null, null) : (409, "Nội dung đang hiển thị, không cần bỏ ẩn.", null);
        }

        private NotificationLog Notify(Guid userId, string title, string body, string referenceType, Guid referenceId)
        {
            var log = new NotificationLog
            {
                Id = Guid.NewGuid(), UserId = userId, Title = title, Body = body, Type = "COMMUNITY",
                ReferenceType = referenceType, ReferenceId = referenceId, IsRead = false, CreatedAt = DateTimeOffset.UtcNow
            };
            _context.NotificationLogs.Add(log);
            return log;
        }

        private static ApiResponse<object?> Res(int status, string message) => new() { StatusCode = status, Message = message };
    }
}
