using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Socials
{
    /// <summary>
    /// Chủ kèo xin hủy kèo đã chốt (trong vòng 48 giờ trước giờ chơi): mọi người đã vào kèo bỏ phiếu.
    /// Tất cả đồng ý thì kèo bị hủy; có người không đồng ý hoặc hết hạn bỏ phiếu thì kèo vẫn diễn ra
    /// </summary>
    public class LfgCancelRequest : Entity<Guid>
    {
        public Guid LfgCardId { get; set; }
        [ForeignKey(nameof(LfgCardId))]
        public LfgCard LfgCard { get; set; } = null!;

        public Guid RequestedById { get; set; }
        [ForeignKey(nameof(RequestedById))]
        public Account RequestedBy { get; set; } = null!;

        [MaxLength(500)]
        public string Reason { get; set; } = null!;

        /// <summary>PENDING | APPROVED | REJECTED | EXPIRED</summary>
        [MaxLength(20)]
        public string Status { get; set; } = "PENDING";

        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
        /// <summary>Hết hạn bỏ phiếu: chưa đủ người đồng ý thì coi như không hủy</summary>
        public DateTimeOffset ExpiresAt { get; set; }
        public DateTimeOffset? ResolvedAt { get; set; }

        public ICollection<LfgCancelVote> Votes { get; set; } = new List<LfgCancelVote>();
    }

    public class LfgCancelVote : Entity<Guid>
    {
        public Guid RequestId { get; set; }
        [ForeignKey(nameof(RequestId))]
        public LfgCancelRequest Request { get; set; } = null!;

        public Guid UserId { get; set; }
        [ForeignKey(nameof(UserId))]
        public Account User { get; set; } = null!;

        public bool Approve { get; set; }

        [MaxLength(500)]
        public string? Note { get; set; }

        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    }
}
