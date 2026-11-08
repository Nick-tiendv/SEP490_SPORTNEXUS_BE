using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace SEP490_SPORTNEXUS_BE.Services.RequestModel
{
    public class CreateTeamRequest
    {
        [MaxLength(100, ErrorMessage = "Tên đội tối đa 100 ký tự.")]
        public string Name { get; set; } = null!;

        [MaxLength(1000, ErrorMessage = "Mô tả tối đa 1000 ký tự.")]
        public string? Description { get; set; }
        public string? LogoUrl { get; set; }
        /// <summary>Môn của đội (bắt buộc): đội chỉ đăng ký được giải của môn này</summary>
        public Guid SportCategoryId { get; set; }
        /// <summary>Không dùng nữa (bỏ qua): trình độ / Elo đội = trung bình Elo cá nhân của thành viên</summary>
        public string? SkillLevel { get; set; }
        /// <summary>Những người này sẽ nhận LỜI MỜI vào đội (phải chấp nhận mới trở thành thành viên)</summary>
        public List<Guid>? MemberAccountIds { get; set; }
        /// <summary>Mời theo số điện thoại (tương tự MemberAccountIds)</summary>
        public List<string>? MemberPhones { get; set; }
    }

    public class UpdateTeamRequest
    {
        [MaxLength(100, ErrorMessage = "Tên đội tối đa 100 ký tự.")]
        public string? Name { get; set; }

        [MaxLength(1000, ErrorMessage = "Mô tả tối đa 1000 ký tự.")]
        public string? Description { get; set; }

        public string? LogoUrl { get; set; }

        /// <summary>Môn của đội; chỉ khai được khi đội chưa có môn (đội tạo trước khi bắt buộc khai môn)</summary>
        public Guid? SportCategoryId { get; set; }
        /// <summary>Không dùng nữa (bỏ qua): trình độ / Elo đội = trung bình Elo cá nhân của thành viên</summary>
        public string? SkillLevel { get; set; }
    }

    public class TransferCaptainRequest
    {
        [Required(ErrorMessage = "Vui lòng chọn thành viên nhận quyền đội trưởng.")]
        public Guid NewCaptainId { get; set; }
    }

    public class AdminTeamFilterRequest
    {
        /// <summary>Tìm theo tên đội, tên / SĐT đội trưởng</summary>
        public string? Keyword { get; set; }
        public Guid? CaptainId { get; set; }
        /// <summary>all (mặc định, gồm cả đội đã giải tán) | active | locked | disbanded</summary>
        public string? Status { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 20;
    }

    public class LockTeamRequest
    {
        [Required(ErrorMessage = "Vui lòng nhập lý do khóa đội.")]
        [MaxLength(500, ErrorMessage = "Lý do tối đa 500 ký tự.")]
        public string Reason { get; set; } = null!;
    }

    public class AdminDisbandTeamRequest
    {
        [MaxLength(500, ErrorMessage = "Lý do tối đa 500 ký tự.")]
        public string? Reason { get; set; }
    }

    public class CreateTeamInvitationRequest
    {
        /// <summary>Mời theo AccountId hoặc số điện thoại</summary>
        public Guid? AccountId { get; set; }
        public string? Phone { get; set; }

        [MaxLength(500, ErrorMessage = "Lời nhắn tối đa 500 ký tự.")]
        public string? Message { get; set; }
    }
}

