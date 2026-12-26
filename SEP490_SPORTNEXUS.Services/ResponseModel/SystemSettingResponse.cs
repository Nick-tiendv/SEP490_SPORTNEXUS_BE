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
}
