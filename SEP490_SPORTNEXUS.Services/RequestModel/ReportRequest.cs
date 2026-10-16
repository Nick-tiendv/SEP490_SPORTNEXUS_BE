using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.RequestModel
{
    public class CreateReportRequest
    {
        /// <summary>
        /// Loại đối tượng bị báo cáo/khiếu nại: BOOKING, FACILITY, USER, COMMUNITY_POST. Mặc định là BOOKING.
        /// </summary>
        public string TargetType { get; set; } = "BOOKING";

        /// <summary>
        /// ID đơn đặt sân (Bắt buộc nếu TargetType = BOOKING).
        /// </summary>
        public Guid? BookingId { get; set; }

        /// <summary>
        /// ID cụm sân (Tự động suy ra từ BookingId nếu TargetType = BOOKING, hoặc truyền trực tiếp nếu TargetType = FACILITY).
        /// </summary>
        public Guid? FacilityId { get; set; }

        /// <summary>
        /// ID người dùng bị báo cáo (Bắt buộc nếu TargetType = USER).
        /// </summary>
        public Guid? TargetUserId { get; set; }

        /// <summary>
        /// ID đối tượng khác (ví dụ CommunityPostId nếu TargetType = COMMUNITY_POST).
        /// </summary>
        public Guid? TargetObjectId { get; set; }

        /// <summary>
        /// Mã lý do hoặc tiêu đề lý do báo cáo (VD: FACILITY_CLOSED, DOUBLE_BOOKING_OFFLINE, POOR_COURT_CONDITION, WRONG_DESCRIPTION, OWNER_BAD_ATTITUDE, NO_SHOW, TOXIC_BEHAVIOR, SPAM_CONTENT, OTHER).
        /// </summary>
        public string Reason { get; set; } = null!;

        /// <summary>
        /// Mô tả chi tiết sự việc từ phía người báo cáo.
        /// </summary>
        public string Description { get; set; } = null!;

        /// <summary>
        /// Danh sách link ảnh/bằng chứng đính kèm (nếu có).
        /// </summary>
        public List<string>? EvidenceImageUrls { get; set; }

        /// <summary>
        /// Mức phần trăm hoàn tiền mong muốn (0 - 100), áp dụng khi khiếu nại đơn đặt sân (TargetType = BOOKING).
        /// </summary>
        public int? RequestedRefundPercentage { get; set; }
    }

    public class UpdateReportRequest
    {
        public string? Reason { get; set; }
        public string? Description { get; set; }
        public List<string>? EvidenceImageUrls { get; set; }
        public int? RequestedRefundPercentage { get; set; }
    }

    public class WithdrawReportRequest
    {
        /// <summary>
        /// Ghi chú lý do rút đơn khiếu nại (VD: Đã tự thỏa thuận đền bù với chủ sân).
        /// </summary>
        public string? Note { get; set; }
    }
}

