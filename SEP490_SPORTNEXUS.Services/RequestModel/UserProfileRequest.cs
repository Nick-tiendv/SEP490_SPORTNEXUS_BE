using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.RequestModel
{
    public class SportProfileItem
    {
        public Guid SportCategoryId { get; set; }
        /// <summary>BEGINNER | INTERMEDIATE | ADVANCED | PROFESSIONAL</summary>
        public string SkillLevel { get; set; } = null!;
    }

    public class UpdateUserSportsRequest
    {
        /// <summary>Danh sách môn yêu thích (thay thế toàn bộ, tối đa 10); mảng rỗng = bỏ hết</summary>
        public List<SportProfileItem> Sports { get; set; } = new();
    }

    public class SubmitOwnerVerificationRequest
    {
        /// <summary>Họ tên đúng như trên CCCD</summary>
        public string FullName { get; set; } = null!;
        /// <summary>Số CCCD 12 chữ số</summary>
        public string IdNumber { get; set; } = null!;
        public DateTime DateOfBirth { get; set; }
        public string? Address { get; set; }
        /// <summary>Link ảnh lấy từ POST /api/v1/owner/verification/images</summary>
        public string IdFrontImageUrl { get; set; } = null!;
        public string IdBackImageUrl { get; set; } = null!;
        /// <summary>Ảnh chân dung cầm CCCD</summary>
        public string SelfieImageUrl { get; set; } = null!;
        public string? BusinessLicenseUrl { get; set; }
    }

    public class RejectOwnerVerificationRequest
    {
        public string Reason { get; set; } = null!;
    }
}
