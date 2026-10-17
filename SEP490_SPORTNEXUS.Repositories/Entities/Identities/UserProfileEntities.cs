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

        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
        public DateTimeOffset? UpdatedAt { get; set; }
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
        /// <summary>Số CCCD (12 chữ số)</summary>
        [Required, MaxLength(20)]
        public string IdNumber { get; set; } = null!;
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
