using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.MasterData;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities
{
    public class Team : Entity<Guid>, IAuditable
    {
        [Required]
        [MaxLength(100)]
        public string Name { get; set; } = null!;

        public string? LogoUrl { get; set; }

        public string? Description { get; set; }

        /// <summary>Môn của đội (khai khi tạo đội): đội chỉ đăng ký giải đúng môn này. null = đội cũ chưa khai</summary>
        public Guid? SportCategoryId { get; set; }
        [ForeignKey(nameof(SportCategoryId))]
        public SportCategory? SportCategory { get; set; }

        /// <summary>Trình độ đội tự khai khi tạo đội (BEGINNER | INTERMEDIATE | ADVANCED | PROFESSIONAL), dùng làm Elo khởi đầu của đội</summary>
        [MaxLength(20)]
        public string? SkillLevel { get; set; }

        [Required]
        public Guid CreatedById { get; set; }

        [ForeignKey(nameof(CreatedById))]
        public Account CreatedBy { get; set; } = null!;

        // Navigation property for Team Members
        public ICollection<TeamMember> Members { get; set; } = new List<TeamMember>();

        /// <summary>Admin khóa đội vi phạm: không đăng ký giải, không mời/nhận thành viên, không sửa thông tin</summary>
        public bool IsLocked { get; set; } = false;
        [MaxLength(500)]
        public string? LockedReason { get; set; }
        public DateTimeOffset? LockedAt { get; set; }
        public Guid? LockedById { get; set; }

        public DateTimeOffset CreateAt { get; set; } = DateTimeOffset.UtcNow;
        public DateTimeOffset? ModifiedAt { get; set; }
    }
}

