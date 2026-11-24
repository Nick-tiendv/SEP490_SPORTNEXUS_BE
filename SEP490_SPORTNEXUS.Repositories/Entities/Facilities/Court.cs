using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.MasterData;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities
{
    public class Court : Entity<Guid>
    {
        [Required]
        public Guid FacilityId { get; set; }

        [ForeignKey(nameof(FacilityId))]
        public Facility Facility { get; set; } = null!;

        [Required]
        public Guid CategoryId { get; set; }

        [ForeignKey(nameof(CategoryId))]
        public SportCategory Category { get; set; } = null!;

        [Required]
        [MaxLength(100)]
        public string Name { get; set; } = null!;

        [MaxLength(50)]
        public string Status { get; set; } = SEP490_SPORTNEXUS_BE.Repositories.Enums.CourtStatuses.Active;

        [Required]
        [Column(TypeName = "decimal(18,2)")]
        public decimal DefaultPrice { get; set; }

        /// <summary>Loại sân, vd "Sân 5 người", "Sân 7 người", "Sân đơn", "Full court"</summary>
        [MaxLength(50)]
        public string? CourtType { get; set; }

        /// <summary>true = trong nhà, false = ngoài trời, null = chưa khai báo</summary>
        public bool? IsIndoor { get; set; }

        /// <summary>Mặt sân, vd "Cỏ nhân tạo", "Thảm PU", "Sàn gỗ", "Đất nện"</summary>
        [MaxLength(50)]
        public string? SurfaceType { get; set; }

        /// <summary>Số người chơi tối đa cùng lúc trên sân</summary>
        public int? MaxPlayers { get; set; }

        /// <summary>Thể thức sân: số người mỗi đội (bóng đá 5 / 7 / 11, bóng rổ 3 / 5 / 7). Dùng cho kèo Team vs Team</summary>
        public int? TeamSize { get; set; }

        /// <summary>Thời lượng 1 ca (phút) do chủ sân chọn, bội số 15, 15 - 480. null = theo thời lượng mặc định của môn</summary>
        public int? SlotMinutes { get; set; }

        /// <summary>Bảng giá theo khung giờ / thứ (giờ vàng, cuối tuần) dạng JSON [{daysOfWeek, startTime, endTime, price}]. Job tự sinh ca đọc từ đây</summary>
        [Column(TypeName = "jsonb")]
        public string? PriceRulesJson { get; set; }
    }
}
