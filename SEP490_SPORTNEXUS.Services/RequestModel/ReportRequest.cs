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

    public class OwnerReportFilterRequest
    {
        /// <summary>
        /// Lọc theo một cụm sân cụ thể của chủ sân (nếu để trống sẽ lấy toàn bộ cụm sân thuộc sở hữu của chủ sân).
        /// </summary>
        public Guid? FacilityId { get; set; }

        /// <summary>
        /// Lọc theo một sân cụ thể (CourtId).
        /// </summary>
        public Guid? CourtId { get; set; }

        /// <summary>
        /// Lọc theo trạng thái đơn khiếu nại (PENDING, OWNER_RESPONDED, RESOLVED_REFUNDED, RESOLVED_NO_REFUND, REJECTED, WITHDRAWN).
        /// </summary>
        public string? Status { get; set; }

        /// <summary>
        /// Lọc theo loại khiếu nại (BOOKING, FACILITY).
        /// </summary>
        public string? TargetType { get; set; }

        /// <summary>
        /// Lọc từ ngày tạo khiếu nại.
        /// </summary>
        public DateTimeOffset? FromDate { get; set; }

        /// <summary>
        /// Lọc đến ngày tạo khiếu nại.
        /// </summary>
        public DateTimeOffset? ToDate { get; set; }

        /// <summary>
        /// Tìm kiếm theo tên/SĐT/Email người gửi, mã lý do hoặc nội dung mô tả khiếu nại.
        /// </summary>
        public string? SearchKeyword { get; set; }

        public int PageIndex { get; set; } = 1;
        public int PageSize { get; set; } = 20;
    }

    public class OwnerRespondReportRequest
    {
        /// <summary>
        /// Nội dung giải trình / phản hồi của chủ sân đối với khiếu nại của khách.
        /// </summary>
        public string OwnerResponse { get; set; } = null!;

        /// <summary>
        /// Danh sách link hình ảnh / bằng chứng từ phía chủ sân (VD: ảnh camera sân mở cửa, biên nhận,...).
        /// </summary>
        public List<string>? OwnerEvidenceUrls { get; set; }
    }

    public class OwnerAcceptRefundReportRequest
    {
        /// <summary>
        /// Lời nhắn / phản hồi giải trình của chủ sân gửi cho khách khi đồng ý hoàn tiền.
        /// </summary>
        public string? OwnerResponse { get; set; }

        /// <summary>
        /// Danh sách link ảnh minh chứng đính kèm (nếu có).
        /// </summary>
        public List<string>? OwnerEvidenceUrls { get; set; }

        /// <summary>
        /// Mức phần trăm hoàn tiền chủ sân đồng ý hoàn trả (1 - 100). Nếu để trống, mặc định hoàn theo mức khách yêu cầu (RequestedRefundPercentage) hoặc 100%.
        /// </summary>
        public int? RefundPercentage { get; set; }

        /// <summary>
        /// Nếu true và ca sân bị sự cố kỹ thuật (hỏng đèn, ngập sân...), khóa luôn ca sân đó sang trạng thái Maintenance.
        /// </summary>
        public bool LockSlotForMaintenance { get; set; } = false;
    }
}

