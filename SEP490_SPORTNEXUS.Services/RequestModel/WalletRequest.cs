using System;

namespace SEP490_SPORTNEXUS_BE.Services.RequestModel
{
    public class DepositRequest
    {
        /// <summary>Số tiền nạp (số nguyên, 10.000đ - 50.000.000đ), thanh toán thật qua PayOS</summary>
        public decimal Amount { get; set; }

        /// <summary>
        /// Không bắt buộc: "web" (mặc định) | "mobile". Chọn trang quay về sau thanh toán từ cấu hình máy chủ:
        /// web dùng PayOS:ReturnUrl / PayOS:CancelUrl, mobile dùng PayOS:MobileReturnUrl / PayOS:MobileCancelUrl (thiếu thì dùng của web)
        /// </summary>
        public string? Platform { get; set; }

        /// <summary>
        /// Không bắt buộc: link mở lại sau khi thanh toán xong / hủy (App truyền deep link, vd sportnexus://wallet/deposit-success).
        /// Chỉ nhận link bắt đầu bằng các tiền tố trong PayOS:AllowedReturnUrlPrefixes; bỏ trống thì dùng link theo platform. Có returnUrl / cancelUrl thì ưu tiên hơn platform.
        /// Mở lại app chưa có nghĩa là đã nạp xong: luôn gọi GET /api/v1/wallet/deposits/{orderCode} để xem trạng thái
        /// </summary>
        public string? ReturnUrl { get; set; }
        public string? CancelUrl { get; set; }
    }

    public class WalletTransactionFilterRequest
    {
        /// <summary>DEPOSIT | FREEZE | PAYOUT | REFUND | RELEASE</summary>
        public string? Type { get; set; }
        /// <summary>Lọc theo trạng thái (vd BOOKING_EARNING, TOURNAMENT_FEE, ADMIN_ADJUST)</summary>
        public string? Status { get; set; }
        /// <summary>Khoảng ngày (giờ Việt Nam)</summary>
        public DateTime? From { get; set; }
        public DateTime? To { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 20;
    }

    public class AdminWalletTransactionFilterRequest : WalletTransactionFilterRequest
    {
        public Guid? UserId { get; set; }
        /// <summary>Mã đơn / giải / kèo liên quan</summary>
        public Guid? ReferenceId { get; set; }
        public decimal? MinAmount { get; set; }
    }

    public class AdminWalletFilterRequest
    {
        /// <summary>Tìm theo tên / email / SĐT</summary>
        public string? Keyword { get; set; }
        /// <summary>Player | Owner | Admin</summary>
        public string? Role { get; set; }
        /// <summary>true: chỉ ví đang âm</summary>
        public bool? Negative { get; set; }
        /// <summary>balance_desc (mặc định) | balance_asc | frozen_desc | recent</summary>
        public string? SortBy { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 20;
    }

    public class AdjustWalletRequest
    {
        /// <summary>Số tiền cộng (dương) hoặc trừ (âm)</summary>
        public decimal Amount { get; set; }
        [System.ComponentModel.DataAnnotations.Required(ErrorMessage = "Vui lòng nhập lý do điều chỉnh.")]
        [System.ComponentModel.DataAnnotations.MaxLength(500, ErrorMessage = "Lý do tối đa 500 ký tự.")]
        public string Reason { get; set; } = null!;
    }
}
