using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    /// <summary>Giữ / bỏ giữ khung giờ sân cho giải đấu và xem lịch sân của giải</summary>
    public interface ITournamentCourtService
    {
        Task<ApiResponse<TournamentCourtBlockResultResponse?>> BlockAsync(Guid userId, Guid tournamentId, TournamentCourtBlockRequest request, bool isAdmin = false);
        Task<ApiResponse<TournamentCourtBlockResultResponse?>> ReleaseAsync(Guid userId, Guid tournamentId, TournamentCourtReleaseRequest request, bool isAdmin = false);
        Task<ApiResponse<TournamentCourtScheduleResponse?>> GetScheduleAsync(Guid tournamentId);
    }
}
