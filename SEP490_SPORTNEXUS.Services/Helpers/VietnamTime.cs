using System;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>
    /// Quy đổi giờ Việt Nam (UTC+7) &lt;-&gt; UTC.
    /// Ngày / giờ người dùng nhập (ngày đặt sân, giờ mở cửa...) là giờ Việt Nam; DB lưu UTC.
    /// </summary>
    public static class VietnamTime
    {
        public static readonly TimeSpan Offset = TimeSpan.FromHours(7);

        /// <summary>Ngày hôm nay theo giờ Việt Nam</summary>
        public static DateTime Today => DateTimeOffset.UtcNow.ToOffset(Offset).Date;

        /// <summary>Thời điểm (ngày + giờ) theo giờ Việt Nam, đổi ra UTC để lưu / so sánh trong DB</summary>
        public static DateTimeOffset ToUtc(DateTime date, TimeSpan timeOfDay) =>
            new DateTimeOffset(DateTime.SpecifyKind(date.Date, DateTimeKind.Unspecified).Add(timeOfDay), Offset).ToUniversalTime();

        /// <summary>00:00 của ngày (giờ Việt Nam), đổi ra UTC</summary>
        public static DateTimeOffset StartOfDayUtc(DateTime date) => ToUtc(date, TimeSpan.Zero);

        /// <summary>Hiển thị thời điểm theo giờ Việt Nam</summary>
        public static DateTimeOffset ToVietnam(DateTimeOffset value) => value.ToOffset(Offset);

        public static string Format(DateTimeOffset value, string format = "HH:mm dd/MM/yyyy") => value.ToOffset(Offset).ToString(format);
    }
}
