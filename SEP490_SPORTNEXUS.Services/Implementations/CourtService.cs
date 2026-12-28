using SEP490_SPORTNEXUS_BE.Services.Helpers;
using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Repositories.Repository;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    public class CourtService : ICourtService
    {
        private const decimal MaxPrice = 100_000_000m;

        private readonly ICourtRepository _courtRepo;
        private readonly ApplicationDbContext _context;

        public CourtService(ICourtRepository courtRepo, ApplicationDbContext context)
        {
            _courtRepo = courtRepo;
            _context = context;
        }

        private static CourtResponse Map(Court c) => new CourtResponse
        {
            Id = c.Id, FacilityId = c.FacilityId, CategoryId = c.CategoryId,
            CategoryName = c.Category?.Name ?? "", Name = c.Name, Status = c.Status, DefaultPrice = c.DefaultPrice,
            CourtType = c.CourtType, IsIndoor = c.IsIndoor, SurfaceType = c.SurfaceType, MaxPlayers = c.MaxPlayers, TeamSize = c.TeamSize,
            SlotMinutes = c.SlotMinutes, EffectiveSlotMinutes = CourtSlotMerger.EffectiveMinutes(c.SlotMinutes, c.Category?.DefaultSlotMinutes),
            PriceRules = SlotPriceRules.Parse(c.PriceRulesJson)
        };

        /// <summary>Thời lượng ca chủ sân chọn: bội số 30 phút, 30 - 120</summary>
        private static string? ValidateSlotMinutes(int minutes) =>
            !CourtSlotMerger.IsValidMinutes(minutes)
                ? $"Thời lượng mỗi ca phải là bội số {CourtSlotMerger.SlotStepMinutes} phút, từ {CourtSlotMerger.MinSlotMinutes} đến {CourtSlotMerger.MaxSlotMinutes} phút"
                : null;

        /// <summary>Kiểm tra thuộc tính sân: loại sân, mặt sân tối đa 50 ký tự; số người 1-100</summary>
        private static string? ValidateCourtInfo(string? courtType, string? surfaceType, int? maxPlayers, bool allowClear)
        {
            if (courtType != null && courtType.Trim().Length > 50) return "Loại sân tối đa 50 ký tự";
            if (surfaceType != null && surfaceType.Trim().Length > 50) return "Mặt sân tối đa 50 ký tự";
            if (maxPlayers.HasValue && (maxPlayers < (allowClear ? 0 : 1) || maxPlayers > 100)) return "Số người chơi tối đa phải từ 1 đến 100";
            return null;
        }

        private static string? CleanText(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

        /// <summary>Đơn còn hiệu lực (chưa hủy) của sân con mà giờ chơi chưa kết thúc</summary>
        private IQueryable<Repositories.Entities.Bookings.Booking> UpcomingBookings(Guid courtId)
        {
            var now = DateTimeOffset.UtcNow;
            return _context.Bookings.Where(b => b.CourtSlot.CourtId == courtId && !b.IsDeleted
                && b.Status != BookingStatus.CANCELLED && b.CourtSlot.EndTime > now);
        }

        /// <summary>Cơ sở người ngoài xem được: đã duyệt và không bị khóa; chủ sân và Admin xem được mọi cơ sở chưa xóa (giống chi tiết cơ sở)</summary>
        private IQueryable<Facility> VisibleFacilities(Guid? viewerId, bool isAdmin) =>
            _context.Facilities.Where(f => !f.IsDeleted
                && (isAdmin || f.OwnerId == viewerId || (f.ApprovalStatus == FacilityApprovalStatuses.Approved && !f.IsLocked)));

        public async Task<ApiResponse<IEnumerable<CourtResponse>>> GetCourtsByFacilityAsync(Guid facilityId, Guid? viewerId = null, bool isAdmin = false)
        {
            if (!await VisibleFacilities(viewerId, isAdmin).AnyAsync(f => f.Id == facilityId))
                return new ApiResponse<IEnumerable<CourtResponse>> { StatusCode = 404, Message = "Không tìm thấy cơ sở thể thao", Data = null };

            var mapped = (await _courtRepo.GetCourtsByFacilityAsync(facilityId)).Select(Map).ToList();
            if (mapped.Count == 0) return new ApiResponse<IEnumerable<CourtResponse>> { StatusCode = 200, Message = "Sân này hiện chưa có cụm sân con nào", Data = mapped };
            return new ApiResponse<IEnumerable<CourtResponse>> { StatusCode = 200, Message = "Success", Data = mapped };
        }

        public async Task<ApiResponse<CourtDetailResponse?>> GetCourtDetailAsync(Guid facilityId, Guid courtId, Guid? viewerId = null, bool isAdmin = false)
        {
            var now = DateTimeOffset.UtcNow;
            var weekLater = now.AddDays(7);
            if (!await VisibleFacilities(viewerId, isAdmin).AnyAsync(f => f.Id == facilityId))
                return new ApiResponse<CourtDetailResponse?> { StatusCode = 404, Message = "Không tìm thấy sân con trong cơ sở này", Data = null };
            var data = await _context.Courts.AsNoTracking()
                .Where(c => c.Id == courtId && c.FacilityId == facilityId && !c.IsDeleted && !c.Facility.IsDeleted)
                .Select(c => new CourtDetailResponse
                {
                    Id = c.Id,
                    FacilityId = c.FacilityId,
                    CategoryId = c.CategoryId,
                    CategoryName = c.Category.Name,
                    Name = c.Name,
                    Status = c.Status,
                    DefaultPrice = c.DefaultPrice,
                    CourtType = c.CourtType,
                    IsIndoor = c.IsIndoor,
                    SurfaceType = c.SurfaceType,
                    MaxPlayers = c.MaxPlayers,
                    TeamSize = c.TeamSize,
                    SlotMinutes = c.SlotMinutes,
                    EffectiveSlotMinutes = c.SlotMinutes ?? (c.Category.DefaultSlotMinutes > 0 ? c.Category.DefaultSlotMinutes : CourtSlotMerger.DefaultSlotMinutes),
                    PriceRules = SlotPriceRules.Parse(c.PriceRulesJson),
                    FacilityName = c.Facility.Name,
                    FacilityAddress = c.Facility.StreetAddress,
                    FacilityOpenTime = c.Facility.OpenTime,
                    FacilityCloseTime = c.Facility.CloseTime,
                    AvailableSlotsNext7Days = _context.CourtSlots.Count(s => s.CourtId == c.Id && !s.IsDeleted && s.Status == CourtSlotStatus.Available && s.StartTime > now && s.StartTime <= weekLater),
                    MinUpcomingPrice = _context.CourtSlots.Where(s => s.CourtId == c.Id && !s.IsDeleted && s.StartTime > now).Min(s => (decimal?)s.Price),
                    MaxUpcomingPrice = _context.CourtSlots.Where(s => s.CourtId == c.Id && !s.IsDeleted && s.StartTime > now).Max(s => (decimal?)s.Price)
                })
                .FirstOrDefaultAsync();

            if (data == null) return new ApiResponse<CourtDetailResponse?> { StatusCode = 404, Message = "Không tìm thấy sân con trong cơ sở này", Data = null };
            return new ApiResponse<CourtDetailResponse?> { StatusCode = 200, Message = "Success", Data = data };
        }

        public async Task<ApiResponse<CourtResponse?>> CreateCourtAsync(Guid facilityId, Guid ownerId, CreateCourtRequest request)
        {
            if (request == null) return Bad("Dữ liệu sân con không hợp lệ");

            var facility = await _context.Facilities.AsNoTracking().FirstOrDefaultAsync(f => f.Id == facilityId && !f.IsDeleted);
            if (facility == null) return new ApiResponse<CourtResponse?> { StatusCode = 404, Message = "Không tìm thấy cơ sở thể thao", Data = null };
            if (facility.OwnerId != ownerId) return new ApiResponse<CourtResponse?> { StatusCode = 403, Message = "Bạn không có quyền thêm sân con cho cơ sở này", Data = null };

            var name = request.Name?.Trim();
            var error = ValidateName(name) ?? ValidatePrice(request.DefaultPrice)
                ?? ValidateCourtInfo(request.CourtType, request.SurfaceType, request.MaxPlayers, false) ?? await ValidateCategoryAsync(request.CategoryId)
                ?? (request.TeamSize.HasValue ? await ValidateTeamSizeAsync(request.TeamSize.Value, request.CategoryId) : null)
                ?? (request.SlotMinutes.HasValue ? ValidateSlotMinutes(request.SlotMinutes.Value) : null)
                ?? SlotPriceRules.Validate(request.PriceRules);
            if (error != null) return Bad(error);
            if (await NameTakenAsync(facilityId, name!, null))
                return new ApiResponse<CourtResponse?> { StatusCode = 409, Message = $"Cơ sở đã có sân con tên \"{name}\"", Data = null };

            var court = new Court
            {
                Id = Guid.NewGuid(),
                FacilityId = facilityId,
                CategoryId = request.CategoryId,
                Name = name!,
                DefaultPrice = request.DefaultPrice,
                Status = CourtStatuses.Active,
                CourtType = CleanText(request.CourtType),
                IsIndoor = request.IsIndoor,
                SurfaceType = CleanText(request.SurfaceType),
                MaxPlayers = request.MaxPlayers,
                TeamSize = request.TeamSize,
                SlotMinutes = request.SlotMinutes,
                PriceRulesJson = SlotPriceRules.Serialize(request.PriceRules)
            };

            await _courtRepo.AddAsync(court);
            await _courtRepo.SaveChangesAsync();

            var created = await _context.Courts.AsNoTracking().Include(c => c.Category).FirstAsync(c => c.Id == court.Id);
            return new ApiResponse<CourtResponse?> { StatusCode = 201, Message = "Tạo sân con thành công", Data = Map(created) };
        }

        public async Task<ApiResponse<CourtResponse?>> UpdateCourtAsync(Guid facilityId, Guid courtId, Guid ownerId, UpdateCourtRequest request, bool isAdmin = false)
        {
            if (request == null) return Bad("Dữ liệu cập nhật không hợp lệ");

            var court = await _context.Courts.Include(c => c.Facility).Include(c => c.Category)
                .FirstOrDefaultAsync(c => c.Id == courtId && c.FacilityId == facilityId && !c.IsDeleted && !c.Facility.IsDeleted);
            if (court == null) return new ApiResponse<CourtResponse?> { StatusCode = 404, Message = "Không tìm thấy sân con trong cơ sở này", Data = null };
            if (court.Facility.OwnerId != ownerId && !isAdmin) return new ApiResponse<CourtResponse?> { StatusCode = 403, Message = "Bạn không có quyền chỉnh sửa sân con này", Data = null };

            var name = string.IsNullOrEmpty(request.Name) ? null : request.Name.Trim();
            string? status = null;
            string? error = null;
            if (name != null) error = ValidateName(name);
            if (error == null && request.DefaultPrice.HasValue) error = ValidatePrice(request.DefaultPrice.Value);
            if (error == null) error = ValidateCourtInfo(request.CourtType, request.SurfaceType, request.MaxPlayers, true);
            if (error == null && request.CategoryId.HasValue && request.CategoryId != court.CategoryId) error = await ValidateCategoryAsync(request.CategoryId.Value);
            // Thể thức sân phải hợp với môn (môn mới nếu đang đổi môn)
            int? teamSize = request.TeamSize.HasValue ? (request.TeamSize == 0 ? null : request.TeamSize) : court.TeamSize;
            if (error == null && teamSize.HasValue && (request.TeamSize.HasValue || request.CategoryId.HasValue))
                error = await ValidateTeamSizeAsync(teamSize.Value, request.CategoryId ?? court.CategoryId);
            if (error == null && request.SlotMinutes is int slotMinutes && slotMinutes != 0) error = ValidateSlotMinutes(slotMinutes);
            if (error == null) error = SlotPriceRules.Validate(request.PriceRules);
            if (error == null && !string.IsNullOrEmpty(request.Status))
            {
                status = CourtStatuses.Normalize(request.Status);
                if (status == null) error = $"Trạng thái sân con chỉ nhận: {string.Join(", ", CourtStatuses.All)}";
            }
            if (error != null) return Bad(error);

            if (name != null && !string.Equals(name, court.Name, StringComparison.OrdinalIgnoreCase) && await NameTakenAsync(facilityId, name, courtId))
                return new ApiResponse<CourtResponse?> { StatusCode = 409, Message = $"Cơ sở đã có sân con tên \"{name}\"", Data = null };

            int upcoming = await UpcomingBookings(courtId).CountAsync();
            if (request.CategoryId.HasValue && request.CategoryId != court.CategoryId && upcoming > 0)
                return Bad($"Sân con đang có {upcoming} đơn đặt sắp tới, không thể đổi môn thể thao");

            if (request.CategoryId.HasValue) court.CategoryId = request.CategoryId.Value;
            if (name != null) court.Name = name;
            if (status != null) court.Status = status;
            bool defaultPriceChanged = request.DefaultPrice.HasValue && request.DefaultPrice.Value != court.DefaultPrice;
            if (request.DefaultPrice.HasValue) court.DefaultPrice = request.DefaultPrice.Value;
            if (request.CourtType != null) court.CourtType = CleanText(request.CourtType);
            if (request.ClearIsIndoor == true) court.IsIndoor = null;
            else if (request.IsIndoor.HasValue) court.IsIndoor = request.IsIndoor;
            if (request.TeamSize.HasValue) court.TeamSize = teamSize;
            bool slotLengthChanged = request.SlotMinutes.HasValue && (request.SlotMinutes == 0 ? null : request.SlotMinutes) != court.SlotMinutes;
            if (request.SlotMinutes.HasValue) court.SlotMinutes = request.SlotMinutes == 0 ? null : request.SlotMinutes;
            string? priceRulesJson = request.PriceRules != null ? SlotPriceRules.Serialize(request.PriceRules) : court.PriceRulesJson;
            bool priceRulesChanged = priceRulesJson != court.PriceRulesJson;
            court.PriceRulesJson = priceRulesJson;
            if (request.SurfaceType != null) court.SurfaceType = CleanText(request.SurfaceType);
            if (request.MaxPlayers.HasValue) court.MaxPlayers = request.MaxPlayers == 0 ? null : request.MaxPlayers;

            await _context.SaveChangesAsync();
            var updated = await _context.Courts.AsNoTracking().Include(c => c.Category).FirstAsync(c => c.Id == courtId);

            var message = "Cập nhật sân con thành công";
            bool slotConfigChanged = slotLengthChanged || priceRulesChanged || defaultPriceChanged;
            if (slotConfigChanged)
                message += ". Cấu hình ca mới áp dụng cho các ca sinh từ bây giờ; ca đã sinh giữ nguyên (dùng \"Áp dụng lại từ ngày\" để cập nhật các ca còn trống)";
            if (status != null && status != CourtStatuses.Active && upcoming > 0)
                message += $". Lưu ý: còn {upcoming} đơn đặt sắp tới vẫn giữ nguyên, hãy hủy và hoàn tiền nếu sân không phục vụ được";
            var data = Map(updated);
            data.SlotConfigChanged = slotConfigChanged;
            return new ApiResponse<CourtResponse?> { StatusCode = 200, Message = message, Data = data };
        }

        public async Task<ApiResponse<object?>> DeleteCourtAsync(Guid facilityId, Guid courtId, Guid ownerId, bool isAdmin = false)
        {
            var court = await _context.Courts.Include(c => c.Facility)
                .FirstOrDefaultAsync(c => c.Id == courtId && c.FacilityId == facilityId && !c.IsDeleted);
            if (court == null) return new ApiResponse<object?> { StatusCode = 404, Message = "Không tìm thấy sân con trong cơ sở này", Data = null };
            if (court.Facility.OwnerId != ownerId && !isAdmin) return new ApiResponse<object?> { StatusCode = 403, Message = "Bạn không có quyền xóa sân con này", Data = null };

            // Khóa các ca chưa kết thúc của sân (luồng đặt sân cũng khóa ca) rồi mới đếm đơn: không có đơn mới chen vào giữa lúc kiểm tra và lúc xóa
            using var tx = await _context.Database.BeginTransactionAsync();
            var lockNow = DateTimeOffset.UtcNow;
            await _context.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM \"CourtSlots\" WHERE \"CourtId\" = {courtId} AND \"IsDeleted\" = false AND \"EndTime\" > {lockNow} ORDER BY \"Id\" FOR UPDATE");

            int upcoming = await UpcomingBookings(courtId).CountAsync();
            if (upcoming > 0)
                return new ApiResponse<object?> { StatusCode = 400, Message = $"Sân con đang có {upcoming} đơn đặt sắp tới. Vui lòng hủy và hoàn tiền các đơn này trước khi xóa", Data = null };

            var now = DateTimeOffset.UtcNow;
            bool usedByMatch = await _context.BracketMatches.AnyAsync(m => m.CourtSlot != null && m.CourtSlot.CourtId == courtId && (m.EndTime ?? m.CourtSlot.EndTime) > now);
            if (usedByMatch)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Sân con đang được xếp lịch cho trận đấu giải sắp tới, không thể xóa", Data = null };

            var blockTournamentIds = await _context.CourtSlots
                .Where(s => s.CourtId == courtId && !s.IsDeleted && s.TournamentId != null && s.Status == CourtSlotStatus.Reserved && s.EndTime > now)
                .Select(s => s.TournamentId!.Value).Distinct().ToListAsync();
            foreach (var tid in blockTournamentIds)
            {
                if (await Helpers.SlotHoldRules.IsTournamentActiveAsync(_context, tid))
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Sân con đang được giữ khung giờ cho giải đấu sắp tới, không thể xóa", Data = null };
            }

            // Xóa mềm sân con và các ca tương lai chưa có người đặt; ca đã qua giữ lại làm lịch sử
            int removedSlots = await _context.CourtSlots
                .Where(s => s.CourtId == courtId && !s.IsDeleted && s.StartTime > now && s.Status != CourtSlotStatus.Booked)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.IsDeleted, true));

            court.IsDeleted = true;
            court.Status = CourtStatuses.Inactive;
            await _context.SaveChangesAsync();
            await tx.CommitAsync();

            return new ApiResponse<object?> { StatusCode = 200, Message = "Đã xóa sân con", Data = new { CourtId = courtId, RemovedFutureSlots = removedSlots } };
        }

        private static ApiResponse<CourtResponse?> Bad(string message) => new ApiResponse<CourtResponse?> { StatusCode = 400, Message = message, Data = null };

        private static string? ValidateName(string? name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "Vui lòng nhập tên sân con";
            if (name.Length > 100) return "Tên sân con không được vượt quá 100 ký tự";
            return null;
        }

        private static string? ValidatePrice(decimal price)
        {
            if (price <= 0) return "Giá mặc định phải lớn hơn 0";
            if (price > MaxPrice) return $"Giá mặc định không được vượt quá {MaxPrice:N0} Điểm";
            return null;
        }

        private async Task<string?> ValidateTeamSizeAsync(int teamSize, Guid categoryId)
        {
            var sport = await _context.SportCategories.AsNoTracking().Where(c => c.Id == categoryId).Select(c => new { c.Name, c.ScoringRule, c.SportType }).FirstOrDefaultAsync();
            if (sport == null) return null;
            var sizes = await SportTeamFormats.FormatSizesAsync(_context, categoryId);
            return SportTeamFormats.Validate(teamSize, sport.ScoringRule, sport.Name, sport.SportType, sizes.GetValueOrDefault(categoryId));
        }

        private async Task<string?> ValidateCategoryAsync(Guid categoryId)
        {
            if (categoryId == Guid.Empty) return "Vui lòng chọn môn thể thao";
            return await _context.SportCategories.AnyAsync(c => c.Id == categoryId && !c.IsDeleted)
                ? null
                : "Môn thể thao không tồn tại hoặc đã bị xóa";
        }

        private Task<bool> NameTakenAsync(Guid facilityId, string name, Guid? exceptCourtId)
        {
            var lower = name.ToLower();
            return _context.Courts.AnyAsync(c => c.FacilityId == facilityId && !c.IsDeleted && c.Name.ToLower() == lower
                && (exceptCourtId == null || c.Id != exceptCourtId));
        }
    }
}
