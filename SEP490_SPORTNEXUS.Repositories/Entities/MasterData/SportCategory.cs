using System;
using System.ComponentModel.DataAnnotations;
using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.MasterData
{
    public class SportCategory : Entity<Guid>
    {
        [Required]
        [MaxLength(100)]
        public string Name { get; set; } = null!;

        public string? RulesDescription { get; set; }

        /// <summary>
        /// Luật tính điểm trận đấu: BADMINTON | PICKLEBALL | TABLE_TENNIS | TENNIS | VOLLEYBALL | FOOTBALL | BASKETBALL
        /// | GENERIC_SETS (thắng theo số hiệp) | GENERIC_TOTAL (thắng theo tổng điểm). null = tự nhận theo tên môn
        /// </summary>
        [MaxLength(30)]
        public string? ScoringRule { get; set; }

        /// <summary>
        /// Loại môn: TEAM (đồng đội, giải chỉ thi đấu theo đội) | RACKET (đơn / đôi) | INDIVIDUAL (cá nhân hoặc đội tùy giải).
        /// null = tự suy theo luật tính điểm
        /// </summary>
        [MaxLength(20)]
        public string? SportType { get; set; }

        /// <summary>Thời lượng một ca mặc định khi chủ sân sinh ca (phút), mặc định 120 (1 ca = 2 tiếng)</summary>
        public int DefaultSlotMinutes { get; set; } = 120;

        /// <summary>
        /// Số người tối thiểu / tối đa của một đội (null = theo mặc định của loại môn). MaxTeamSize cũng là số thành viên tối đa của Team
        /// và số người đăng ký giải (tính cả dự bị). Môn vợt không dùng: đội luôn 2 người
        /// </summary>
        public int? MinTeamSize { get; set; }
        public int? MaxTeamSize { get; set; }
    }
}
