using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Bookings;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Socials
{
    public class LfgCard : Entity<Guid>
    {
        /// <summary>Chủ kèo (người đặt sân)</summary>
        [Required]
        public Guid HostId { get; set; }
        [ForeignKey(nameof(HostId))]
        public Account Host { get; set; } = null!;

        [Required]
        public Guid BookingId { get; set; }
        [ForeignKey(nameof(BookingId))]
        public Booking Booking { get; set; } = null!;

        /// <summary>Kèo đội (Team vs Team): đội của chủ kèo. null = kèo thường (ghép lẻ / đối kháng lẻ)</summary>
        public Guid? HostTeamId { get; set; }
        [ForeignKey(nameof(HostTeamId))]
        public Team? HostTeam { get; set; }

        /// <summary>Kèo đội: đội thách đấu đã nhận kèo (null = chưa có đội nhận)</summary>
        public Guid? ChallengerTeamId { get; set; }
        [ForeignKey(nameof(ChallengerTeamId))]
        public Team? ChallengerTeam { get; set; }

        [MaxLength(100)]
        public string? SkillLevelTag { get; set; }

        [MaxLength(1000)]
        public string? Description { get; set; }

        /// <summary>Tổng số người chơi cần tìm (không tính chủ kèo)</summary>
        public int TotalSlots { get; set; }

        /// <summary>Số suất còn trống</summary>
        [Required]
        public int SlotsNeeded { get; set; }

        /// <summary>Kèo đối kháng: số người mỗi bên (vd 5 = 5v5). null = ghép lẻ không chia phe</summary>
        public int? SideSize { get; set; }

        /// <summary>Số tiền mỗi người tham gia trả cho chủ kèo</summary>
        [Column(TypeName = "decimal(18,2)")]
        public decimal PricePerPerson { get; set; }

        /// <summary>true = người tham gia phải chờ chủ kèo duyệt; false = vào thẳng</summary>
        public bool RequireApproval { get; set; } = false;

        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
        public DateTimeOffset? CancelledAt { get; set; }

        /// <summary>Chủ kèo chốt sớm và tự gánh các suất còn trống (kèo chuyển FILLED, không nhận thêm người, không bị hủy ở mốc chốt)</summary>
        public DateTimeOffset? HostAbsorbedAt { get; set; }

        /// <summary>Đã nhắc chủ kèo (trước mốc chốt 6 giờ) rằng kèo còn thiếu người</summary>
        public DateTimeOffset? AbsorbReminderSentAt { get; set; }
        [MaxLength(500)]
        public string? CancelReason { get; set; }

        [Required]
        [MaxLength(20)]
        public LfgCardStatus Status { get; set; } = LfgCardStatus.PENDING;

        public ICollection<LfgParticipant> Participants { get; set; } = new List<LfgParticipant>();
    }
}