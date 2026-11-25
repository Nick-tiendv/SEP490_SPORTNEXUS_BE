using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    /// <summary>Demo / test: lấp suất còn trống của 1 giải bằng tài khoản người chơi (hoặc đội) có sẵn</summary>
    public interface IDemoTournamentFillService
    {
        Task<ApiResponse<object?>> FillAsync(Guid tournamentId, int? count);
    }
}
