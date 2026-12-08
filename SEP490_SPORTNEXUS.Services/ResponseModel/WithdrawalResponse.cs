using System;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    public class BankAccountResponse
    {
        public string? BankName { get; set; }
        /// <summary>Mã BIN ngân hàng (null = chưa lưu, không chuyển tự động qua PayOS được)</summary>
        public string? BankBin { get; set; }
        public string? BankAccountNumber { get; set; }
        public string? BankAccountHolder { get; set; }
        /// <summary>Tên chủ tài khoản có khớp tên eKYC đã duyệt (bỏ dấu); null = chưa có eKYC</summary>
        public bool? HolderMatchesKyc { get; set; }
    }

    public class WithdrawalConfigResponse
    {
        public decimal MinAmount { get; set; }
        public decimal Fee { get; set; }
        public decimal Balance { get; set; }
        public bool CanWithdraw { get; set; }
        /// <summary>KYC_REQUIRED | NO_BANK_ACCOUNT | FACILITY_SUSPENDED | PENDING_REQUEST | NEGATIVE_BALANCE | INSUFFICIENT_BALANCE</summary>
        public string? BlockedCode { get; set; }
        public string? BlockedReason { get; set; }
    }

    public class WithdrawalResponse
    {
        public Guid Id { get; set; }
        public Guid UserId { get; set; }
        public string? FullName { get; set; }
        public string? Email { get; set; }
        public string? Phone { get; set; }
        /// <summary>Số tiền trừ khỏi ví (đã gồm phí)</summary>
        public decimal Amount { get; set; }
        /// <summary>Phí rút tiền (người chơi 5.000 Điểm / giao dịch, chủ sân 0)</summary>
        public decimal Fee { get; set; }
        /// <summary>Số tiền thực nhận về ngân hàng = Amount - Fee</summary>
        public decimal NetAmount { get; set; }
        public string BankName { get; set; } = null!;
        public string? BankBin { get; set; }
        public string BankAccountNumber { get; set; } = null!;
        public string BankAccountHolder { get; set; } = null!;
        /// <summary>PENDING | PROCESSING (đang chuyển qua PayOS) | COMPLETED | REJECTED | CANCELLED</summary>
        public string Status { get; set; } = null!;
        public string? RejectReason { get; set; }
        public string? BankTransactionRef { get; set; }
        /// <summary>Id lệnh chi PayOS (chỉ có khi chuyển tự động)</summary>
        public string? PayoutId { get; set; }
        public DateTimeOffset? ProcessedAt { get; set; }
        public DateTimeOffset CreatedAt { get; set; }

        // Chỉ có ở danh sách của Admin: cảnh báo trước khi chuyển khoản
        /// <summary>Player | Owner</summary>
        public string? RoleName { get; set; }
        /// <summary>false = tài khoản đang bị khóa (không xác nhận chuyển tiền được)</summary>
        public bool? UserIsActive { get; set; }
        /// <summary>true = người rút có cơ sở đang tạm ngưng do khiếu nại (không xác nhận chuyển tiền được)</summary>
        public bool? FacilitySuspended { get; set; }
        /// <summary>Tên chủ tài khoản ngân hàng khớp tên eKYC đã duyệt (null = chưa có eKYC)</summary>
        public bool? HolderMatchesKyc { get; set; }
        /// <summary>Tên Admin đã xử lý</summary>
        public string? ProcessedByName { get; set; }
    }
}
