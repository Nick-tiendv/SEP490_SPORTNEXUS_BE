using System;
using System.Threading;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    /// <summary>Chuyển tiền đặt sân đang giữ tạm cho chủ sân khi đơn đã chơi xong</summary>
    public interface IBookingSettlementService
    {
        /// <summary>Thời gian giữ tiền sau khi ca kết thúc (để khách kịp khiếu nại)</summary>
        TimeSpan HoldTime { get; }

        /// <summary>Hết giờ ca: chuyển tiền đang giữ cho chủ sân; trả về số đơn đã chuyển tiền</summary>
        Task<int> SettleDueAsync(DateTimeOffset now, CancellationToken cancellationToken = default);

        /// <summary>Kèo LFG chưa đủ người khi còn 2 ngày tới giờ chơi: hủy kèo + đơn sân, hoàn 100%</summary>
        Task<int> ExpireUnfilledLfgAsync(DateTimeOffset now, CancellationToken cancellationToken = default);
    }
}
