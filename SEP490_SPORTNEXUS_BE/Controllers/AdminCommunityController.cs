using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Controllers
{
    /// <summary>
    /// Admin xử lý vi phạm cộng đồng trực tiếp: ẩn / bỏ ẩn bài viết và bình luận (kèm lý do, báo tác giả).
    /// Xử lý theo báo cáo của người dùng: POST /api/v1/reports/admin/{reportId}/resolve
    /// </summary>
    [Route("api/v1/admin/community")]
    [ApiController]
    [Authorize(Roles = "Admin")]
    public class AdminCommunityController : ControllerBase
    {
        private readonly IAdminCommunityService _service;
        public AdminCommunityController(IAdminCommunityService service) { _service = service; }

        private Guid AdminId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        public class HideContentRequest
        {
            /// <summary>Lý do ẩn (bắt buộc, tối đa 500 ký tự; tác giả thấy lý do)</summary>
            public string? Reason { get; set; }
        }

        /// <summary>Danh sách bài viết và bình luận đang bị ẩn</summary>
        [HttpGet("hidden")]
        public async Task<IActionResult> Hidden()
        {
            var res = await _service.GetHiddenContentAsync();
            return StatusCode(res.StatusCode, res);
        }

        [HttpPatch("posts/{postId:guid}/hide")]
        public async Task<IActionResult> HidePost(Guid postId, [FromBody] HideContentRequest request)
        {
            var res = await _service.SetPostHiddenAsync(AdminId, postId, true, request?.Reason);
            return StatusCode(res.StatusCode, res);
        }

        [HttpPatch("posts/{postId:guid}/unhide")]
        public async Task<IActionResult> UnhidePost(Guid postId)
        {
            var res = await _service.SetPostHiddenAsync(AdminId, postId, false, null);
            return StatusCode(res.StatusCode, res);
        }

        [HttpPatch("comments/{commentId:guid}/hide")]
        public async Task<IActionResult> HideComment(Guid commentId, [FromBody] HideContentRequest request)
        {
            var res = await _service.SetCommentHiddenAsync(AdminId, commentId, true, request?.Reason);
            return StatusCode(res.StatusCode, res);
        }

        [HttpPatch("comments/{commentId:guid}/unhide")]
        public async Task<IActionResult> UnhideComment(Guid commentId)
        {
            var res = await _service.SetCommentHiddenAsync(AdminId, commentId, false, null);
            return StatusCode(res.StatusCode, res);
        }
    }
}
