using System;

namespace SEP490_SPORTNEXUS_BE.Services.RequestModel
{
    public class UpsertProductRequest
    {
        public string Name { get; set; } = null!;
        public string? Description { get; set; }
        public decimal Price { get; set; }
        public int Stock { get; set; }
        public string? ImageUrl { get; set; }
        public bool IsActive { get; set; } = true;
        /// <summary>Chỉ dùng khi sửa: tồn kho lúc mở form. Khác tồn hiện tại thì 409 (không ghi đè). Bỏ trống = ghi đè như cũ</summary>
        public int? ExpectedStock { get; set; }
    }

    public class CreateProductOrderRequest
    {
        public Guid ProductId { get; set; }
        public int Quantity { get; set; } = 1;
        public string? Note { get; set; }
    }

    public class UpdateProductOrderStatusRequest
    {
        /// <summary>READY | PICKED_UP | CANCELLED</summary>
        public string Status { get; set; } = null!;
        /// <summary>Lý do hủy (tùy chọn, tối đa 500 ký tự), gửi kèm thông báo cho khách khi CANCELLED</summary>
        public string? Reason { get; set; }
    }
}
