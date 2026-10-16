using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Controllers
{
    [Route("api/v1/bookings")]
    [ApiController]
    public class BookingController : ControllerBase
    {
        private readonly IBookingService _service;
        public BookingController(IBookingService service)
        {
            _service = service;
        }

        [HttpPost]
        [Authorize]
        public async Task<IActionResult> CreateBooking([FromBody] CreateBookingRequest request)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid userId)) return Unauthorized();

            var res = await _service.CreateBookingAsync(userId, request);
            return StatusCode(res.StatusCode, res);
        }

        [HttpPost("{bookingId}/join")]
        [Authorize]
        public async Task<IActionResult> JoinBooking(Guid bookingId)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid userId)) return Unauthorized();

            var res = await _service.JoinBookingAsync(userId, bookingId);
            return StatusCode(res.StatusCode, res);
        }

        [HttpPost("{bookingId}/participants")]
        [Authorize]
        public async Task<IActionResult> AddParticipants(Guid bookingId, [FromBody] AddBookingParticipantsRequest request)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid userId)) return Unauthorized();

            var res = await _service.AddParticipantsAsync(userId, bookingId, request);
            return StatusCode(res.StatusCode, res);
        }

        [HttpGet("{bookingId}/qr-ticket")]
        [Authorize]
        public async Task<IActionResult> GetQrTicket(Guid bookingId)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid userId)) return Unauthorized();

            var res = await _service.GetDynamicQrTicketAsync(userId, bookingId);
            return StatusCode(res.StatusCode, res);
        }

        [HttpGet("my-bookings")]
        [Authorize]
        public async Task<IActionResult> GetMyBookings([FromQuery] string? status)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid userId)) return Unauthorized();

            var res = await _service.GetMyBookingsAsync(userId, status);
            return StatusCode(res.StatusCode, res);
        }

        [HttpGet("upcoming")]
        [Authorize]
        public async Task<IActionResult> GetUpcomingBookings()
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid userId)) return Unauthorized();

            var res = await _service.GetUpcomingBookingsAsync(userId);
            return StatusCode(res.StatusCode, res);
        }

        [HttpGet("{bookingId:guid}")]
        [Authorize]
        public async Task<IActionResult> GetBookingDetail(Guid bookingId)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid userId)) return Unauthorized();

            var res = await _service.GetBookingDetailAsync(userId, bookingId);
            return StatusCode(res.StatusCode, res);
        }

        [HttpGet("cancellation-reasons")]
        public IActionResult GetCancellationReasons()
        {
            var res = _service.GetCancellationReasons();
            return StatusCode(res.StatusCode, res);
        }

        [HttpPost("{bookingId}/cancel")]
        [Authorize]
        public async Task<IActionResult> CancelBooking(Guid bookingId, [FromBody] CancelBookingRequest? request)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid userId)) return Unauthorized();

            var res = await _service.CancelBookingAsync(bookingId, userId, request);
            return StatusCode(res.StatusCode, res);
        }
    }
}