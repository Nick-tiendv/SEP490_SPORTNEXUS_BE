using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.MasterData;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Socials
{
    public class CommunityPost : Entity<Guid>
    {
        [Required]
        public Guid AuthorId { get; set; }
        [ForeignKey(nameof(AuthorId))]
        public Account Author { get; set; } = null!;

        [Required]
        public string Content { get; set; } = null!;

        [Column(TypeName = "jsonb")]
        public List<string> MediaUrls { get; set; } = new List<string>();

        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
        public DateTimeOffset? UpdatedAt { get; set; }

        /// <summary>Môn thể thao của bài (lọc feed theo môn)</summary>
        public Guid? SportCategoryId { get; set; }
        [ForeignKey(nameof(SportCategoryId))]
        public SportCategory? SportCategory { get; set; }

        /// <summary>Kèo LFG được chia sẻ trong bài (rủ người vào kèo)</summary>
        public Guid? LfgCardId { get; set; }
        [ForeignKey(nameof(LfgCardId))]
        public LfgCard? LfgCard { get; set; }

        /// <summary>Giải đấu được chia sẻ trong bài</summary>
        public Guid? TournamentId { get; set; }
        [ForeignKey(nameof(TournamentId))]
        public Tournament? Tournament { get; set; }

        /// <summary>Bài đăng nhân danh cơ sở (chỉ chủ cơ sở gắn được) - hiện nhãn "Bài viết của sân X"</summary>
        public Guid? FacilityId { get; set; }
        [ForeignKey(nameof(FacilityId))]
        public Facility? Facility { get; set; }

        /// <summary>Admin ẩn bài vi phạm</summary>
        public bool IsHidden { get; set; } = false;
        [MaxLength(500)]
        public string? HiddenReason { get; set; }
        public DateTimeOffset? HiddenAt { get; set; }
        public Guid? HiddenById { get; set; }

        public ICollection<PostComment> Comments { get; set; } = new List<PostComment>();
        public ICollection<PostReaction> Reactions { get; set; } = new List<PostReaction>();
    }
}