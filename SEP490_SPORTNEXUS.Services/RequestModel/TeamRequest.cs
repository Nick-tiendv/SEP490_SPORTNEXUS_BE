using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.RequestModel
{
    public class CreateTeamRequest
    {
        public string Name { get; set; } = null!;
        public string? Description { get; set; }
        public string? LogoUrl { get; set; }
        public List<Guid>? MemberAccountIds { get; set; }
        public List<string>? MemberPhones { get; set; }
    }

    public class AddTeamMemberRequest
    {
        public Guid? AccountId { get; set; }
        public string? Phone { get; set; }
    }
}

