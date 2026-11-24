using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities
{
    /// <summary>
    /// Đợt giá đặc biệt của cơ sở (Lễ / Tết / Sale theo ngày): ca bắt đầu trong [FromDate, ToDate] và [StartTime, EndTime)
    /// (giờ Việt Nam) trên các sân CourtIds có giá cố định Price, ưu tiên hơn bảng giá giờ vàng của sân con
    /// </summary>
    public class FacilityPricePeriod
    {
        [Key]
        public Guid Id { get; set; }

        [Required]
        public Guid FacilityId { get; set; }
        [ForeignKey(nameof(FacilityId))]
        public Facility Facility { get; set; } = null!;

        [Required]
        [MaxLength(100)]
        public string Name { get; set; } = null!;

        /// <summary>Ngày bắt đầu / kết thúc (giờ Việt Nam, tính cả 2 ngày)</summary>
        [Column(TypeName = "date")]
        public DateTime FromDate { get; set; }
        [Column(TypeName = "date")]
        public DateTime ToDate { get; set; }

        /// <summary>Sân con áp dụng; null / rỗng = mọi sân của cơ sở</summary>
        public List<Guid>? CourtIds { get; set; }

        /// <summary>Khung giờ (giờ Việt Nam) theo giờ bắt đầu ca; null = cả ngày</summary>
        [Column(TypeName = "time")]
        public TimeSpan? StartTime { get; set; }
        [Column(TypeName = "time")]
        public TimeSpan? EndTime { get; set; }

        /// <summary>Giá cố định mỗi ca</summary>
        [Column(TypeName = "decimal(18,2)")]
        public decimal Price { get; set; }

        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    }
}
