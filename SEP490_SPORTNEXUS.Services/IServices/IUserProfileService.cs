using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    /// <summary>Môn yêu thích + trình độ của người chơi, xác minh eKYC của chủ sân</summary>
    public interface IUserProfileService
    {
        Task<string?> ValidateSportsAsync(List<SportProfileItem>? sports);
        Task ReplaceSportsAsync(Guid userId, List<SportProfileItem> sports);
        Task<List<UserSportResponse>> GetSportsListAsync(Guid userId);
        Task<ApiResponse<List<UserSportResponse>?>> GetSportsAsync(Guid userId);
        Task<ApiResponse<List<UserSportResponse>?>> UpdateSportsAsync(Guid userId, UpdateUserSportsRequest request);

        Task<ApiResponse<OnboardingResponse?>> GetOnboardingAsync(Guid userId);
        Task<ApiResponse<OnboardingResponse?>> SaveOnboardingAsync(Guid userId, OnboardingRequest request);

        Task<string?> GetVerificationStatusAsync(Guid userId);
        Task<ApiResponse<UploadImageResponse?>> UploadVerificationImageAsync(Guid userId, Stream stream, string fileName, string? contentType, long length);
        Task<ApiResponse<UploadImageResponse?>> UploadVerificationImagesAsync(Guid userId, List<UploadFileRequest> files);
        Task<ApiResponse<OwnerVerificationResponse?>> SubmitVerificationAsync(Guid userId, SubmitOwnerVerificationRequest request);
        Task<ApiResponse<OwnerVerificationResponse?>> GetMyVerificationAsync(Guid userId);
        Task<ApiResponse<PagedResponse<OwnerVerificationResponse>?>> GetVerificationsAsync(string? status, string? keyword, int page, int pageSize);
        Task<ApiResponse<OwnerVerificationResponse?>> GetVerificationDetailAsync(Guid id, Guid? viewerId = null);
        Task<ApiResponse<OwnerVerificationResponse?>> ReviewVerificationAsync(Guid adminId, Guid id, bool approve, string? reason);
        Task<ApiResponse<OwnerVerificationResponse?>> RevokeVerificationAsync(Guid adminId, Guid id, string? reason);
    }
}
