using System;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    public class BankAccountResponse
    {
        public string? BankName { get; set; }
        public string? BankAccountNumber { get; set; }
        public string? BankAccountHolder { get; set; }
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
        public string BankAccountNumber { get; set; } = null!;
        public string BankAccountHolder { get; set; } = null!;
        /// <summary>PENDING | COMPLETED | REJECTED | CANCELLED</summary>
        public string Status { get; set; } = null!;
        public string? RejectReason { get; set; }
        public string? BankTransactionRef { get; set; }
        public DateTimeOffset? ProcessedAt { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
    }
}
