using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.RequestModel
{
    public class AddTournamentStaffRequest
    {
        public string FullName { get; set; } = null!;
        public string Phone { get; set; } = null!;
        /// <summary>REFEREE | SCORER | OTHER</summary>
        public string Role { get; set; } = null!;
        /// <summary>Tài khoản SportNexus của người này (không bắt buộc): có thì được nhập tỉ số tới khi giải kết thúc</summary>
        public Guid? AccountId { get; set; }
        public string? Note { get; set; }
    }

    public class SetMatchOfficialsRequest
    {
        /// <summary>Danh sách trọng tài (TournamentStaff, vai trò REFEREE) cho trận; rỗng = bỏ phân công</summary>
        public List<Guid> StaffIds { get; set; } = new();
    }
}
