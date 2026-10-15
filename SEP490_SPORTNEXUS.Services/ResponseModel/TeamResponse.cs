using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    public class TeamResponse
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = null!;
        public string? Description { get; set; }
        public string? LogoUrl { get; set; }
        public Guid CreatedById { get; set; }
        public string? CreatedByName { get; set; }
        public DateTimeOffset CreateAt { get; set; }
        public int TotalMembers => Members.Count;
        public List<TeamMemberResponse> Members { get; set; } = new();
    }

    public class TeamMemberResponse
    {
        public Guid AccountId { get; set; }
        public string FullName { get; set; } = null!;
        public string? Phone { get; set; }
        public string? AvatarUrl { get; set; }
        public DateTimeOffset JoinedAt { get; set; }
    }
}

