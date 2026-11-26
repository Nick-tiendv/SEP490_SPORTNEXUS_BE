namespace SEP490_SPORTNEXUS_BE.Repositories.Enums
{
    public enum ReportTargetType
    {
        BOOKING,
        FACILITY,
        USER,
        COMMUNITY_POST,
        /// <summary>Bình luận trong bài viết cộng đồng (TargetObjectId = id bình luận)</summary>
        POST_COMMENT,
        /// <summary>Kết quả trận đấu giải (TargetObjectId = id trận)</summary>
        MATCH,
        /// <summary>Chủ sân báo cáo đánh giá cơ sở sai sự thật / xúc phạm (TargetObjectId = id đánh giá)</summary>
        FACILITY_REVIEW
    }

    public enum ReportStatus
    {
        PENDING,
        OWNER_RESPONDED,
        RESOLVED_REFUNDED,
        RESOLVED_NO_REFUND,
        REJECTED,
        WITHDRAWN
    }
}

