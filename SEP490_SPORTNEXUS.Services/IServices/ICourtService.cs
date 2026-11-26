using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface ICourtService
    {
        Task<ApiResponse<IEnumerable<CourtResponse>>> GetCourtsByFacilityAsync(Guid facilityId, Guid? viewerId = null, bool isAdmin = false);
        Task<ApiResponse<CourtDetailResponse?>> GetCourtDetailAsync(Guid facilityId, Guid courtId, Guid? viewerId = null, bool isAdmin = false);
        Task<ApiResponse<CourtResponse?>> CreateCourtAsync(Guid facilityId, Guid ownerId, CreateCourtRequest request);
        Task<ApiResponse<CourtResponse?>> UpdateCourtAsync(Guid facilityId, Guid courtId, Guid ownerId, UpdateCourtRequest request, bool isAdmin = false);
        Task<ApiResponse<object?>> DeleteCourtAsync(Guid facilityId, Guid courtId, Guid ownerId, bool isAdmin = false);
    }
}
