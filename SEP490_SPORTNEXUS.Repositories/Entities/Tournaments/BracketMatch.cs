using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments
{
    public class BracketMatch : Entity<Guid>
    {
        public Guid TournamentId { get; set; }
        [ForeignKey(nameof(TournamentId))]
        public Tournament Tournament { get; set; } = null!;

        public Guid? CourtSlotId { get; set; }
        [ForeignKey(nameof(CourtSlotId))]
        public CourtSlot? CourtSlot { get; set; }

        /// <summary>
        /// Giờ trận do Ban tổ chức tự đặt trong phần sân đã giữ (có thể lệch giờ ca, trải qua nhiều ca liền nhau của cùng sân);
        /// CourtSlotId là ca chứa giờ bắt đầu. null = trận chiếm trọn ca CourtSlot (giờ trận = giờ ca)
        /// </summary>
        public DateTimeOffset? StartTime { get; set; }
        public DateTimeOffset? EndTime { get; set; }

        /// <summary>Giờ bắt đầu / kết thúc thực tế của trận (giờ tự đặt, không có thì theo ca); cần nạp CourtSlot. Chỉ dùng ngoài truy vấn DB</summary>
        [NotMapped] public DateTimeOffset? EffectiveStart => StartTime ?? CourtSlot?.StartTime;
        [NotMapped] public DateTimeOffset? EffectiveEnd => EndTime ?? CourtSlot?.EndTime;

        [MaxLength(50)]
        public string RoundName { get; set; } = null!;

        public int MatchIndex { get; set; } // The Binary Tree Index (1 = Final, 2 = Semifinal 1, 3 = Semifinal 2...); trận vòng bảng từ 1000

        /// <summary>KNOCKOUT (loại trực tiếp, cây nhị phân theo MatchIndex) | GROUP (vòng bảng / vòng tròn)</summary>
        [MaxLength(10)]
        public string Stage { get; set; } = BracketStages.Knockout;
        /// <summary>Tên bảng (A, B, ...) với trận vòng bảng</summary>
        [MaxLength(5)]
        public string? GroupName { get; set; }

        /// <summary>NORMAL | WALKOVER (một bên không ra sân / thiếu người) | RETIRED (bỏ cuộc giữa trận, tỉ số dở dang) | DRAW (hòa, chỉ vòng bảng bóng đá; WinnerId = null)</summary>
        [MaxLength(10)]
        public string ResultType { get; set; } = MatchResultTypes.Normal;

        /// <summary>Tỉ số do trọng tài được phân công nhập: không ai sửa được nữa, trừ Admin hoặc khi xử lý khiếu nại kết quả</summary>
        public bool ScoredByReferee { get; set; }

        /// <summary>Thời điểm nhập kết quả gần nhất (mốc tính hạn khiếu nại kết quả trận)</summary>
        public DateTimeOffset? FinishedAt { get; set; }

        /// <summary>Đã cộng / trừ Elo cho kết quả hiện tại (null = chưa, chờ hết hạn khiếu nại và không còn khiếu nại đang mở)</summary>
        public DateTimeOffset? RatingAppliedAt { get; set; }

        /// <summary>Đã nhắc người thi đấu mở mã QR của trận để điểm danh (job nhắc trước giờ trận); null = chưa nhắc</summary>
        public DateTimeOffset? CheckInRemindedAt { get; set; }

        /// <summary>Giờ dự kiến ban đầu, giữ lại khi trận bị gọi sớm / dời vì trận trước trễ (để tính độ trễ); null = giờ hiện tại chính là giờ dự kiến</summary>
        public DateTimeOffset? PlannedStartTime { get; set; }
        /// <summary>Đã gọi trận ra sân (Auto-Run hoặc Ban tổ chức bấm gọi); null = còn trong hàng chờ, giờ trận chỉ là dự kiến</summary>
        public DateTimeOffset? CalledAt { get; set; }
        /// <summary>Trận bắt đầu đá thực tế (người ghi điểm bấm bắt đầu / ghi điểm đầu tiên)</summary>
        public DateTimeOffset? StartedAt { get; set; }
        /// <summary>Auto-Run chế độ gợi ý: sân đang đề xuất cho trận, chờ Ban tổ chức duyệt</summary>
        public Guid? SuggestedCourtId { get; set; }
        /// <summary>Ban tổ chức vừa thu hồi lượt gọi: Auto-Run không gọi lại trận này trước giờ này</summary>
        public DateTimeOffset? AutoRunHoldUntil { get; set; }

        public Guid? Participant1Id { get; set; }
        [ForeignKey(nameof(Participant1Id))]
        public TournamentParticipant? Participant1 { get; set; }

        public Guid? Participant2Id { get; set; }
        [ForeignKey(nameof(Participant2Id))]
        public TournamentParticipant? Participant2 { get; set; }

        public Guid? WinnerId { get; set; }
        [ForeignKey(nameof(WinnerId))]
        public TournamentParticipant? Winner { get; set; }

        /// <summary>PENDING (chờ đấu thủ từ vòng trước) | SCHEDULED | PENDING_CONFIRM (2 bên tự báo tỉ số, chưa chốt) | FINISHED</summary>
        [MaxLength(50)]
        public string Status { get; set; } = "SCHEDULED";

        public ICollection<MatchScoreDetail> Scores { get; set; } = new List<MatchScoreDetail>();
    }

    public static class MatchResultTypes
    {
        public const string Normal = "NORMAL";
        public const string Walkover = "WALKOVER";
        public const string Retired = "RETIRED";
        public const string Draw = "DRAW";
    }

    public static class BracketStages
    {
        public const string Knockout = "KNOCKOUT";
        public const string Group = "GROUP";
    }
}