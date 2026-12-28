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
        /// <summary>Giá trị đang áp dụng của các quy tắc công khai (key → giá trị) để FE hiển thị và chặn nhập đúng như BE</summary>
        ApiResponse<Dictionary<string, decimal>> GetPublicRules();
        /// <summary>Xem trước ảnh hưởng của cấu hình Elo chưa lưu (chỉ nhận key nhóm ELO)</summary>
        Task<ApiResponse<EloPreviewResponse?>> PreviewEloAsync(UpdateSystemSettingsRequest? request);
    }
}
