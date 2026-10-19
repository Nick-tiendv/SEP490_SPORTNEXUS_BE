using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments
{
    public class Tournament : Entity<Guid>
    {
        public Guid FacilityId { get; set; }
        [ForeignKey(nameof(FacilityId))]
        public Facility Facility { get; set; } = null!;

        public Guid CategoryId { get; set; }

        public Guid? ParentTournamentId { get; set; }
        [ForeignKey(nameof(ParentTournamentId))]
        public Tournament? ParentTournament { get; set; }

        [Required]
        [MaxLength(20)]
        public TournamentCategoryType CategoryType { get; set; }

        [Required]
        [MaxLength(255)]
        public string Name { get; set; } = null!;

        [MaxLength(50)]
        public string Format { get; set; } = "Knockout";

        public int MaxParticipants { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal EntryFee { get; set; }

        [Required]
        [MaxLength(20)]
        public TournamentStatus Status { get; set; } = TournamentStatus.OPEN;

        /// <summary>Quỹ giải thưởng chủ sân đặt trước (bị giữ tạm trong ví chủ sân khi tạo giải)</summary>
        [Column(TypeName = "decimal(18,2)")]
        public decimal PrizeFundAmount { get; set; }

        /// <summary>Số tiền thưởng đã trả cho người thắng từ quỹ</summary>
        [Column(TypeName = "decimal(18,2)")]
        public decimal PrizePaidAmount { get; set; }

        /// <summary>Thời điểm đã chuyển phí tham gia cho chủ sân và trả lại phần quỹ thưởng chưa dùng</summary>
        public DateTimeOffset? SettledAt { get; set; }

        /// <summary>Bảng đấu đội: số thành viên tối thiểu / tối đa của mỗi đội (null = theo cấu hình môn)</summary>
        public int? MinTeamSize { get; set; }
        public int? MaxTeamSize { get; set; }

        /// <summary>Admin khóa giải vi phạm: ẩn khỏi danh sách công khai, không nhận đăng ký</summary>
        public bool IsLocked { get; set; } = false;
        [MaxLength(500)]
        public string? LockReason { get; set; }

        public DateTimeOffset? CancelledAt { get; set; }
        [MaxLength(500)]
        public string? CancelReason { get; set; }

        public ICollection<TournamentPrize> Prizes { get; set; } = new List<TournamentPrize>();
        public ICollection<TournamentParticipant> Participants { get; set; } = new List<TournamentParticipant>();
    }
}