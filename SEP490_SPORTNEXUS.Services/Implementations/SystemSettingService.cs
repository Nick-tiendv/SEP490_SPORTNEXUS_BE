using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Màn hình cấu hình hệ thống của Admin: mọi quy tắc trong RuntimeSettings.Definitions, gom theo nhóm.
    /// Lưu xong áp dụng ngay cho mọi thao tác sau đó; mỗi lần lưu ghi AuditLogs (giá trị cũ / mới của các key đổi)
    /// </summary>
    public class SystemSettingService : ISystemSettingService
    {
        public const string UpdateAction = "UPDATE_SYSTEM_SETTINGS";
        private static readonly string[] Keys = RuntimeSettings.Definitions.Select(d => d.Key).ToArray();

        private readonly ApplicationDbContext _context;

        public SystemSettingService(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<ApiResponse<List<SystemSettingGroupResponse>?>> GetAllAsync() =>
            new() { StatusCode = 200, Message = "Lấy cấu hình hệ thống thành công", Data = await BuildAsync() };

        public ApiResponse<Dictionary<string, decimal>> GetPublicRules() =>
            new() { StatusCode = 200, Message = "Lấy quy tắc hệ thống thành công", Data = RuntimeSettings.Definitions.Where(d => d.IsPublic).ToDictionary(d => d.Key, d => RuntimeSettings.Get(d.Key)) };

        public async Task<ApiResponse<List<SystemSettingGroupResponse>?>> UpdateAsync(Guid adminId, UpdateSystemSettingsRequest? request)
        {
            if (request?.Values == null || request.Values.Count == 0)
                return Fail(400, "Vui lòng gửi ít nhất một giá trị cần đổi (values: { key: giá trị })");

            foreach (var (key, value) in request.Values)
            {
                if (!RuntimeSettings.ByKey.TryGetValue(key, out var def))
                    return Fail(400, $"Không có cấu hình \"{key}\"");
                if (!RuntimeSettings.IsValid(def, value))
                    return Fail(400, $"{def.Label}: giá trị phải {(def.IsInteger ? "là số nguyên " : "")}từ {RuntimeSettings.Format(def.Min)} đến {RuntimeSettings.Format(def.Max)} {def.Unit}");
            }

            var rows = await _context.SystemSettings.Where(s => Keys.Contains(s.Key)).ToDictionaryAsync(s => s.Key);
            decimal Current(string key) =>
                rows.TryGetValue(key, out var row) && RuntimeSettings.TryParse(RuntimeSettings.ByKey[key], row.Value, out var v) ? v : RuntimeSettings.DefaultOf(key);

            var combinationError = RuntimeSettings.ValidateCombination(k => request.Values.TryGetValue(k, out var v) ? v : Current(k));
            if (combinationError != null) return Fail(400, combinationError);

            var changed = request.Values.Where(kv => kv.Value != Current(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value);
            if (changed.Count == 0) return new() { StatusCode = 200, Message = "Không có giá trị nào thay đổi", Data = await BuildAsync() };

            AuditTrail.Add(_context, adminId, UpdateAction, "SystemSettings",
                changed.ToDictionary(kv => kv.Key, kv => Current(kv.Key)), changed);
            PolicyNotice.AddSettings(_context, adminId, changed.Select(kv => (kv.Key, Current(kv.Key), kv.Value)).ToArray());
            var now = DateTimeOffset.UtcNow;
            foreach (var (key, value) in changed)
            {
                if (!rows.TryGetValue(key, out var row))
                {
                    row = new SystemSetting { Key = key };
                    _context.SystemSettings.Add(row);
                }
                row.Value = RuntimeSettings.Format(value);
                row.UpdatedAt = now;
                row.UpdatedById = adminId;
            }
            await _context.SaveChangesAsync();
            foreach (var (key, value) in changed) RuntimeSettings.Apply(key, RuntimeSettings.Format(value));

            return new()
            {
                StatusCode = 200,
                Message = $"Đã cập nhật {changed.Count} cấu hình, áp dụng cho mọi thao tác từ bây giờ",
                Data = await BuildAsync()
            };
        }

        private async Task<List<SystemSettingGroupResponse>> BuildAsync()
        {
            var rows = await _context.SystemSettings.AsNoTracking().Where(s => Keys.Contains(s.Key)).ToDictionaryAsync(s => s.Key);
            return RuntimeSettings.Definitions.GroupBy(d => d.Group).Select(g => new SystemSettingGroupResponse
            {
                Group = g.Key,
                GroupLabel = RuntimeSettings.GroupLabels[g.Key],
                Items = g.Select(d =>
                {
                    rows.TryGetValue(d.Key, out var row);
                    var stored = row != null && RuntimeSettings.TryParse(d, row.Value, out var v) ? v : (decimal?)null;
                    return new SystemSettingItemResponse
                    {
                        Key = d.Key, Label = d.Label, Unit = d.Unit,
                        Value = stored ?? RuntimeSettings.DefaultOf(d.Key), DefaultValue = RuntimeSettings.DefaultOf(d.Key),
                        Min = d.Min, Max = d.Max, IsInteger = d.IsInteger, IsPublic = d.IsPublic,
                        UpdatedAt = stored.HasValue ? row!.UpdatedAt : null, UpdatedById = stored.HasValue ? row!.UpdatedById : null
                    };
                }).ToList()
            }).ToList();
        }

        private static ApiResponse<List<SystemSettingGroupResponse>?> Fail(int status, string message) =>
            new() { StatusCode = status, Message = message, Data = null };
    }
}
