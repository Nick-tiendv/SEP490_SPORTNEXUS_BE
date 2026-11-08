using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities
{
    /// <summary>Sản phẩm chủ sân bán tại cơ sở (nước, cầu, thuê vợt...); thanh toán tại quầy, không qua ví</summary>
    public class Product : Entity<Guid>
    {
        public Guid FacilityId { get; set; }
        [ForeignKey(nameof(FacilityId))]
        public Facility Facility { get; set; } = null!;

        [Required, MaxLength(100)]
        public string Name { get; set; } = null!;
        [MaxLength(1000)]
        public string? Description { get; set; }
        [Column(TypeName = "decimal(18,2)")]
        public decimal Price { get; set; }
        /// <summary>Tồn kho; đặt hàng giữ trước số lượng, hủy thì trả lại</summary>
        public int Stock { get; set; }
        public string? ImageUrl { get; set; }
        public bool IsActive { get; set; } = true;
        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
        public DateTimeOffset? UpdatedAt { get; set; }
    }

    /// <summary>Đơn đặt trước sản phẩm; người chơi nhận và trả tiền tại quầy</summary>
    public class ProductOrder : Entity<Guid>
    {
        public Guid ProductId { get; set; }
        [ForeignKey(nameof(ProductId))]
        public Product Product { get; set; } = null!;
        public Guid FacilityId { get; set; }
        public Guid UserId { get; set; }
        [ForeignKey(nameof(UserId))]
        public Account User { get; set; } = null!;

        public int Quantity { get; set; }
        [Column(TypeName = "decimal(18,2)")]
        public decimal UnitPrice { get; set; }
        [Column(TypeName = "decimal(18,2)")]
        public decimal TotalAmount { get; set; }
        /// <summary>PENDING (chờ chuẩn bị) | READY (đã sẵn sàng) | PICKED_UP (đã nhận, đã trả tiền) | CANCELLED</summary>
        [MaxLength(20)]
        public string Status { get; set; } = ProductOrderStatuses.Pending;
        [MaxLength(500)]
        public string? Note { get; set; }
        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
        public DateTimeOffset? UpdatedAt { get; set; }
    }

    public static class ProductOrderStatuses
    {
        public const string Pending = "PENDING";
        public const string Ready = "READY";
        public const string PickedUp = "PICKED_UP";
        public const string Cancelled = "CANCELLED";
    }
}
