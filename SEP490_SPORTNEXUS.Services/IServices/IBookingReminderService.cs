using System;
using System.Threading;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface IBookingReminderService
    {
        /// <summary>
        /// Nhắc lịch các đơn đã thanh toán sắp bắt đầu trong leadTime tới (mỗi đơn chỉ nhắc 1 lần).
        /// Trả về số đơn đã nhắc.
        /// </summary>
        Task<int> SendDueRemindersAsync(DateTimeOffset now, TimeSpan leadTime, CancellationToken cancellationToken = default);
    }
}
