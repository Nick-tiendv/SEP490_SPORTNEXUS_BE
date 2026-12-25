using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments
{
    public class Tournament : Entity<Guid>
    {
        public Guid FacilityId { get; set; }
        [ForeignKey(nameof(FacilityId))]
        public Facility Facility { get; set; } = null!;

        /// <summary>Ban tổ chức (người quản lý giải, nhận lệ phí): chủ sân của cơ sở, hoặc người chơi được Admin duyệt yêu cầu tổ chức</summary>
        public Guid OrganizerId { get; set; }
        [ForeignKey(nameof(OrganizerId))]
        public Account Organizer { get; set; } = null!;

        /// <summary>
        /// APPROVED | PENDING_ADMIN | REJECTED (xem TournamentApprovalStatuses).
        /// Mọi giải mới tạo chờ Admin duyệt (PENDING_ADMIN) rồi mới công khai. PENDING_OWNER chỉ còn ở dữ liệu cũ (đã chuyển sang PENDING_ADMIN)
        /// </summary>
        [MaxLength(20)]
        public string ApprovalStatus { get; set; } = TournamentApprovalStatuses.Approved;
        /// <summary>Lý do từ chối yêu cầu tổ chức (chủ sân hoặc Admin)</summary>
        [MaxLength(500)]
        public string? ApprovalNote { get; set; }
        /// <summary>Thời điểm chủ sân đồng ý cho tổ chức giải tại cơ sở (luồng cũ, giải mới không còn bước này)</summary>
        public DateTimeOffset? OwnerApprovedAt { get; set; }
        /// <summary>Ghi chú / lý do của chủ sân khi đồng ý hoặc từ chối</summary>
        [MaxLength(500)]
        public string? OwnerNote { get; set; }

        /// <summary>Lịch sân Ban tổ chức yêu cầu: mảng JSON { date, session: MORNING|AFTERNOON|EVENING|FULL_DAY, courtCount }</summary>
        [Column(TypeName = "jsonb")]
        public string? RequestedScheduleJson { get; set; }
        /// <summary>Các file điều lệ / nhân sự (PDF / ảnh trên Cloudinary), theo thứ tự BTC gửi</summary>
        public List<string> RulesFileUrls { get; set; } = new List<string>();
        /// <summary>Hợp đồng thuê sân Ban tổ chức đã ký với chủ sân (PDF / ảnh), bắt buộc khi Ban tổ chức không phải chủ sân; Admin xem khi duyệt</summary>
        [MaxLength(1000)]
        public string? ContractFileUrl { get; set; }
        /// <summary>Hồ sơ theo ô kèm tên file gốc: mảng JSON { type: RULES|STAFF_LIST|PLAN|CONTRACT, url, fileName }; null = giải cũ (dựng từ RulesFileUrls / ContractFileUrl)</summary>
        [Column(TypeName = "jsonb")]
        public string? DocumentsJson { get; set; }
        /// <summary>Thể thức chốt lúc tạo giải (cùng giá trị với Format: Knockout | RoundRobin | GroupKnockout); null = chọn khi sinh sơ đồ</summary>
        [MaxLength(20)]
        public string? DefaultBracketFormat { get; set; }

        /// <summary>Cấp độ: AMATEUR (ao làng, không xét Elo, bốc thăm ngẫu nhiên) | SEMI_PRO | PRO (xét Elo, xếp hạt giống)</summary>
        [MaxLength(20)]
        public string Tier { get; set; } = TournamentTiers.Amateur;
        /// <summary>Mục đích: EXCHANGE (giao lưu) | COMMERCIAL (thương mại) | DEVELOPMENT (phát triển chuyên môn)</summary>
        [MaxLength(20)]
        public string Purpose { get; set; } = TournamentPurposes.Exchange;
        /// <summary>Điều kiện Elo khi đăng ký (null = không giới hạn); Elo theo loại của bảng đấu (đơn / đôi / đội)</summary>
        public int? MinRating { get; set; }
        public int? MaxRating { get; set; }
        /// <summary>Số trận giải tối thiểu đã thi đấu (chống tạo tài khoản mới để vào giải hạng thấp)</summary>
        public int? MinRatedMatches { get; set; }

        /// <summary>Số đấu thủ / đội tối thiểu để thi đấu (null = 2); hết hạn đăng ký mà thiếu thì Ban tổ chức quyết định</summary>
        public int? MinParticipants { get; set; }
        /// <summary>Hạn Ban tổ chức chọn hủy / gia hạn / vẫn thi đấu khi thiếu người; quá hạn hệ thống tự hủy</summary>
        public DateTimeOffset? CloseDecisionDueAt { get; set; }
        /// <summary>Số phút sau khi trận kết thúc được khiếu nại kết quả (null = 15)</summary>
        public int? MatchComplaintMinutes { get; set; }

        /// <summary>Thể thức thi đấu Ban tổ chức chọn khi tạo giải (null = giải cũ, dùng luật tính điểm mặc định của môn)</summary>
        public Guid? SportFormatId { get; set; }
        /// <summary>Bản chụp thể thức lúc tạo giải (JSON SportFormatSnapshot): luật của giải không đổi khi Admin sửa thể thức sau đó</summary>
        public string? SportFormatJson { get; set; }

        /// <summary>Tự điều phối sân: AUTO (tự gọi trận) | SUGGEST (đề xuất, Ban tổ chức duyệt) | MANUAL (chỉ xem hàng chờ, tự gọi); null = tắt</summary>
        [MaxLength(10)]
        public string? AutoRunMode { get; set; }
        /// <summary>Thời lượng 1 trận khi tự điều phối (phút)</summary>
        public int? AutoRunMatchMinutes { get; set; }
        /// <summary>Sân Ban tổ chức tạm ngưng dùng cho giải này (hỏng, ngập...): không xếp / gọi trận lên sân này tới khi mở lại</summary>
        public List<Guid> ClosedCourtIds { get; set; } = new();

        /// <summary>Chuỗi bí mật dùng để bốc thăm, sinh lúc tạo giải. Trước khi bốc chỉ công bố mã SHA-256 của chuỗi, bốc xong mới công bố chuỗi. KHÔNG trả ra API trước khi bốc</summary>
        [MaxLength(64)]
        public string? DrawSecret { get; set; }
        /// <summary>Kết quả bốc thăm đã công bố (JSON): cách xếp hạt giống, thứ tự đấu thủ, các cặp đã đổi chỗ để tránh cùng đội</summary>
        [Column(TypeName = "jsonb")]
        public string? DrawResultJson { get; set; }

        /// <summary>Ngày hội đa môn chứa giải này (null = giải riêng)</summary>
        public Guid? FestivalId { get; set; }
        [ForeignKey(nameof(FestivalId))]
        public TournamentFestival? Festival { get; set; }

        public Guid CategoryId { get; set; }

        [Required]
        [MaxLength(20)]
        public TournamentCategoryType CategoryType { get; set; }

        [Required]
        [MaxLength(255)]
        public string Name { get; set; } = null!;

        [MaxLength(50)]
        public string Format { get; set; } = "Knockout";

        /// <summary>Ngày giờ bắt đầu / kết thúc thi đấu</summary>
        public DateTimeOffset? StartDate { get; set; }
        public DateTimeOffset? EndDate { get; set; }

        /// <summary>Hạn chót đăng ký: sau hạn không nhận đăng ký mới, rút đăng ký không được hoàn lệ phí</summary>
        public DateTimeOffset? RegistrationDeadline { get; set; }

        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

        /// <summary>Ảnh bìa của giải</summary>
        [MaxLength(1000)]
        public string? ImageUrl { get; set; }

        /// <summary>Điều lệ riêng của giải (ngoài luật chung của môn)</summary>
        [MaxLength(8000)]
        public string? Rules { get; set; }

        public int MaxParticipants { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal EntryFee { get; set; }

        [Required]
        [MaxLength(20)]
        public TournamentStatus Status { get; set; } = TournamentStatus.OPEN;

        /// <summary>Quỹ giải thưởng chủ sân đặt trước (bị giữ tạm trong ví chủ sân khi tạo giải)</summary>
        [Column(TypeName = "decimal(18,2)")]
        public decimal PrizeFundAmount { get; set; }

        /// <summary>Số tiền thưởng đã trả cho người thắng từ quỹ</summary>
        [Column(TypeName = "decimal(18,2)")]
        public decimal PrizePaidAmount { get; set; }

        /// <summary>Thời điểm đã chuyển phí tham gia cho Ban tổ chức và trả lại phần quỹ thưởng chưa dùng</summary>
        public DateTimeOffset? SettledAt { get; set; }

        /// <summary>Phí nền tảng đã trừ trên lệ phí khi quyết toán (cùng % với đặt sân)</summary>
        [Column(TypeName = "decimal(18,2)")]
        public decimal PlatformFee { get; set; }

        /// <summary>Bảng đấu đội: số thành viên tối thiểu / tối đa của mỗi đội (null = theo cấu hình môn)</summary>
        public int? MinTeamSize { get; set; }
        public int? MaxTeamSize { get; set; }

        /// <summary>Admin khóa giải vi phạm: ẩn khỏi danh sách công khai, không nhận đăng ký</summary>
        public bool IsLocked { get; set; } = false;
        [MaxLength(500)]
        public string? LockReason { get; set; }

        public DateTimeOffset? CancelledAt { get; set; }
        /// <summary>Lần hủy này bị tính vi phạm của Ban tổ chức (tự hủy giải đã duyệt, đã có người đăng ký): dùng để đếm số lần hủy trong 60 ngày</summary>
        public DateTimeOffset? OrganizerCancelPenalizedAt { get; set; }
        [MaxLength(500)]
        public string? CancelReason { get; set; }

        /// <summary>Hạn Admin duyệt (24h từ lúc gửi form); quá hạn thì tự từ chối, trả ca, hoàn tiền thuê sân</summary>
        public DateTimeOffset? ApprovalDeadline { get; set; }
        /// <summary>Đã nhắc Ban tổ chức nhập kết quả (giải quá ngày kết thúc 24h mà chưa xong)</summary>
        public DateTimeOffset? OverdueRemindedAt { get; set; }
        /// <summary>Giải quá ngày kết thúc 48h mà chưa xong: chờ Admin chốt lệ phí (chuyển Ban tổ chức hay hoàn người chơi)</summary>
        public DateTimeOffset? AwaitingAdminSettlementAt { get; set; }

        public ICollection<TournamentPrize> Prizes { get; set; } = new List<TournamentPrize>();
        public ICollection<TournamentParticipant> Participants { get; set; } = new List<TournamentParticipant>();
    }

    /// <summary>Chế độ tự điều phối sân (Tournament.AutoRunMode)</summary>
    public static class AutoRunModes
    {
        public const string Auto = "AUTO";
        public const string Suggest = "SUGGEST";
        public const string Manual = "MANUAL";
    }

    public static class TournamentTiers
    {
        public const string Amateur = "AMATEUR";
        public const string SemiPro = "SEMI_PRO";
        public const string Pro = "PRO";
    }

    public static class TournamentPurposes
    {
        public const string Exchange = "EXCHANGE";
        public const string Commercial = "COMMERCIAL";
        public const string Development = "DEVELOPMENT";
        /// <summary>Nội bộ (vd giải công ty): không hiện công khai, chỉ tham gia qua lời mời của Ban tổ chức; Ban tổ chức được tự thi đấu</summary>
        public const string Internal = "INTERNAL";
    }

    /// <summary>Trạng thái duyệt yêu cầu tổ chức giải</summary>
    public static class TournamentApprovalStatuses
    {
        public const string Approved = "APPROVED";
        /// <summary>Chờ chủ sân đồng ý cho tổ chức tại cơ sở</summary>
        public const string PendingOwner = "PENDING_OWNER";
        /// <summary>Chủ sân đã đồng ý, chờ Admin duyệt công khai</summary>
        public const string PendingAdmin = "PENDING_ADMIN";
        public const string Rejected = "REJECTED";

        public static bool IsPending(string status) => status is PendingOwner or PendingAdmin;
    }
}
