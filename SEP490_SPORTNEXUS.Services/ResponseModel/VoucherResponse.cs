using System;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    /// <summary>Mã giảm giá trong ví của người chơi</summary>
    public class VoucherResponse
    {
        public Guid Id { get; set; }
        public int DiscountPercent { get; set; }
        /// <summary>ACTIVE | USED | EXPIRED. Mã ACTIVE đã quá ExpiredDate trả về EXPIRED</summary>
        public string Status { get; set; } = null!;
        public DateTimeOffset ExpiredDate { get; set; }
        /// <summary>Đơn đặt sân bị chủ sân hủy dẫn tới việc cấp mã</summary>
        public Guid? SourceBookingId { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
    }
}
