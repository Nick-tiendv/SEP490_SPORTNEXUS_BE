using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    public class WalletResponse
    {
        public Guid WalletId { get; set; }
        public decimal Balance { get; set; }
        public decimal FrozenBalance { get; set; }
        /// <summary>Số dư khả dụng = Balance (FrozenBalance đã được tách riêng khỏi Balance).</summary>
        public decimal AvailableBalance { get; set; }
    }

    public class WalletTransactionResponse
    {
        public Guid Id { get; set; }
        public string Type { get; set; } = null!;
        public decimal Amount { get; set; }
        public string Status { get; set; } = null!;
        public Guid? ReferenceId { get; set; }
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

