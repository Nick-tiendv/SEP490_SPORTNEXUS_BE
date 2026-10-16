using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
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
    public class CourtSlotService : ICourtSlotService
    {
        private readonly ICourtSlotRepository _slotRepo;
        private readonly ICourtRepository _courtRepo;
        private readonly IFacilityRepository _facilityRepo;

        public CourtSlotService(ICourtSlotRepository slotRepo, ICourtRepository courtRepo, IFacilityRepository facilityRepo)
        {
            _slotRepo = slotRepo;
            _courtRepo = courtRepo;
            _facilityRepo = facilityRepo;
        }

        public async Task<ApiResponse<object?>> GenerateCourtSlotsAsync(Guid courtId, Guid ownerId, GenerateCourtSlotsRequest request)
        {
            if (request.DateFrom.Date > request.DateTo.Date)
            {
                return new ApiResponse<object?> { StatusCode = 400, Message = "DateFrom không được lớn hơn DateTo", Data = null };
            }

            if (request.DurationMinutes <= 0)
            {
                return new ApiResponse<object?> { StatusCode = 400, Message = "DurationMinutes phải lớn hơn 0", Data = null };
            }

            if (request.OpenTime >= request.CloseTime)
            {
                return new ApiResponse<object?> { StatusCode = 400, Message = "OpenTime phải nhỏ hơn CloseTime", Data = null };
            }

            if (request.Price < 0)
            {
                return new ApiResponse<object?> { StatusCode = 400, Message = "Price không được âm", Data = null };
            }

            var court = await _courtRepo.GetByIdAsync(courtId);
            if (court == null) return new ApiResponse<object?> { StatusCode = 404, Message = "Court not found", Data = null };
            
            var facility = await _facilityRepo.GetByIdAsync(court.FacilityId);
            if (facility == null || facility.OwnerId != ownerId) return new ApiResponse<object?> { StatusCode = 403, Message = "Forbidden", Data = null };

            // Query existing slots in the range to prevent duplicates and overlaps
            DateTime rangeStart = DateTime.SpecifyKind(request.DateFrom.Date, DateTimeKind.Utc);
            DateTime rangeEnd = DateTime.SpecifyKind(request.DateTo.Date.AddDays(1), DateTimeKind.Utc);

            var existingSlots = (await _slotRepo.GetSlotsByDateRangeAsync(courtId, rangeStart, rangeEnd)).ToList();

            var newSlots = new List<CourtSlot>();
            int createdCount = 0;
            int updatedCount = 0;
            int skippedCount = 0;

            // Normalize dates to UTC start of day to avoid timezone confusion during loop
            DateTime currentDate = request.DateFrom.Date;
            DateTime endDate = request.DateTo.Date;

            while (currentDate <= endDate)
            {
                TimeSpan currentTime = request.OpenTime;
                while (currentTime.Add(TimeSpan.FromMinutes(request.DurationMinutes)) <= request.CloseTime)
                {
                    // Create DateTime as UTC
                    DateTime startDateTime = DateTime.SpecifyKind(currentDate.Add(currentTime), DateTimeKind.Utc);
                    DateTime endDateTime = startDateTime.AddMinutes(request.DurationMinutes);

                    // Check if any existing slot overlaps with this candidate slot
                    var overlapping = existingSlots.Where(s => s.StartTime < endDateTime && s.EndTime > startDateTime).ToList();

                    if (!overlapping.Any())
                    {
                        var newSlot = new CourtSlot
                        {
                            Id = Guid.NewGuid(),
                            CourtId = courtId,
                            StartTime = startDateTime,
                            EndTime = endDateTime,
                            Price = request.Price,
                            Status = Repositories.Enums.CourtSlotStatus.Available
                        };
                        newSlots.Add(newSlot);
                        existingSlots.Add(newSlot); // track to avoid duplicates within same generation
                        createdCount++;
                    }
                    else if (overlapping.Count == 1 && overlapping[0].StartTime == startDateTime && overlapping[0].EndTime == endDateTime)
                    {
                        // Exact match: if Available, update price if different
                        var existingSlot = overlapping[0];
                        if (existingSlot.Status == Repositories.Enums.CourtSlotStatus.Available)
                        {
                            if (existingSlot.Price != request.Price)
                            {
                                existingSlot.Price = request.Price;
                                _slotRepo.Update(existingSlot);
                                updatedCount++;
                            }
                            else
                            {
                                skippedCount++; // already exists with same price
                            }
                        }
                        else
                        {
                            // Slot is Booked or Locked, do not touch
                            skippedCount++;
                        }
                    }
                    else
                    {
                        // Overlaps partially with different slot duration or timing
                        skippedCount++;
                    }

                    currentTime = currentTime.Add(TimeSpan.FromMinutes(request.DurationMinutes));
                }
                currentDate = currentDate.AddDays(1);
            }

            if (newSlots.Any())
            {
                await _slotRepo.BulkInsertSlotsAsync(newSlots);
            }
            else if (updatedCount > 0)
            {
                await _slotRepo.SaveChangesAsync();
            }

            return new ApiResponse<object?>
            {
                StatusCode = createdCount > 0 ? 201 : 200,
                Message = $"Sinh ca thành công: tạo mới {createdCount}, cập nhật {updatedCount}, bỏ qua {skippedCount} ca trùng/đã đặt.",
                Data = new
                {
                    CreatedSlots = createdCount,
                    UpdatedSlots = updatedCount,
                    SkippedSlots = skippedCount,
                    TotalProcessed = createdCount + updatedCount + skippedCount
                }
            };
        }

        public async Task<ApiResponse<IEnumerable<CourtSlotResponse>>> GetTimeGridAsync(Guid courtId, DateTime date)
        {
            // Convert to UTC range for the given day
            DateTime startOfDay = DateTime.SpecifyKind(date.Date, DateTimeKind.Utc);
            DateTime endOfDay = startOfDay.AddDays(1).AddTicks(-1);

            var slots = await _slotRepo.GetSlotsByDateRangeAsync(courtId, startOfDay, endOfDay);
            
            var mapped = slots.Select(s => new CourtSlotResponse
            {
                Id = s.Id,
                CourtId = s.CourtId,
                StartTime = s.StartTime,
                EndTime = s.EndTime,
                Price = s.Price,
                Status = s.Status.ToString()
            });

            if (!mapped.Any()) return new ApiResponse<IEnumerable<CourtSlotResponse>> { StatusCode = 200, Message = "Không có ca trống nào trong ngày này", Data = mapped };
            return new ApiResponse<IEnumerable<CourtSlotResponse>> { StatusCode = 200, Message = "Success", Data = mapped };
        }

        public async Task<ApiResponse<CourtSlotResponse?>> UpdateSlotStatusAsync(Guid slotId, Guid ownerId, UpdateSlotStatusRequest request, bool isAdmin = false)
        {
            var slot = await _slotRepo.GetByIdAsync(slotId);
            if (slot == null) return new ApiResponse<CourtSlotResponse?> { StatusCode = 404, Message = "Slot not found", Data = null };

            var court = await _courtRepo.GetByIdAsync(slot.CourtId);
            var facility = await _facilityRepo.GetByIdAsync(court!.FacilityId);
            if (facility!.OwnerId != ownerId && !isAdmin) return new ApiResponse<CourtSlotResponse?> { StatusCode = 403, Message = "Forbidden", Data = null };

            if (slot.Status == Repositories.Enums.CourtSlotStatus.Booked && request.Status != Repositories.Enums.CourtSlotStatus.Booked)
            {
                return new ApiResponse<CourtSlotResponse?>
                {
                    StatusCode = 400,
                    Message = "Ca sân này đang có khách đặt (Booked). Vui lòng hủy đơn đặt sân của khách (POST /api/v1/bookings/owner/{bookingId}/cancel) để hoàn tiền cho khách trước khi khóa/mở lại ca sân.",
                    Data = null
                };
            }

            slot.Status = request.Status;
            if (request.Price.HasValue)
            {
                if (request.Price.Value < 0)
                    return new ApiResponse<CourtSlotResponse?> { StatusCode = 400, Message = "Giá ca sân không được âm", Data = null };
                slot.Price = request.Price.Value;
            }

            _slotRepo.Update(slot);
            await _slotRepo.SaveChangesAsync();

            var res = new CourtSlotResponse
            {
                Id = slot.Id, CourtId = slot.CourtId, StartTime = slot.StartTime, EndTime = slot.EndTime, Price = slot.Price, Status = slot.Status.ToString()
            };
            return new ApiResponse<CourtSlotResponse?> { StatusCode = 200, Message = "Updated", Data = res };
        }
    }
}
