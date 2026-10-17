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

        /// <summary>Chốt các đơn đến hạn; trả về số đơn đã chuyển tiền</summary>
        Task<int> SettleDueAsync(DateTimeOffset now, CancellationToken cancellationToken = default);
    }
}
