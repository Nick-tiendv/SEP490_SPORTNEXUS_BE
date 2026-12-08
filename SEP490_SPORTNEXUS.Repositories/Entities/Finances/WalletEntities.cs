using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances
{
    /// <summary>Cấu hình hệ thống dạng khóa - giá trị (vd phí hoa hồng nền tảng)</summary>
    public class SystemSetting
    {
        [Key]
        [MaxLength(100)]
        public string Key { get; set; } = null!;

        [Required]
        [MaxLength(500)]
        public string Value { get; set; } = null!;

        public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
        public Guid? UpdatedById { get; set; }
    }

    /// <summary>Yêu cầu rút tiền về tài khoản ngân hàng, Admin chuyển khoản thủ công rồi xác nhận</summary>
    public class WithdrawalRequest : Entity<Guid>
    {
        [Required]
        public Guid UserId { get; set; }
        [ForeignKey(nameof(UserId))]
        public Account User { get; set; } = null!;

        /// <summary>Số tiền trừ khỏi ví (đã gồm phí)</summary>
        [Column(TypeName = "decimal(18,2)")]
        public decimal Amount { get; set; }
        /// <summary>Phí rút tiền nền tảng giữ lại khi Admin xác nhận; số thực chuyển khoản = Amount - Fee</summary>
        [Column(TypeName = "decimal(18,2)")]
        public decimal Fee { get; set; }

        [Required, MaxLength(100)]
        public string BankName { get; set; } = null!;
        [Required, MaxLength(50)]
        public string BankAccountNumber { get; set; } = null!;
        [Required, MaxLength(100)]
        public string BankAccountHolder { get; set; } = null!;
        /// <summary>Mã BIN ngân hàng nhận (bắt buộc khi chuyển tiền tự động qua PayOS)</summary>
        [MaxLength(10)]
        public string? BankBin { get; set; }
        /// <summary>Id lệnh chi PayOS khi Admin chuyển tiền tự động</summary>
        [MaxLength(100)]
        public string? PayoutId { get; set; }

        /// <summary>PENDING | PROCESSING (đang chuyển qua PayOS) | COMPLETED | REJECTED | CANCELLED</summary>
        [Required, MaxLength(20)]
        public string Status { get; set; } = "PENDING";

        [MaxLength(500)]
        public string? RejectReason { get; set; }
        /// <summary>Mã giao dịch ngân hàng Admin nhập khi đã chuyển khoản</summary>
        [MaxLength(100)]
        public string? BankTransactionRef { get; set; }
        public Guid? ProcessedById { get; set; }
        public DateTimeOffset? ProcessedAt { get; set; }
        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    }

    /// <summary>Gói đẩy sân / giải lên đầu danh sách do Admin tạo, chủ sân mua bằng ví</summary>
    public class PromotionPackage : Entity<Guid>
    {
        [Required, MaxLength(100)]
        public string Name { get; set; } = null!;
        [MaxLength(500)]
        public string? Description { get; set; }
        /// <summary>FACILITY | TOURNAMENT</summary>
        [Required, MaxLength(20)]
        public string TargetType { get; set; } = null!;
        public int DurationDays { get; set; }
        [Column(TypeName = "decimal(18,2)")]
        public decimal Price { get; set; }
        public bool IsActive { get; set; } = true;
        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    }

    /// <summary>Lượt đẩy tin chủ sân đã mua cho 1 cơ sở / giải đấu</summary>
    public class Promotion : Entity<Guid>
    {
        public Guid PackageId { get; set; }
        [ForeignKey(nameof(PackageId))]
        public PromotionPackage Package { get; set; } = null!;

        public Guid OwnerId { get; set; }
        [ForeignKey(nameof(OwnerId))]
        public Account Owner { get; set; } = null!;

        /// <summary>FACILITY | TOURNAMENT</summary>
        [Required, MaxLength(20)]
        public string TargetType { get; set; } = null!;
        public Guid TargetId { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal Price { get; set; }
        public DateTimeOffset StartAt { get; set; }
        public DateTimeOffset EndAt { get; set; }
        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    }

    /// <summary>Admin gợi ý chủ sân mua gói đẩy tin cho 1 cơ sở (thông báo trỏ tới bản ghi này để mở đúng màn mua gói)</summary>
    public class PromotionRecommendation : Entity<Guid>
    {
        public Guid FacilityId { get; set; }
        [ForeignKey(nameof(FacilityId))]
        public SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities.Facility Facility { get; set; } = null!;

        public Guid PackageId { get; set; }
        [ForeignKey(nameof(PackageId))]
        public PromotionPackage Package { get; set; } = null!;

        /// <summary>Chủ sân nhận gợi ý</summary>
        public Guid OwnerId { get; set; }
        public Guid AdminId { get; set; }

        [MaxLength(500)]
        public string? Message { get; set; }
        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    }
}
