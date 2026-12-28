using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    /// <summary>Một nhóm quy tắc trên màn hình cấu hình hệ thống của Admin</summary>
    public class SystemSettingGroupResponse
    {
        public string Group { get; set; } = null!;
        public string GroupLabel { get; set; } = null!;
        public List<SystemSettingItemResponse> Items { get; set; } = new();
    }

    public class SystemSettingItemResponse
    {
        public string Key { get; set; } = null!;
        public string Label { get; set; } = null!;
        /// <summary>phút | giờ | ngày | giây | h (giờ trong ngày) | % | Điểm (tiền) | điểm (Fair Play) | Elo | ca | trận | người...</summary>
        public string Unit { get; set; } = null!;
        /// <summary>Giá trị đang áp dụng</summary>
        public decimal Value { get; set; }
        /// <summary>Giá trị mặc định khi Admin chưa đặt (appsettings hoặc mặc định hệ thống)</summary>
        public decimal DefaultValue { get; set; }
        public decimal Min { get; set; }
        public decimal Max { get; set; }
        /// <summary>true = chỉ nhận số nguyên</summary>
        public bool IsInteger { get; set; }
        /// <summary>true = đổi giá trị sẽ gửi thông báo tới mọi tài khoản và có trong GET /api/v1/master-data/rules</summary>
        public bool IsPublic { get; set; }
        /// <summary>null = chưa từng chỉnh (đang dùng mặc định)</summary>
        public DateTimeOffset? UpdatedAt { get; set; }
        public Guid? UpdatedById { get; set; }
    }

    /// <summary>Ảnh hưởng của cấu hình Elo Admin định lưu</summary>
    public class EloPreviewResponse
    {
        /// <summary>Từ hạng thấp tới cao. "Before" = theo cấu hình đang áp dụng, "After" = theo giá trị vừa gửi</summary>
        public List<EloRankPreviewResponse> Ranks { get; set; } = new();
        /// <summary>Số Elo cá nhân / Elo đội sẽ đổi hạng (1 người chơi nhiều môn tính mỗi môn 1 lần)</summary>
        public int PlayersChanged { get; set; }
        public int TeamsChanged { get; set; }
        /// <summary>Trận loại trực tiếp, cả 2 bên đã hết giai đoạn tạm tính, theo mức chênh Elo</summary>
        public List<EloSampleResponse> Samples { get; set; } = new();
    }

    public class EloRankPreviewResponse
    {
        public string Rank { get; set; } = null!;
        /// <summary>Elo bắt đầu của hạng (giá trị vừa gửi)</summary>
        public int From { get; set; }
        public int PlayersBefore { get; set; }
        public int PlayersAfter { get; set; }
        public int TeamsBefore { get; set; }
        public int TeamsAfter { get; set; }
    }

    public class EloSampleResponse
    {
        /// <summary>Bên mạnh hơn bên kia bao nhiêu Elo</summary>
        public int Gap { get; set; }
        public int FavoriteWinPercent { get; set; }
        /// <summary>Bên mạnh thắng: được cộng (bên kia bị trừ cùng số)</summary>
        public int FavoriteWinDelta { get; set; }
        /// <summary>Bên yếu thắng: được cộng (bên kia bị trừ cùng số)</summary>
        public int UnderdogWinDelta { get; set; }
    }
}
