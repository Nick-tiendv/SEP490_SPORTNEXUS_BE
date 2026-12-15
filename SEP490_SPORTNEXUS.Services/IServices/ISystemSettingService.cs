using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    /// <summary>Admin xem / chỉnh toàn bộ quy tắc thời gian và tiền của hệ thống (bảng SystemSettings)</summary>
    public interface ISystemSettingService
    {
        Task<ApiResponse<List<SystemSettingGroupResponse>?>> GetAllAsync();
        Task<ApiResponse<List<SystemSettingGroupResponse>?>> UpdateAsync(Guid adminId, UpdateSystemSettingsRequest? request);
    }
}
