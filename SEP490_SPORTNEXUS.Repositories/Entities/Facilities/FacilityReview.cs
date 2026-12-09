using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities
{
    public class FacilityReview : Entity<Guid>
    {
        [Required]
        public Guid FacilityId { get; set; }

        [ForeignKey(nameof(FacilityId))]
        public Facility Facility { get; set; } = null!;

        [Required]
        public Guid UserId { get; set; }

        [ForeignKey(nameof(UserId))]
        public Account User { get; set; } = null!;

        // Lượt chơi được đánh giá (đúng 1 trong 3): đơn đặt sân (chủ đơn / người góp tiền), kèo LFG (người nhận suất), giải đấu (người thi đấu).
        // Mỗi lượt chơi chỉ được đánh giá 1 lần; null ở cả 3 = đánh giá cũ không tìm được lượt chơi
        public Guid? BookingId { get; set; }
        [ForeignKey(nameof(BookingId))]
        public Bookings.Booking? Booking { get; set; }

        public Guid? LfgCardId { get; set; }
        [ForeignKey(nameof(LfgCardId))]
        public Socials.LfgCard? LfgCard { get; set; }

        public Guid? TournamentId { get; set; }
        [ForeignKey(nameof(TournamentId))]
        public Tournaments.Tournament? Tournament { get; set; }

        /// <summary>Sân con đã chơi (hiển thị kèm đánh giá); null với giải đấu</summary>
        public Guid? CourtId { get; set; }
        [ForeignKey(nameof(CourtId))]
        public Court? Court { get; set; }

        /// <summary>Lần sửa duy nhất (chỉ được sửa 1 lần, trong 48 giờ từ lúc đánh giá); null = chưa sửa</summary>
        public DateTimeOffset? EditedAt { get; set; }

        [Range(1, 5)]
        public int Rating { get; set; }

        public string? Comment { get; set; }

        /// <summary>Phản hồi của chủ sân cho đánh giá này</summary>
        [MaxLength(1000)]
        public string? OwnerReply { get; set; }
        public DateTimeOffset? RepliedAt { get; set; }

        /// <summary>Admin ẩn đánh giá vi phạm: không hiển thị công khai và không tính vào điểm trung bình</summary>
        public bool IsHidden { get; set; } = false;
        [MaxLength(500)]
        public string? HiddenReason { get; set; }
        public DateTimeOffset? HiddenAt { get; set; }
        public Guid? HiddenById { get; set; }

        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    }
}
