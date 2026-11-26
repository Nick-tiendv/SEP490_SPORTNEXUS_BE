using System;
using System.Collections.Generic;
using System.Text;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    public class AdminVoucherResponse
    {
        public Guid Id { get; set; }
        public Guid UserId { get; set; }
        public string? UserName { get; set; }
        public string? UserEmail { get; set; }
        public int DiscountPercent { get; set; }
        /// <summary>ACTIVE | USED | EXPIRED. Mã ACTIVE đã quá ExpiredDate trả về EXPIRED</summary>
        public string Status { get; set; } = null!;
        /// <summary>OWNER_CANCEL | FORCE_MAJEURE | ADMIN</summary>
        public string Source { get; set; } = null!;
        public DateTimeOffset ExpiredDate { get; set; }
        public Guid? SourceBookingId { get; set; }
        /// <summary>Đơn đặt sân đang dùng mã (null = chưa dùng hoặc đã được trả lại). Có giá trị thì không sửa / xóa được</summary>
        public Guid? UsedBookingId { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
    }

    public class AdminVoucherPageResponse
    {
        public int Page { get; set; }
        public int PageSize { get; set; }
        public int TotalItems { get; set; }
        public List<AdminVoucherResponse> Items { get; set; } = new();
    }
}
