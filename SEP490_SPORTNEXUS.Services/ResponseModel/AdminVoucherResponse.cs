using System;
using System.Collections.Generic;
using System.Text;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    public class AdminVoucherResponse
    {
        public Guid Id { get; set; }
        public Guid UserId { get; set; }
        public int DiscountPercent { get; set; }
        public string Status { get; set; } = null!;
        public DateTimeOffset ExpiredDate { get; set; }
        public Guid? SourceBookingId { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
    }
}
