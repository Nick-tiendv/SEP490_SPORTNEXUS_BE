using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Bookings;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Socials;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using System;
using System.ComponentModel.DataAnnotations.Schema;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities
{
    public class CheckInLog : Entity<Guid>
    {
        public Guid FacilityId { get; set; }
        [ForeignKey(nameof(FacilityId))]
        public Facility Facility { get; set; } = null!;

        public Guid? BookingParticipantId { get; set; }
        [ForeignKey(nameof(BookingParticipantId))]
        public BookingParticipant? BookingParticipant { get; set; }

        public Guid? LfgParticipantId { get; set; }
        [ForeignKey(nameof(LfgParticipantId))]
        public LfgParticipant? LfgParticipant { get; set; }

        public Guid? TournamentParticipantId { get; set; }
        [ForeignKey(nameof(TournamentParticipantId))]
        public TournamentParticipant? TournamentParticipant { get; set; }

        /// <summary>Trận được điểm danh (vé giải điểm danh theo từng trận); null với vé đặt sân / kèo và lượt điểm danh giải cũ</summary>
        public Guid? BracketMatchId { get; set; }
        [ForeignKey(nameof(BracketMatchId))]
        public BracketMatch? BracketMatch { get; set; }

        public DateTimeOffset CheckedInAt { get; set; } = DateTimeOffset.UtcNow;

        /// <summary>Người quét vé (chủ sân / trọng tài), null với điểm danh thủ công cũ</summary>
        public Guid? ScannedById { get; set; }

        /// <summary>Thời điểm kết thúc lượt chơi; null = vẫn đang trên sân</summary>
        public DateTimeOffset? CheckedOutAt { get; set; }
        public CheckOutType? CheckOutType { get; set; }
    }
}