using System;
using System.Collections.Generic;
using System.Text;

namespace SEP490_SPORTNEXUS_BE.Services.RequestModel
{
    public class AdminCreateVoucherRequest
    {
        public Guid UserId { get; set; }
        public int DiscountPercent { get; set; }
        public string Status { get; set; } = "ACTIVE";
        public DateTimeOffset ExpiredDate { get; set; }
    }

    public class AdminUpdateVoucherRequest
    {
        public int DiscountPercent { get; set; }
        public string Status { get; set; } = "ACTIVE";
        public DateTimeOffset ExpiredDate { get; set; }
    }

    /// <summary>% voucher hệ thống tự tặng (1 - 100); bỏ trống (null) = giữ nguyên</summary>
    public class VoucherSettingsRequest
    {
        /// <summary>Chủ sân hủy ca (OWNER_CANCEL)</summary>
        public int? OwnerCancelPercent { get; set; }
        /// <summary>Admin phân xử khiếu nại là bất khả kháng do thời tiết (FORCE_MAJEURE)</summary>
        public int? ForceMajeurePercent { get; set; }
        /// <summary>Chủ kèo LFG hủy kèo (LFG_HOST_CANCEL)</summary>
        public int? LfgHostCancelPercent { get; set; }
    }
}
