using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Controllers
{
    /// <summary>Ngày hội thể thao đa môn: gộp nhiều giải của cùng Ban tổ chức</summary>
    [Route("api/v1/festivals")]
    [ApiController]
    public class FestivalController : ControllerBase
    {
        private readonly ITournamentService _service;
        public FestivalController(ITournamentService service) { _service = service; }

        /// <summary>Danh sách ngày hội có giải công khai</summary>
        [HttpGet]
        [AllowAnonymous]
        public async Task<IActionResult> GetFestivals()
        {
            var res = await _service.GetFestivalsAsync();
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Các ngày hội tôi tổ chức</summary>
        [HttpGet("mine")]
        [Authorize(Roles = "Owner,Player,Admin")]
        public async Task<IActionResult> GetMyFestivals()
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.GetFestivalsAsync(userId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Trang ngày hội: các giải, tổng sắp huy chương theo đơn vị, vận động viên đa môn</summary>
        [HttpGet("{id:guid}")]
        [AllowAnonymous]
        public async Task<IActionResult> GetFestival(Guid id)
        {
            var res = await _service.GetFestivalAsync(id, Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var viewer) ? viewer : null, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Tạo ngày hội</summary>
        [HttpPost]
        [Authorize(Roles = "Owner,Player")]
        public async Task<IActionResult> CreateFestival([FromBody] FestivalRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.CreateFestivalAsync(userId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Sửa ngày hội</summary>
        [HttpPut("{id:guid}")]
        [Authorize(Roles = "Owner,Player,Admin")]
        public async Task<IActionResult> UpdateFestival(Guid id, [FromBody] FestivalRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.UpdateFestivalAsync(userId, id, request, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Xóa ngày hội, các giải vẫn giữ nguyên</summary>
        [HttpDelete("{id:guid}")]
        [Authorize(Roles = "Owner,Player,Admin")]
        public async Task<IActionResult> DeleteFestival(Guid id)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.DeleteFestivalAsync(userId, id, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Thêm giải của tôi vào ngày hội</summary>
        [HttpPost("{id:guid}/tournaments/{tournamentId:guid}")]
        [Authorize(Roles = "Owner,Player,Admin")]
        public async Task<IActionResult> AttachTournament(Guid id, Guid tournamentId)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.SetFestivalTournamentAsync(userId, id, tournamentId, true, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Bỏ giải khỏi ngày hội</summary>
        [HttpDelete("{id:guid}/tournaments/{tournamentId:guid}")]
        [Authorize(Roles = "Owner,Player,Admin")]
        public async Task<IActionResult> DetachTournament(Guid id, Guid tournamentId)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.SetFestivalTournamentAsync(userId, id, tournamentId, false, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Vận động viên của ngày hội và đơn vị của họ (Ban tổ chức)</summary>
        [HttpGet("{id:guid}/members")]
        [Authorize(Roles = "Owner,Player,Admin")]
        public async Task<IActionResult> GetMembers(Guid id)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.GetFestivalMembersAsync(userId, id, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Xếp đơn vị cho vận động viên; unitName trống = bỏ đơn vị</summary>
        [HttpPut("{id:guid}/units")]
        [Authorize(Roles = "Owner,Player,Admin")]
        public async Task<IActionResult> SetUnits(Guid id, [FromBody] List<FestivalUnitItem> members)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.SetFestivalUnitsAsync(userId, id, members, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }
    }
}
