using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    /// <summary>Khảo sát toàn diện quy ra Elo khởi đầu, đánh giá trình độ sau trận, Admin kiểm soát khai gian</summary>
    public interface ISkillRatingService
    {
        Task<ApiResponse<AssessmentFormResponse?>> GetFormAsync(Guid userId, Guid sportCategoryId);
        Task<ApiResponse<List<SkillAssessmentResponse>>> GetMyAssessmentsAsync(Guid userId, bool history = false, Guid? sportCategoryId = null);
        Task<ApiResponse<SkillAssessmentResponse?>> SubmitAsync(Guid userId, Guid sportCategoryId, SubmitSkillAssessmentRequest request);
        Task<ApiResponse<object?>> SubmitFeedbackAsync(Guid reviewerId, SkillFeedbackRequest request);

        Task<ApiResponse<List<SkillAssessmentResponse>>> GetAssessmentsAsync(string? evidenceStatus, Guid? userId = null, Guid? sportCategoryId = null);
        Task<ApiResponse<SkillAssessmentResponse?>> ReviewAssessmentAsync(Guid adminId, Guid assessmentId, ReviewSkillAssessmentRequest request);
        Task<ApiResponse<List<FlaggedRatingResponse>>> GetFlaggedAsync();
        Task<ApiResponse<object?>> ClearFlagAsync(Guid adminId, Guid ratingId, ClearRatingFlagRequest? request);
        Task<ApiResponse<object?>> PenalizeAsync(Guid adminId, Guid ratingId, PenalizeSkillRequest request);

        Task<ApiResponse<SkillQuestionListResponse?>> GetQuestionsAsync(string? scoringRule);
        Task<ApiResponse<SkillQuestionResponse?>> CreateQuestionAsync(Guid adminId, SkillQuestionRequest request);
        Task<ApiResponse<SkillQuestionResponse?>> UpdateQuestionAsync(Guid adminId, Guid questionId, SkillQuestionRequest request);
        Task<ApiResponse<object?>> DeleteQuestionAsync(Guid adminId, Guid questionId);
    }
}
