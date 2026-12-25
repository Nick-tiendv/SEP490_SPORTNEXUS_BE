using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments
{
    /// <summary>1 lần bấm của người ghi điểm trực tiếp (livescore). Tỉ số đang đấu tính lại từ các dòng này; hoàn tác = IsDeleted</summary>
    public class MatchLiveEvent : Entity<Guid>
    {
        public Guid BracketMatchId { get; set; }
        [ForeignKey(nameof(BracketMatchId))]
        public BracketMatch BracketMatch { get; set; } = null!;

        /// <summary>Thứ tự bấm trong trận, từ 1</summary>
        public int Sequence { get; set; }

        /// <summary>Xem MatchLiveEventTypes</summary>
        [Required, MaxLength(20)]
        public string Type { get; set; } = null!;

        /// <summary>1 | 2 = bên của sự kiện; null với PERIOD_END</summary>
        public int? Side { get; set; }
        /// <summary>Hiệp / ván lúc bấm, từ 1</summary>
        public int Period { get; set; }
        /// <summary>Số điểm cộng (POINT): 1, riêng bóng rổ 1 - 3</summary>
        public int Value { get; set; }
        /// <summary>Phút thi đấu (bóng đá, bóng rổ)</summary>
        public int? Minute { get; set; }

        /// <summary>Tài khoản người ghi bàn / nhận thẻ</summary>
        public Guid? PlayerId { get; set; }

        public Guid CreatedById { get; set; }
        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    }

    public static class MatchLiveEventTypes
    {
        /// <summary>Ghi điểm / bàn thắng</summary>
        public const string Point = "POINT";
        /// <summary>Đổi bên giao cầu</summary>
        public const string Serve = "SERVE";
        /// <summary>Hết hiệp (môn tính tổng điểm: bóng đá, bóng rổ)</summary>
        public const string PeriodEnd = "PERIOD_END";
        public const string YellowCard = "YELLOW_CARD";
        /// <summary>Người nhận thẻ nghỉ trận kế tiếp của đội trong giải</summary>
        public const string RedCard = "RED_CARD";
    }
}
