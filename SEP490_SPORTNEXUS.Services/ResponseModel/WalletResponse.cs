using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    public class WalletResponse
    {
        public Guid WalletId { get; set; }
        public decimal Balance { get; set; }
        /// <summary>Tiền đang tạm giữ (kèo LFG, phí giải đấu...), không dùng được cho tới khi được hoàn hoặc chuyển đi</summary>
        public decimal FrozenBalance { get; set; }
        /// <summary>Số dư khả dụng = Balance (FrozenBalance đã được tách riêng khỏi Balance).</summary>
        public decimal AvailableBalance { get; set; }
        /// <summary>Tổng tiền trong ví = Balance + FrozenBalance</summary>
        public decimal TotalBalance { get; set; }
    }

    public class WalletTransactionResponse
    {
        public Guid Id { get; set; }
        /// <summary>DEPOSIT | FREEZE (tạm giữ) | PAYOUT | REFUND | RELEASE (tiền tạm giữ được chuyển đi)</summary>
        public string Type { get; set; } = null!;
        public decimal Amount { get; set; }
        public string Status { get; set; } = null!;
        /// <summary>Mô tả dễ đọc của giao dịch</summary>
        public string Description { get; set; } = null!;
        /// <summary>Số dư khả dụng thay đổi: + tiền vào, - tiền ra, 0 nếu chỉ dịch chuyển tiền đang tạm giữ</summary>
        public decimal BalanceChange { get; set; }
        public string? Note { get; set; }
        public Guid? ReferenceId { get; set; }
        /// <summary>Mã đơn PayOS (chỉ có ở giao dịch nạp tiền)</summary>
        public string? OrderCode { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
    }

    public class WalletTransactionPageResponse
    {
        public int Page { get; set; }
        public int PageSize { get; set; }
        public int TotalItems { get; set; }
        public List<WalletTransactionResponse> Items { get; set; } = new();
    }
}

