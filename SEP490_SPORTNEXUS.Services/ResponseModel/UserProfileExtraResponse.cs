using System;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    public class UserSportResponse
    {
        public Guid SportCategoryId { get; set; }
        public string SportName { get; set; } = null!;
        /// <summary>BEGINNER | INTERMEDIATE | ADVANCED | PROFESSIONAL</summary>
        public string SkillLevel { get; set; } = null!;
    }

    public class OwnerVerificationResponse
    {
        public Guid Id { get; set; }
        public Guid UserId { get; set; }
        /// <summary>Tên tài khoản (tên hiển thị trên app)</summary>
        public string? AccountName { get; set; }
        public string? AccountEmail { get; set; }
        public string? AccountPhone { get; set; }
        /// <summary>Tài khoản đang hoạt động (false = đang bị Admin khóa)</summary>
        public bool? AccountIsActive { get; set; }
        /// <summary>Họ tên trên CCCD</summary>
        public string FullName { get; set; } = null!;
        /// <summary>Danh sách chỉ hiện 4 số cuối; xem chi tiết mới hiện đủ</summary>
        public string IdNumber { get; set; } = null!;
        public DateTime DateOfBirth { get; set; }
        public string? Address { get; set; }
        public string? IdFrontImageUrl { get; set; }
        public string? IdBackImageUrl { get; set; }
        public string? SelfieImageUrl { get; set; }
        public string? BusinessLicenseUrl { get; set; }
        /// <summary>PENDING | APPROVED | REJECTED | REVOKED (Admin thu hồi xác minh đã duyệt)</summary>
        public string Status { get; set; } = null!;
        /// <summary>Lý do từ chối (REJECTED) hoặc lý do thu hồi (REVOKED)</summary>
        public string? RejectReason { get; set; }
        public DateTimeOffset? ReviewedAt { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
    }
}
