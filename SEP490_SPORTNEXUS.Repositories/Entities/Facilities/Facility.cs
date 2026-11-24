using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using NetTopologySuite.Geometries;
using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities
{
    public class Facility : Entity<Guid>, IAuditable
    {
        [Required]
        public Guid OwnerId { get; set; }

        [ForeignKey(nameof(OwnerId))]
        public Account Owner { get; set; } = null!;

        [Required]
        [MaxLength(200)]
        public string Name { get; set; } = null!;

        /// <summary>Mã tỉnh/thành phố (FK → Provinces.Code)</summary>
        [Required]
        [MaxLength(10)]
        public string ProvinceCode { get; set; } = null!;

        /// <summary>Mã phường/xã (FK → Wards.Code)</summary>
        [Required]
        [MaxLength(10)]
        public string WardCode { get; set; } = null!;

        /// <summary>Số nhà, tên đường</summary>
        [MaxLength(250)]
        public string? StreetAddress { get; set; }

        [ForeignKey(nameof(ProvinceCode))]
        public Province Province { get; set; } = null!;

        [ForeignKey(nameof(WardCode))]
        public Ward Ward { get; set; } = null!;

        /// <summary>Nội quy riêng của cơ sở (giờ giấc, trang phục, giày, đồ ăn uống...)</summary>
        [MaxLength(4000)]
        public string? Rules { get; set; }

        /// <summary>Hệ thống tự sinh ca cho các ngày sắp tới (giờ mở cửa của cơ sở, thời lượng ca và bảng giá của sân con)</summary>
        public bool AutoGenerateSlots { get; set; } = true;

        /// <summary>% giảm mỗi buổi cho gói định kỳ (từ 4 buổi hằng tuần, chủ sân chịu), 0 - 50. 0 = không giảm</summary>
        public int RecurringDiscountPercent { get; set; } = 0;

        /// <summary>
        /// Vị trí (kinh độ X, vĩ độ Y, SRID 4326) kiểu geography: khoảng cách / bán kính tính bằng mét trên mặt cầu ngay trong PostGIS
        /// (ST_Distance, ST_DWithin), có GIST index
        /// </summary>
        [Column(TypeName = "geography (point, 4326)")]
        public Point? Location { get; set; }

        /// <summary>Giới thiệu cơ sở</summary>
        [MaxLength(2000)]
        public string? Description { get; set; }

        /// <summary>SĐT liên hệ của cơ sở</summary>
        [MaxLength(20)]
        public string? Phone { get; set; }

        /// <summary>Giờ mở / đóng cửa (giờ Việt Nam). Dùng làm mặc định khi sinh ca</summary>
        [Column(TypeName = "time")]
        public TimeSpan? OpenTime { get; set; }
        [Column(TypeName = "time")]
        public TimeSpan? CloseTime { get; set; }

        [MaxLength(50)]
        public string Status { get; set; } = SEP490_SPORTNEXUS_BE.Repositories.Enums.FacilityStatuses.Active;

        /// <summary>Kiểm duyệt của Admin: PENDING | APPROVED | REJECTED. Chỉ cơ sở APPROVED mới hiện công khai</summary>
        [MaxLength(20)]
        public string ApprovalStatus { get; set; } = SEP490_SPORTNEXUS_BE.Repositories.Enums.FacilityApprovalStatuses.Pending;
        [MaxLength(500)]
        public string? RejectReason { get; set; }
        public DateTimeOffset? ReviewedAt { get; set; }
        public Guid? ReviewedById { get; set; }

        /// <summary>Admin khóa cơ sở vi phạm: ẩn khỏi tìm kiếm, không nhận đặt mới. Chủ sân không tự mở khóa được</summary>
        public bool IsLocked { get; set; } = false;
        [MaxLength(500)]
        public string? LockedReason { get; set; }
        public DateTimeOffset? LockedAt { get; set; }
        public Guid? LockedById { get; set; }

        /// <summary>
        /// Tạm ngưng tự động (khác IsLocked của Admin): bật khi có khiếu nại BOOKING / FACILITY mở quá 48 giờ mà chủ sân chưa phản hồi.
        /// Đang tạm ngưng: chặn người chơi đặt sân mới và chặn chủ sân rút tiền. Chỉ nhả khi Admin phân xử xong khiếu nại đó
        /// </summary>
        public bool IsSuspended { get; set; } = false;

        public DateTimeOffset CreateAt { get; set; } = DateTimeOffset.UtcNow;
        public DateTimeOffset? ModifiedAt { get; set; }

        public ICollection<FacilityImage> Images { get; set; } = new List<FacilityImage>();
        public ICollection<FacilityAmenity> FacilityAmenities { get; set; } = new List<FacilityAmenity>();
        public ICollection<Court> Courts { get; set; } = new List<Court>();
        public ICollection<FacilityReview> Reviews { get; set; } = new List<FacilityReview>();
    }
}
