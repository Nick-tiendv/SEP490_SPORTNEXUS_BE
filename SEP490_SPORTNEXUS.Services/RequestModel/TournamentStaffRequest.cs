using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.RequestModel
{
    public class AddTournamentStaffRequest
    {
        /// <summary>Bỏ trống khi truyền tài khoản (accountId / usernameOrEmail): lấy theo tài khoản</summary>
        public string? FullName { get; set; }
        /// <summary>Bỏ trống khi truyền tài khoản: lấy theo tài khoản</summary>
        public string? Phone { get; set; }
        /// <summary>REFEREE | SCORER | OTHER</summary>
        public string Role { get; set; } = null!;
        /// <summary>Tài khoản SportNexus của người này (không bắt buộc): có thì được nhập tỉ số tới khi giải kết thúc</summary>
        public Guid? AccountId { get; set; }
        /// <summary>Tìm tài khoản có sẵn theo username hoặc email (thay cho accountId)</summary>
        public string? UsernameOrEmail { get; set; }
        public string? Note { get; set; }
    }

    public class SetMatchOfficialsRequest
    {
        /// <summary>Danh sách trọng tài (TournamentStaff, vai trò REFEREE) cho trận; rỗng = bỏ phân công</summary>
        public List<Guid> StaffIds { get; set; } = new();
    }
}
