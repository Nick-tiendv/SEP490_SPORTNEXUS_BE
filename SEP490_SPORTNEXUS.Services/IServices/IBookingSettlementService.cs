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

        /// <summary>Kèo LFG chưa đủ người tới mốc chốt (48 giờ trước giờ chơi): hủy kèo + đơn sân, hoàn 100% cho người tham gia, chủ kèo được hoàn 50% tiền sân</summary>
        Task<int> ExpireUnfilledLfgAsync(DateTimeOffset now, CancellationToken cancellationToken = default);

        /// <summary>Nhắc chủ kèo khi kèo còn thiếu người và còn 6 giờ tới mốc chốt (54 giờ trước giờ chơi); trả về số kèo đã nhắc</summary>
        Task<int> RemindUnfilledLfgHostsAsync(DateTimeOffset now, CancellationToken cancellationToken = default);
    }
}
