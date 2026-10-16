using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.RequestModel
{
    public class CreateBookingRequest
    {
        /// <summary>
        /// ID của ca sân bắt đầu (dùng khi đặt 1 ca hoặc đặt N ca liên tiếp từ ca này).
        /// </summary>
        public Guid? CourtSlotId { get; set; }

        /// <summary>
        /// Số lượng ca liên tiếp muốn đặt (mỗi ca 1 tiếng). Mặc định = 1.
        /// Ví dụ: Chọn ca 17:00-18:00 và NumberOfSlots = 3 -> hệ thống tự động đặt 3 ca liên tiếp (17:00-20:00).
        /// </summary>
        public int NumberOfSlots { get; set; } = 1;

        /// <summary>
        /// Danh sách các CourtSlotId cụ thể (dùng khi chọn nhiều ca rời nhau trong ngày hoặc đặt nhiều ngày trong tuần).
        /// </summary>
        public List<Guid>? CourtSlotIds { get; set; }

        /// <summary>
        /// [Ignored for security] Hệ thống tự tính tổng tiền từ giá gốc của CourtSlot trong DB để chống giả mạo giá.
        /// Giữ lại trường này (optional) để tương thích ngược với FE cũ.
        /// </summary>
        public decimal? TotalAmount { get; set; }

        public bool IsSplitPayment { get; set; }
        public List<Guid>? ParticipantIds { get; set; }
    }

    public class AddBookingParticipantsRequest
    {
        public List<Guid> ParticipantIds { get; set; } = new();
    }

    public class CancelBookingRequest
    {
        public int? ReasonCode { get; set; }
        public string? Reason { get; set; }
    }
}