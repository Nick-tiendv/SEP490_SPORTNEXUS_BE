using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Repositories.Repository;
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
    public class CourtSlotService : ICourtSlotService
    {
        private const int MaxRangeDays = 92;
        private const int MaxSlotsPerRequest = 5000;
        private const int MinDurationMinutes = 15;
        private const int MaxDurationMinutes = 480;
        private const decimal MaxPrice = 100_000_000m;

        private readonly ICourtSlotRepository _slotRepo;
        private readonly ApplicationDbContext _context;

        public CourtSlotService(ICourtSlotRepository slotRepo, ApplicationDbContext context)
        {
            _slotRepo = slotRepo;
            _context = context;
        }

        /// <summary>Trả giờ ca theo múi giờ Việt Nam (+07:00) để FE hiển thị đúng</summary>
        internal static CourtSlotResponse Map(CourtSlot s) => new CourtSlotResponse
        {
            Id = s.Id,
            CourtId = s.CourtId,
            StartTime = VietnamTime.ToVietnam(s.StartTime),
            EndTime = VietnamTime.ToVietnam(s.EndTime),
            Price = s.Price,
            Status = s.Status.ToString()
        };

        public async Task<ApiResponse<object?>> GenerateCourtSlotsAsync(Guid courtId, Guid ownerId, GenerateCourtSlotsRequest request)
        {
            if (request == null) return Bad("Dữ liệu sinh ca không hợp lệ");

            var rangeError = ValidateDateRange(request.DateFrom, request.DateTo, allowPast: false);
            if (rangeError != null) return Bad(rangeError);
            if (request.DurationMinutes < MinDurationMinutes || request.DurationMinutes > MaxDurationMinutes)
                return Bad($"Thời lượng mỗi ca phải từ {MinDurationMinutes} đến {MaxDurationMinutes} phút");
            if (request.Price.HasValue && (request.Price <= 0 || request.Price > MaxPrice))
                return Bad($"Giá ca phải lớn hơn 0 và không vượt quá {MaxPrice:N0}đ");

            var court = await _context.Courts.AsNoTracking().Include(c => c.Facility)
                .FirstOrDefaultAsync(c => c.Id == courtId && !c.IsDeleted && !c.Facility.IsDeleted);
            if (court == null) return new ApiResponse<object?> { StatusCode = 404, Message = "Không tìm thấy sân con", Data = null };
            if (court.Facility.OwnerId != ownerId) return new ApiResponse<object?> { StatusCode = 403, Message = "Bạn không có quyền sinh ca cho sân con này", Data = null };

            // Không truyền giờ thì lấy giờ mở / đóng cửa của cơ sở
            var openTime = request.OpenTime ?? court.Facility.OpenTime;
            var closeTime = request.CloseTime ?? court.Facility.CloseTime;
            if (!openTime.HasValue || !closeTime.HasValue)
                return Bad("Vui lòng nhập giờ mở / đóng cửa (hoặc cài đặt giờ mở cửa cho cơ sở)");
            if (openTime < TimeSpan.Zero || closeTime > TimeSpan.FromHours(24))
                return Bad("Giờ mở / đóng cửa phải nằm trong khoảng 00:00 - 24:00");
            if (openTime >= closeTime)
                return Bad("OpenTime phải nhỏ hơn CloseTime");

            int slotsPerDay = (int)((closeTime.Value - openTime.Value).TotalMinutes / request.DurationMinutes);
            if (slotsPerDay == 0)
                return Bad("Khoảng giờ mở cửa ngắn hơn thời lượng 1 ca");
            int days = (int)(request.DateTo.Date - request.DateFrom.Date).TotalDays + 1;
            if (slotsPerDay * days > MaxSlotsPerRequest)
                return Bad($"Mỗi lần chỉ được sinh tối đa {MaxSlotsPerRequest} ca, hãy chia nhỏ khoảng ngày");

            var rules = request.PriceRules ?? new List<SlotPriceRule>();
            foreach (var rule in rules)
            {
                if (rule.StartTime < TimeSpan.Zero || rule.EndTime > TimeSpan.FromHours(24) || rule.StartTime >= rule.EndTime)
                    return Bad("Khung giờ của bảng giá không hợp lệ (StartTime phải trước EndTime, trong khoảng 00:00 - 24:00)");
                if (rule.Price <= 0 || rule.Price > MaxPrice)
                    return Bad($"Giá trong bảng giá phải lớn hơn 0 và không vượt quá {MaxPrice:N0}đ");
                if (rule.DaysOfWeek != null && rule.DaysOfWeek.Any(d => !Enum.IsDefined(d)))
                    return Bad("Thứ trong bảng giá chỉ nhận 0 (Chủ nhật) đến 6 (Thứ 7)");
            }

            decimal basePrice = request.Price ?? court.DefaultPrice;

            // Ngày và giờ chủ sân nhập là giờ Việt Nam; quy ra UTC để lưu
            var rangeStart = VietnamTime.StartOfDayUtc(request.DateFrom);
            var rangeEnd = VietnamTime.StartOfDayUtc(request.DateTo.Date.AddDays(1));
            var existingSlots = (await _slotRepo.GetSlotsByDateRangeAsync(courtId, rangeStart.AddDays(-1), rangeEnd)).ToList();

            var now = DateTimeOffset.UtcNow;
            var newSlots = new List<CourtSlot>();
            int createdCount = 0, updatedCount = 0, skippedCount = 0, pastCount = 0;

            for (var currentDate = request.DateFrom.Date; currentDate <= request.DateTo.Date; currentDate = currentDate.AddDays(1))
            {
                for (var currentTime = openTime.Value;
                     currentTime.Add(TimeSpan.FromMinutes(request.DurationMinutes)) <= closeTime.Value;
                     currentTime = currentTime.Add(TimeSpan.FromMinutes(request.DurationMinutes)))
                {
                    var startTime = VietnamTime.ToUtc(currentDate, currentTime);
                    var endTime = startTime.AddMinutes(request.DurationMinutes);

                    if (startTime <= now)
                    {
                        pastCount++;
                        continue;
                    }

                    var day = currentDate.DayOfWeek;
                    var time = currentTime;
                    decimal price = rules.FirstOrDefault(r => time >= r.StartTime && time < r.EndTime
                        && (r.DaysOfWeek == null || r.DaysOfWeek.Count == 0 || r.DaysOfWeek.Contains(day)))?.Price ?? basePrice;

                    var overlapping = existingSlots.Where(s => s.StartTime < endTime && s.EndTime > startTime).ToList();
                    if (overlapping.Count == 0)
                    {
                        var newSlot = new CourtSlot
                        {
                            Id = Guid.NewGuid(),
                            CourtId = courtId,
                            StartTime = startTime,
                            EndTime = endTime,
                            Price = price,
                            Status = CourtSlotStatus.Available
                        };
                        newSlots.Add(newSlot);
                        existingSlots.Add(newSlot); // tránh sinh trùng trong cùng 1 lần
                        createdCount++;
                    }
                    else if (overlapping.Count == 1 && overlapping[0].StartTime == startTime && overlapping[0].EndTime == endTime
                             && overlapping[0].Status == CourtSlotStatus.Available)
                    {
                        // Trùng khớp ca trống có sẵn: chỉ cập nhật giá nếu khác
                        if (overlapping[0].Price != price)
                        {
                            overlapping[0].Price = price;
                            _slotRepo.Update(overlapping[0]);
                            updatedCount++;
                        }
                        else skippedCount++;
                    }
                    else
                    {
                        // Ca đã đặt / bảo trì, hoặc lệch khung giờ với ca có sẵn: giữ nguyên
                        skippedCount++;
                    }
                }
            }

            if (newSlots.Any()) await _slotRepo.BulkInsertSlotsAsync(newSlots);
            else if (updatedCount > 0) await _slotRepo.SaveChangesAsync();

            var message = $"Sinh ca thành công: tạo mới {createdCount}, cập nhật giá {updatedCount}, bỏ qua {skippedCount} ca trùng/đã đặt";
            if (pastCount > 0) message += $", bỏ qua {pastCount} ca đã qua giờ";

            return new ApiResponse<object?>
            {
                StatusCode = createdCount > 0 ? 201 : 200,
                Message = message,
                Data = new
                {
                    CreatedSlots = createdCount,
                    UpdatedSlots = updatedCount,
                    SkippedSlots = skippedCount,
                    PastSlots = pastCount,
                    TotalProcessed = createdCount + updatedCount + skippedCount + pastCount,
                    Price = basePrice,
                    OpenTime = openTime,
                    CloseTime = closeTime
                }
            };
        }

        public async Task<ApiResponse<IEnumerable<CourtSlotResponse>>> GetTimeGridAsync(Guid courtId, DateTime date)
        {
            if (date == default) date = VietnamTime.Today;
            if (!await _context.Courts.AnyAsync(c => c.Id == courtId && !c.IsDeleted && !c.Facility.IsDeleted))
                return new ApiResponse<IEnumerable<CourtSlotResponse>> { StatusCode = 404, Message = "Không tìm thấy sân con", Data = null };

            // "date" là ngày theo giờ Việt Nam
            var startOfDay = VietnamTime.StartOfDayUtc(date);
            var endOfDay = startOfDay.AddDays(1).AddTicks(-1);

            var mapped = (await _slotRepo.GetSlotsByDateRangeAsync(courtId, startOfDay, endOfDay)).Select(Map).ToList();
            if (mapped.Count == 0) return new ApiResponse<IEnumerable<CourtSlotResponse>> { StatusCode = 200, Message = "Không có ca nào trong ngày này", Data = mapped };
            return new ApiResponse<IEnumerable<CourtSlotResponse>> { StatusCode = 200, Message = "Success", Data = mapped };
        }

        public async Task<ApiResponse<CourtSlotResponse?>> UpdateSlotStatusAsync(Guid slotId, Guid ownerId, UpdateSlotStatusRequest request, bool isAdmin = false)
        {
            if (request == null) return SlotBad("Dữ liệu cập nhật không hợp lệ");

            var slot = await _context.CourtSlots.Include(s => s.Court).ThenInclude(c => c.Facility)
                .FirstOrDefaultAsync(s => s.Id == slotId && !s.IsDeleted && !s.Court.IsDeleted && !s.Court.Facility.IsDeleted);
            if (slot == null) return new ApiResponse<CourtSlotResponse?> { StatusCode = 404, Message = "Không tìm thấy ca sân", Data = null };
            if (slot.Court.Facility.OwnerId != ownerId && !isAdmin) return new ApiResponse<CourtSlotResponse?> { StatusCode = 403, Message = "Bạn không có quyền chỉnh sửa ca sân này", Data = null };

            if (!Enum.IsDefined(request.Status) || request.Status is not (CourtSlotStatus.Available or CourtSlotStatus.Maintenance))
                return SlotBad("Chỉ được chuyển ca sang Available (mở) hoặc Maintenance (khóa / bảo trì)");
            if (slot.EndTime <= DateTimeOffset.UtcNow)
                return SlotBad("Ca sân đã qua, không thể chỉnh sửa");
            if (request.Price.HasValue && (request.Price.Value <= 0 || request.Price.Value > MaxPrice))
                return SlotBad($"Giá ca sân phải lớn hơn 0 và không vượt quá {MaxPrice:N0}đ");

            if (slot.Status is CourtSlotStatus.Booked or CourtSlotStatus.Locking)
            {
                return SlotBad("Ca sân này đang có khách đặt. Vui lòng hủy đơn đặt sân của khách (POST /api/v1/bookings/owner/{bookingId}/cancel) để hoàn tiền cho khách trước khi khóa/mở lại ca sân.");
            }

            slot.Status = request.Status;
            if (request.Price.HasValue) slot.Price = request.Price.Value;
            await _context.SaveChangesAsync();

            return new ApiResponse<CourtSlotResponse?> { StatusCode = 200, Message = "Cập nhật ca sân thành công", Data = Map(slot) };
        }

        public async Task<ApiResponse<object?>> DeleteSlotAsync(Guid slotId, Guid ownerId, bool isAdmin = false)
        {
            var slot = await _context.CourtSlots.Include(s => s.Court).ThenInclude(c => c.Facility)
                .FirstOrDefaultAsync(s => s.Id == slotId && !s.IsDeleted && !s.Court.IsDeleted && !s.Court.Facility.IsDeleted);
            if (slot == null) return new ApiResponse<object?> { StatusCode = 404, Message = "Không tìm thấy ca sân", Data = null };
            if (slot.Court.Facility.OwnerId != ownerId && !isAdmin) return new ApiResponse<object?> { StatusCode = 403, Message = "Bạn không có quyền xóa ca sân này", Data = null };
            if (slot.StartTime <= DateTimeOffset.UtcNow) return Bad("Ca sân đã bắt đầu hoặc đã qua, không thể xóa");
            if (slot.Status is CourtSlotStatus.Booked or CourtSlotStatus.Locking) return Bad("Ca sân đang có khách đặt, không thể xóa");
            if (await _context.BracketMatches.AnyAsync(m => m.CourtSlotId == slotId)) return Bad("Ca sân đang được xếp cho trận đấu giải, không thể xóa");

            slot.IsDeleted = true;
            await _context.SaveChangesAsync();
            return new ApiResponse<object?> { StatusCode = 200, Message = "Đã xóa ca sân", Data = null };
        }

        public async Task<ApiResponse<BulkSlotResultResponse?>> BulkUpdateSlotsAsync(Guid facilityId, Guid ownerId, BulkUpdateSlotsRequest request, bool isAdmin = false)
        {
            if (request == null) return Fail<BulkSlotResultResponse?>(400, "Dữ liệu không hợp lệ");
            var action = (request.Action ?? "").Trim().ToUpperInvariant();
            if (action is not ("LOCK" or "UNLOCK" or "SET_PRICE"))
                return Fail<BulkSlotResultResponse?>(400, "action chỉ nhận: LOCK, UNLOCK, SET_PRICE");
            if (action == "SET_PRICE" && (!request.Price.HasValue || request.Price <= 0 || request.Price > MaxPrice))
                return Fail<BulkSlotResultResponse?>(400, $"Vui lòng nhập giá mới lớn hơn 0 và không vượt quá {MaxPrice:N0}đ");

            var (slots, error) = await FindSlotsAsync(facilityId, ownerId, request, isAdmin);
            if (error != null) return error;

            int affected = 0;
            foreach (var slot in slots!)
            {
                switch (action)
                {
                    case "LOCK" when slot.Status == CourtSlotStatus.Available:
                        slot.Status = CourtSlotStatus.Maintenance;
                        affected++;
                        break;
                    case "UNLOCK" when slot.Status == CourtSlotStatus.Maintenance:
                        slot.Status = CourtSlotStatus.Available;
                        affected++;
                        break;
                    case "SET_PRICE" when slot.Status is CourtSlotStatus.Available or CourtSlotStatus.Maintenance:
                        if (slot.Price != request.Price!.Value)
                        {
                            slot.Price = request.Price.Value;
                            affected++;
                        }
                        break;
                }
            }
            await _context.SaveChangesAsync();

            var verb = action switch { "LOCK" => "Đã khóa", "UNLOCK" => "Đã mở lại", _ => "Đã đổi giá" };
            return new ApiResponse<BulkSlotResultResponse?>
            {
                StatusCode = 200,
                Message = slots.Count == 0 ? "Không có ca nào khớp điều kiện" : $"{verb} {affected}/{slots.Count} ca",
                Data = new BulkSlotResultResponse { MatchedSlots = slots.Count, AffectedSlots = affected, SkippedSlots = slots.Count - affected }
            };
        }

        public async Task<ApiResponse<BulkSlotResultResponse?>> BulkDeleteSlotsAsync(Guid facilityId, Guid ownerId, BulkSlotFilterRequest request, bool isAdmin = false)
        {
            if (request == null) return Fail<BulkSlotResultResponse?>(400, "Dữ liệu không hợp lệ");
            var (slots, error) = await FindSlotsAsync(facilityId, ownerId, request, isAdmin);
            if (error != null) return error;

            var slotIds = slots!.Select(s => s.Id).ToList();
            var usedByMatch = (await _context.BracketMatches.Where(m => m.CourtSlotId != null && slotIds.Contains(m.CourtSlotId.Value))
                .Select(m => m.CourtSlotId!.Value).ToListAsync()).ToHashSet();

            int affected = 0;
            foreach (var slot in slots!.Where(s => (s.Status is CourtSlotStatus.Available or CourtSlotStatus.Maintenance) && !usedByMatch.Contains(s.Id)))
            {
                slot.IsDeleted = true;
                affected++;
            }
            await _context.SaveChangesAsync();

            return new ApiResponse<BulkSlotResultResponse?>
            {
                StatusCode = 200,
                Message = slots.Count == 0 ? "Không có ca nào khớp điều kiện" : $"Đã xóa {affected}/{slots.Count} ca (ca đã có người đặt được giữ lại)",
                Data = new BulkSlotResultResponse { MatchedSlots = slots.Count, AffectedSlots = affected, SkippedSlots = slots.Count - affected }
            };
        }

        public async Task<ApiResponse<FacilityCalendarResponse?>> GetFacilityCalendarAsync(Guid facilityId, Guid userId, DateTime date, bool isAdmin = false)
        {
            if (date == default) date = VietnamTime.Today;
            var facility = await _context.Facilities.AsNoTracking().FirstOrDefaultAsync(f => f.Id == facilityId && !f.IsDeleted);
            if (facility == null) return Fail<FacilityCalendarResponse?>(404, "Không tìm thấy cơ sở thể thao");
            if (facility.OwnerId != userId && !isAdmin) return Fail<FacilityCalendarResponse?>(403, "Bạn không có quyền xem lịch của cơ sở này");

            var from = VietnamTime.StartOfDayUtc(date);
            var to = from.AddDays(1);

            var courts = await _context.Courts.AsNoTracking()
                .Where(c => c.FacilityId == facilityId && !c.IsDeleted)
                .OrderBy(c => c.Name)
                .Select(c => new { c.Id, c.Name, c.Status, SportName = c.Category.Name })
                .ToListAsync();
            var courtIds = courts.Select(c => c.Id).ToList();

            var slots = await _context.CourtSlots.AsNoTracking()
                .Where(s => courtIds.Contains(s.CourtId) && !s.IsDeleted && s.StartTime >= from && s.StartTime < to)
                .OrderBy(s => s.StartTime)
                .ToListAsync();
            var slotIds = slots.Select(s => s.Id).ToList();

            // Đơn còn hiệu lực của từng ca (mỗi ca tối đa 1 đơn chưa hủy)
            var bookings = (await _context.Bookings.AsNoTracking()
                .Where(b => slotIds.Contains(b.CourtSlotId) && !b.IsDeleted && b.Status != BookingStatus.CANCELLED)
                .Select(b => new { b.Id, b.CourtSlotId, b.Status, b.DynamicQRCode, HostName = b.Host.FullName, HostPhone = b.Host.Phone })
                .ToListAsync())
                .GroupBy(b => b.CourtSlotId).ToDictionary(g => g.Key, g => g.First());

            var result = new FacilityCalendarResponse
            {
                FacilityId = facility.Id,
                FacilityName = facility.Name,
                Date = date.Date,
                TotalSlots = slots.Count,
                BookedSlots = slots.Count(s => s.Status == CourtSlotStatus.Booked),
                AvailableSlots = slots.Count(s => s.Status == CourtSlotStatus.Available),
                LockedSlots = slots.Count(s => s.Status == CourtSlotStatus.Maintenance),
                Courts = courts.Select(c => new CalendarCourtDto
                {
                    CourtId = c.Id,
                    CourtName = c.Name,
                    SportName = c.SportName,
                    Status = c.Status,
                    Slots = slots.Where(s => s.CourtId == c.Id).Select(s =>
                    {
                        var dto = new CalendarSlotDto
                        {
                            Id = s.Id, CourtId = s.CourtId, Price = s.Price, Status = s.Status.ToString(),
                            StartTime = VietnamTime.ToVietnam(s.StartTime), EndTime = VietnamTime.ToVietnam(s.EndTime)
                        };
                        if (bookings.TryGetValue(s.Id, out var b))
                        {
                            // Đơn vãng lai lưu tên / SĐT khách trong DynamicQRCode dạng WALKIN|tên|sđt|ghi chú
                            var parts = b.DynamicQRCode != null && b.DynamicQRCode.StartsWith("WALKIN|", StringComparison.OrdinalIgnoreCase) ? b.DynamicQRCode.Split('|') : null;
                            dto.BookingId = b.Id;
                            dto.BookingStatus = b.Status.ToString();
                            dto.IsWalkIn = parts != null;
                            dto.CustomerName = parts != null && parts.Length >= 2 && !string.IsNullOrWhiteSpace(parts[1]) ? parts[1] : b.HostName;
                            dto.CustomerPhone = parts != null && parts.Length >= 3 && !string.IsNullOrWhiteSpace(parts[2]) ? parts[2] : b.HostPhone;
                        }
                        return dto;
                    }).ToList()
                }).ToList()
            };
            return new ApiResponse<FacilityCalendarResponse?> { StatusCode = 200, Message = "Success", Data = result };
        }

        /// <summary>Tìm các ca chưa bắt đầu của cơ sở khớp bộ lọc (tracking để cập nhật)</summary>
        private async Task<(List<CourtSlot>? Slots, ApiResponse<BulkSlotResultResponse?>? Error)> FindSlotsAsync(Guid facilityId, Guid ownerId, BulkSlotFilterRequest request, bool isAdmin)
        {
            var rangeError = ValidateDateRange(request.DateFrom, request.DateTo, allowPast: true);
            if (rangeError != null) return (null, Fail<BulkSlotResultResponse?>(400, rangeError));
            if (request.StartTime.HasValue != request.EndTime.HasValue)
                return (null, Fail<BulkSlotResultResponse?>(400, "Vui lòng truyền đủ cả StartTime và EndTime"));
            if (request.StartTime.HasValue && (request.StartTime < TimeSpan.Zero || request.EndTime > TimeSpan.FromHours(24) || request.StartTime >= request.EndTime))
                return (null, Fail<BulkSlotResultResponse?>(400, "Khung giờ không hợp lệ (StartTime phải trước EndTime, trong khoảng 00:00 - 24:00)"));
            if (request.DaysOfWeek != null && request.DaysOfWeek.Any(d => !Enum.IsDefined(d)))
                return (null, Fail<BulkSlotResultResponse?>(400, "Thứ chỉ nhận 0 (Chủ nhật) đến 6 (Thứ 7)"));

            var facility = await _context.Facilities.AsNoTracking().FirstOrDefaultAsync(f => f.Id == facilityId && !f.IsDeleted);
            if (facility == null) return (null, Fail<BulkSlotResultResponse?>(404, "Không tìm thấy cơ sở thể thao"));
            if (facility.OwnerId != ownerId && !isAdmin) return (null, Fail<BulkSlotResultResponse?>(403, "Bạn không có quyền quản lý ca của cơ sở này"));

            var courtQuery = _context.Courts.Where(c => c.FacilityId == facilityId && !c.IsDeleted);
            if (request.CourtIds != null && request.CourtIds.Count > 0)
            {
                var ids = request.CourtIds.Distinct().ToList();
                if (await courtQuery.CountAsync(c => ids.Contains(c.Id)) != ids.Count)
                    return (null, Fail<BulkSlotResultResponse?>(400, "Có sân con không thuộc cơ sở này hoặc đã bị xóa"));
                courtQuery = courtQuery.Where(c => ids.Contains(c.Id));
            }
            var courtIds = await courtQuery.Select(c => c.Id).ToListAsync();

            var now = DateTimeOffset.UtcNow;
            var from = VietnamTime.StartOfDayUtc(request.DateFrom);
            var to = VietnamTime.StartOfDayUtc(request.DateTo.Date.AddDays(1));
            var slots = await _context.CourtSlots
                .Where(s => courtIds.Contains(s.CourtId) && !s.IsDeleted && s.StartTime >= from && s.StartTime < to && s.StartTime > now)
                .ToListAsync();

            // Lọc khung giờ / thứ theo giờ Việt Nam
            slots = slots.Where(s =>
            {
                var local = VietnamTime.ToVietnam(s.StartTime);
                if (request.StartTime.HasValue && (local.TimeOfDay < request.StartTime || local.TimeOfDay >= request.EndTime)) return false;
                if (request.DaysOfWeek != null && request.DaysOfWeek.Count > 0 && !request.DaysOfWeek.Contains(local.DayOfWeek)) return false;
                return true;
            }).ToList();
            return (slots, null);
        }

        private static string? ValidateDateRange(DateTime from, DateTime to, bool allowPast)
        {
            if (from == default || to == default) return "Vui lòng chọn khoảng ngày (DateFrom, DateTo)";
            if (from.Date > to.Date) return "DateFrom không được lớn hơn DateTo";
            if (!allowPast && from.Date < VietnamTime.Today) return "Không thể sinh ca cho ngày đã qua";
            if (allowPast && to.Date < VietnamTime.Today) return "Khoảng ngày đã qua, không còn ca nào để thao tác";
            if ((to.Date - from.Date).TotalDays + 1 > MaxRangeDays) return $"Mỗi lần chỉ được thao tác tối đa {MaxRangeDays} ngày";
            return null;
        }

        private static ApiResponse<object?> Bad(string message) => new ApiResponse<object?> { StatusCode = 400, Message = message, Data = null };
        private static ApiResponse<CourtSlotResponse?> SlotBad(string message) => new ApiResponse<CourtSlotResponse?> { StatusCode = 400, Message = message, Data = null };
        private static ApiResponse<T> Fail<T>(int statusCode, string message) => new() { StatusCode = statusCode, Message = message, Data = default };
    }
}
