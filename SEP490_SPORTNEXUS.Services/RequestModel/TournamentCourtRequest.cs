using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.RequestModel
{
    /// <summary>Chọn khung giờ sân (ngày / giờ theo giờ Việt Nam). Bỏ trống StartTime / EndTime = cả ngày</summary>
    public class TournamentCourtReleaseRequest
    {
        /// <summary>Các sân con; khi bỏ giữ có thể bỏ trống = mọi sân con</summary>
        public List<Guid>? CourtIds { get; set; }
        /// <summary>Ngày bắt đầu; khi bỏ giữ có thể bỏ trống = mọi ca chưa tới giờ đang giữ cho giải</summary>
        public DateTime? DateFrom { get; set; }
        /// <summary>Ngày kết thúc, bỏ trống = bằng DateFrom (tối đa 14 ngày)</summary>
        public DateTime? DateTo { get; set; }
        public TimeSpan? StartTime { get; set; }
        public TimeSpan? EndTime { get; set; }
    }

    /// <summary>Giữ khung giờ sân cho giải: bắt buộc chọn sân con và ngày</summary>
    public class TournamentCourtBlockRequest : TournamentCourtReleaseRequest
    {
    }
}
