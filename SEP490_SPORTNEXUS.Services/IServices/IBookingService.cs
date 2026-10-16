using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface IBookingService
    {
        Task<ApiResponse<object?>> CreateBookingAsync(Guid hostId, CreateBookingRequest request);
        Task<ApiResponse<object?>> JoinBookingAsync(Guid userId, Guid bookingId);
        Task<ApiResponse<object?>> AddParticipantsAsync(Guid hostId, Guid bookingId, AddBookingParticipantsRequest request);
        Task<ApiResponse<string?>> GetDynamicQrTicketAsync(Guid userId, Guid bookingId);
        Task<ApiResponse<object?>> CancelBookingAsync(Guid bookingId, Guid userId, CancelBookingRequest? request);
        ApiResponse<object> GetCancellationReasons();
        Task<ApiResponse<IEnumerable<BookingSummaryResponse>>> GetMyBookingsAsync(Guid userId, string? status);
        Task<ApiResponse<IEnumerable<BookingSummaryResponse>>> GetUpcomingBookingsAsync(Guid userId);
        Task<ApiResponse<BookingDetailResponse?>> GetBookingDetailAsync(Guid userId, Guid bookingId);
    }
}