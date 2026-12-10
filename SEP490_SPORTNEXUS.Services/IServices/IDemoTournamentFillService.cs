using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    /// <summary>Demo / test: lấp suất còn trống của 1 giải qua luồng đăng ký thật (trừ lệ phí); createTeams = true thì thiếu sẽ tự tạo tài khoản / lập đội</summary>
    public interface IDemoTournamentFillService
    {
        Task<ApiResponse<object?>> FillAsync(Guid tournamentId, int? count, bool createTeams = false);
    }
}
