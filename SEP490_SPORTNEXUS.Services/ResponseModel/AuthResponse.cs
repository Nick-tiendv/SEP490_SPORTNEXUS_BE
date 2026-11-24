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
        /// <summary>Số trận giải đã có kết quả của tôi (cá nhân hoặc đội tôi đang là thành viên); chỉ có ở GET /api/auth/me</summary>
        public int TournamentMatches { get; set; }
        public int TournamentWins { get; set; }
        /// <summary>% thắng trận giải (0 - 100, 1 chữ số thập phân); null = chưa có trận giải nào</summary>
        public double? WinRate { get; set; }
        /// <summary>Số lần check-in muộn / vắng mặt (theo lịch sử điểm Fair Play)</summary>
        public int LateCount { get; set; }
        public int NoShowCount { get; set; }
        /// <summary>% đúng giờ = (số lần check-in − số lần muộn) / (số lần check-in + số lần vắng) × 100; null = chưa có trận nào</summary>
        public double? OnTimeRate { get; set; }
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

