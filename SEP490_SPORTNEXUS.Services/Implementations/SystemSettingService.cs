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

            var (error, rows, Current) = await CheckAsync(request.Values);
            if (error != null) return Fail(400, error);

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
            await using (var tx = await _context.Database.BeginTransactionAsync())
            {
                await _context.SaveChangesAsync();
                if (EloRules.RankKeys.Any(changed.ContainsKey)) await SyncSkillLevelsAsync(k => changed.TryGetValue(k, out var v) ? v : Current(k));
                await tx.CommitAsync();
            }
            foreach (var (key, value) in changed) RuntimeSettings.Apply(key, RuntimeSettings.Format(value));

            return new()
            {
                StatusCode = 200,
                Message = $"Đã cập nhật {changed.Count} cấu hình, áp dụng cho mọi thao tác từ bây giờ",
                Data = await BuildAsync()
            };
        }

        /// <summary>
        /// Kiểm tra bộ giá trị Admin muốn đặt: key có thật, đúng kiểu và khoảng, hợp với các key còn lại (ValidateCombination).
        /// Trả lỗi (null = hợp lệ), các dòng đang lưu và hàm đọc giá trị hiện tại
        /// </summary>
        private async Task<(string? Error, Dictionary<string, SystemSetting> Rows, Func<string, decimal> Current)> CheckAsync(Dictionary<string, decimal> values)
        {
            var rows = await _context.SystemSettings.Where(s => Keys.Contains(s.Key)).ToDictionaryAsync(s => s.Key);
            decimal Current(string key) =>
                rows.TryGetValue(key, out var row) && RuntimeSettings.TryParse(RuntimeSettings.ByKey[key], row.Value, out var v) ? v : RuntimeSettings.DefaultOf(key);

            foreach (var (key, value) in values)
            {
                if (!RuntimeSettings.ByKey.TryGetValue(key, out var def))
                    return ($"Không có cấu hình \"{key}\"", rows, Current);
                if (!RuntimeSettings.IsValid(def, value))
                    return ($"{def.Label}: giá trị phải {(def.IsInteger ? "là số nguyên " : "")}từ {RuntimeSettings.Format(def.Min)} đến {RuntimeSettings.Format(def.Max)} {def.Unit}", rows, Current);
            }
            return (RuntimeSettings.ValidateCombination(k => values.TryGetValue(k, out var v) ? v : Current(k)), rows, Current);
        }

        /// <summary>Đổi mốc hạng Elo: trình độ đang lưu trong hồ sơ môn (người đã có Elo) và của đội tính lại theo mốc mới (cùng cách với EloRules.LevelOf)</summary>
        private async Task SyncSkillLevelsAsync(Func<string, decimal> get)
        {
            int silver = (int)get(SettingKeys.EloRankSilver), gold = (int)get(SettingKeys.EloRankGold), platinum = (int)get(SettingKeys.EloRankPlatinum);
            await _context.Database.ExecuteSqlInterpolatedAsync($@"
                UPDATE ""UserSportProfiles"" p SET ""SkillLevel"" = l.""Level"", ""UpdatedAt"" = now()
                FROM (SELECT ""OwnerId"", ""SportCategoryId"", CASE WHEN ""Rating"" < {silver} THEN 'BEGINNER' WHEN ""Rating"" < {gold} THEN 'INTERMEDIATE' WHEN ""Rating"" < {platinum} THEN 'ADVANCED' ELSE 'PROFESSIONAL' END AS ""Level""
                      FROM ""SportRatings"" WHERE ""OwnerType"" = 'USER' AND ""RatingType"" = 'PERSONAL') l
                WHERE l.""OwnerId"" = p.""UserId"" AND l.""SportCategoryId"" = p.""SportCategoryId"" AND NOT p.""IsDeleted"" AND p.""SkillLevel"" <> l.""Level""");
            await _context.Database.ExecuteSqlInterpolatedAsync($@"
                UPDATE ""Teams"" t SET ""SkillLevel"" = l.""Level""
                FROM (SELECT ""OwnerId"", ""SportCategoryId"", CASE WHEN ""Rating"" < {silver} THEN 'BEGINNER' WHEN ""Rating"" < {gold} THEN 'INTERMEDIATE' WHEN ""Rating"" < {platinum} THEN 'ADVANCED' ELSE 'PROFESSIONAL' END AS ""Level""
                      FROM ""SportRatings"" WHERE ""OwnerType"" = 'TEAM' AND ""RatingType"" = 'TEAM') l
                WHERE l.""OwnerId"" = t.""Id"" AND l.""SportCategoryId"" = t.""SportCategoryId"" AND NOT t.""IsDeleted"" AND t.""SkillLevel"" IS DISTINCT FROM l.""Level""");
        }

        /// <summary>
        /// Xem trước khi lưu cấu hình Elo (không lưu gì): số người / đội ở từng hạng trước và sau, số người đổi hạng,
        /// và Elo cộng trừ của trận loại trực tiếp theo mức chênh lệch. Không gửi giá trị nào = số liệu hiện tại
        /// </summary>
        public async Task<ApiResponse<EloPreviewResponse?>> PreviewEloAsync(UpdateSystemSettingsRequest? request)
        {
            var values = request?.Values ?? new();
            var other = values.Keys.FirstOrDefault(k => RuntimeSettings.ByKey.TryGetValue(k, out var d) && d.Group != RuntimeSettings.GroupElo);
            if (other != null) return new() { StatusCode = 400, Message = $"\"{RuntimeSettings.ByKey[other].Label}\" không thuộc nhóm Elo và trình độ" };
            var (error, _, current) = await CheckAsync(values);
            if (error != null) return new() { StatusCode = 400, Message = error };
            decimal Next(string key) => values.TryGetValue(key, out var v) ? v : current(key);

            var ratings = await _context.SportRatings.AsNoTracking().Where(r => r.RatingType == EloRules.Personal || r.RatingType == EloRules.Team)
                .GroupBy(r => new { r.RatingType, r.Rating }).Select(g => new { g.Key.RatingType, g.Key.Rating, Count = g.Count() }).ToListAsync();
            var ranked = ratings.Select(r => (Team: r.RatingType == EloRules.Team, r.Count, Before: EloRules.RankIndex(r.Rating, current), After: EloRules.RankIndex(r.Rating, Next))).ToList();
            int Count(bool team, Func<(bool Team, int Count, int Before, int After), bool> match) => ranked.Where(r => r.Team == team && match(r)).Sum(r => r.Count);

            int k = (int)Next(SettingKeys.EloKMatch);
            return new()
            {
                StatusCode = 200, Message = "Success",
                Data = new EloPreviewResponse
                {
                    Ranks = EloRules.RankNames.Select((name, i) => new EloRankPreviewResponse
                    {
                        Rank = name, From = i == 0 ? 0 : (int)Next(EloRules.RankKeys[i - 1]),
                        PlayersBefore = Count(false, r => r.Before == i), PlayersAfter = Count(false, r => r.After == i),
                        TeamsBefore = Count(true, r => r.Before == i), TeamsAfter = Count(true, r => r.After == i)
                    }).ToList(),
                    PlayersChanged = Count(false, r => r.Before != r.After), TeamsChanged = Count(true, r => r.Before != r.After),
                    Samples = new[] { 0, 100, 200, 300, 400 }.Select(gap =>
                    {
                        double favorite = EloRules.Expected(gap, 0, Next(SettingKeys.EloScale));
                        return new EloSampleResponse
                        {
                            Gap = gap, FavoriteWinPercent = (int)Math.Round(100 * favorite),
                            FavoriteWinDelta = EloRules.Delta(k, favorite), UnderdogWinDelta = EloRules.Delta(k, 1 - favorite)
                        };
                    }).ToList()
                }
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
