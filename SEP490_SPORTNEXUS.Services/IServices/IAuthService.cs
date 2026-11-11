using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface IAuthService
    {
        Task<ApiResponse<object?>> RegisterAsync(RegisterRequest request);
        Task<ApiResponse<object?>> RegisterAdminAsync(RegisterRequest request, ClaimsPrincipal currentUser);
        Task<ApiResponse<LoginResponse?>> LoginAsync(LoginRequest request);
        Task<ApiResponse<object?>> SendOtpAsync(SendOtpRequest request);
        Task<ApiResponse<PhoneCheckResponse?>> CheckPhoneAsync(string? phone);
        Task<ApiResponse<VerifyOtpResponse?>> VerifyOtpAsync(VerifyOtpRequest request);
        Task<ApiResponse<object?>> ForgotPasswordAsync(ForgotPasswordRequest request);
        Task<ApiResponse<object?>> ResetPasswordAsync(ResetPasswordRequest request);
        Task<ApiResponse<object?>> ChangePasswordAsync(Guid userId, ChangePasswordRequest request);
        Task<ApiResponse<LoginResponse?>> RefreshTokenAsync(RefreshTokenRequest request);
        Task<ApiResponse<object?>> LogoutAsync(Guid userId, Guid? sessionId, string? refreshToken, bool allDevices = false);
        Task<ApiResponse<UserProfileResponse?>> GetProfileAsync(Guid userId);
        Task<ApiResponse<UserProfileResponse?>> UpdateProfileAsync(Guid userId, UpdateProfileRequest request);
        Task<ApiResponse<UserProfileResponse?>> UploadAvatarAsync(Guid userId, System.IO.Stream fileStream, string fileName, string contentType, long length);
        Task<ApiResponse<object?>> DeleteMyAccountAsync(Guid userId, DeleteMyAccountRequest request);
        Task<ApiResponse<LoginResponse?>> LoginWithGoogleAsync(SocialLoginRequest request);
        Task<ApiResponse<LoginResponse?>> LoginWithFacebookAsync(SocialLoginRequest request);
        Task<ApiResponse<object?>> AddPhoneAsync(Guid userId, AddPhoneRequest request);
        Task<ApiResponse<object?>> SetPasswordAsync(Guid userId, SetPasswordRequest request);
        Task<ApiResponse<object?>> SendEmailOtpAsync(Guid userId);
        Task<ApiResponse<object?>> VerifyEmailAsync(Guid userId, VerifyEmailRequest request);
    }
}

