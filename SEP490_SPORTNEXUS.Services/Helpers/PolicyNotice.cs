using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.System;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using System;
using System.Globalization;
using System.Linq;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>
    /// Báo mọi tài khoản khi Admin đổi chính sách hoạt động (môn thể thao, thể thức thi đấu, quy tắc trong cấu hình hệ thống, văn bản chính sách).
    /// Chỉ thêm 1 đợt thông báo vào context, lưu cùng SaveChanges của luồng gọi: thay đổi không lưu được thì cũng không có thông báo.
    /// NotificationBroadcastWorker gửi ở lượt quét kế tiếp; đợt nằm trong lịch sử thông báo nên Admin thu hồi được
    /// </summary>
    public static class PolicyNotice
    {
        public const string Title = "Cập nhật chính sách hoạt động";
        private const int MaxListedSettings = 5;
        private static readonly NumberFormatInfo Vn = new() { NumberGroupSeparator = ".", NumberDecimalSeparator = "," };

        /// <summary>adminId = null (không rõ người đổi) thì bỏ qua, vì đợt thông báo phải có người tạo. policyId: văn bản mở ra khi bấm thông báo</summary>
        public static void Add(ApplicationDbContext context, Guid? adminId, string body, Guid? policyId = null)
        {
            if (adminId == null) return;
            var now = DateTimeOffset.UtcNow;
            context.NotificationBroadcasts.Add(new NotificationBroadcast
            {
                Id = Guid.NewGuid(), Title = Title, Body = body, Target = NotificationBroadcast.TargetEveryone,
                ReferenceType = policyId == null ? null : NotificationReferenceTypes.Policy, ReferenceId = policyId,
                Status = "SCHEDULED", ScheduledAt = now, CreatedById = adminId.Value, CreatedAt = now
            });
        }

        /// <summary>Các quy tắc trong RuntimeSettings vừa đổi giá trị; không có giá trị nào khác đi thì không báo, quy tắc nội bộ (IsPublic = false) cũng không báo</summary>
        public static void AddSettings(ApplicationDbContext context, Guid adminId, params (string Key, decimal Old, decimal New)[] settings)
        {
            var lines = settings.Where(s => s.Old != s.New && RuntimeSettings.ByKey[s.Key].IsPublic).Select(s =>
            {
                var def = RuntimeSettings.ByKey[s.Key];
                var unit = def.Unit == "%" ? "%" : " " + def.Unit;
                return $"\n• {RuntimeSettings.GroupLabels[def.Group]} - {def.Label}: {Number(s.Old)}{unit} → {Number(s.New)}{unit}";
            }).ToList();
            if (lines.Count == 0) return;
            var more = lines.Count > MaxListedSettings ? $"\n• và {lines.Count - MaxListedSettings} thay đổi khác" : "";
            Add(context, adminId, "Quy tắc vừa thay đổi, áp dụng từ bây giờ:" + string.Concat(lines.Take(MaxListedSettings)) + more);
        }

        private static string Number(decimal v) => v.ToString("#,0.##", Vn);
    }
}
