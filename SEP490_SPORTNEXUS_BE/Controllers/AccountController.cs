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
        /// Admin: Danh sách tài khoản (chưa xóa). Lọc tùy chọn: keyword (tên đăng nhập / họ tên / email / SĐT), roleId, isActive.
        /// Không truyền page: trả mảng như cũ; có page (và pageSize, tối đa 100): trả { page, pageSize, totalItems, totalPages, items }
        /// </summary>
        [HttpGet]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> GetAll([FromQuery] AccountFilterRequest filter)
        {
            if (filter.Page.HasValue)
            {
                var paged = await _svc.GetPagedAsync(filter);
                return StatusCode(paged.StatusCode, paged);
            }
            var res = await _svc.GetAllAsync(filter);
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
        /// Admin: Cập nhật vai trò, trạng thái hoạt động. Không được sửa thông tin cá nhân (403), không sửa điểm Fair Play
        /// (dùng /api/v1/admin/fair-play/users/{id}/adjust), không nâng lên Admin. Đổi vai trò: người dùng phải đăng nhập lại
        /// </summary>
        [HttpPut("{id:guid}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Update(Guid id, [FromBody] UpdateAccountRequest request)
        {
            var res = await _svc.UpdateAsync(id, request, AdminId());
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
        /// Admin: Khóa hoặc Mở khóa tài khoản, body tùy chọn { reason } khi khóa.
        /// Người chơi bị khóa: thu hồi ngay mọi phiên đăng nhập. Chủ sân bị khóa: vẫn đăng nhập để vận hành đơn đã có,
        /// các cơ sở ngừng nhận đặt sân mới, không tạo cơ sở / giải mới, không rút tiền
        /// </summary>
        [HttpPatch("{id:guid}/toggle-status")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> ToggleStatus(Guid id, [FromBody] ToggleAccountStatusRequest? request = null)
        {
            var res = await _svc.ToggleStatusAsync(id, AdminId(), request?.Reason);
            return StatusCode(res.StatusCode, res);
        }

        private Guid? AdminId() => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
    }
}

