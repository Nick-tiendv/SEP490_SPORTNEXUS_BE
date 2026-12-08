using System;

namespace SEP490_SPORTNEXUS_BE.Services.RequestModel
{
    public class BankAccountRequest
    {
        public string BankName { get; set; } = null!;
        /// <summary>Mã BIN 6 chữ số (danh sách ngân hàng VietQR); không gửi thì Admin chỉ chuyển khoản thủ công được</summary>
        public string? BankBin { get; set; }
        public string BankAccountNumber { get; set; } = null!;
        public string BankAccountHolder { get; set; } = null!;
    }

    public class CreateWithdrawalRequest
    {
        /// <summary>Số tiền trừ khỏi ví, đã gồm phí (chủ sân tối thiểu Wallet:MinWithdrawal, mặc định 50.000 Điểm; người chơi tối thiểu 200.000 Điểm, phí 5.000 Điểm)</summary>
        public decimal Amount { get; set; }
    }

    public class AdminWithdrawalFilterRequest
    {
        /// <summary>PENDING | PROCESSING | COMPLETED | REJECTED | CANCELLED</summary>
        public string? Status { get; set; }
        /// <summary>Tên / email người rút, số tài khoản</summary>
        public string? Keyword { get; set; }
        public Guid? UserId { get; set; }
        /// <summary>Lọc theo ngày gửi yêu cầu (giờ Việt Nam, gồm cả ngày cuối)</summary>
        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }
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
