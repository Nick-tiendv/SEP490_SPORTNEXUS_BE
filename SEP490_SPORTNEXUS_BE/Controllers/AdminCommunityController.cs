using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Controllers
{
    /// <summary>
    /// Admin kiểm duyệt cộng đồng: xem toàn bộ bài viết, ẩn / hiện bài và bình luận, thống kê, cấm đăng bài có thời hạn
    /// </summary>
    [Route("api/v1/admin/community")]
    [ApiController]
    [Authorize(Roles = "Admin")]
    public class AdminCommunityController : ControllerBase
    {
        private readonly IAdminCommunityService _service;

        public AdminCommunityController(IAdminCommunityService service)
        {
            _service = service;
        }

        /// <summary>
        /// Toàn bộ bài viết (kể cả đã ẩn / xóa). Lọc: authorId, facilityId, keyword, fromDate / toDate,
        /// status (all | visible | hidden | deleted), reported (true / false); có phân trang
        /// </summary>
        [HttpGet("posts")]
        public async Task<IActionResult> GetPosts([FromQuery] AdminCommunityPostFilterRequest filter)
        {
            var res = await _service.GetPostsAsync(filter);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Chi tiết bài: nội dung, tác giả (kèm trạng thái cấm), toàn bộ bình luận (kể cả đã ẩn / xóa), các báo cáo liên quan
        /// </summary>
        [HttpGet("posts/{postId:guid}")]
        public async Task<IActionResult> GetPostDetail(Guid postId)
        {
            var res = await _service.GetPostDetailAsync(postId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Ẩn bài viết vi phạm (bắt buộc lý do); tác giả nhận thông báo
        /// </summary>
        [HttpPatch("posts/{postId:guid}/hide")]
        public async Task<IActionResult> HidePost(Guid postId, [FromBody] HideContentRequest request)
        {
            var adminId = GetCurrentUserId();
            if (!adminId.HasValue) return Unauthorized();

            var res = await _service.HidePostAsync(adminId.Value, postId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Hiển thị lại bài viết đã ẩn
        /// </summary>
        [HttpPatch("posts/{postId:guid}/unhide")]
        public async Task<IActionResult> UnhidePost(Guid postId)
        {
            var res = await _service.UnhidePostAsync(postId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Ẩn bình luận vi phạm (bắt buộc lý do); người viết nhận thông báo
        /// </summary>
        [HttpPatch("comments/{commentId:guid}/hide")]
        public async Task<IActionResult> HideComment(Guid commentId, [FromBody] HideContentRequest request)
        {
            var adminId = GetCurrentUserId();
            if (!adminId.HasValue) return Unauthorized();

            var res = await _service.HideCommentAsync(adminId.Value, commentId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Hiển thị lại bình luận đã ẩn
        /// </summary>
        [HttpPatch("comments/{commentId:guid}/unhide")]
        public async Task<IActionResult> UnhideComment(Guid commentId)
        {
            var res = await _service.UnhideCommentAsync(commentId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Thống kê cộng đồng: tổng bài / bình luận / lượt thích, số bài và bình luận theo ngày (days ngày gần nhất, mặc định 30),
        /// bài bị báo cáo nhiều nhất, tác giả tích cực, số tài khoản đang bị cấm
        /// </summary>
        [HttpGet("statistics")]
        public async Task<IActionResult> GetStatistics([FromQuery] int days = 30)
        {
            var res = await _service.GetStatisticsAsync(days);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Danh sách tài khoản đang bị cấm đăng bài
        /// </summary>
        [HttpGet("banned-users")]
        public async Task<IActionResult> GetBannedUsers()
        {
            var res = await _service.GetBannedUsersAsync();
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Cấm một tài khoản đăng bài và bình luận cộng đồng trong 1-365 ngày (không khóa tài khoản); người dùng nhận thông báo
        /// </summary>
        [HttpPost("users/{userId:guid}/ban")]
        public async Task<IActionResult> BanUser(Guid userId, [FromBody] CommunityBanRequest request)
        {
            var res = await _service.BanUserAsync(userId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Bỏ cấm đăng bài
        /// </summary>
        [HttpDelete("users/{userId:guid}/ban")]
        public async Task<IActionResult> UnbanUser(Guid userId)
        {
            var res = await _service.UnbanUserAsync(userId);
            return StatusCode(res.StatusCode, res);
        }

        private Guid? GetCurrentUserId()
        {
            var idClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            return Guid.TryParse(idClaim, out var id) ? id : null;
        }
    }
}
