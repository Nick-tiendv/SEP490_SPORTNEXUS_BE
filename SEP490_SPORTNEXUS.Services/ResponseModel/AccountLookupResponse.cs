using System;
using System.Collections.Generic;
using System.Text;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    public class AccountLookupResponse
    {
        public Guid Id { get; set; }
        public string FullName { get; set; } = default!;
        public string? AvatarUrl { get; set; }
        public string PhoneMasked { get; set; } = default!;
    }
}

