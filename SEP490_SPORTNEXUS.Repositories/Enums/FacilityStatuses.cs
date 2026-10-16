using System;
using System.Collections.Generic;
using System.Linq;

namespace SEP490_SPORTNEXUS_BE.Repositories.Enums
{
    /// <summary>Trạng thái hoạt động do chủ sân đặt cho cơ sở (lưu dạng chuỗi trong Facilities.Status)</summary>
    public static class FacilityStatuses
    {
        /// <summary>Đang hoạt động, nhận đặt sân</summary>
        public const string Active = "ACTIVE";
        /// <summary>Chủ sân tạm ngưng hoạt động: vẫn xem được nhưng không hiện trong tìm kiếm và không nhận đặt mới</summary>
        public const string Inactive = "INACTIVE";

        public static readonly IReadOnlyList<string> All = new[] { Active, Inactive };

        /// <summary>Chuẩn hóa giá trị người dùng gửi lên (không phân biệt hoa thường). Trả về null nếu không hợp lệ</summary>
        public static string? Normalize(string? value)
        {
            var v = (value ?? "").Trim().ToUpperInvariant();
            return All.FirstOrDefault(s => s == v);
        }
    }

    /// <summary>Trạng thái của sân con (lưu dạng chuỗi trong Courts.Status)</summary>
    public static class CourtStatuses
    {
        /// <summary>Đang hoạt động, nhận đặt sân</summary>
        public const string Active = "ACTIVE";
        /// <summary>Tạm bảo trì: không nhận đặt mới</summary>
        public const string Maintenance = "MAINTENANCE";
        /// <summary>Ngưng sử dụng: không nhận đặt mới</summary>
        public const string Inactive = "INACTIVE";

        public static readonly IReadOnlyList<string> All = new[] { Active, Maintenance, Inactive };

        public static string? Normalize(string? value)
        {
            var v = (value ?? "").Trim().ToUpperInvariant();
            return All.FirstOrDefault(s => s == v);
        }
    }
}
