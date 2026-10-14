using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SEP490_SPORTNEXUS_BE.Services.Implementations;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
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

        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            var res = await _svc.GetAllAsync();
            return StatusCode(res.StatusCode, res);
        }

        [HttpGet("{id:guid}")]
        public async Task<IActionResult> GetById(Guid id)
        {
            var res = await _svc.GetByIdAsync(id);
            return StatusCode(res.StatusCode, res);
        }

        [HttpGet("admin/by-phone")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> GetByPhoneAdmin([FromQuery] string phone)
        {
            var result = await _svc.GetByPhoneAsync(phone);
            return StatusCode(result.StatusCode, result);
        }

        [HttpGet("lookup")]
        [Authorize]
        public async Task<IActionResult> LookupByPhone([FromQuery] string phone)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid userId)) return Unauthorized();

            var result = await _svc.LookupByPhoneAsync(phone, userId);
            return StatusCode(result.StatusCode, result);
        }

        [HttpPost]
        public async Task<IActionResult> Create([FromBody] CreateAccountRequest request)
        {
            var res = await _svc.CreateAsync(request);
            return StatusCode(res.StatusCode, res);
        }

        [HttpPut("{id:guid}")]
        public async Task<IActionResult> Update(Guid id, [FromBody] UpdateAccountRequest request)
        {
            var res = await _svc.UpdateAsync(id, request);
            return StatusCode(res.StatusCode, res);
        }

        [HttpDelete("{id:guid}")]
        public async Task<IActionResult> Delete(Guid id)
        {
            var res = await _svc.DeleteAsync(id);
            return StatusCode(res.StatusCode, res);
        }
    }
}
