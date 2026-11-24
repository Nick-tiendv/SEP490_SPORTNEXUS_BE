using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    /// <summary>Gợi ý sân và giải theo khảo sát người chơi (gợi ý kèo LFG: ILfgService.GetRecommendedAsync)</summary>
    public interface IRecommendationService
    {
        Task<ApiResponse<List<CourtSuggestionResponse>?>> GetCourtSuggestionsAsync(Guid userId, int limit = 10);
        Task<ApiResponse<List<TournamentSuggestionResponse>?>> GetTournamentSuggestionsAsync(Guid userId, int limit = 10);
    }
}
