using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Controllers
{
    /// <summary>
    /// Cộng đồng: bài viết (có thể chia sẻ kèo LFG / giải đấu), bình luận lồng 1 cấp, lượt thích
    /// </summary>
    [Route("api/v1/community")]
    [ApiController]
    public class CommunityController : ControllerBase
    {
        private readonly ICommunityService _service;

        public CommunityController(ICommunityService service)
        {
            _service = service;
        }

        // ============================== BÀI VIẾT ==============================

        /// <summary>
        /// News feed. Lọc: sportCategoryId, authorId, keyword (nội dung / tên tác giả).
        /// sortBy: newest (mặc định) | hot (bài đăng trong 7 ngày gần nhất, xếp theo lượt thích + 2 × bình luận). Có phân trang
        /// </summary>
        [HttpGet("posts")]
        public async Task<IActionResult> GetFeed([FromQuery] CommunityFeedRequest request)
        {
            var res = await _service.GetFeedAsync(request, GetCurrentUserId());
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Bài viết của tôi (có phân trang). includeRemoved = true: gồm cả bài đã xóa / bị Admin ẩn (xem status, hiddenReason, isEdited)
        /// </summary>
        [HttpGet("my-posts")]
        [Authorize]
        public async Task<IActionResult> GetMyPosts([FromQuery] int page = 1, [FromQuery] int pageSize = 10, [FromQuery] bool includeRemoved = false)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.GetFeedAsync(new CommunityFeedRequest { AuthorId = userId, Page = page, PageSize = pageSize, IncludeRemoved = includeRemoved }, userId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Bài viết của một người dùng (có phân trang)
        /// </summary>
        [HttpGet("users/{userId:guid}/posts")]
        public async Task<IActionResult> GetUserPosts(Guid userId, [FromQuery] int page = 1, [FromQuery] int pageSize = 10)
        {
            var res = await _service.GetFeedAsync(new CommunityFeedRequest { AuthorId = userId, Page = page, PageSize = pageSize }, GetCurrentUserId());
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Chi tiết bài viết: số lượt thích, số bình luận, tôi đã thích chưa, kèo / giải đấu được chia sẻ.
        /// Tác giả xem được cả bài đã xóa / bị ẩn của mình (chỉ đọc, xem status, hiddenReason)
        /// </summary>
        [HttpGet("posts/{postId:guid}")]
        public async Task<IActionResult> GetPost(Guid postId)
        {
            var res = await _service.GetPostAsync(postId, GetCurrentUserId());
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Lịch sử sửa bài viết (nội dung / ảnh trước mỗi lần sửa, mới nhất trước)</summary>
        [HttpGet("posts/{postId:guid}/edits")]
        public async Task<IActionResult> GetPostEdits(Guid postId)
        {
            var res = await _service.GetEditHistoryAsync(SEP490_SPORTNEXUS_BE.Repositories.Entities.Socials.ContentEditTargets.Post, postId, GetCurrentUserId());
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Lịch sử sửa bình luận (nội dung trước mỗi lần sửa, mới nhất trước)</summary>
        [HttpGet("comments/{commentId:guid}/edits")]
        public async Task<IActionResult> GetCommentEdits(Guid commentId)
        {
            var res = await _service.GetEditHistoryAsync(SEP490_SPORTNEXUS_BE.Repositories.Entities.Socials.ContentEditTargets.Comment, commentId, GetCurrentUserId());
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Đăng bài (nội dung tối đa 5000 ký tự, tối đa 10 ảnh). Có thể gắn môn thể thao,
        /// chia sẻ một kèo LFG đang mở (lfgCardId) hoặc một giải đấu (tournamentId)
        /// </summary>
        [HttpPost("posts")]
        [Authorize]
        [EnableRateLimiting(RateLimitPolicies.CommunityPost)]
        public async Task<IActionResult> CreatePost([FromBody] CreatePostRequest request)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.CreatePostAsync(userId.Value, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Sửa bài viết của mình (gửi field nào sửa field đó)
        /// </summary>
        [HttpPut("posts/{postId:guid}")]
        [Authorize]
        public async Task<IActionResult> UpdatePost(Guid postId, [FromBody] UpdatePostRequest request)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.UpdatePostAsync(userId.Value, postId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Xóa bài viết của mình
        /// </summary>
        [HttpDelete("posts/{postId:guid}")]
        [Authorize]
        public async Task<IActionResult> DeletePost(Guid postId)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.DeletePostAsync(userId.Value, postId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Tải ảnh lên để đính kèm bài viết (multipart/form-data; JPG/PNG/WEBP, mỗi ảnh tối đa 5MB): field "file" (1 ảnh) và / hoặc "files" (nhiều ảnh, tối đa 10).
        /// Trả về url (ảnh đầu tiên) và urls (tất cả ảnh theo thứ tự gửi) để đưa vào mediaUrls khi đăng / sửa bài
        /// </summary>
        [HttpPost("posts/images")]
        [Authorize]
        [EnableRateLimiting(RateLimitPolicies.CommunityPost)]
        [Consumes("multipart/form-data")]
        [RequestSizeLimit(55 * 1024 * 1024)]
        public async Task<IActionResult> UploadImage(IFormFile? file, [FromForm] List<IFormFile>? files)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();
            var all = UploadFiles.Collect(Request, file, files);
            if (all.Count == 0) return BadRequest(new ApiResponse<object?> { StatusCode = 400, Message = "Vui lòng chọn ảnh để tải lên.", Data = null });

            var streams = new List<Stream>();
            try
            {
                var uploads = new List<UploadFileRequest>();
                foreach (var f in all)
                {
                    var stream = f.OpenReadStream();
                    streams.Add(stream);
                    uploads.Add(new UploadFileRequest(stream, f.FileName, UploadFiles.ContentType(f), f.Length));
                }
                var res = await _service.UploadImagesAsync(userId.Value, uploads);
                return StatusCode(res.StatusCode, res);
            }
            finally
            {
                foreach (var s in streams) await s.DisposeAsync();
            }
        }

        // ============================== LƯỢT THÍCH ==============================

        /// <summary>
        /// Thích bài viết
        /// </summary>
        [HttpPost("posts/{postId:guid}/like")]
        [Authorize]
        [EnableRateLimiting(RateLimitPolicies.CommunityReact)]
        public async Task<IActionResult> Like(Guid postId)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.LikeAsync(userId.Value, postId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Bỏ thích bài viết
        /// </summary>
        [HttpDelete("posts/{postId:guid}/like")]
        [Authorize]
        [EnableRateLimiting(RateLimitPolicies.CommunityReact)]
        public async Task<IActionResult> Unlike(Guid postId)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.UnlikeAsync(userId.Value, postId);
            return StatusCode(res.StatusCode, res);
        }

        // ============================== BÌNH LUẬN ==============================

        /// <summary>
        /// Bình luận của bài viết: phân trang theo bình luận gốc (cũ trước), mỗi bình luận kèm các câu trả lời.
        /// Bình luận bị Admin ẩn chỉ người viết thấy (status = HIDDEN, hiddenReason)
        /// </summary>
        [HttpGet("posts/{postId:guid}/comments")]
        public async Task<IActionResult> GetComments(Guid postId, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
        {
            var res = await _service.GetCommentsAsync(postId, GetCurrentUserId(), page, pageSize);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Bình luận bài viết. Truyền parentCommentId để trả lời một bình luận (lồng 1 cấp)
        /// </summary>
        [HttpPost("posts/{postId:guid}/comments")]
        [Authorize]
        [EnableRateLimiting(RateLimitPolicies.CommunityComment)]
        public async Task<IActionResult> CreateComment(Guid postId, [FromBody] CreateCommentRequest request)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.CreateCommentAsync(userId.Value, postId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Sửa bình luận của mình
        /// </summary>
        [HttpPut("comments/{commentId:guid}")]
        [Authorize]
        public async Task<IActionResult> UpdateComment(Guid commentId, [FromBody] UpdateCommentRequest request)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.UpdateCommentAsync(userId.Value, commentId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Xóa bình luận của mình, hoặc bình luận trong bài viết của mình (xóa kèm các câu trả lời)
        /// </summary>
        [HttpDelete("comments/{commentId:guid}")]
        [Authorize]
        public async Task<IActionResult> DeleteComment(Guid commentId)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.DeleteCommentAsync(userId.Value, commentId);
            return StatusCode(res.StatusCode, res);
        }

        private Guid? GetCurrentUserId()
        {
            var idClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            return Guid.TryParse(idClaim, out var id) ? id : null;
        }
    }
}
