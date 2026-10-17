using System;

namespace SEP490_SPORTNEXUS_BE.Services.RequestModel
{
    public class BankAccountRequest
    {
        public string BankName { get; set; } = null!;
        public string BankAccountNumber { get; set; } = null!;
        public string BankAccountHolder { get; set; } = null!;
    }

    public class CreateWithdrawalRequest
    {
        /// <summary>Số tiền rút (tối thiểu Wallet:MinWithdrawal, mặc định 50.000đ)</summary>
        public decimal Amount { get; set; }
    }

    public class AdminWithdrawalFilterRequest
    {
        /// <summary>PENDING | COMPLETED | REJECTED | CANCELLED</summary>
        public string? Status { get; set; }
        /// <summary>Tên / email người rút, số tài khoản</summary>
        public string? Keyword { get; set; }
        public Guid? UserId { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 20;
    }

    public class CompleteWithdrawalRequest
    {
        /// <summary>Mã giao dịch ngân hàng khi Admin đã chuyển khoản</summary>
        public string BankTransactionRef { get; set; } = null!;
    }

    public class RejectWithdrawalRequest
    {
        public string Reason { get; set; } = null!;
    }
}
