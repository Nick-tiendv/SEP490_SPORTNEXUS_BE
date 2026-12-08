using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities
{
    public class Account : Entity<Guid>, IAuditable
    {
        [Required]
        [MaxLength(50)]
        public string Username { get; set; } = null!;

        [Required]
        [MaxLength(20)]
        public string Phone { get; set; } = null!;

        [Required]
        [MaxLength(100)]
        public string Email { get; set; } = null!;

        [Required]
        public string PasswordHash { get; set; } = null!;
        
        [Required]
        [MaxLength(100)]
        public string FullName { get; set; } = null!;

        public string? AvatarUrl { get; set; }

        /// <summary>MALE | FEMALE; null = chưa khai (dùng cho nội dung giải nam / nữ / đôi nam nữ)</summary>
        [MaxLength(10)]
        public string? Gender { get; set; }

        /// <summary>Thời điểm hoàn thành khảo sát người chơi (môn, trình độ, lịch rảnh); null = chưa làm</summary>
        public DateTimeOffset? OnboardingCompletedAt { get; set; }

        [Column(TypeName = "decimal(5,2)")]
        public decimal FairPlayScore { get; set; } = 100.0m;

        public bool IsActive { get; set; } = true;

        /// <summary>Số lần chủ sân chủ động hủy đơn đặt sân của khách (tăng 1 mỗi lần, dùng để theo dõi / xử phạt chủ sân)</summary>
        public int OwnerCancelCount { get; set; } = 0;

        /// <summary>Số lần Ban tổ chức tự hủy giải đã duyệt và đã có người đăng ký (bị trừ điểm Fair Play)</summary>
        public int OrganizerCancelCount { get; set; } = 0;
        /// <summary>Bị cấm tạo giải mới tới thời điểm này do hủy giải liên tục (null hoặc đã qua = không bị cấm)</summary>
        public DateTimeOffset? TournamentBannedUntil { get; set; }

        /// <summary>Admin cấm nhận suất Flash Claim (LFG); hết hạn khi tới ClaimBannedUntil (null = cấm vô thời hạn)</summary>
        public bool IsClaimBanned { get; set; } = false;
        [MaxLength(500)]
        public string? ClaimBanReason { get; set; }
        public DateTimeOffset? ClaimBannedUntil { get; set; }
        /// <summary>Tự động cấm đặt sân do hủy đơn liên tục (null hoặc đã qua = không bị cấm)</summary>
        public DateTimeOffset? BookingBannedUntil { get; set; }
        public bool IsPhoneVerified { get; set; } = false;
        /// <summary>Email đã được xác thực (nhập đúng mã OTP gửi qua email, hoặc email do Google / Facebook xác minh)</summary>
        public bool IsEmailVerified { get; set; } = false;

        /// <summary>Id người dùng Google (sub) / Facebook đã liên kết để đăng nhập mạng xã hội</summary>
        [MaxLength(100)]
        public string? GoogleId { get; set; }
        [MaxLength(100)]
        public string? FacebookId { get; set; }
        /// <summary>false = tài khoản tạo qua Google/Facebook, chưa tự đặt mật khẩu</summary>
        public bool HasPassword { get; set; } = true;
        public DateTimeOffset? TokenRevokedAt { get; set; }

        /// <summary>Lý do / thời điểm Admin khóa tài khoản (null khi đang hoạt động)</summary>
        [MaxLength(500)]
        public string? LockReason { get; set; }
        public DateTimeOffset? LockedAt { get; set; }

        /// <summary>Các nhóm thông báo người dùng đã tắt (xem NotificationTypes, trừ nhóm bắt buộc)</summary>
        [Column(TypeName = "jsonb")]
        public List<string> DisabledNotificationTypes { get; set; } = new List<string>();

        public Guid RoleId { get; set; }
        public Role Role { get; set; } = null!;

        /// <summary>Tài khoản ngân hàng nhận tiền khi rút tiền</summary>
        [MaxLength(100)]
        public string? BankName { get; set; }
        [MaxLength(50)]
        public string? BankAccountNumber { get; set; }
        [MaxLength(100)]
        public string? BankAccountHolder { get; set; }
        /// <summary>Mã BIN ngân hàng (theo danh sách VietQR), cần để chuyển tiền tự động qua PayOS</summary>
        [MaxLength(10)]
        public string? BankBin { get; set; }

        /// <summary>Giới thiệu bản thân (tối đa 500 ký tự)</summary>
        [MaxLength(500)]
        public string? Bio { get; set; }

        public DateTimeOffset CreateAt { get; set; } = DateTimeOffset.UtcNow;
        public DateTimeOffset? ModifiedAt { get; set; }
    }
}
