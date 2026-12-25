using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments
{
    /// <summary>Tỉ số do 1 bên thi đấu tự báo (trận không có trọng tài), chờ đối thủ xác nhận. Giữ lại các lần gửi cũ làm lịch sử</summary>
    public class MatchScoreSubmission : Entity<Guid>
    {
        public Guid BracketMatchId { get; set; }
        [ForeignKey(nameof(BracketMatchId))]
        public BracketMatch BracketMatch { get; set; } = null!;

        /// <summary>Bên gửi tỉ số</summary>
        public Guid ParticipantId { get; set; }
        [ForeignKey(nameof(ParticipantId))]
        public TournamentParticipant Participant { get; set; } = null!;

        /// <summary>Tài khoản bấm gửi (đấu thủ hoặc đội trưởng)</summary>
        public Guid SubmittedById { get; set; }

        /// <summary>Tỉ số các hiệp và luân lưu đã chuẩn hóa (JSON); 2 bên gửi trùng nhau thì chuỗi này bằng nhau</summary>
        [Required]
        public string ScoreJson { get; set; } = null!;

        [Required, MaxLength(20)]
        public string Status { get; set; } = ScoreSubmissionStatuses.Pending;

        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

        /// <summary>Người xác nhận / phản đối; null khi hệ thống tự chốt</summary>
        public Guid? RespondedById { get; set; }
        public DateTimeOffset? RespondedAt { get; set; }
        [MaxLength(500)]
        public string? DisputeReason { get; set; }
    }

    public static class ScoreSubmissionStatuses
    {
        /// <summary>Chờ đối thủ xác nhận</summary>
        public const string Pending = "PENDING";
        /// <summary>Đối thủ không trả lời ở trận chốt xong là không sửa được (chung kết, trận cuối vòng bảng): chờ Ban tổ chức, đối thủ vẫn xác nhận được</summary>
        public const string Expired = "EXPIRED";
        /// <summary>2 bên không khớp: chờ Ban tổ chức nhập tỉ số</summary>
        public const string Disputed = "DISPUTED";
        /// <summary>Đối thủ đã xác nhận, thành kết quả trận</summary>
        public const string Confirmed = "CONFIRMED";
        /// <summary>Quá hạn, hệ thống tự chốt thành kết quả trận</summary>
        public const string AutoConfirmed = "AUTO_CONFIRMED";
        /// <summary>Không dùng nữa: bên gửi đã gửi lại, hoặc Ban tổ chức nhập tỉ số</summary>
        public const string Closed = "CLOSED";
    }

    public static class MatchStatuses
    {
        public const string PendingConfirm = "PENDING_CONFIRM";
    }
}
