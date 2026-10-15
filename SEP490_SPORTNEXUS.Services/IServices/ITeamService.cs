using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface ITeamService
    {
        Task<ApiResponse<TeamResponse>> CreateTeamAsync(Guid creatorUserId, CreateTeamRequest request);
        Task<ApiResponse<IEnumerable<TeamResponse>>> GetMyTeamsAsync(Guid userId);
        Task<ApiResponse<TeamResponse>> GetTeamDetailAsync(Guid teamId);
        Task<ApiResponse<IEnumerable<TeamMemberResponse>>> GetTeamMembersAsync(Guid teamId);
        Task<ApiResponse<object?>> AddTeamMemberAsync(Guid captainUserId, Guid teamId, AddTeamMemberRequest request);
        Task<ApiResponse<object?>> RemoveTeamMemberAsync(Guid captainUserId, Guid teamId, Guid accountId);
    }
}

