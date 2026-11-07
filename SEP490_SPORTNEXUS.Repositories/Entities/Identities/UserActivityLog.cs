using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using System;
using System.ComponentModel.DataAnnotations;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities
{
    /// <summary>
    /// Hành vi của người dùng (đặt sân, tạo / nhận kèo, đăng ký giải) dùng để gợi ý kèo / sân / giải phù hợp:
    /// môn hay chơi, cơ sở hay tới, khung giờ hay chơi
    /// </summary>
    public class UserActivityLog : Entity<Guid>
    {
        public Guid UserId { get; set; }
        /// <summary>BOOK_COURT | CREATE_LFG | CLAIM_LFG | REGISTER_TOURNAMENT</summary>
        [Required, MaxLength(30)]
        public string Action { get; set; } = null!;
        public Guid? SportCategoryId { get; set; }
        public Guid? FacilityId { get; set; }
        /// <summary>Đơn / kèo / giải liên quan</summary>
        public Guid? ReferenceId { get; set; }
        /// <summary>Giờ chơi (giờ bắt đầu ca / trận) nếu có</summary>
        public DateTimeOffset? PlayTime { get; set; }
        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    }
}
