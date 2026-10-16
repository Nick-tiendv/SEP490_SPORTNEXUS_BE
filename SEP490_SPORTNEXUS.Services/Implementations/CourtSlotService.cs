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

            if (request.DateFrom == default || request.DateTo == default)
                return Bad("Vui lòng chọn khoảng ngày (DateFrom, DateTo)");
            if (request.DateFrom.Date > request.DateTo.Date)
                return Bad("DateFrom không được lớn hơn DateTo");
            if (request.DateFrom.Date < VietnamTime.Today)
                return Bad("Không thể sinh ca cho ngày đã qua");
            if ((request.DateTo.Date - request.DateFrom.Date).TotalDays + 1 > MaxRangeDays)
                return Bad($"Mỗi lần chỉ được sinh ca tối đa {MaxRangeDays} ngày");
            if (request.DurationMinutes < MinDurationMinutes || request.DurationMinutes > MaxDurationMinutes)
                return Bad($"Thời lượng mỗi ca phải từ {MinDurationMinutes} đến {MaxDurationMinutes} phút");
            if (request.OpenTime < TimeSpan.Zero || request.CloseTime > TimeSpan.FromHours(24))
                return Bad("Giờ mở / đóng cửa phải nằm trong khoảng 00:00 - 24:00");
            if (request.OpenTime >= request.CloseTime)
                return Bad("OpenTime phải nhỏ hơn CloseTime");
            if (request.Price.HasValue && (request.Price <= 0 || request.Price > MaxPrice))
                return Bad($"Giá ca phải lớn hơn 0 và không vượt quá {MaxPrice:N0}đ");

            int slotsPerDay = (int)((request.CloseTime - request.OpenTime).TotalMinutes / request.DurationMinutes);
            if (slotsPerDay == 0)
                return Bad("Khoảng giờ mở cửa ngắn hơn thời lượng 1 ca");
            int days = (int)(request.DateTo.Date - request.DateFrom.Date).TotalDays + 1;
            if (slotsPerDay * days > MaxSlotsPerRequest)
                return Bad($"Mỗi lần chỉ được sinh tối đa {MaxSlotsPerRequest} ca, hãy chia nhỏ khoảng ngày");

            var court = await _context.Courts.AsNoTracking().Include(c => c.Facility)
                .FirstOrDefaultAsync(c => c.Id == courtId && !c.IsDeleted && !c.Facility.IsDeleted);
            if (court == null) return new ApiResponse<object?> { StatusCode = 404, Message = "Không tìm thấy sân con", Data = null };
            if (court.Facility.OwnerId != ownerId) return new ApiResponse<object?> { StatusCode = 403, Message = "Bạn không có quyền sinh ca cho sân con này", Data = null };

            decimal price = request.Price ?? court.DefaultPrice;

            // Ngày và giờ chủ sân nhập là giờ Việt Nam; quy ra UTC để lưu
            var rangeStart = VietnamTime.StartOfDayUtc(request.DateFrom);
            var rangeEnd = VietnamTime.StartOfDayUtc(request.DateTo.Date.AddDays(1));
            var existingSlots = (await _slotRepo.GetSlotsByDateRangeAsync(courtId, rangeStart.AddDays(-1), rangeEnd)).ToList();

            var now = DateTimeOffset.UtcNow;
            var newSlots = new List<CourtSlot>();
            int createdCount = 0, updatedCount = 0, skippedCount = 0, pastCount = 0;

            for (var currentDate = request.DateFrom.Date; currentDate <= request.DateTo.Date; currentDate = currentDate.AddDays(1))
            {
                for (var currentTime = request.OpenTime;
                     currentTime.Add(TimeSpan.FromMinutes(request.DurationMinutes)) <= request.CloseTime;
                     currentTime = currentTime.Add(TimeSpan.FromMinutes(request.DurationMinutes)))
                {
                    var startTime = VietnamTime.ToUtc(currentDate, currentTime);
                    var endTime = startTime.AddMinutes(request.DurationMinutes);

                    if (startTime <= now)
                    {
                        pastCount++;
                        continue;
                    }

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
                    Price = price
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

        private static ApiResponse<object?> Bad(string message) => new ApiResponse<object?> { StatusCode = 400, Message = message, Data = null };
        private static ApiResponse<CourtSlotResponse?> SlotBad(string message) => new ApiResponse<CourtSlotResponse?> { StatusCode = 400, Message = message, Data = null };
    }
}
