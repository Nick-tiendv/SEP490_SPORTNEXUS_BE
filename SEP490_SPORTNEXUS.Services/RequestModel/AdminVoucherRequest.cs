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
}
