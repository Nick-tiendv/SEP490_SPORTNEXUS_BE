using System.Collections.Generic;
using System;
using System.ComponentModel.DataAnnotations;

namespace SEP490_SPORTNEXUS_BE.Services.RequestModel
{
    public class CreateLfgRequest
    {
        /// <summary>Ca sân muốn đặt để ghép kèo (hệ thống tự đặt sân và trừ tiền ví chủ kèo)</summary>
        [Required(ErrorMessage = "Vui lòng chọn ca sân.")]
        public Guid CourtSlotId { get; set; }

        /// <summary>
        /// Số ca liên tiếp (từ CourtSlotId, cùng sân) chủ kèo đặt cho buổi chơi, vd 2 ca x 2 tiếng = 4 tiếng (1-6, mặc định 1).
        /// Các ca được gộp thành 1 ca dài; người nhận suất chơi cả buổi, phần mỗi người = tổng tiền sân / số người
        /// </summary>
        [Range(1, 6, ErrorMessage = "Số ca liên tiếp phải từ 1 đến 6.")]
        public int NumberOfSlots { get; set; } = 1;

        /// <summary>
        /// Số người lạ cần tìm (không tính chủ kèo và bạn bè chủ kèo mang theo).
        /// Kèo đối kháng (có sideSize) có thể bỏ trống: hệ thống tự tính = 2 x sideSize - 1 - số bạn mang theo
        /// </summary>
        [Range(0, 30, ErrorMessage = "Số người cần tìm phải từ 1 đến 30.")]
        public int SlotsNeeded { get; set; }

        /// <summary>Kèo đối kháng: số người mỗi bên (1-15), vd 5 = 5v5. Bỏ trống = ghép lẻ không chia phe</summary>
        public int? SideSize { get; set; }

        /// <summary>Tài khoản bạn bè chủ kèo mang theo (phe A, tối đa 20 người)</summary>
        public List<Guid>? FriendIds { get; set; }

        /// <summary>SELF (mặc định): mỗi bạn tự xác nhận và trả phần mình trong 24 giờ. PAYER: chủ kèo trả hộ (bạn bè tự thanh toán với chủ kèo ngoài hệ thống)</summary>
        public string? FriendPayMode { get; set; }

        /// <summary>[Bỏ qua] Phần mỗi người luôn = tiền sân / tổng số người. Giữ trường để tương thích FE cũ</summary>
        public decimal? PricePerPerson { get; set; }

        [MaxLength(100, ErrorMessage = "Trình độ tối đa 100 ký tự.")]
        public string? SkillLevelTag { get; set; }

        [MaxLength(1000, ErrorMessage = "Mô tả tối đa 1000 ký tự.")]
        public string? Description { get; set; }

        /// <summary>[Bỏ qua] Kèo luôn là Flash Claim (ai nhận trước được suất). Giữ trường để tương thích FE cũ</summary>
        public bool RequireApproval { get; set; } = false;

        /// <summary>
        /// Kèo đội (Team vs Team): đội của chủ kèo (chủ kèo phải là đội trưởng). Bắt buộc sideSize đúng thể thức môn / sân và đội có
        /// đúng sideSize thành viên đang hoạt động; bỏ qua slotsNeeded / friendIds. Kèo chờ 1 đội khác nhận (POST /{id}/claim với challengerTeamId)
        /// </summary>
        public Guid? HostTeamId { get; set; }
    }

    public class UpdateLfgRequest
    {
        /// <summary>Tổng số người cần tìm (không nhỏ hơn số người đã vào kèo)</summary>
        [Range(1, 30, ErrorMessage = "Số người cần tìm phải từ 1 đến 30.")]
        public int? TotalSlots { get; set; }

        [MaxLength(100, ErrorMessage = "Trình độ tối đa 100 ký tự.")]
        public string? SkillLevelTag { get; set; }

        [MaxLength(1000, ErrorMessage = "Mô tả tối đa 1000 ký tự.")]
        public string? Description { get; set; }

        /// <summary>[Bỏ qua] Kèo luôn là Flash Claim</summary>
        public bool? RequireApproval { get; set; }
    }

    public class CancelLfgRequest
    {
        [MaxLength(500, ErrorMessage = "Lý do tối đa 500 ký tự.")]
        public string? Reason { get; set; }
    }

    /// <summary>Người chơi hủy suất: chọn lý do có sẵn (GET /api/v1/lfgs/cancel-reasons) hoặc tự nhập</summary>
    public class LeaveLfgRequest
    {
        [MaxLength(500, ErrorMessage = "Lý do tối đa 500 ký tự.")]
        public string? Reason { get; set; }
    }

    /// <summary>Chủ kèo xin hủy kèo đã chốt</summary>
    public class CreateLfgCancelRequest
    {
        [Required(ErrorMessage = "Vui lòng chọn hoặc nhập lý do hủy.")]
        [MaxLength(500, ErrorMessage = "Lý do tối đa 500 ký tự.")]
        public string Reason { get; set; } = null!;
    }

    public class LfgCancelVoteRequest
    {
        /// <summary>true = đồng ý hủy kèo, false = không đồng ý (kèo vẫn diễn ra)</summary>
        public bool Approve { get; set; }
        [MaxLength(500, ErrorMessage = "Ghi chú tối đa 500 ký tự.")]
        public string? Note { get; set; }
    }

    public class AdminLfgFilterRequest
    {
        /// <summary>all (mặc định) | open (đang mở, chưa tới giờ) | filled | cancelled | expired (quá giờ mà chưa đủ người)</summary>
        public string? Status { get; set; }
        public Guid? HostId { get; set; }
        public Guid? FacilityId { get; set; }
        public Guid? CategoryId { get; set; }
        /// <summary>Lọc theo giờ chơi</summary>
        public DateTimeOffset? FromDate { get; set; }
        public DateTimeOffset? ToDate { get; set; }
        /// <summary>Tìm theo tên / SĐT chủ kèo, tên cơ sở, mô tả kèo</summary>
        public string? Keyword { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 20;
    }

    public class AdminCancelLfgRequest
    {
        [Required(ErrorMessage = "Vui lòng nhập lý do hủy kèo.")]
        [MaxLength(500, ErrorMessage = "Lý do tối đa 500 ký tự.")]
        public string Reason { get; set; } = null!;

        /// <summary>true = hủy luôn đơn đặt sân của chủ kèo (mặc định false: chỉ hủy kèo, chủ kèo vẫn giữ sân)</summary>
        public bool CancelBooking { get; set; } = false;

        /// <summary>Tỷ lệ hoàn tiền sân cho chủ kèo khi CancelBooking = true (0-100, mặc định 100). Người tham gia luôn được hoàn 100%</summary>
        [Range(0, 100, ErrorMessage = "Tỷ lệ hoàn tiền phải từ 0 đến 100.")]
        public decimal BookingRefundPercentage { get; set; } = 100m;
    }

    public class LfgSearchRequest
    {
        /// <summary>Môn thể thao</summary>
        public Guid? CategoryId { get; set; }
        /// <summary>Tìm theo tên sân, địa chỉ (khu vực), mô tả kèo</summary>
        public string? Keyword { get; set; }
        /// <summary>Vị trí người dùng cho lọc "gần tôi" / sắp xếp theo khoảng cách</summary>
        public double? Lat { get; set; }
        public double? Lng { get; set; }
        public double? RadiusKm { get; set; }
        /// <summary>Lọc theo giờ bắt đầu chơi</summary>
        public DateTimeOffset? FromTime { get; set; }
        public DateTimeOffset? ToTime { get; set; }
        /// <summary>Trình độ (khớp một phần, không phân biệt hoa thường)</summary>
        public string? SkillLevelTag { get; set; }
        /// <summary>Giá tối đa mỗi người</summary>
        public decimal? MaxPricePerPerson { get; set; }
        /// <summary>Kèo đối kháng theo số người mỗi bên, vd 5 = chỉ lấy kèo 5v5</summary>
        public int? SideSize { get; set; }
        /// <summary>Chỉ lấy kèo còn ít nhất N suất (vd nhóm 3 người muốn vào cùng)</summary>
        public int? MinRemainingSlots { get; set; }
        /// <summary>soonest (mặc định) | nearest | price_asc | newest</summary>
        public string? SortBy { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 10;
    }

    /// <summary>Nhận suất (body không bắt buộc): nhận 1 suất cho mình, hoặc kéo bạn bè đi cùng</summary>
    public class ClaimLfgRequest
    {
        /// <summary>Tài khoản bạn bè đi cùng (mỗi người chiếm 1 suất, tối đa 20)</summary>
        public List<Guid>? FriendIds { get; set; }

        /// <summary>SELF (mặc định): mỗi bạn tự xác nhận và trả phần mình trong 24 giờ. PAYER: bạn trả hộ cả nhóm (bạn bè tự thanh toán với bạn ngoài hệ thống)</summary>
        public string? FriendPayMode { get; set; }

        /// <summary>Kèo đối kháng: chọn phe A (cùng phe chủ kèo) hoặc B (đối thủ). Bỏ trống = phe còn nhiều chỗ hơn</summary>
        public string? Side { get; set; }

        /// <summary>
        /// Kèo đội: đội nhận kèo (người gọi phải là đội trưởng). Hệ thống giữ tiền đồng loạt mọi thành viên đang hoạt động của cả 2 đội
        /// (trừ chủ kèo); ai thiếu tiền thì không giữ tiền của ai. Bỏ qua friendIds / side
        /// </summary>
        public Guid? ChallengerTeamId { get; set; }
    }
}
