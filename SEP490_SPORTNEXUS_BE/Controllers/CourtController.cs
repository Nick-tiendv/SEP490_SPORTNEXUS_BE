using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Controllers
{
    [Route("api/v1/facilities/{facilityId:guid}/courts")]
    [ApiController]
    public class CourtController : ControllerBase
    {
        private readonly ICourtService _service;
        public CourtController(ICourtService service)
        {
            _service = service;
        }

        [HttpGet]
        public async Task<IActionResult> GetCourts(Guid facilityId)
        {
            var res = await _service.GetCourtsByFacilityAsync(facilityId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Chi tiết 1 sân con: thông tin cơ sở, số ca trống 7 ngày tới, khoảng giá các ca sắp tới</summary>
        [HttpGet("{courtId:guid}")]
        public async Task<IActionResult> GetDetail(Guid facilityId, Guid courtId)
        {
            var res = await _service.GetCourtDetailAsync(facilityId, courtId);
            return StatusCode(res.StatusCode, res);
        }

        [HttpPost]
        [Authorize(Roles = "Owner")]
        public async Task<IActionResult> Create(Guid facilityId, [FromBody] CreateCourtRequest request)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid ownerId)) return Unauthorized();

            var res = await _service.CreateCourtAsync(facilityId, ownerId, request);
            return StatusCode(res.StatusCode, res);
        }

        [HttpPut("{courtId:guid}")]
        [Authorize(Roles = "Owner,Admin")]
        public async Task<IActionResult> Update(Guid facilityId, Guid courtId, [FromBody] UpdateCourtRequest request)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid ownerId)) return Unauthorized();

            var res = await _service.UpdateCourtAsync(facilityId, courtId, ownerId, request, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        [HttpDelete("{courtId:guid}")]
        [Authorize(Roles = "Owner,Admin")]
        public async Task<IActionResult> Delete(Guid facilityId, Guid courtId)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid ownerId)) return Unauthorized();

            var res = await _service.DeleteCourtAsync(facilityId, courtId, ownerId, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }
    }
}
