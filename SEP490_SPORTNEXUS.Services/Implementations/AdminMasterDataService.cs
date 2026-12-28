using SEP490_SPORTNEXUS_BE.Services.Helpers;
using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.MasterData;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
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
    /// CRUD môn thể thao và tiện ích. Xóa là xóa mềm (có thể khôi phục) để không làm hỏng dữ liệu cũ đang tham chiếu.
    /// </summary>
    public class AdminMasterDataService : IAdminMasterDataService
    {
        private const string AutoRule = "AUTO";
        private readonly ApplicationDbContext _context;

        public AdminMasterDataService(ApplicationDbContext context)
        {
            _context = context;
        }

        #region Môn thể thao

        private IQueryable<AdminSportCategoryResponse> SportQuery() =>
            _context.SportCategories.AsNoTracking().Select(c => new AdminSportCategoryResponse
            {
                Id = c.Id,
                Name = c.Name,
                RulesDescription = c.RulesDescription,
                ScoringRule = c.ScoringRule,
                ScoringRuleAuto = c.ScoringRule == null,
                SportType = c.SportType!,
                SportTypeAuto = c.SportType == null,
                DefaultSlotMinutes = c.DefaultSlotMinutes,
                MinTeamSize = c.MinTeamSize,
                MaxTeamSize = c.MaxTeamSize,
                IsDeleted = c.IsDeleted,
                CourtCount = _context.Courts.Count(x => x.CategoryId == c.Id && !x.IsDeleted && !x.Facility.IsDeleted),
                TournamentCount = _context.Tournaments.Count(t => t.CategoryId == c.Id && !t.IsDeleted)
            });

        public async Task<ApiResponse<IEnumerable<AdminSportCategoryResponse>>> GetSportsAsync(bool includeDeleted)
        {
            var data = await SportQuery().Where(c => includeDeleted || !c.IsDeleted).OrderBy(c => c.IsDeleted).ThenBy(c => c.Name).ToListAsync();
            // ScoringRule lúc này là luật Admin chọn (null = tự nhận theo tên), FillRules mới đổi thành luật đang áp dụng
            var formats = await SportFormatService.BySportAsync(_context, data.Select(c => (c.Id, c.Name, (string?)c.ScoringRule)).ToList(), includeInactive: true);
            var sizes = await SportTeamFormats.FormatSizesAsync(_context, data.Select(c => c.Id).ToArray());
            data.ForEach(c => FillRules(c, sizes.GetValueOrDefault(c.Id)));
            data.ForEach(c => c.Formats = formats[c.Id]);
            return new ApiResponse<IEnumerable<AdminSportCategoryResponse>> { StatusCode = 200, Message = data.Count == 0 ? "Chưa có môn thể thao nào" : "Success", Data = data };
        }

        public async Task<ApiResponse<AdminSportCategoryResponse?>> CreateSportAsync(SportCategoryRequest request, Guid? adminId = null)
        {
            var name = request?.Name?.Trim();
            if (string.IsNullOrWhiteSpace(name)) return Fail<AdminSportCategoryResponse?>(400, "Vui lòng nhập tên môn thể thao");
            if (await SportNameTakenAsync(name, null)) return Fail<AdminSportCategoryResponse?>(409, $"Môn \"{name}\" đã tồn tại");

            var rule = ResolveRule(request!.ScoringRule, null, out var ruleError);
            var type = ResolveType(request.SportType, null, out var typeError);
            if (rule == null && !SportScoringRules.IsRecognized(name)) ruleError ??= UnknownRuleMessage(name);
            int slotMinutes = request.DefaultSlotMinutes ?? Helpers.CourtSlotMerger.DefaultSlotMinutes;
            int? minTeam = ResolveTeamSize(request.MinTeamSize, null), maxTeam = ResolveTeamSize(request.MaxTeamSize, null);
            var configError = ruleError ?? typeError ?? ValidateSportConfig(slotMinutes, minTeam, maxTeam);
            if (configError != null) return Fail<AdminSportCategoryResponse?>(400, configError);
            var sport = new SportCategory
            {
                Id = Guid.NewGuid(), Name = name, RulesDescription = Clean(request.RulesDescription), ScoringRule = rule, SportType = type,
                DefaultSlotMinutes = slotMinutes, MinTeamSize = minTeam, MaxTeamSize = maxTeam
            };
            _context.SportCategories.Add(sport);
            // Thể thức thi đấu mẫu theo cách tính điểm, Admin sửa tiếp ở /sports/{id}/formats
            _context.SportFormats.AddRange(SportFormatRules.Defaults(sport.Id, SportScoringRules.EffectiveRule(rule, name)));
            AuditTrail.Add(_context, adminId, AuditTrail.CreateSport, "SportCategories", null, SportAudit(sport));
            PolicyNotice.Add(_context, adminId, $"Hệ thống vừa thêm môn thể thao mới: {sport.Name}.");
            await _context.SaveChangesAsync();
            return new ApiResponse<AdminSportCategoryResponse?> { StatusCode = 201, Message = "Đã thêm môn thể thao", Data = await LoadSportAsync(sport.Id) };
        }

        /// <summary>
        /// Sửa môn. Tên và mô tả luật luôn thay theo request; luật tính điểm, loại môn, thời lượng ca, số người mỗi đội bỏ trống (null) = giữ nguyên
        /// (FE chỉ gửi tên + mô tả thì không làm mất cấu hình); số người mỗi đội = 0 là bỏ giới hạn. Không cho đổi luật tính điểm đang áp dụng khi môn còn giải đang diễn ra.
        /// </summary>
        public async Task<ApiResponse<AdminSportCategoryResponse?>> UpdateSportAsync(Guid id, SportCategoryRequest request, Guid? adminId = null)
        {
            var name = request?.Name?.Trim();
            if (string.IsNullOrWhiteSpace(name)) return Fail<AdminSportCategoryResponse?>(400, "Vui lòng nhập tên môn thể thao");

            var sport = await _context.SportCategories.FirstOrDefaultAsync(c => c.Id == id && !c.IsDeleted);
            if (sport == null) return Fail<AdminSportCategoryResponse?>(404, "Không tìm thấy môn thể thao");
            if (await SportNameTakenAsync(name, id)) return Fail<AdminSportCategoryResponse?>(409, $"Môn \"{name}\" đã tồn tại");

            var rule = ResolveRule(request!.ScoringRule, sport.ScoringRule, out var ruleError);
            var type = ResolveType(request.SportType, sport.SportType, out var typeError);
            // Chỉ xét khi đổi tên hoặc đổi luật: môn lạ đã tạo từ trước vẫn sửa được mô tả
            if (rule == null && !SportScoringRules.IsRecognized(name) && (name != sport.Name || sport.ScoringRule != null)) ruleError ??= UnknownRuleMessage(name);
            int slotMinutes = request.DefaultSlotMinutes ?? sport.DefaultSlotMinutes;
            int? minTeam = ResolveTeamSize(request.MinTeamSize, sport.MinTeamSize), maxTeam = ResolveTeamSize(request.MaxTeamSize, sport.MaxTeamSize);
            var configError = ruleError ?? typeError ?? ValidateSportConfig(slotMinutes, minTeam, maxTeam);
            if (configError != null) return Fail<AdminSportCategoryResponse?>(400, configError);

            // Môn đang "tự nhận theo tên" thì đổi tên cũng có thể đổi luật, nên so luật đang áp dụng trước / sau
            var oldRule = SportScoringRules.EffectiveRule(sport.ScoringRule, sport.Name);
            var newRule = SportScoringRules.EffectiveRule(rule, name);
            if (oldRule != newRule)
            {
                int running = await _context.Tournaments.CountAsync(t => t.CategoryId == id && !t.IsDeleted && t.Status == TournamentStatus.IN_PROGRESS);
                if (running > 0)
                    return Fail<AdminSportCategoryResponse?>(400, $"Môn đang có {running} giải đấu đang diễn ra, không thể đổi luật tính điểm ({oldRule} → {newRule}). Hãy giữ luật / tên cũ tới khi các giải kết thúc");
            }

            string oldType = SportTypes.Effective(sport.SportType, sport.ScoringRule, sport.Name), newType = SportTypes.Effective(type, rule, name);
            if (oldType != newType && newType == SportTypes.Racket
                && await _context.SportFormats.AnyAsync(f => f.SportCategoryId == id && !f.IsDeleted && f.IsActive && f.PlayersPerSide > 2))
                return Fail<AdminSportCategoryResponse?>(400, "Môn vợt chỉ thi đấu đơn hoặc đôi: hãy ẩn hoặc sửa các thể thức nhiều hơn 2 người mỗi bên trước khi đổi loại môn");

            var before = SportAudit(sport);
            bool slotChanged = slotMinutes != sport.DefaultSlotMinutes;
            var changes = new List<string>();
            if (name != sport.Name) changes.Add($"tên môn (trước là {sport.Name})");
            if (Clean(request.RulesDescription) != sport.RulesDescription) changes.Add("mô tả luật chơi");
            if (oldRule != newRule) changes.Add("cách tính điểm");
            if (oldType != newType) changes.Add("loại môn");
            if (slotChanged) changes.Add($"thời lượng ca {sport.DefaultSlotMinutes} → {slotMinutes} phút");
            if (minTeam != sport.MinTeamSize || maxTeam != sport.MaxTeamSize) changes.Add("số người mỗi đội");
            if (changes.Count > 0) PolicyNotice.Add(_context, adminId, $"Môn {name} vừa cập nhật: {string.Join(", ", changes)}.");
            sport.Name = name;
            sport.RulesDescription = Clean(request.RulesDescription);
            sport.ScoringRule = rule;
            sport.SportType = type;
            sport.DefaultSlotMinutes = slotMinutes;
            sport.MinTeamSize = minTeam;
            sport.MaxTeamSize = maxTeam;
            AuditTrail.Add(_context, adminId, AuditTrail.UpdateSport, "SportCategories", before, SportAudit(sport));
            await _context.SaveChangesAsync();
            var message = slotChanged
                ? $"Đã cập nhật môn thể thao. Thời lượng ca {slotMinutes} phút áp dụng cho các ca sinh từ bây giờ; ca đã sinh giữ nguyên (bấm \"Gộp ca theo môn\" để gộp các ca trống ngắn hơn)"
                : "Đã cập nhật môn thể thao";
            return new ApiResponse<AdminSportCategoryResponse?> { StatusCode = 200, Message = message, Data = await LoadSportAsync(id) };
        }

        public async Task<ApiResponse<object?>> DeleteSportAsync(Guid id, Guid? adminId = null)
        {
            var sport = await _context.SportCategories.FirstOrDefaultAsync(c => c.Id == id && !c.IsDeleted);
            if (sport == null) return Fail<object?>(404, "Không tìm thấy môn thể thao");

            int courts = await _context.Courts.CountAsync(c => c.CategoryId == id && !c.IsDeleted && !c.Facility.IsDeleted);
            if (courts > 0) return Fail<object?>(400, $"Đang có {courts} sân con dùng môn này, không thể xóa");
            int tournaments = await _context.Tournaments.CountAsync(t => t.CategoryId == id && !t.IsDeleted && t.Status != TournamentStatus.FINISHED && t.Status != TournamentStatus.CANCELLED);
            if (tournaments > 0) return Fail<object?>(400, $"Đang có {tournaments} giải đấu chưa kết thúc dùng môn này, không thể xóa");

            // Đội, Elo, giải cũ, môn yêu thích của người chơi được giữ (xóa mềm, khôi phục là dùng lại được)
            sport.IsDeleted = true;
            AuditTrail.Add(_context, adminId, AuditTrail.DeleteSport, "SportCategories", new { sport.Id, sport.Name }, null);
            PolicyNotice.Add(_context, adminId, $"Môn {sport.Name} đã ngừng hoạt động trên hệ thống.");
            await _context.SaveChangesAsync();
            return new ApiResponse<object?> { StatusCode = 200, Message = "Đã xóa môn thể thao", Data = null };
        }

        public async Task<ApiResponse<AdminSportCategoryResponse?>> RestoreSportAsync(Guid id, Guid? adminId = null)
        {
            var sport = await _context.SportCategories.FirstOrDefaultAsync(c => c.Id == id && c.IsDeleted);
            if (sport == null) return Fail<AdminSportCategoryResponse?>(404, "Không tìm thấy môn thể thao đã xóa");
            if (await SportNameTakenAsync(sport.Name, id)) return Fail<AdminSportCategoryResponse?>(409, $"Đã có môn khác tên \"{sport.Name}\", hãy đổi tên môn đó trước");

            sport.IsDeleted = false;
            AuditTrail.Add(_context, adminId, AuditTrail.RestoreSport, "SportCategories", null, new { sport.Id, sport.Name });
            PolicyNotice.Add(_context, adminId, $"Môn {sport.Name} đã hoạt động trở lại trên hệ thống.");
            await _context.SaveChangesAsync();
            return new ApiResponse<AdminSportCategoryResponse?> { StatusCode = 200, Message = "Đã khôi phục môn thể thao", Data = await LoadSportAsync(id) };
        }

        /// <summary>null = giữ luật hiện tại; "" hoặc AUTO = tự nhận theo tên môn (lưu null); còn lại phải là luật hợp lệ</summary>
        private static string? ResolveRule(string? raw, string? current, out string? error)
        {
            error = null;
            if (raw == null) return current;
            var value = raw.Trim();
            if (value.Length == 0 || value.Equals(AutoRule, StringComparison.OrdinalIgnoreCase)) return null;
            var rule = SportScoringRules.NormalizeRule(value);
            if (rule == null) error = $"Luật tính điểm chỉ nhận: {AutoRule}, {string.Join(", ", SportScoringRules.RuleKeys)}";
            return rule;
        }

        /// <summary>null = giữ loại hiện tại; "" hoặc AUTO = suy theo luật tính điểm (lưu null); còn lại phải là loại hợp lệ</summary>
        private static string? ResolveType(string? raw, string? current, out string? error)
        {
            error = null;
            if (raw == null) return current;
            var value = raw.Trim();
            if (value.Length == 0 || value.Equals(AutoRule, StringComparison.OrdinalIgnoreCase)) return null;
            var type = SportTypes.Normalize(value);
            if (type == null) error = $"Loại môn chỉ nhận: {AutoRule}, {string.Join(", ", SportTypes.All)}";
            return type;
        }

        /// <summary>null = giữ nguyên, 0 = bỏ giới hạn</summary>
        private static int? ResolveTeamSize(int? raw, int? current) => raw == 0 ? null : raw ?? current;

        private static string UnknownRuleMessage(string name) =>
            $"Hệ thống chưa nhận ra cách tính điểm của môn \"{name}\". Vui lòng chọn cách tính điểm: {SportScoringRules.GenericSets} (thắng theo số ván / hiệp) hoặc {SportScoringRules.GenericTotal} (thắng theo tổng điểm), hay luật của một môn tương tự";

        private static string? ValidateSportConfig(int slotMinutes, int? minTeam, int? maxTeam)
        {
            if (!CourtSlotMerger.IsValidMinutes(slotMinutes))
                return $"Thời lượng ca mặc định phải là bội số {CourtSlotMerger.SlotStepMinutes} phút, từ {CourtSlotMerger.MinSlotMinutes} đến {CourtSlotMerger.MaxSlotMinutes} phút";
            if (minTeam.HasValue && (minTeam < 1 || minTeam > 50)) return "Số người tối thiểu mỗi đội phải từ 1 đến 50";
            if (maxTeam.HasValue && (maxTeam < 1 || maxTeam > 50)) return "Số người tối đa mỗi đội phải từ 1 đến 50";
            if (minTeam.HasValue && maxTeam.HasValue && minTeam > maxTeam) return "Số người tối thiểu không được lớn hơn số người tối đa mỗi đội";
            return null;
        }

        private static object SportAudit(SportCategory s) =>
            new { s.Id, s.Name, s.RulesDescription, s.ScoringRule, s.SportType, s.DefaultSlotMinutes, s.MinTeamSize, s.MaxTeamSize };

        private async Task<AdminSportCategoryResponse> LoadSportAsync(Guid id)
        {
            var c = await SportQuery().FirstAsync(x => x.Id == id);
            FillRules(c, (await SportTeamFormats.FormatSizesAsync(_context, id)).GetValueOrDefault(id));
            return c;
        }

        /// <summary>Luật, loại môn và số người mỗi đội đang áp dụng: Admin chưa chọn thì tự nhận theo tên môn / luật tính điểm</summary>
        private static void FillRules(SportCategoryResponse c, List<int>? formatSizes)
        {
            var rule = SportScoringRules.EffectiveRule(c.ScoringRule, c.Name);
            c.ScoringRule = rule;
            c.ScoringMode = SportScoringRules.ModeName(SportScoringRules.Resolve(rule, c.Name));
            c.Scoring = SportScoringRules.Limits(SportScoringRules.Resolve(rule, c.Name));
            c.SportType = SportTypes.Effective(c.SportType, rule, c.Name);
            c.IsTeamSport = c.SportType == SportTypes.Team;
            c.AllowedTeamSizes = SportTeamFormats.AllowedTeamSizes(rule, c.Name, c.SportType, formatSizes);
            c.MaxTeamMembers = SportTeamFormats.MaxTeamMembers(rule, c.Name, c.SportType, formatSizes, c.MaxTeamSize);
        }

        private Task<bool> SportNameTakenAsync(string name, Guid? exceptId)
        {
            var lower = name.ToLower();
            return _context.SportCategories.AnyAsync(c => !c.IsDeleted && c.Name.ToLower() == lower && (exceptId == null || c.Id != exceptId));
        }

        #endregion

        #region Tiện ích

        private IQueryable<AdminAmenityResponse> AmenityQuery() =>
            _context.Amenities.AsNoTracking().Select(a => new AdminAmenityResponse
            {
                Id = a.Id,
                Name = a.Name,
                IconCode = a.IconCode,
                IsDeleted = a.IsDeleted,
                FacilityCount = _context.FacilityAmenities.Count(fa => fa.AmenityId == a.Id && !fa.Facility.IsDeleted)
            });

        public async Task<ApiResponse<IEnumerable<AdminAmenityResponse>>> GetAmenitiesAsync(bool includeDeleted)
        {
            var data = await AmenityQuery().Where(a => includeDeleted || !a.IsDeleted).OrderBy(a => a.IsDeleted).ThenBy(a => a.Name).ToListAsync();
            return new ApiResponse<IEnumerable<AdminAmenityResponse>> { StatusCode = 200, Message = data.Count == 0 ? "Chưa có tiện ích nào" : "Success", Data = data };
        }

        public async Task<ApiResponse<AdminAmenityResponse?>> CreateAmenityAsync(AmenityRequest request, Guid? adminId = null)
        {
            var name = request?.Name?.Trim();
            if (string.IsNullOrWhiteSpace(name)) return Fail<AdminAmenityResponse?>(400, "Vui lòng nhập tên tiện ích");
            if (await AmenityNameTakenAsync(name, null)) return Fail<AdminAmenityResponse?>(409, $"Tiện ích \"{name}\" đã tồn tại");

            var amenity = new Amenity { Id = Guid.NewGuid(), Name = name, IconCode = Clean(request!.IconCode) };
            _context.Amenities.Add(amenity);
            AuditTrail.Add(_context, adminId, AuditTrail.CreateAmenity, "Amenities", null, new { amenity.Id, amenity.Name, amenity.IconCode });
            await _context.SaveChangesAsync();
            return new ApiResponse<AdminAmenityResponse?> { StatusCode = 201, Message = "Đã thêm tiện ích", Data = await AmenityQuery().FirstAsync(a => a.Id == amenity.Id) };
        }

        public async Task<ApiResponse<AdminAmenityResponse?>> UpdateAmenityAsync(Guid id, AmenityRequest request, Guid? adminId = null)
        {
            var name = request?.Name?.Trim();
            if (string.IsNullOrWhiteSpace(name)) return Fail<AdminAmenityResponse?>(400, "Vui lòng nhập tên tiện ích");

            var amenity = await _context.Amenities.FirstOrDefaultAsync(a => a.Id == id && !a.IsDeleted);
            if (amenity == null) return Fail<AdminAmenityResponse?>(404, "Không tìm thấy tiện ích");
            if (await AmenityNameTakenAsync(name, id)) return Fail<AdminAmenityResponse?>(409, $"Tiện ích \"{name}\" đã tồn tại");

            var before = new { amenity.Id, amenity.Name, amenity.IconCode };
            amenity.Name = name;
            amenity.IconCode = Clean(request!.IconCode);
            AuditTrail.Add(_context, adminId, AuditTrail.UpdateAmenity, "Amenities", before, new { amenity.Id, amenity.Name, amenity.IconCode });
            await _context.SaveChangesAsync();
            return new ApiResponse<AdminAmenityResponse?> { StatusCode = 200, Message = "Đã cập nhật tiện ích", Data = await AmenityQuery().FirstAsync(a => a.Id == id) };
        }

        /// <summary>Tiện ích chỉ là nhãn: xóa thì gỡ luôn khỏi các cơ sở đang gắn</summary>
        public async Task<ApiResponse<object?>> DeleteAmenityAsync(Guid id, Guid? adminId = null)
        {
            var amenity = await _context.Amenities.FirstOrDefaultAsync(a => a.Id == id && !a.IsDeleted);
            if (amenity == null) return Fail<object?>(404, "Không tìm thấy tiện ích");

            // Gỡ khỏi cơ sở và đánh dấu xóa cùng 1 transaction: lỗi giữa chừng thì không cơ sở nào mất tiện ích
            await using var tx = await _context.Database.BeginTransactionAsync();
            var facilityIds = await _context.FacilityAmenities.Where(fa => fa.AmenityId == id).Select(fa => fa.FacilityId).ToListAsync();
            int removed = await _context.FacilityAmenities.Where(fa => fa.AmenityId == id).ExecuteDeleteAsync();
            amenity.IsDeleted = true;
            AuditTrail.Add(_context, adminId, AuditTrail.DeleteAmenity, "Amenities", new { amenity.Id, amenity.Name, FacilityIds = facilityIds }, null);
            await _context.SaveChangesAsync();
            await tx.CommitAsync();
            return new ApiResponse<object?> { StatusCode = 200, Message = removed > 0 ? $"Đã xóa tiện ích và gỡ khỏi {removed} cơ sở" : "Đã xóa tiện ích", Data = new { RemovedFromFacilities = removed } };
        }

        public async Task<ApiResponse<AdminAmenityResponse?>> RestoreAmenityAsync(Guid id, Guid? adminId = null)
        {
            var amenity = await _context.Amenities.FirstOrDefaultAsync(a => a.Id == id && a.IsDeleted);
            if (amenity == null) return Fail<AdminAmenityResponse?>(404, "Không tìm thấy tiện ích đã xóa");
            if (await AmenityNameTakenAsync(amenity.Name, id)) return Fail<AdminAmenityResponse?>(409, $"Đã có tiện ích khác tên \"{amenity.Name}\", hãy đổi tên tiện ích đó trước");

            amenity.IsDeleted = false;
            AuditTrail.Add(_context, adminId, AuditTrail.RestoreAmenity, "Amenities", null, new { amenity.Id, amenity.Name });
            await _context.SaveChangesAsync();
            return new ApiResponse<AdminAmenityResponse?> { StatusCode = 200, Message = "Đã khôi phục tiện ích", Data = await AmenityQuery().FirstAsync(a => a.Id == id) };
        }

        private Task<bool> AmenityNameTakenAsync(string name, Guid? exceptId)
        {
            var lower = name.ToLower();
            return _context.Amenities.AnyAsync(a => !a.IsDeleted && a.Name.ToLower() == lower && (exceptId == null || a.Id != exceptId));
        }

        #endregion

        private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

        private static ApiResponse<T> Fail<T>(int statusCode, string message) => new() { StatusCode = statusCode, Message = message, Data = default };

        public async Task<ApiResponse<object?>> MergeCourtSlotsToSportLengthAsync(Guid? adminId = null)
        {
            int merged = await Helpers.CourtSlotMerger.MergeUpcomingToSportLengthAsync(_context, DateTimeOffset.UtcNow);
            AuditTrail.Add(_context, adminId, AuditTrail.MergeCourtSlots, "CourtSlots", null, new { merged });
            await _context.SaveChangesAsync();
            return new ApiResponse<object?> { StatusCode = 200, Message = $"Đã gộp thành {merged} ca đúng thời lượng của môn. Ca đã có người đặt giữ nguyên.", Data = new { merged } };
        }
    }
}
