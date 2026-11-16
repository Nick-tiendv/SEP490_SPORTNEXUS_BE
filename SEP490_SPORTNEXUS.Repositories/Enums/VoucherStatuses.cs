using System;
using System.Collections.Generic;
using System.Linq;

namespace SEP490_SPORTNEXUS_BE.Repositories.Enums
{
    /// <summary>Trạng thái mã giảm giá (lưu dạng chuỗi trong Vouchers.Status)</summary>
    public static class VoucherStatuses
    {
        /// <summary>Còn dùng được (nếu chưa quá ExpiredDate)</summary>
        public const string Active = "ACTIVE";
        /// <summary>Đã dùng</summary>
        public const string Used = "USED";
        /// <summary>Hết hạn (ACTIVE nhưng đã quá ExpiredDate cũng được coi là hết hạn)</summary>
        public const string Expired = "EXPIRED";

        public static readonly IReadOnlyList<string> All = new[] { Active, Used, Expired };

        /// <summary>Chuẩn hóa giá trị người dùng gửi lên (không phân biệt hoa thường). Trả về null nếu không hợp lệ</summary>
        public static string? Normalize(string? value)
        {
            var v = (value ?? "").Trim().ToUpperInvariant();
            return All.Contains(v) ? v : null;
        }
    }
}
