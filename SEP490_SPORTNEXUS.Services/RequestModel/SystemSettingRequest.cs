using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.RequestModel
{
    /// <summary>Đổi một hoặc nhiều quy tắc: key (xem GET /api/v1/admin/system-settings) → giá trị mới; key không gửi giữ nguyên</summary>
    public class UpdateSystemSettingsRequest
    {
        public Dictionary<string, decimal>? Values { get; set; }
    }
}
