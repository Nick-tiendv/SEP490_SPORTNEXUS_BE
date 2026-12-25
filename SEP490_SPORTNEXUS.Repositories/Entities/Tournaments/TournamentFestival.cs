using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments
{
    /// <summary>Ngày hội thể thao đa môn: gộp nhiều giải (mỗi giải 1 môn / nội dung) của cùng Ban tổ chức, có bảng tổng sắp huy chương theo đơn vị</summary>
    public class TournamentFestival : Entity<Guid>
    {
        [Required, MaxLength(255)]
        public string Name { get; set; } = null!;
        [MaxLength(4000)]
        public string? Description { get; set; }
        [MaxLength(1000)]
        public string? ImageUrl { get; set; }

        public Guid OrganizerId { get; set; }
        [ForeignKey(nameof(OrganizerId))]
        public Account Organizer { get; set; } = null!;

        public DateTimeOffset? StartDate { get; set; }
        public DateTimeOffset? EndDate { get; set; }
        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

        public ICollection<Tournament> Tournaments { get; set; } = new List<Tournament>();
    }

    /// <summary>Đơn vị (khoa, phòng ban, CLB...) của 1 người trong ngày hội: huy chương của người đó / đội do người đó làm đội trưởng tính cho đơn vị này</summary>
    public class FestivalUnitMember : Entity<Guid>
    {
        public Guid FestivalId { get; set; }
        [ForeignKey(nameof(FestivalId))]
        public TournamentFestival Festival { get; set; } = null!;

        public Guid AccountId { get; set; }
        [ForeignKey(nameof(AccountId))]
        public Account Account { get; set; } = null!;

        [Required, MaxLength(100)]
        public string UnitName { get; set; } = null!;
    }
}
