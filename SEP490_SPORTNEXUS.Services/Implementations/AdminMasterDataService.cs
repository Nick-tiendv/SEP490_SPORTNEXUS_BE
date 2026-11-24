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
            data.ForEach(FillScoring);
            return new ApiResponse<IEnumerable<AdminSportCategoryResponse>> { StatusCode = 200, Message = data.Count == 0 ? "Chưa có môn thể thao nào" : "Success", Data = data };
        }

        public async Task<ApiResponse<AdminSportCategoryResponse?>> CreateSportAsync(SportCategoryRequest request)
        {
            var name = request?.Name?.Trim();
            if (string.IsNullOrWhiteSpace(name)) return Fail<AdminSportCategoryResponse?>(400, "Vui lòng nhập tên môn thể thao");
            if (await SportNameTakenAsync(name, null)) return Fail<AdminSportCategoryResponse?>(409, $"Môn \"{name}\" đã tồn tại");

            var configError = ValidateSportConfig(request!);
            if (configError != null) return Fail<AdminSportCategoryResponse?>(400, configError);
            var sport = new SportCategory { Id = Guid.NewGuid(), Name = name, RulesDescription = Clean(request!.RulesDescription) };
            ApplySportConfig(sport, request);
            _context.SportCategories.Add(sport);
            await _context.SaveChangesAsync();
            return new ApiResponse<AdminSportCategoryResponse?> { StatusCode = 201, Message = "Đã thêm môn thể thao", Data = WithScoring(await SportQuery().FirstAsync(c => c.Id == sport.Id)) };
        }

        public async Task<ApiResponse<AdminSportCategoryResponse?>> UpdateSportAsync(Guid id, SportCategoryRequest request)
        {
            var name = request?.Name?.Trim();
            if (string.IsNullOrWhiteSpace(name)) return Fail<AdminSportCategoryResponse?>(400, "Vui lòng nhập tên môn thể thao");

            var sport = await _context.SportCategories.FirstOrDefaultAsync(c => c.Id == id && !c.IsDeleted);
            if (sport == null) return Fail<AdminSportCategoryResponse?>(404, "Không tìm thấy môn thể thao");
            if (await SportNameTakenAsync(name, id)) return Fail<AdminSportCategoryResponse?>(409, $"Môn \"{name}\" đã tồn tại");

            var configError = ValidateSportConfig(request!);
            if (configError != null) return Fail<AdminSportCategoryResponse?>(400, configError);
            sport.Name = name;
            sport.RulesDescription = Clean(request!.RulesDescription);
            ApplySportConfig(sport, request);
            await _context.SaveChangesAsync();
            return new ApiResponse<AdminSportCategoryResponse?> { StatusCode = 200, Message = "Đã cập nhật môn thể thao", Data = WithScoring(await SportQuery().FirstAsync(c => c.Id == id)) };
        }

        public async Task<ApiResponse<object?>> DeleteSportAsync(Guid id)
        {
            var sport = await _context.SportCategories.FirstOrDefaultAsync(c => c.Id == id && !c.IsDeleted);
            if (sport == null) return Fail<object?>(404, "Không tìm thấy môn thể thao");

            int courts = await _context.Courts.CountAsync(c => c.CategoryId == id && !c.IsDeleted && !c.Facility.IsDeleted);
            if (courts > 0) return Fail<object?>(400, $"Đang có {courts} sân con dùng môn này, không thể xóa");
            int tournaments = await _context.Tournaments.CountAsync(t => t.CategoryId == id && !t.IsDeleted && t.Status != TournamentStatus.FINISHED && t.Status != TournamentStatus.CANCELLED);
            if (tournaments > 0) return Fail<object?>(400, $"Đang có {tournaments} giải đấu chưa kết thúc dùng môn này, không thể xóa");

            sport.IsDeleted = true;
            await _context.SaveChangesAsync();
            return new ApiResponse<object?> { StatusCode = 200, Message = "Đã xóa môn thể thao", Data = null };
        }

        public async Task<ApiResponse<AdminSportCategoryResponse?>> RestoreSportAsync(Guid id)
        {
            var sport = await _context.SportCategories.FirstOrDefaultAsync(c => c.Id == id && c.IsDeleted);
            if (sport == null) return Fail<AdminSportCategoryResponse?>(404, "Không tìm thấy môn thể thao đã xóa");
            if (await SportNameTakenAsync(sport.Name, id)) return Fail<AdminSportCategoryResponse?>(409, $"Đã có môn khác tên \"{sport.Name}\", hãy đổi tên môn đó trước");

            sport.IsDeleted = false;
            await _context.SaveChangesAsync();
            return new ApiResponse<AdminSportCategoryResponse?> { StatusCode = 200, Message = "Đã khôi phục môn thể thao", Data = WithScoring(await SportQuery().FirstAsync(c => c.Id == id)) };
        }

        private static string? ValidateSportConfig(SportCategoryRequest r)
        {
            if (!string.IsNullOrWhiteSpace(r.ScoringRule) && SportScoringRules.NormalizeRule(r.ScoringRule) == null)
                return $"Luật tính điểm chỉ nhận: {string.Join(", ", SportScoringRules.RuleKeys)}";
            if (r.DefaultSlotMinutes.HasValue && (r.DefaultSlotMinutes < 15 || r.DefaultSlotMinutes > 480))
                return "Thời lượng ca mặc định phải từ 15 đến 480 phút";
            if (r.MinTeamSize.HasValue && (r.MinTeamSize < 1 || r.MinTeamSize > 50)) return "Số người tối thiểu mỗi đội phải từ 1 đến 50";
            if (r.MaxTeamSize.HasValue && (r.MaxTeamSize < 1 || r.MaxTeamSize > 50)) return "Số người tối đa mỗi đội phải từ 1 đến 50";
            if (r.MinTeamSize.HasValue && r.MaxTeamSize.HasValue && r.MinTeamSize > r.MaxTeamSize)
                return "Số người tối thiểu không được lớn hơn số người tối đa mỗi đội";
            return null;
        }

        private static void ApplySportConfig(SportCategory sport, SportCategoryRequest r)
        {
            sport.ScoringRule = SportScoringRules.NormalizeRule(r.ScoringRule);
            sport.DefaultSlotMinutes = r.DefaultSlotMinutes ?? Helpers.CourtSlotMerger.DefaultSlotMinutes;
            sport.MinTeamSize = r.MinTeamSize;
            sport.MaxTeamSize = r.MaxTeamSize;
        }

        /// <summary>Luật đang áp dụng: Admin chưa chọn thì tự nhận theo tên môn</summary>
        private static void FillScoring(SportCategoryResponse c)
        {
            var rule = SportScoringRules.EffectiveRule(c.ScoringRule, c.Name);
            c.ScoringRule = rule;
            c.ScoringMode = SportScoringRules.ModeName(SportScoringRules.Resolve(rule, c.Name));
        }

        private static T WithScoring<T>(T c) where T : SportCategoryResponse { FillScoring(c); return c; }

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

        public async Task<ApiResponse<AdminAmenityResponse?>> CreateAmenityAsync(AmenityRequest request)
        {
            var name = request?.Name?.Trim();
            if (string.IsNullOrWhiteSpace(name)) return Fail<AdminAmenityResponse?>(400, "Vui lòng nhập tên tiện ích");
            if (await AmenityNameTakenAsync(name, null)) return Fail<AdminAmenityResponse?>(409, $"Tiện ích \"{name}\" đã tồn tại");

            var amenity = new Amenity { Id = Guid.NewGuid(), Name = name, IconCode = Clean(request!.IconCode) };
            _context.Amenities.Add(amenity);
            await _context.SaveChangesAsync();
            return new ApiResponse<AdminAmenityResponse?> { StatusCode = 201, Message = "Đã thêm tiện ích", Data = await AmenityQuery().FirstAsync(a => a.Id == amenity.Id) };
        }

        public async Task<ApiResponse<AdminAmenityResponse?>> UpdateAmenityAsync(Guid id, AmenityRequest request)
        {
            var name = request?.Name?.Trim();
            if (string.IsNullOrWhiteSpace(name)) return Fail<AdminAmenityResponse?>(400, "Vui lòng nhập tên tiện ích");

            var amenity = await _context.Amenities.FirstOrDefaultAsync(a => a.Id == id && !a.IsDeleted);
            if (amenity == null) return Fail<AdminAmenityResponse?>(404, "Không tìm thấy tiện ích");
            if (await AmenityNameTakenAsync(name, id)) return Fail<AdminAmenityResponse?>(409, $"Tiện ích \"{name}\" đã tồn tại");

            amenity.Name = name;
            amenity.IconCode = Clean(request!.IconCode);
            await _context.SaveChangesAsync();
            return new ApiResponse<AdminAmenityResponse?> { StatusCode = 200, Message = "Đã cập nhật tiện ích", Data = await AmenityQuery().FirstAsync(a => a.Id == id) };
        }

        /// <summary>Tiện ích chỉ là nhãn: xóa thì gỡ luôn khỏi các cơ sở đang gắn</summary>
        public async Task<ApiResponse<object?>> DeleteAmenityAsync(Guid id)
        {
            var amenity = await _context.Amenities.FirstOrDefaultAsync(a => a.Id == id && !a.IsDeleted);
            if (amenity == null) return Fail<object?>(404, "Không tìm thấy tiện ích");

            int removed = await _context.FacilityAmenities.Where(fa => fa.AmenityId == id).ExecuteDeleteAsync();
            amenity.IsDeleted = true;
            await _context.SaveChangesAsync();
            return new ApiResponse<object?> { StatusCode = 200, Message = removed > 0 ? $"Đã xóa tiện ích và gỡ khỏi {removed} cơ sở" : "Đã xóa tiện ích", Data = new { RemovedFromFacilities = removed } };
        }

        public async Task<ApiResponse<AdminAmenityResponse?>> RestoreAmenityAsync(Guid id)
        {
            var amenity = await _context.Amenities.FirstOrDefaultAsync(a => a.Id == id && a.IsDeleted);
            if (amenity == null) return Fail<AdminAmenityResponse?>(404, "Không tìm thấy tiện ích đã xóa");
            if (await AmenityNameTakenAsync(amenity.Name, id)) return Fail<AdminAmenityResponse?>(409, $"Đã có tiện ích khác tên \"{amenity.Name}\", hãy đổi tên tiện ích đó trước");

            amenity.IsDeleted = false;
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

        public async Task<ApiResponse<object?>> MergeCourtSlotsToSportLengthAsync()
        {
            int merged = await Helpers.CourtSlotMerger.MergeUpcomingToSportLengthAsync(_context, DateTimeOffset.UtcNow);
            return new ApiResponse<object?> { StatusCode = 200, Message = $"Đã gộp thành {merged} ca đúng thời lượng của môn. Ca đã có người đặt giữ nguyên.", Data = new { merged } };
        }
    }
}
