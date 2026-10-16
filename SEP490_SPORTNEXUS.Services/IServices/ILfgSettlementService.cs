using System;
using System.Threading;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface ILfgSettlementService
    {
        /// <summary>
        /// Chuyển tiền đang tạm giữ (HELD) cho chủ kèo với các người chơi mà ca sân đã kết thúc quá thời gian chờ
        /// (người không đến vẫn phải trả), trừ kèo / đơn đặt sân đang có báo cáo chưa xử lý. Trả về số người đã chuyển.
        /// </summary>
        Task<int> ReleaseDueAsync(DateTimeOffset now, CancellationToken cancellationToken = default);
    }
}
