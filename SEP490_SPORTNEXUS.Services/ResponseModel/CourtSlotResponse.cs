using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using System;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    public class CourtSlotResponse
    {
        public Guid Id { get; set; }
        public Guid CourtId { get; set; }
        public DateTimeOffset StartTime { get; set; }
        public DateTimeOffset EndTime { get; set; }
        public decimal Price { get; set; }
        /// <summary>Available | Booked | Maintenance (khóa / bảo trì) | Reserved (giữ cho trận đấu giải)</summary>
        public string Status { get; set; } = null!;
        /// <summary>Ca đã tới / qua giờ bắt đầu</summary>
        public bool IsPast { get; set; }
        /// <summary>Người chơi đặt được ngay: ca trống, chưa qua giờ, sân con và cơ sở đang nhận đặt</summary>
        public bool IsBookable { get; set; }
    }
}
