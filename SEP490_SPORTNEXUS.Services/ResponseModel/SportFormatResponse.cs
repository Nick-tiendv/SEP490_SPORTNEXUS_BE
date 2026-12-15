using SEP490_SPORTNEXUS_BE.Services.Helpers;
using System;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    /// <summary>Thể thức thi đấu của môn (FE dùng để hiển thị luật, chọn khi tạo giải; Admin dùng để sửa)</summary>
    public class SportFormatResponse : SportFormatSnapshot
    {
        public Guid SportCategoryId { get; set; }
        public bool IsDefault { get; set; }
        public bool IsActive { get; set; }
        public int DisplayOrder { get; set; }
        /// <summary>Giới hạn ô nhập điểm theo thể thức (null khi thể thức đang lỗi)</summary>
        public SportScoringLimits? Scoring { get; set; }
        /// <summary>Thể thức không còn hợp với luật tính điểm hiện tại của môn (Admin đổi luật môn): cần sửa lại, Ban tổ chức không chọn được</summary>
        public string? ConfigError { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset? UpdatedAt { get; set; }
    }
}
