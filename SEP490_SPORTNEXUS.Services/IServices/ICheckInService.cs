using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface ICheckInService
    {
        Task<ApiResponse<object?>> ScanQrCodeAsync(Guid ownerId, Guid facilityId, string qrCode);
        Task<ApiResponse<object?>> RateFairPlayAsync(Guid reviewerId, Guid revieweeId, Guid contextId, int score, string comment, int? reasonId = null);
        Task<ApiResponse<PagedResponse<CheckInHistoryItemResponse>?>> GetMyHistoryAsync(Guid userId, string? type, int page, int pageSize);
        Task<int> AutoCheckOutAsync(DateTimeOffset now, CancellationToken cancellationToken = default);
    }
}