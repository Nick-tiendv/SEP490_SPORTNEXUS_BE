using System;
using System.Collections.Generic;
using System.Text;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    public class AccountReponse
    {
        public Guid Id { get; set; }
        public string Username { get; set; } = null!;
        public string FullName { get; set; } = null!;
        public string Phone { get; set; } = null!;
        public string Email { get; set; } = null!;
        public string? AvatarUrl { get; set; }
        public decimal FairPlayScore { get; set; }
        public bool IsActive { get; set; }
        public Guid RoleId { get; set; }
        public string RoleName { get; set; } = null!;
        public decimal WalletBalance { get; set; }
        public DateTimeOffset CreateAt { get; set; }
        public DateTimeOffset? ModifiedAt { get; set; }
        /// <summary>Tài khoản đã bị xóa mềm (chỉ gặp khi xem chi tiết / tra SĐT)</summary>
        public bool IsDeleted { get; set; }
        /// <summary>Lý do / thời điểm bị khóa (null khi đang hoạt động)</summary>
        public string? LockReason { get; set; }
        public DateTimeOffset? LockedAt { get; set; }
        /// <summary>Trạng thái eKYC mới nhất: null (chưa gửi) | PENDING | APPROVED | REJECTED | REVOKED</summary>
        public string? VerificationStatus { get; set; }
        /// <summary>Số cơ sở chưa xóa đang sở hữu (chủ sân)</summary>
        public int FacilityCount { get; set; }
    }
}
