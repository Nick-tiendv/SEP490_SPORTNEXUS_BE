using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace SEP490_SPORTNEXUS_BE.Services.RequestModel
{
    public class CreateTeamRequest
    {
        public string Name { get; set; } = null!;
        public string? Description { get; set; }
        public string? LogoUrl { get; set; }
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
    }

    public class TransferCaptainRequest
    {
        [Required(ErrorMessage = "Vui lòng chọn thành viên nhận quyền đội trưởng.")]
        public Guid NewCaptainId { get; set; }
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

