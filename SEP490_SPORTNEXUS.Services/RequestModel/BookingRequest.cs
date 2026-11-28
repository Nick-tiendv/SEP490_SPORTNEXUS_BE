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
        /// Số ca liên tiếp muốn đặt tính từ MỖI ca gốc (đếm theo số ca, không theo phút). Mặc định = 1.
        /// Ví dụ: sân ca 60', chọn ca 17:00-18:00 và NumberOfSlots = 3 -> hệ thống tự động đặt 3 ca liên tiếp (17:00-20:00).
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

        /// <summary>Chia tiền. Có ParticipantIds (khác người tạo đơn) thì BE tự coi là đơn chia tiền dù trường này false</summary>
        public bool IsSplitPayment { get; set; }
        public Guid? VoucherId { get; set; }
        /// <summary>Id tài khoản bạn bè góp tiền (không gồm người tạo đơn). Mỗi người nhận thông báo và thấy đơn trong my-bookings / upcoming</summary>
        public List<Guid>? ParticipantIds { get; set; }

        /// <summary>
        /// Khách đang chọn chế độ đặt định kỳ: true thì các buổi bắt buộc thành gói (từ 4 buổi, cùng sân, cùng thứ + giờ, các tuần liên tiếp,
        /// dài bằng nhau), không thành gói thì trả 400 kèm lý do thay vì đặt thành ca lẻ không giảm giá. Mặc định false (tự nhận gói như cũ)
        /// </summary>
        public bool IsRecurring { get; set; }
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

    public class OwnerBookingFilterRequest
    {
        public Guid? FacilityId { get; set; }
        public Guid? CourtId { get; set; }
        public DateTime? Date { get; set; }
        public DateTime? DateFrom { get; set; }
        public DateTime? DateTo { get; set; }
        public string? Status { get; set; }
        public string? Search { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 20;
    }

    public class CreateWalkInBookingRequest
    {
        /// <summary>ID của ca sân bắt đầu (dùng khi đặt 1 ca hoặc đặt N ca liên tiếp từ ca này).</summary>
        public Guid? CourtSlotId { get; set; }

        /// <summary>Số lượng ca liên tiếp muốn đặt (mỗi ca 1 tiếng). Mặc định = 1.</summary>
        public int NumberOfSlots { get; set; } = 1;

        /// <summary>Danh sách các CourtSlotId cụ thể (dùng khi chọn nhiều ca rời nhau hoặc đặt nhiều ngày trong tuần).</summary>
        public List<Guid>? CourtSlotIds { get; set; }

        /// <summary>ID tài khoản khách hàng (nếu khách đã có tài khoản trên App).</summary>
        public Guid? CustomerAccountId { get; set; }

        /// <summary>Tên khách vãng lai (VD: "Anh Nam - Khách vãng lai").</summary>
        public string? CustomerName { get; set; }

        /// <summary>Số điện thoại khách hàng (nếu trùng với tài khoản có sẵn, hệ thống tự động gắn đơn vào tài khoản đó).</summary>
        public string? CustomerPhone { get; set; }

        /// <summary>Ghi chú tại quầy (VD: "Đã thu tiền mặt 100%", "Khách đặt qua điện thoại").</summary>
        public string? Note { get; set; }

        /// <summary>Nếu = true, đơn đặt sân chuyển thẳng sang CHECKED_IN ngay khi tạo.</summary>
        public bool AutoCheckIn { get; set; } = false;
    }

    public class OwnerCancelBookingRequest
    {
        /// <summary>
        /// Bắt buộc, lấy từ GET /api/v1/bookings/owner/cancellation-reasons. Lý do chính đáng: 1 Sự cố kỹ thuật, 2 Thời tiết xấu, 3 Bảo trì khẩn cấp, 4 Khách vãng lai gọi hủy.
        /// Không chính đáng (trừ Fair Play nặng hơn): 5 Trùng lịch giải đấu / sự kiện của cơ sở, 6 Đóng cửa sớm, 7 Sân có người khác đá, 8 Khác (bắt buộc nhập Reason).
        /// </summary>
        public int? CancelReasonId { get; set; }

        /// <summary>Ghi chú thêm; bắt buộc khi CancelReasonId = 8 (Khác)</summary>
        public string? Reason { get; set; }

        /// <summary>Nếu = true, sau khi hủy đơn ca sân sẽ chuyển sang trạng thái Locked (Bảo trì) thay vì Available.</summary>
        public bool LockSlotAfterCancel { get; set; } = false;
    }

    public class OwnerManualCheckInRequest
    {
        /// <summary>Nếu truyền UserId cụ thể thì check-in cho thành viên đó; nếu null và CheckInAllParticipants = true thì check-in toàn bộ thành viên trong đơn.</summary>
        public Guid? ParticipantUserId { get; set; }
        public bool CheckInAllParticipants { get; set; } = true;
    }

    // =========================================================================
    // PHẦN 3: ROLE ADMIN (QUẢN LÝ TOÀN SÀN, THỐNG KÊ & XỬ LÝ KHIẾU NẠI)
    // =========================================================================

    public class AdminBookingFilterRequest
    {
        public Guid? FacilityId { get; set; }
        public Guid? OwnerId { get; set; }
        public Guid? CourtId { get; set; }
        public Guid? HostId { get; set; }
        public bool? IsWalkIn { get; set; }
        public DateTime? Date { get; set; }
        public DateTime? DateFrom { get; set; }
        public DateTime? DateTo { get; set; }
        public string? Status { get; set; }
        public string? Search { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 20;
    }

    public class AdminBookingStatisticsFilterRequest
    {
        public Guid? FacilityId { get; set; }
        public Guid? OwnerId { get; set; }
        public DateTime? DateFrom { get; set; }
        public DateTime? DateTo { get; set; }
    }

    public class AdminCancelBookingRequest
    {
        /// <summary>Lý do Admin can thiệp hủy đơn / giải quyết khiếu nại.</summary>
        public string? Reason { get; set; }

        /// <summary>
        /// Tỷ lệ hoàn tiền do Admin quyết định (từ 0 đến 100%). Mặc định = 100% (hoàn toàn bộ).
        /// Ví dụ: 100 = hoàn 100%, 50 = hoàn 50%, 0 = không hoàn tiền.
        /// </summary>
        public decimal RefundPercentage { get; set; } = 100m;

        /// <summary>Nếu = true, ca sân sẽ chuyển sang trạng thái Maintenance (Bảo trì) sau khi hủy.</summary>
        public bool LockSlotAfterCancel { get; set; } = false;

        /// <summary>Nhãn đầu lý do hủy (chỉ dùng nội bộ, không nhận từ request): khóa cơ sở / kèo LFG vi phạm ghi nhãn riêng</summary>
        [System.Text.Json.Serialization.JsonIgnore]
        public string ReasonTag { get; set; } = "Admin xử lý khiếu nại";
    }
}