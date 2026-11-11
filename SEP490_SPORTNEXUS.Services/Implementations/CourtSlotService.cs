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
        private const int MaxCalendarDays = 31;

        private readonly ICourtSlotRepository _slotRepo;
        private readonly ApplicationDbContext _context;

        public CourtSlotService(ICourtSlotRepository slotRepo, ApplicationDbContext context)
        {
            _slotRepo = slotRepo;
            _context = context;
        }

        /// <summary>
        /// Trả giờ ca theo múi giờ Việt Nam (+07:00) để FE hiển thị đúng.
        /// courtBookable: sân con và cơ sở đang nhận đặt; IsBookable = ca trống, chưa qua giờ và sân đang nhận đặt
        /// </summary>
        internal static CourtSlotResponse Map(CourtSlot s, bool courtBookable = false)
        {
            bool isPast = s.StartTime <= DateTimeOffset.UtcNow;
            return new CourtSlotResponse
            {
                Id = s.Id,
                CourtId = s.CourtId,
                StartTime = VietnamTime.ToVietnam(s.StartTime),
                EndTime = VietnamTime.ToVietnam(s.EndTime),
                Price = s.Price,
                Status = s.Status.ToString(),
                IsPast = isPast,
                IsBookable = courtBookable && !isPast && s.Status == CourtSlotStatus.Available
            };
        }

        public async Task<ApiResponse<object?>> GenerateCourtSlotsAsync(Guid courtId, Guid ownerId, GenerateCourtSlotsRequest request)
        {
            if (request == null) return Bad("Dữ liệu sinh ca không hợp lệ");

            var rangeError = ValidateDateRange(request.DateFrom, request.DateTo, allowPast: false);
            if (rangeError != null) return Bad(rangeError);
            if (request.DurationMinutes.HasValue && (request.DurationMinutes < MinDurationMinutes || request.DurationMinutes > MaxDurationMinutes))
                return Bad($"Thời lượng mỗi ca phải từ {MinDurationMinutes} đến {MaxDurationMinutes} phút");
            if (request.Price.HasValue && (request.Price <= 0 || request.Price > MaxPrice))
                return Bad($"Giá ca phải lớn hơn 0 và không vượt quá {MaxPrice:N0}đ");

            var court = await _context.Courts.AsNoTracking().Include(c => c.Facility).Include(c => c.Category)
                .FirstOrDefaultAsync(c => c.Id == courtId && !c.IsDeleted && !c.Facility.IsDeleted);
            if (court == null) return new ApiResponse<object?> { StatusCode = 404, Message = "Không tìm thấy sân con", Data = null };
            if (court.Facility.OwnerId != ownerId) return new ApiResponse<object?> { StatusCode = 403, Message = "Bạn không có quyền sinh ca cho sân con này", Data = null };
            // Không truyền thời lượng thì lấy thời lượng ca chủ sân chọn cho sân, chưa chọn thì theo môn (mặc định 120 phút)
            int duration = request.DurationMinutes ?? CourtSlotMerger.EffectiveMinutes(court.SlotMinutes, court.Category?.DefaultSlotMinutes);

            // Không truyền giờ thì lấy giờ mở / đóng cửa của cơ sở
            var openTime = request.OpenTime ?? court.Facility.OpenTime;
            var closeTime = request.CloseTime ?? court.Facility.CloseTime;
            if (!openTime.HasValue || !closeTime.HasValue)
                return Bad("Vui lòng nhập giờ mở / đóng cửa (hoặc cài đặt giờ mở cửa cho cơ sở)");
            if (openTime < TimeSpan.Zero || closeTime > TimeSpan.FromHours(24))
                return Bad("Giờ mở / đóng cửa phải nằm trong khoảng 00:00 - 24:00");
            if (openTime >= closeTime)
                return Bad("OpenTime phải nhỏ hơn CloseTime");

            int slotsPerDay = (int)((closeTime.Value - openTime.Value).TotalMinutes / duration);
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
                     currentTime.Add(TimeSpan.FromMinutes(duration)) <= closeTime.Value;
                     currentTime = currentTime.Add(TimeSpan.FromMinutes(duration)))
                {
                    var startTime = VietnamTime.ToUtc(currentDate, currentTime);
                    var endTime = startTime.AddMinutes(duration);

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

            try
            {
                if (newSlots.Any()) await _slotRepo.BulkInsertSlotsAsync(newSlots);
                else if (updatedCount > 0) await _slotRepo.SaveChangesAsync();
            }
            catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" })
            {
                // Ràng buộc không trùng giờ bắt đầu: có request sinh ca khác chạy cùng lúc
                _context.ChangeTracker.Clear();
                return new ApiResponse<object?> { StatusCode = 409, Message = "Đang có thao tác sinh ca khác cho sân này, vui lòng thử lại", Data = null };
            }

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

        /// <summary>
        /// Tự sinh ca cho các ngày sắp tới (giờ Việt Nam, từ hôm nay tới hôm nay + days - 1) của mọi sân con đang nhận đặt
        /// thuộc cơ sở bật AutoGenerateSlots. Chỉ sinh cho ngày sân chưa có ca nào (kể cả ca chủ sân đã xóa, để không sinh lại
        /// ngày chủ sân cố ý đóng). Khung ca và giá lấy theo cùng thứ của tuần trước (giữ giá giờ vàng); không có thì theo
        /// giờ mở cửa của cơ sở, thời lượng mặc định của môn và giá mặc định của sân con. Không bao giờ sửa ca có sẵn.
        /// </summary>
        public async Task<int> AutoGenerateUpcomingSlotsAsync(DateTimeOffset now, int days, System.Threading.CancellationToken ct = default, Guid? courtId = null)
        {
            if (days < 1) return 0;
            var today = VietnamTime.ToVietnam(now).Date;
            var windowStart = VietnamTime.StartOfDayUtc(today.AddDays(-7));
            var windowEnd = VietnamTime.StartOfDayUtc(today.AddDays(days));

            var courts = await _context.Courts.AsNoTracking().Where(FacilityRules.IsBookable)
                .Where(c => c.Facility.AutoGenerateSlots)
                .Where(c => courtId == null || c.Id == courtId)
                .Select(c => new { c.Id, c.DefaultPrice, c.Facility.OpenTime, c.Facility.CloseTime, SlotMinutes = c.SlotMinutes ?? (int?)c.Category.DefaultSlotMinutes })
                .ToListAsync(ct);

            int total = 0;
            foreach (var court in courts)
            {
                ct.ThrowIfCancellationRequested();
                // Lấy cả ca đã xóa để biết ngày nào chủ sân đã từng có / đã đóng
                var existing = await _context.CourtSlots.AsNoTracking()
                    .Where(s => s.CourtId == court.Id && s.StartTime >= windowStart && s.StartTime < windowEnd)
                    .Select(s => new { s.StartTime, s.EndTime, s.Price, s.IsDeleted })
                    .ToListAsync(ct);
                var byDay = existing.GroupBy(s => VietnamTime.ToVietnam(s.StartTime).Date).ToDictionary(g => g.Key, g => g.ToList());

                var created = new List<CourtSlot>();
                for (int i = 0; i < days; i++)
                {
                    var day = today.AddDays(i);
                    if (byDay.ContainsKey(day)) continue;

                    // Mẫu: các ca (chưa xóa) cùng thứ của tuần trước, kể cả ca vừa sinh trong lần chạy này
                    int duration = court.SlotMinutes is int d && d >= MinDurationMinutes && d <= MaxDurationMinutes ? d : CourtSlotMerger.DefaultSlotMinutes;
                    var template = byDay.TryGetValue(day.AddDays(-7), out var prev)
                        ? prev.Where(s => !s.IsDeleted).Select(s => (Start: s.StartTime.AddDays(7), End: s.EndTime.AddDays(7), s.Price)).ToList()
                        : new List<(DateTimeOffset Start, DateTimeOffset End, decimal Price)>();
                    // Chủ sân đã đổi thời lượng ca: không chép mẫu tuần trước (ca độ dài cũ), sinh lại theo giờ mở cửa.
                    // Ca đã đặt / đã gộp dài hơn vẫn là bội số thời lượng nên không tính là đổi
                    if (template.Any(s => (int)(s.End - s.Start).TotalMinutes % duration != 0)) template.Clear();
                    if (template.Count == 0 && court.OpenTime.HasValue && court.CloseTime.HasValue && court.OpenTime < court.CloseTime)
                    {
                        for (var t = court.OpenTime.Value; t.Add(TimeSpan.FromMinutes(duration)) <= court.CloseTime.Value; t = t.Add(TimeSpan.FromMinutes(duration)))
                        {
                            var start = VietnamTime.ToUtc(day, t);
                            template.Add((start, start.AddMinutes(duration), court.DefaultPrice));
                        }
                    }

                    var daySlots = template.Where(s => s.Start > now && s.Price > 0)
                        .Select(s => new CourtSlot { Id = Guid.NewGuid(), CourtId = court.Id, StartTime = s.Start, EndTime = s.End, Price = s.Price, Status = CourtSlotStatus.Available })
                        .ToList();
                    if (daySlots.Count == 0) continue;
                    created.AddRange(daySlots);
                    byDay[day] = daySlots.Select(s => new { s.StartTime, s.EndTime, s.Price, IsDeleted = false }).ToList();
                }

                if (created.Count == 0) continue;
                try
                {
                    await _context.CourtSlots.AddRangeAsync(created, ct);
                    await _context.SaveChangesAsync(ct);
                    total += created.Count;
                }
                catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" })
                {
                    // Chủ sân vừa sinh ca cùng lúc: bỏ qua sân này, lần chạy sau sẽ thử lại
                }
                finally
                {
                    _context.ChangeTracker.Clear();
                }
            }
            return total;
        }

        public async Task<ApiResponse<IEnumerable<CourtSlotResponse>>> GetTimeGridAsync(Guid courtId, DateTime date)
        {
            if (date == default) date = VietnamTime.Today;
            if (!await _context.Courts.AnyAsync(c => c.Id == courtId && !c.IsDeleted && !c.Facility.IsDeleted))
                return new ApiResponse<IEnumerable<CourtSlotResponse>> { StatusCode = 404, Message = "Không tìm thấy sân con", Data = null };

            // "date" là ngày theo giờ Việt Nam
            var startOfDay = VietnamTime.StartOfDayUtc(date);
            var endOfDay = startOfDay.AddDays(1).AddTicks(-1);

            bool courtBookable = await _context.Courts.Where(c => c.Id == courtId).Where(FacilityRules.IsBookable).AnyAsync();
            var mapped = (await _slotRepo.GetSlotsByDateRangeAsync(courtId, startOfDay, endOfDay)).Select(s => Map(s, courtBookable)).ToList();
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

            // Ca Reserved mà không còn trận nào đang dùng (giữ "mồ côi") thì chủ sân được mở / khóa lại
            if (slot.Status == CourtSlotStatus.Reserved && await IsHeldByActiveMatchAsync(slotId))
                return SlotBad("Ca sân đang được giữ cho giải đấu / trận đấu. Hãy bỏ giữ khung giờ của giải hoặc phân trận sang ca khác trước khi khóa / mở ca này.");

            if (slot.Status is CourtSlotStatus.Booked or CourtSlotStatus.Locking)
            {
                return SlotBad("Ca sân này đang có khách đặt. Vui lòng hủy đơn đặt sân của khách (POST /api/v1/bookings/owner/{bookingId}/cancel) để hoàn tiền cho khách trước khi khóa/mở lại ca sân.");
            }

            slot.Status = request.Status;
            slot.TournamentId = null;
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
            if (await IsHeldByActiveMatchAsync(slotId))
                return Bad("Ca sân đang được xếp cho trận đấu giải, không thể xóa");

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
            var res = await GetFacilityCalendarRangeAsync(facilityId, userId, date, date, isAdmin);
            return new ApiResponse<FacilityCalendarResponse?> { StatusCode = res.StatusCode, Message = res.Message, Data = res.Data?.Days.FirstOrDefault() };
        }

        public async Task<ApiResponse<FacilityCalendarRangeResponse?>> GetFacilityCalendarRangeAsync(Guid facilityId, Guid userId, DateTime from, DateTime to, bool isAdmin = false)
        {
            if (from == default) from = VietnamTime.Today;
            if (to == default) to = from.AddDays(6);
            if (from.Date > to.Date) return Fail<FacilityCalendarRangeResponse?>(400, "Ngày bắt đầu không được sau ngày kết thúc");
            if ((to.Date - from.Date).TotalDays + 1 > MaxCalendarDays) return Fail<FacilityCalendarRangeResponse?>(400, $"Chỉ xem được tối đa {MaxCalendarDays} ngày mỗi lần");

            var facility = await _context.Facilities.AsNoTracking().FirstOrDefaultAsync(f => f.Id == facilityId && !f.IsDeleted);
            if (facility == null) return Fail<FacilityCalendarRangeResponse?>(404, "Không tìm thấy cơ sở thể thao");
            if (facility.OwnerId != userId && !isAdmin) return Fail<FacilityCalendarRangeResponse?>(403, "Bạn không có quyền xem lịch của cơ sở này");

            var fromUtc = VietnamTime.StartOfDayUtc(from);
            var toUtc = VietnamTime.StartOfDayUtc(to.Date.AddDays(1));

            var courts = await _context.Courts.AsNoTracking()
                .Where(c => c.FacilityId == facilityId && !c.IsDeleted)
                .OrderBy(c => c.Name)
                .Select(c => new { c.Id, c.Name, c.Status, SportName = c.Category.Name })
                .ToListAsync();
            var courtIds = courts.Select(c => c.Id).ToList();

            var slots = await _context.CourtSlots.AsNoTracking()
                .Where(s => courtIds.Contains(s.CourtId) && !s.IsDeleted && s.StartTime >= fromUtc && s.StartTime < toUtc)
                .OrderBy(s => s.StartTime)
                .ToListAsync();
            var slotIds = slots.Select(s => s.Id).ToList();

            // Đơn còn hiệu lực của từng ca (mỗi ca tối đa 1 đơn chưa hủy)
            var bookings = (await _context.Bookings.AsNoTracking()
                .Where(b => slotIds.Contains(b.CourtSlotId) && !b.IsDeleted && b.Status != BookingStatus.CANCELLED)
                .Select(b => new { b.Id, b.CourtSlotId, b.Status, b.DynamicQRCode, HostName = b.Host.FullName, HostPhone = b.Host.Phone })
                .ToListAsync())
                .GroupBy(b => b.CourtSlotId).ToDictionary(g => g.Key, g => g.First());

            // Trận đấu giải đang giữ ca
            var matches = (await _context.BracketMatches.AsNoTracking()
                .Where(m => m.CourtSlotId != null && slotIds.Contains(m.CourtSlotId.Value) && !m.IsDeleted)
                .Select(m => new { m.Id, SlotId = m.CourtSlotId!.Value, m.RoundName, TournamentName = m.Tournament.Name })
                .ToListAsync())
                .GroupBy(m => m.SlotId).ToDictionary(g => g.Key, g => g.First());

            var blockTournamentIds = slots.Where(s => s.TournamentId != null).Select(s => s.TournamentId!.Value).Distinct().ToList();
            var tournamentNames = await _context.Tournaments.AsNoTracking()
                .Where(t => blockTournamentIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.Name);

            var now = DateTimeOffset.UtcNow;
            CalendarSlotDto ToDto(CourtSlot s)
            {
                var dto = new CalendarSlotDto
                {
                    Id = s.Id, CourtId = s.CourtId, Price = s.Price, Status = s.Status.ToString(),
                    StartTime = VietnamTime.ToVietnam(s.StartTime), EndTime = VietnamTime.ToVietnam(s.EndTime),
                    IsPast = s.StartTime <= now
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
                if (s.TournamentId.HasValue)
                {
                    dto.TournamentId = s.TournamentId;
                    dto.TournamentName = tournamentNames.GetValueOrDefault(s.TournamentId.Value);
                }
                if (matches.TryGetValue(s.Id, out var m))
                {
                    dto.MatchId = m.Id;
                    dto.MatchName = $"{m.TournamentName} - {m.RoundName}";
                }
                return dto;
            }

            var days = Enumerable.Range(0, (int)(to.Date - from.Date).TotalDays + 1).Select(i => from.Date.AddDays(i)).Select(day =>
            {
                var daySlots = slots.Where(s => VietnamTime.ToVietnam(s.StartTime).Date == day).ToList();
                return new FacilityCalendarResponse
                {
                    FacilityId = facility.Id,
                    FacilityName = facility.Name,
                    Date = day,
                    TotalSlots = daySlots.Count,
                    BookedSlots = daySlots.Count(s => s.Status == CourtSlotStatus.Booked),
                    AvailableSlots = daySlots.Count(s => s.Status == CourtSlotStatus.Available),
                    LockedSlots = daySlots.Count(s => s.Status == CourtSlotStatus.Maintenance),
                    ReservedSlots = daySlots.Count(s => s.Status == CourtSlotStatus.Reserved),
                    Courts = courts.Select(c => new CalendarCourtDto
                    {
                        CourtId = c.Id,
                        CourtName = c.Name,
                        SportName = c.SportName,
                        Status = c.Status,
                        Slots = daySlots.Where(s => s.CourtId == c.Id).Select(ToDto).ToList()
                    }).ToList()
                };
            }).ToList();

            return new ApiResponse<FacilityCalendarRangeResponse?>
            {
                StatusCode = 200,
                Message = "Success",
                Data = new FacilityCalendarRangeResponse
                {
                    FacilityId = facility.Id,
                    FacilityName = facility.Name,
                    From = from.Date,
                    To = to.Date,
                    TotalSlots = slots.Count,
                    BookedSlots = slots.Count(s => s.Status == CourtSlotStatus.Booked),
                    AvailableSlots = slots.Count(s => s.Status == CourtSlotStatus.Available),
                    LockedSlots = slots.Count(s => s.Status == CourtSlotStatus.Maintenance),
                    ReservedSlots = slots.Count(s => s.Status == CourtSlotStatus.Reserved),
                    Days = days
                }
            };
        }

        public async Task<ApiResponse<FacilityAvailabilityResponse?>> GetFacilityAvailabilityAsync(Guid facilityId, DateTime date, Guid? categoryId)
        {
            if (date == default) date = VietnamTime.Today;
            if (date.Date < VietnamTime.Today) return Fail<FacilityAvailabilityResponse?>(400, "Không xem được lịch trống của ngày đã qua");

            // Chỉ cơ sở đang hiện công khai
            var facility = await _context.Facilities.AsNoTracking().Where(FacilityRules.IsPublic).FirstOrDefaultAsync(f => f.Id == facilityId);
            if (facility == null) return Fail<FacilityAvailabilityResponse?>(404, "Không tìm thấy cơ sở thể thao");

            var courts = await _context.Courts.AsNoTracking()
                .Where(c => c.FacilityId == facilityId && !c.IsDeleted && (categoryId == null || c.CategoryId == categoryId))
                .OrderBy(c => c.Name)
                .Select(c => new { c.Id, c.Name, c.Status, c.CategoryId, SportName = c.Category.Name, c.DefaultPrice })
                .ToListAsync();
            var courtIds = courts.Select(c => c.Id).ToList();

            var fromUtc = VietnamTime.StartOfDayUtc(date);
            var slots = await _context.CourtSlots.AsNoTracking()
                .Where(s => courtIds.Contains(s.CourtId) && !s.IsDeleted && s.StartTime >= fromUtc && s.StartTime < fromUtc.AddDays(1))
                .OrderBy(s => s.StartTime)
                .ToListAsync();

            var result = new FacilityAvailabilityResponse
            {
                FacilityId = facility.Id,
                FacilityName = facility.Name,
                Date = date.Date,
                OpenTime = facility.OpenTime,
                CloseTime = facility.CloseTime,
                Courts = courts.Select(c =>
                {
                    bool courtBookable = c.Status == CourtStatuses.Active;
                    var courtSlots = slots.Where(s => s.CourtId == c.Id).Select(s => Map(s, courtBookable)).ToList();
                    return new AvailabilityCourtDto
                    {
                        CourtId = c.Id,
                        CourtName = c.Name,
                        CategoryId = c.CategoryId,
                        SportName = c.SportName,
                        Status = c.Status,
                        DefaultPrice = c.DefaultPrice,
                        IsBookable = courtBookable,
                        AvailableSlots = courtSlots.Count(s => s.IsBookable),
                        Slots = courtSlots
                    };
                }).ToList()
            };
            result.AvailableSlots = result.Courts.Sum(c => c.AvailableSlots);

            return new ApiResponse<FacilityAvailabilityResponse?>
            {
                StatusCode = 200,
                Message = result.AvailableSlots == 0 ? "Không còn ca trống trong ngày này" : "Success",
                Data = result
            };
        }

        public async Task<ApiResponse<List<FacilityGenerateResultItem>?>> GenerateFacilitySlotsAsync(Guid facilityId, Guid ownerId, GenerateFacilitySlotsRequest request)
        {
            if (request == null) return Fail<List<FacilityGenerateResultItem>?>(400, "Dữ liệu sinh ca không hợp lệ");

            var facility = await _context.Facilities.AsNoTracking().FirstOrDefaultAsync(f => f.Id == facilityId && !f.IsDeleted);
            if (facility == null) return Fail<List<FacilityGenerateResultItem>?>(404, "Không tìm thấy cơ sở thể thao");
            if (facility.OwnerId != ownerId) return Fail<List<FacilityGenerateResultItem>?>(403, "Bạn không có quyền sinh ca cho cơ sở này");

            // Mặc định: mọi sân con chưa xóa và không ngưng sử dụng
            var courtQuery = _context.Courts.AsNoTracking().Where(c => c.FacilityId == facilityId && !c.IsDeleted);
            if (request.CourtIds != null && request.CourtIds.Count > 0)
            {
                var ids = request.CourtIds.Distinct().ToList();
                if (await courtQuery.CountAsync(c => ids.Contains(c.Id)) != ids.Count)
                    return Fail<List<FacilityGenerateResultItem>?>(400, "Có sân con không thuộc cơ sở này hoặc đã bị xóa");
                courtQuery = courtQuery.Where(c => ids.Contains(c.Id));
            }
            else courtQuery = courtQuery.Where(c => c.Status != CourtStatuses.Inactive);

            var courts = await courtQuery.OrderBy(c => c.Name).Select(c => new { c.Id, c.Name }).ToListAsync();
            if (courts.Count == 0) return Fail<List<FacilityGenerateResultItem>?>(400, "Cơ sở chưa có sân con nào để sinh ca");

            var results = new List<FacilityGenerateResultItem>();
            foreach (var court in courts)
            {
                var res = await GenerateCourtSlotsAsync(court.Id, ownerId, request);
                // Lỗi dữ liệu đầu vào giống nhau cho mọi sân: trả lỗi ngay
                if (res.StatusCode == 400 && results.Count == 0)
                    return Fail<List<FacilityGenerateResultItem>?>(400, res.Message);

                var data = res.Data;
                int Get(string name) => data == null ? 0 : (int)(data.GetType().GetProperty(name)?.GetValue(data) ?? 0);
                results.Add(new FacilityGenerateResultItem
                {
                    CourtId = court.Id,
                    CourtName = court.Name,
                    Success = res.StatusCode is 200 or 201,
                    Message = res.Message,
                    CreatedSlots = Get("CreatedSlots"),
                    UpdatedSlots = Get("UpdatedSlots"),
                    SkippedSlots = Get("SkippedSlots"),
                    PastSlots = Get("PastSlots")
                });
            }

            int created = results.Sum(r => r.CreatedSlots);
            return new ApiResponse<List<FacilityGenerateResultItem>?>
            {
                StatusCode = created > 0 ? 201 : 200,
                Message = $"Sinh ca cho {results.Count(r => r.Success)}/{results.Count} sân con: tạo mới {created}, cập nhật giá {results.Sum(r => r.UpdatedSlots)} ca",
                Data = results
            };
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

        /// <summary>Ca đang bị giữ bởi trận đấu chưa kết thúc hoặc khung giờ của giải còn diễn ra</summary>
        private Task<bool> IsHeldByActiveMatchAsync(Guid slotId) => SlotHoldRules.IsSlotHeldAsync(_context, slotId);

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
