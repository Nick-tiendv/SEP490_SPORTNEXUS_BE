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
        Task<ApiResponse<TeamResponse>> GetTeamDetailAsync(Guid teamId, Guid? viewerId = null, bool isAdmin = false);
        Task<ApiResponse<IEnumerable<TeamMemberResponse>>> GetTeamMembersAsync(Guid teamId, Guid? viewerId = null, bool isAdmin = false);
        Task<ApiResponse<object?>> RemoveTeamMemberAsync(Guid captainUserId, Guid teamId, Guid accountId);
        Task<ApiResponse<object?>> LeaveTeamAsync(Guid userId, Guid teamId);
        Task<ApiResponse<TeamResponse>> UpdateTeamAsync(Guid captainUserId, Guid teamId, UpdateTeamRequest request);
        Task<ApiResponse<object?>> DisbandTeamAsync(Guid captainUserId, Guid teamId);
        Task<ApiResponse<TeamResponse>> TransferCaptainAsync(Guid captainUserId, Guid teamId, TransferCaptainRequest request);
        Task<ApiResponse<TeamResponse>> UploadLogoAsync(Guid captainUserId, Guid teamId, System.IO.Stream fileStream, string fileName, string contentType, long length);
        Task<ApiResponse<PagedResponse<TeamSummaryResponse>?>> SearchTeamsAsync(string? keyword, int page, int pageSize, Guid? sportCategoryId = null, bool excludeLocked = false);
        Task<ApiResponse<IEnumerable<TeamTournamentHistoryResponse>>> GetTeamTournamentsAsync(Guid teamId);
        Task<ApiResponse<TeamInvitationResponse?>> InviteMemberAsync(Guid captainUserId, Guid teamId, CreateTeamInvitationRequest request);
        Task<ApiResponse<IEnumerable<TeamInvitationResponse>>> GetMyInvitationsAsync(Guid userId, string? status);
        Task<ApiResponse<IEnumerable<TeamInvitationResponse>>> GetTeamInvitationsAsync(Guid captainUserId, Guid teamId, string? status);
        Task<ApiResponse<TeamResponse>> AcceptInvitationAsync(Guid userId, Guid invitationId);
        Task<ApiResponse<object?>> DeclineInvitationAsync(Guid userId, Guid invitationId);
        Task<ApiResponse<object?>> CancelInvitationAsync(Guid captainUserId, Guid invitationId);
    }
}

