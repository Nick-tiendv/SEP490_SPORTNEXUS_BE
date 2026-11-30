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
        /// <summary>OWNER_CANCEL (chủ sân hủy đơn) | FORCE_MAJEURE (bất khả kháng do thời tiết) | ADMIN (Admin tặng)</summary>
        public string Source { get; set; } = null!;
        public DateTimeOffset ExpiredDate { get; set; }
        /// <summary>Đơn dẫn tới việc cấp mã (đơn bị chủ sân hủy / đơn bị khiếu nại)</summary>
        public Guid? SourceBookingId { get; set; }
        /// <summary>Chỉ dùng được ở cơ sở này (mã đền bù chủ sân hủy); null = mọi cơ sở. Mọi voucher chỉ áp cho đơn 1 ca lẻ</summary>
        public Guid? FacilityId { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
    }
}
