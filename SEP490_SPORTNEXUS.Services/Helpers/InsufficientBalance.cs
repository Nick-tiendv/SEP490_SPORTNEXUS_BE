using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>
    /// Ví không đủ Điểm để trả / tạm giữ. Trả kèm ErrorCode INSUFFICIENT_BALANCE và ErrorDetail để FE hỏi
    /// "Bạn đang thiếu X Điểm, nạp phần thiếu hay thanh toán toàn bộ" rồi mở PayOS (POST /api/v1/wallet/deposit) với số tiền tương ứng.
    /// Dùng được như string (message) ở các chỗ cũ
    /// </summary>
    public sealed class InsufficientBalance
    {
        /// <summary>Số tiền nạp tối thiểu mỗi lần qua PayOS (Admin cấu hình, cùng giá trị với WalletService)</summary>
        public static decimal MinDeposit => RuntimeSettings.Get(SettingKeys.WalletMinDeposit);

        public decimal Required { get; }
        public decimal Balance { get; }
        public string Message { get; }

        public InsufficientBalance(decimal required, decimal balance, string? message = null)
        {
            Required = required;
            Balance = balance;
            Message = message ?? $"Số dư ví không đủ (cần {required:N0} Điểm, hiện có {balance:N0} Điểm).";
        }

        public decimal Shortfall => Math.Max(0, Math.Ceiling(Required - Balance));

        /// <summary>
        /// required / balance / shortfall: cần, đang có, còn thiếu.
        /// topUpShortfall: số nạp khi chọn "nạp phần thiếu" (không dưới mức nạp tối thiểu).
        /// topUpFull: số nạp khi chọn "thanh toán toàn bộ bằng chuyển khoản" (= toàn bộ số tiền cần trả, không dưới mức nạp tối thiểu)
        /// </summary>
        public object Detail => new
        {
            required = Required,
            balance = Balance,
            shortfall = Shortfall,
            minDeposit = MinDeposit,
            topUpShortfall = Math.Max(Shortfall, MinDeposit),
            topUpFull = Math.Max(Math.Ceiling(Required), MinDeposit)
        };

        public ApiResponse<T> ToResponse<T>(string? message = null) =>
            new ApiResponse<T> { StatusCode = 400, Message = message ?? Message }.WithError(ErrorCodes.InsufficientBalance, Detail);

        public override string ToString() => Message;

        public static implicit operator string?(InsufficientBalance? e) => e?.Message;
    }
}
