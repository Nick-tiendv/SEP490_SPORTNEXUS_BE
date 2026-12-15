using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface ISportFormatService
    {
        /// <summary>Thể thức của môn; includeInactive = true (Admin) xem cả thể thức đang ẩn</summary>
        Task<ApiResponse<IEnumerable<SportFormatResponse>>> GetFormatsAsync(Guid sportId, bool includeInactive);
        Task<ApiResponse<SportFormatResponse?>> CreateAsync(Guid sportId, SportFormatRequest request, Guid? adminId);
        Task<ApiResponse<SportFormatResponse?>> UpdateAsync(Guid sportId, Guid formatId, SportFormatRequest request, Guid? adminId);
        Task<ApiResponse<object?>> DeleteAsync(Guid sportId, Guid formatId, Guid? adminId);
        /// <summary>Tạo thể thức mẫu cho các môn chưa từng có thể thức (5 môn có mẫu), trả số thể thức đã tạo</summary>
        Task<int> EnsureDefaultsAsync();
    }
}
