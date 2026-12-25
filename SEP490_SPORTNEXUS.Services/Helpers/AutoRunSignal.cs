using System;
using System.Threading;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>Đánh thức job tự điều phối ngay khi có sân vừa trống, không phải chờ hết chu kỳ</summary>
    public static class AutoRunSignal
    {
        private static readonly SemaphoreSlim Signal = new(0, 1);

        public static void Wake()
        {
            try { Signal.Release(); }
            catch (SemaphoreFullException) { /* đã có tín hiệu đang chờ */ }
        }

        /// <summary>Chờ tới khi có tín hiệu hoặc hết timeout</summary>
        public static Task WaitAsync(TimeSpan timeout, CancellationToken ct) => Signal.WaitAsync(timeout, ct);
    }
}
