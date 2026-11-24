using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Security.Claims;
using System.Threading.Tasks;
using static SEP490_SPORTNEXUS_BE.Services.RequestModel.AccountRequest;

namespace SEP490_SPORTNEXUS_BE.API.Controllers
{
    [Route("api/accounts")]
    [ApiController]
    public class AccountsController : ControllerBase
    {
        private readonly IAccountService _svc;

        public AccountsController(IAccountService svc)
        {
            _svc = svc;
        }

        /// <summary>
        /// Admin: Lấy danh sách toàn bộ tài khoản
        /// </summary>
        [HttpGet]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> GetAll()
        {
            var res = await _svc.GetAllAsync();
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Admin: Xem chi tiết tài khoản theo ID
        /// </summary>
        [HttpGet("{id:guid}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> GetById(Guid id)
        {
            var res = await _svc.GetByIdAsync(id);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Admin: Tra cứu đầy đủ thông tin tài khoản bằng SĐT (Chỉ Admin mới có quyền)
        /// </summary>
        [HttpGet("admin/by-phone")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> GetByPhoneAdmin([FromQuery] string phone)
        {
            var result = await _svc.GetByPhoneAsync(phone);
            return StatusCode(result.StatusCode, result);
        }

        /// <summary>
        /// Người dùng đã đăng nhập: Tra cứu người dùng bằng SĐT để mời vào đội, chia tiền đặt sân (SĐT đã được che PhoneMasked để bảo mật).
        /// Bắt buộc đăng nhập và giới hạn số lần gọi để không bị dò hàng loạt SĐT ra họ tên
        /// </summary>
        [HttpGet("lookup")]
        [Authorize]
        [EnableRateLimiting(RateLimitPolicies.Lookup)]
        public async Task<IActionResult> LookupByPhone([FromQuery] string phone)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out Guid userId)) return Unauthorized();

            var result = await _svc.LookupByPhoneAsync(phone, userId);
            return StatusCode(result.StatusCode, result);
        }

        /// <summary>
        /// Admin: Tạo tài khoản mới trực tiếp
        /// </summary>
        [HttpPost]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Create([FromBody] CreateAccountRequest request)
        {
            var res = await _svc.CreateAsync(request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Admin: Cập nhật vai trò, điểm Fair Play, trạng thái hoạt động. Không được sửa thông tin cá nhân (403)
        /// </summary>
        [HttpPut("{id:guid}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Update(Guid id, [FromBody] UpdateAccountRequest request)
        {
            var res = await _svc.UpdateAsync(id, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Admin: Xóa tài khoản
        /// </summary>
        [HttpDelete("{id:guid}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Delete(Guid id)
        {
            var res = await _svc.DeleteAsync(id);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Admin: Khóa hoặc Mở khóa tài khoản (Khi khóa sẽ lập tức thu hồi mọi phiên đăng nhập)
        /// </summary>
        [HttpPatch("{id:guid}/toggle-status")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> ToggleStatus(Guid id)
        {
            var res = await _svc.ToggleStatusAsync(id);
            return StatusCode(res.StatusCode, res);
        }
    }
}

