using System;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    public class PolicyDocumentResponse
    {
        public Guid Id { get; set; }
        /// <summary>TERMS | PRIVACY | OTHER</summary>
        public string Type { get; set; } = null!;
        public string Title { get; set; } = null!;
        public string FileUrl { get; set; } = null!;
        public DateTimeOffset UpdatedAt { get; set; }
    }
}
