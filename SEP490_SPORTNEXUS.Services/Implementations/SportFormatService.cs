using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.MasterData;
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
    /// Thể thức thi đấu theo môn: Admin thêm / sửa / xóa, mọi người xem; Ban tổ chức chỉ chọn khi tạo giải.
    /// Giải đã tạo giữ bản chụp thể thức nên sửa / xóa ở đây không đổi luật giải cũ
    /// </summary>
    public class SportFormatService : ISportFormatService
    {
        private const string Table = "SportFormats";
        private readonly ApplicationDbContext _context;

        public SportFormatService(ApplicationDbContext context)
        {
            _context = context;
        }

        private static ApiResponse<T> Res<T>(int code, string message, T data = default!) => new() { StatusCode = code, Message = message, Data = data };

        private async Task<SportCategory?> SportAsync(Guid sportId) =>
            await _context.SportCategories.AsNoTracking().FirstOrDefaultAsync(c => c.Id == sportId && !c.IsDeleted);

        private static SportFormatResponse ToResponse(SportFormat f, SportCategory sport) => ToResponse(f, sport.Name, sport.ScoringRule);

        /// <summary>
        /// Thể thức của nhiều môn một lần (gắn vào danh sách môn): sports = (id, tên, luật tính điểm Admin chọn - null = tự nhận theo tên).
        /// includeInactive = false: chỉ thể thức đang dùng và hợp lệ; true (Admin): cả thể thức ẩn / lỗi
        /// </summary>
        internal static async Task<Dictionary<Guid, List<SportFormatResponse>>> BySportAsync(ApplicationDbContext context,
            IReadOnlyCollection<(Guid Id, string Name, string? ScoringRule)> sports, bool includeInactive)
        {
            var ids = sports.Select(s => s.Id).ToList();
            var formats = await context.SportFormats.AsNoTracking()
                .Where(f => ids.Contains(f.SportCategoryId) && !f.IsDeleted && (includeInactive || f.IsActive))
                .OrderByDescending(f => f.IsDefault).ThenBy(f => f.DisplayOrder).ThenBy(f => f.Name).ToListAsync();
            return sports.ToDictionary(s => s.Id, s => formats.Where(f => f.SportCategoryId == s.Id)
                .Select(f => ToResponse(f, s.Name, s.ScoringRule))
                .Where(r => includeInactive || r.ConfigError == null).ToList());
        }

        private static SportFormatResponse ToResponse(SportFormat f, string sportName, string? scoringRule)
        {
            var rule = SportScoringRules.EffectiveRule(scoringRule, sportName);
            var legacy = SportScoringRules.Resolve(scoringRule, sportName);
            var s = SportFormatRules.Snapshot(f, sportName, rule, legacy);
            var configError = SportFormatRules.Validate(f, legacy);
            return new SportFormatResponse
            {
                Id = s.Id, Name = s.Name, Description = s.Description, SportName = s.SportName, ScoringRule = s.ScoringRule, ScoringMode = s.ScoringMode,
                PeriodLabel = s.PeriodLabel, PlayersPerSide = s.PlayersPerSide, SetsToWin = s.SetsToWin, PointsToWin = s.PointsToWin,
                DecidingSetPoints = s.DecidingSetPoints, WinByTwo = s.WinByTwo, PointCap = s.PointCap, RegularPeriods = s.RegularPeriods,
                ExtraTimePeriods = s.ExtraTimePeriods, ExtraTimeMinutes = s.ExtraTimeMinutes, PenaltyShootout = s.PenaltyShootout,
                AllowDrawInGroupStage = s.AllowDrawInGroupStage, MaxPointsPerPeriod = s.MaxPointsPerPeriod, WinPoints = s.WinPoints, DrawPoints = s.DrawPoints,
                PeriodMinutes = s.PeriodMinutes, BreakBetweenPeriodsMinutes = s.BreakBetweenPeriodsMinutes, MaxStoppageMinutes = s.MaxStoppageMinutes,
                MinPlayersPresent = s.MinPlayersPresent, CheckInOpenBeforeMinutes = s.CheckInOpenBeforeMinutes, NoShowWaitMinutes = s.NoShowWaitMinutes,
                EstimatedMatchMinutes = s.EstimatedMatchMinutes, Summary = s.Summary,
                SportCategoryId = f.SportCategoryId, IsDefault = f.IsDefault, IsActive = f.IsActive, DisplayOrder = f.DisplayOrder,
                Scoring = configError == null ? SportScoringRules.Limits(SportFormatRules.ToProfile(s, legacy)) : null, ConfigError = configError, CreatedAt = f.CreatedAt, UpdatedAt = f.UpdatedAt
            };
        }

        private static object Audit(SportFormat f) => new
        {
            f.Id, f.SportCategoryId, f.Name, f.IsDefault, f.IsActive, f.PlayersPerSide, f.SetsToWin, f.PointsToWin, f.DecidingSetPoints, f.WinByTwo, f.PointCap,
            f.RegularPeriods, f.ExtraTimePeriods, f.ExtraTimeMinutes, f.PenaltyShootout, f.AllowDrawInGroupStage, f.MaxPointsPerPeriod, f.WinPoints, f.DrawPoints,
            f.PeriodMinutes, f.BreakBetweenPeriodsMinutes, f.MaxStoppageMinutes, f.MinPlayersPresent, f.CheckInOpenBeforeMinutes, f.NoShowWaitMinutes
        };

        private static void Copy(SportFormatRequest r, SportFormat f)
        {
            f.Name = r.Name?.Trim() ?? ""; f.Description = string.IsNullOrWhiteSpace(r.Description) ? null : r.Description.Trim();
            f.IsDefault = r.IsDefault; f.IsActive = r.IsActive; f.DisplayOrder = r.DisplayOrder; f.PlayersPerSide = r.PlayersPerSide;
            f.SetsToWin = r.SetsToWin; f.PointsToWin = r.PointsToWin; f.DecidingSetPoints = r.DecidingSetPoints; f.WinByTwo = r.WinByTwo; f.PointCap = r.PointCap;
            f.RegularPeriods = r.RegularPeriods; f.ExtraTimePeriods = r.ExtraTimePeriods; f.ExtraTimeMinutes = r.ExtraTimeMinutes; f.PenaltyShootout = r.PenaltyShootout;
            f.AllowDrawInGroupStage = r.AllowDrawInGroupStage; f.MaxPointsPerPeriod = r.MaxPointsPerPeriod; f.WinPoints = r.WinPoints; f.DrawPoints = r.DrawPoints;
            f.PeriodMinutes = r.PeriodMinutes; f.BreakBetweenPeriodsMinutes = r.BreakBetweenPeriodsMinutes; f.MaxStoppageMinutes = r.MaxStoppageMinutes;
            f.MinPlayersPresent = r.MinPlayersPresent; f.CheckInOpenBeforeMinutes = r.CheckInOpenBeforeMinutes; f.NoShowWaitMinutes = r.NoShowWaitMinutes;
            // Thể thức mặc định phải chọn được
            if (f.IsDefault) f.IsActive = true;
        }

        /// <summary>Báo mọi tài khoản khi thể thức người dùng chọn được thay đổi; thể thức đang ẩn thì không báo</summary>
        private void Notify(Guid? adminId, SportFormat f, SportCategory sport, bool wasActive, bool changed)
        {
            var name = $"\"{f.Name}\" của môn {sport.Name}";
            if (!wasActive && f.IsActive) PolicyNotice.Add(_context, adminId, $"Có thể thức thi đấu mới {name}: {ToResponse(f, sport).Summary}.");
            else if (wasActive && !f.IsActive) PolicyNotice.Add(_context, adminId, $"Thể thức {name} không còn dùng cho giải mới. Giải đã tạo vẫn giữ luật cũ.");
            else if (f.IsActive && changed) PolicyNotice.Add(_context, adminId, $"Thể thức {name} vừa cập nhật: {ToResponse(f, sport).Summary}. Giải đã tạo vẫn giữ luật cũ.");
        }

        /// <summary>Lỗi hợp lệ của thể thức (theo môn), trùng tên trong môn, null = hợp lệ</summary>
        private async Task<string?> CheckAsync(SportFormat f, SportCategory sport)
        {
            var error = SportFormatRules.Validate(f, SportScoringRules.Resolve(sport.ScoringRule, sport.Name));
            if (error != null) return error;
            if (f.PlayersPerSide > 2 && SportTypes.Effective(sport.SportType, sport.ScoringRule, sport.Name) == SportTypes.Racket)
                return $"{sport.Name} là môn vợt, chỉ thi đấu đơn (1 người) hoặc đôi (2 người) mỗi bên";
            var name = f.Name.ToLower();
            if (await _context.SportFormats.AnyAsync(x => x.SportCategoryId == sport.Id && x.Id != f.Id && !x.IsDeleted && x.Name.ToLower() == name))
                return $"Môn {sport.Name} đã có thể thức \"{f.Name}\"";
            return null;
        }

        /// <summary>Đặt f làm mặc định thì bỏ mặc định các thể thức khác của môn</summary>
        private async Task ClearOtherDefaultsAsync(SportFormat f)
        {
            if (!f.IsDefault) return;
            var others = await _context.SportFormats.Where(x => x.SportCategoryId == f.SportCategoryId && x.Id != f.Id && x.IsDefault).ToListAsync();
            foreach (var o in others) o.IsDefault = false;
        }

        public async Task<ApiResponse<IEnumerable<SportFormatResponse>>> GetFormatsAsync(Guid sportId, bool includeInactive)
        {
            var sport = await SportAsync(sportId);
            if (sport == null) return Res<IEnumerable<SportFormatResponse>>(404, "Không tìm thấy môn thể thao", new List<SportFormatResponse>());
            // Người xem chỉ thấy thể thức hợp lệ; Admin thấy cả thể thức lỗi (ConfigError) để sửa
            var data = (await BySportAsync(_context, new[] { (sport.Id, sport.Name, sport.ScoringRule) }, includeInactive))[sport.Id];
            return Res<IEnumerable<SportFormatResponse>>(200, data.Count == 0 ? $"Môn {sport.Name} chưa có thể thức thi đấu" : "Success", data);
        }

        public async Task<ApiResponse<SportFormatResponse?>> CreateAsync(Guid sportId, SportFormatRequest request, Guid? adminId)
        {
            if (request == null) return Res<SportFormatResponse?>(400, "Thiếu thông tin thể thức", null);
            var sport = await SportAsync(sportId);
            if (sport == null) return Res<SportFormatResponse?>(404, "Không tìm thấy môn thể thao", null);
            var f = new SportFormat { Id = Guid.NewGuid(), SportCategoryId = sportId };
            Copy(request, f);
            // Thể thức đầu tiên của môn tự thành mặc định
            if (!await _context.SportFormats.AnyAsync(x => x.SportCategoryId == sportId && !x.IsDeleted && x.IsActive)) { f.IsDefault = true; f.IsActive = true; }
            var error = await CheckAsync(f, sport);
            if (error != null) return Res<SportFormatResponse?>(400, error, null);
            await ClearOtherDefaultsAsync(f);
            _context.SportFormats.Add(f);
            AuditTrail.Add(_context, adminId, AuditTrail.CreateSportFormat, Table, null, Audit(f));
            Notify(adminId, f, sport, wasActive: false, changed: true);
            await _context.SaveChangesAsync();
            return Res<SportFormatResponse?>(201, $"Đã thêm thể thức \"{f.Name}\" cho môn {sport.Name}", ToResponse(f, sport));
        }

        public async Task<ApiResponse<SportFormatResponse?>> UpdateAsync(Guid sportId, Guid formatId, SportFormatRequest request, Guid? adminId)
        {
            if (request == null) return Res<SportFormatResponse?>(400, "Thiếu thông tin thể thức", null);
            var sport = await SportAsync(sportId);
            if (sport == null) return Res<SportFormatResponse?>(404, "Không tìm thấy môn thể thao", null);
            var f = await _context.SportFormats.FirstOrDefaultAsync(x => x.Id == formatId && x.SportCategoryId == sportId && !x.IsDeleted);
            if (f == null) return Res<SportFormatResponse?>(404, "Không tìm thấy thể thức", null);
            bool wasDefault = f.IsDefault, wasActive = f.IsActive;
            var old = Audit(f);
            Copy(request, f);
            if (wasDefault && !f.IsDefault)
                return Res<SportFormatResponse?>(400, "Môn cần 1 thể thức mặc định: hãy đặt thể thức khác làm mặc định thay vì bỏ mặc định thể thức này", null);
            var error = await CheckAsync(f, sport);
            if (error != null) return Res<SportFormatResponse?>(400, error, null);
            await ClearOtherDefaultsAsync(f);
            f.UpdatedAt = DateTimeOffset.UtcNow;
            AuditTrail.Add(_context, adminId, AuditTrail.UpdateSportFormat, Table, old, Audit(f));
            Notify(adminId, f, sport, wasActive, changed: !old.Equals(Audit(f)));
            await _context.SaveChangesAsync();
            return Res<SportFormatResponse?>(200, $"Đã cập nhật thể thức \"{f.Name}\". Giải đã tạo vẫn giữ luật lúc tạo, giải mới áp dụng luật mới", ToResponse(f, sport));
        }

        public async Task<ApiResponse<object?>> DeleteAsync(Guid sportId, Guid formatId, Guid? adminId)
        {
            var f = await _context.SportFormats.FirstOrDefaultAsync(x => x.Id == formatId && x.SportCategoryId == sportId && !x.IsDeleted);
            if (f == null) return Res<object?>(404, "Không tìm thấy thể thức", null);
            if (f.IsDefault && await _context.SportFormats.AnyAsync(x => x.SportCategoryId == sportId && x.Id != f.Id && !x.IsDeleted && x.IsActive))
                return Res<object?>(400, "Đây là thể thức mặc định của môn: hãy đặt thể thức khác làm mặc định trước khi xóa", null);
            bool wasActive = f.IsActive;
            f.IsDeleted = true; f.IsDefault = false; f.IsActive = false; f.UpdatedAt = DateTimeOffset.UtcNow;
            AuditTrail.Add(_context, adminId, AuditTrail.DeleteSportFormat, Table, Audit(f), null);
            if (await SportAsync(sportId) is { } sport) Notify(adminId, f, sport, wasActive, changed: true);
            await _context.SaveChangesAsync();
            return Res<object?>(200, $"Đã xóa thể thức \"{f.Name}\". Giải đã tạo với thể thức này vẫn giữ luật lúc tạo", null);
        }

        public async Task<int> EnsureDefaultsAsync()
        {
            // Chỉ môn chưa từng có thể thức (kể cả đã xóa) để Admin xóa hết thì không bị tạo lại
            var sports = await _context.SportCategories.AsNoTracking()
                .Where(c => !c.IsDeleted && !_context.SportFormats.Any(f => f.SportCategoryId == c.Id))
                .Select(c => new { c.Id, c.Name, c.ScoringRule }).ToListAsync();
            int created = 0;
            foreach (var s in sports)
            {
                var rule = SportScoringRules.EffectiveRule(s.ScoringRule, s.Name);
                // Môn dùng luật chung đã chạy từ trước: không tự gắn thể thức khởi đầu vì sẽ đổi cách nhập tỉ số của môn
                if (rule is SportScoringRules.GenericSets or SportScoringRules.GenericTotal) continue;
                var formats = SportFormatRules.Defaults(s.Id, rule);
                _context.SportFormats.AddRange(formats);
                created += formats.Count;
            }
            if (created > 0) await _context.SaveChangesAsync();
            return created;
        }
    }
}
