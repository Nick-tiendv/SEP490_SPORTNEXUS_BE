using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.MasterData;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments
{
    /// <summary>
    /// Khảo sát toàn diện 1 môn (mỗi lần làm 1 dòng): câu trả lời, điểm, Elo tính được và Elo được gán.
    /// Elo khởi đầu bị giới hạn 1400 nếu chưa có bằng chứng thành tích được Admin duyệt
    /// </summary>
    public class SkillAssessment : Entity<Guid>
    {
        public Guid UserId { get; set; }
        [ForeignKey(nameof(UserId))]
        public Account User { get; set; } = null!;

        public Guid SportCategoryId { get; set; }
        [ForeignKey(nameof(SportCategoryId))]
        public SportCategory SportCategory { get; set; } = null!;

        /// <summary>Câu trả lời (JSON)</summary>
        [Required]
        public string AnswersJson { get; set; } = null!;
        /// <summary>Điểm khảo sát 0 - 100 (sau khi trừ điểm mâu thuẫn)</summary>
        public int Score { get; set; }
        /// <summary>Elo tính từ điểm khảo sát (1000 - 1600)</summary>
        public int ComputedRating { get; set; }
        /// <summary>Elo được gán khi nộp (giới hạn 1400 nếu chưa duyệt bằng chứng)</summary>
        public int AssignedRating { get; set; }
        /// <summary>Các mâu thuẫn phát hiện được, cách nhau bằng dấu ;</summary>
        [MaxLength(1000)]
        public string? Flags { get; set; }

        /// <summary>Link ảnh bằng chứng thành tích (JSON)</summary>
        public string? EvidenceUrls { get; set; }
        /// <summary>NONE | PENDING | APPROVED | REJECTED</summary>
        [MaxLength(20)]
        public string EvidenceStatus { get; set; } = "NONE";
        public Guid? ReviewedById { get; set; }
        public DateTimeOffset? ReviewedAt { get; set; }
        [MaxLength(500)]
        public string? ReviewNote { get; set; }

        /// <summary>Phiên bản bộ câu hỏi lúc làm (tăng mỗi lần Admin sửa câu hỏi); điểm / Elo đã tính không bị tính lại</summary>
        public int FormVersion { get; set; } = 1;

        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    }

    /// <summary>Đánh giá trình độ thật so với khai của người cùng chơi (sau kèo LFG / đơn đặt sân / trận giải)</summary>
    public class SkillFeedback : Entity<Guid>
    {
        public Guid ReviewerId { get; set; }
        [ForeignKey(nameof(ReviewerId))]
        public Account Reviewer { get; set; } = null!;

        public Guid RevieweeId { get; set; }
        [ForeignKey(nameof(RevieweeId))]
        public Account Reviewee { get; set; } = null!;

        public Guid SportCategoryId { get; set; }
        /// <summary>Id kèo LFG, đơn đặt sân hoặc trận giải</summary>
        public Guid ContextId { get; set; }

        /// <summary>LOWER | ACCURATE | HIGHER (trình độ thật thấp hơn / đúng / cao hơn mức Elo hiện tại)</summary>
        [Required, MaxLength(10)]
        public string Verdict { get; set; } = null!;

        /// <summary>Đã được tính vào 1 lần điều chỉnh Elo (hoặc đã xét mà không đủ điều kiện)</summary>
        public DateTimeOffset? AppliedAt { get; set; }
        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    }
}
