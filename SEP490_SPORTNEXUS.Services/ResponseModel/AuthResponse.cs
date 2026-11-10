using System;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    public class VerifyOtpResponse
    {
        public bool Verified { get; set; }
        public string Phone { get; set; } = null!;
        public string? VerificationToken { get; set; }
        public string Message { get; set; } = null!;
    }

    public class UserProfileResponse
    {
        public bool HasPassword { get; set; } = true;
        public bool HasGoogle { get; set; }
        public bool HasFacebook { get; set; }
        public Guid Id { get; set; }
        public string Username { get; set; } = null!;
        public string FullName { get; set; } = null!;
        public string? Bio { get; set; }
        /// <summary>Tổng số trận đã chơi = số lần đã check-in (đặt sân, kèo LFG, giải đấu); chỉ có ở GET /api/auth/me</summary>
        public int MatchesPlayed { get; set; }
        public string Phone { get; set; } = null!;
        public string Email { get; set; } = null!;
        public string? AvatarUrl { get; set; }
        public decimal FairPlayScore { get; set; }
        public decimal WalletBalance { get; set; }
        public Guid RoleId { get; set; }
        public string RoleName { get; set; } = null!;
        public bool IsActive { get; set; }
        public bool IsPhoneVerified { get; set; }
        public bool IsEmailVerified { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset? ModifiedAt { get; set; }
        /// <summary>Môn yêu thích + trình độ tự đánh giá</summary>
        public System.Collections.Generic.List<UserSportResponse> Sports { get; set; } = new();
        /// <summary>Chỉ với chủ sân: NOT_SUBMITTED | PENDING | APPROVED | REJECTED (phải APPROVED mới tạo được cơ sở)</summary>
        public string? OwnerVerificationStatus { get; set; }
    }
}

