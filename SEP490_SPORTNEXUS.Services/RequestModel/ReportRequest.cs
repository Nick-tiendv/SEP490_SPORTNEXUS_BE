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

    public class AdminReportFilterRequest
    {
        public Guid? FacilityId { get; set; }
        public Guid? OwnerId { get; set; }
        public Guid? ReporterId { get; set; }
        public Guid? TargetUserId { get; set; }
        public string? Status { get; set; }
        public string? TargetType { get; set; }
        public bool? HasOwnerResponded { get; set; }
        public DateTimeOffset? FromDate { get; set; }
        public DateTimeOffset? ToDate { get; set; }
        public string? SearchKeyword { get; set; }
        /// <summary>true = chỉ ticket nghi dìm điểm Fair Play (có điểm đang treo, PendingFairPlayDelta != null); false = loại các ticket đó</summary>
        public bool? FairPlayHold { get; set; }
        public int PageIndex { get; set; } = 1;
        public int PageSize { get; set; } = 20;
    }

    public class AdminReportStatisticsFilterRequest
    {
        public Guid? FacilityId { get; set; }
        public DateTimeOffset? FromDate { get; set; }
        public DateTimeOffset? ToDate { get; set; }
    }

    public class AdminResolveReportRequest
    {
        /// <summary>
        /// Phán quyết của Admin: "REFUND" (Chấp thuận hoàn tiền cho đơn đặt sân), "RESOLVE_NO_REFUND" (Chấp thuận báo cáo & xử lý vi phạm nhưng không hoàn tiền), "REJECT" (Bác bỏ khiếu nại),
        /// hoặc "FORCE_MAJEURE" (khiếu nại đơn đặt sân bất khả kháng do thời tiết: chủ sân giữ tiền, người khiếu nại nhận mã giảm 5%, không ai bị trừ Fair Play).
        /// </summary>
        public string Decision { get; set; } = "REFUND";

        /// <summary>
        /// Ghi chú / Kết luận phân xử của Admin.
        /// </summary>
        public string AdminNote { get; set; } = null!;

        /// <summary>
        /// Phần trăm hoàn tiền (0 - 100) khi Decision = "REFUND". Nếu để trống sẽ lấy theo mức RequestedRefundPercentage hoặc 100%.
        /// </summary>
        public int? RefundPercentage { get; set; }

        /// <summary>
        /// Nếu true (khi xử lý khiếu nại BOOKING), khóa ca sân sang trạng thái Maintenance.
        /// </summary>
        public bool LockSlotForMaintenance { get; set; } = false;

        /// <summary>
        /// Số điểm FairPlay muốn trừ của người bị báo cáo (VD: trừ 5 hoặc 10 điểm khi bùng kèo / hành vi xấu, áp dụng khi có TargetUserId).
        /// </summary>
        public decimal? DeductTargetUserFairPlayPoints { get; set; }

        /// <summary>
        /// Nếu true và TargetType = COMMUNITY_POST / POST_COMMENT: ẩn bài viết / bình luận vi phạm (IsHidden = true, lý do = AdminNote)
        /// và báo tác giả. Admin bỏ ẩn được qua /api/v1/admin/community.
        /// </summary>
        public bool DeleteCommunityPost { get; set; } = false;
    }

    /// <summary>Biên bản trọng tài cho khiếu nại trận (xác nhận sự việc / thẻ phạt), tối đa 2000 ký tự</summary>
    public class MatchRefereeNoteRequest
    {
        public string? Note { get; set; }
    }

    /// <summary>Ban tổ chức chốt quyết định khiếu nại trận: ACCEPT (chấp nhận, sửa tỉ số nếu cần) | REJECT (bác, giữ nguyên kết quả)</summary>
    public class MatchComplaintDecisionRequest
    {
        public string? Decision { get; set; }
        /// <summary>Kết luận của Ban tổ chức (bắt buộc, tối đa 2000 ký tự)</summary>
        public string? Note { get; set; }
    }

    /// <summary>Người khiếu nại chuyển khiếu nại trận lên Admin (lý do bắt buộc, tối đa 1000 ký tự)</summary>
    public class EscalateMatchComplaintRequest
    {
        public string? Reason { get; set; }
    }
}

