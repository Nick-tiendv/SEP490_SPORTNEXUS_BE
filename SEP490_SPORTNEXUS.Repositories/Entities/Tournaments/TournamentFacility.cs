using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments
{
    /// <summary>
    /// Cơ sở phụ của giải tổ chức ở nhiều cơ sở (cơ sở chính là Tournament.FacilityId). Ban tổ chức chọn ca, các ca được giữ và
    /// tiền thuê tạm giữ ngay; chủ cơ sở đồng ý thì trận xếp được vào các ca đó, từ chối / quá hạn thì trả ca và hoàn 100%
    /// </summary>
    public class TournamentFacility : Entity<Guid>
    {
        public Guid TournamentId { get; set; }
        [ForeignKey(nameof(TournamentId))]
        public Tournament Tournament { get; set; } = null!;

        public Guid FacilityId { get; set; }
        [ForeignKey(nameof(FacilityId))]
        public Facility Facility { get; set; } = null!;

        /// <summary>Xem TournamentFacilityStatuses</summary>
        [Required, MaxLength(20)]
        public string Status { get; set; } = TournamentFacilityStatuses.Pending;

        /// <summary>Lời nhắn của Ban tổ chức gửi chủ cơ sở</summary>
        [MaxLength(500)]
        public string? RequestNote { get; set; }
        /// <summary>Phản hồi / lý do từ chối của chủ cơ sở</summary>
        [MaxLength(500)]
        public string? OwnerNote { get; set; }

        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
        /// <summary>Hạn chủ cơ sở trả lời</summary>
        public DateTimeOffset RespondBy { get; set; }
        public DateTimeOffset? RespondedAt { get; set; }
    }

    public static class TournamentFacilityStatuses
    {
        public const string Pending = "PENDING";
        public const string Approved = "APPROVED";
        public const string Rejected = "REJECTED";
        /// <summary>Ban tổ chức rút yêu cầu trước khi chủ cơ sở trả lời</summary>
        public const string Withdrawn = "WITHDRAWN";
        /// <summary>Chủ cơ sở không trả lời kịp</summary>
        public const string Expired = "EXPIRED";
    }
}
