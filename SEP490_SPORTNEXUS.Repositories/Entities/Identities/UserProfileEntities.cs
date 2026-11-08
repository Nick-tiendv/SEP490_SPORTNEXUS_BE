using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.MasterData;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities
{
    /// <summary>Môn yêu thích và trình độ người chơi tự đánh giá cho từng môn</summary>
    public class UserSportProfile : Entity<Guid>
    {
        public Guid UserId { get; set; }
        [ForeignKey(nameof(UserId))]
        public Account User { get; set; } = null!;

        public Guid SportCategoryId { get; set; }
        [ForeignKey(nameof(SportCategoryId))]
        public SportCategory SportCategory { get; set; } = null!;

        /// <summary>BEGINNER | INTERMEDIATE | ADVANCED | PROFESSIONAL</summary>
        [Required, MaxLength(20)]
        public string SkillLevel { get; set; } = null!;

        /// <summary>Nội dung hay chơi, cách nhau bởi dấu phẩy: SINGLES / DOUBLES (môn cá nhân) hoặc số người mỗi đội "5", "7"... (môn đồng đội)</summary>
        [MaxLength(100)]
        public string? PreferredFormats { get; set; }

        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
        public DateTimeOffset? UpdatedAt { get; set; }
    }

    /// <summary>Khung giờ rảnh trong tuần người chơi khai ở khảo sát (giờ Việt Nam), dùng để gợi ý kèo / sân / giải</summary>
    public class UserAvailability : Entity<Guid>
    {
        public Guid UserId { get; set; }
        [ForeignKey(nameof(UserId))]
        public Account User { get; set; } = null!;

        /// <summary>0 = Chủ nhật ... 6 = Thứ bảy (System.DayOfWeek)</summary>
        public int DayOfWeek { get; set; }
        public TimeOnly StartTime { get; set; }
        public TimeOnly EndTime { get; set; }
    }

    /// <summary>Sở thích chơi của người chơi (1 dòng / người), khai ở khảo sát</summary>
    public class UserPreference : Entity<Guid>
    {
        public Guid UserId { get; set; }
        [ForeignKey(nameof(UserId))]
        public Account User { get; set; } = null!;

        /// <summary>Khu vực hay chơi (vị trí gốc để tính khoảng cách)</summary>
        public double? Latitude { get; set; }
        public double? Longitude { get; set; }
        /// <summary>Sẵn sàng đi tối đa bao nhiêu km</summary>
        public int? RadiusKm { get; set; }
        /// <summary>Mức giá sân chấp nhận được mỗi giờ</summary>
        [Column(TypeName = "decimal(18,2)")]
        public decimal? MaxPricePerHour { get; set; }
        /// <summary>EXCHANGE (giao lưu) | TRAINING (rèn luyện) | COMPETITION (thi đấu)</summary>
        [MaxLength(20)]
        public string? Goal { get; set; }
        /// <summary>RARELY (thỉnh thoảng) | WEEKLY_1_2 (1-2 buổi / tuần) | WEEKLY_3_PLUS (từ 3 buổi / tuần)</summary>
        [MaxLength(20)]
        public string? Frequency { get; set; }

        public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    }

    /// <summary>Hồ sơ xác minh danh tính (eKYC) của chủ sân, Admin duyệt trước khi chủ sân được tạo cơ sở</summary>
    public class OwnerVerification : Entity<Guid>
    {
        public Guid UserId { get; set; }
        [ForeignKey(nameof(UserId))]
        public Account User { get; set; } = null!;

        /// <summary>Họ tên đúng như trên CCCD</summary>
        [Required, MaxLength(100)]
        public string FullName { get; set; } = null!;
        /// <summary>Số CCCD (12 chữ số), lưu đã mã hóa (PiiProtector); hồ sơ cũ có thể còn dạng thường</summary>
        [Required, MaxLength(200)]
        public string IdNumber { get; set; } = null!;
        /// <summary>HMAC của số CCCD để kiểm tra trùng mà không giải mã</summary>
        [MaxLength(64)]
        public string? IdNumberHash { get; set; }
        public DateTime DateOfBirth { get; set; }
        [MaxLength(300)]
        public string? Address { get; set; }

        [Required, MaxLength(1000)]
        public string IdFrontImageUrl { get; set; } = null!;
        [Required, MaxLength(1000)]
        public string IdBackImageUrl { get; set; } = null!;
        /// <summary>Ảnh chân dung cầm CCCD</summary>
        [Required, MaxLength(1000)]
        public string SelfieImageUrl { get; set; } = null!;
        /// <summary>Giấy phép kinh doanh (không bắt buộc)</summary>
        [MaxLength(1000)]
        public string? BusinessLicenseUrl { get; set; }

        /// <summary>PENDING | APPROVED | REJECTED</summary>
        [Required, MaxLength(20)]
        public string Status { get; set; } = "PENDING";
        [MaxLength(500)]
        public string? RejectReason { get; set; }
        public Guid? ReviewedById { get; set; }
        public DateTimeOffset? ReviewedAt { get; set; }
        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    }
}
