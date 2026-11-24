using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface IDeviceTokenService
    {
        Task<ApiResponse<object?>> RegisterAsync(Guid userId, RegisterDeviceTokenRequest request);
        Task<ApiResponse<object?>> UnregisterAsync(Guid userId, string? token);
        /// <summary>Xóa mọi thiết bị của tài khoản (đăng xuất khỏi tất cả thiết bị, đổi mật khẩu)</summary>
        Task RemoveAllAsync(Guid userId);
    }
}
