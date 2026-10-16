using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Repository;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    public class FacilityService : IFacilityService
    {
        private readonly IFacilityRepository _repo;
        private readonly ApplicationDbContext _context; // For Transaction

        public FacilityService(IFacilityRepository repo, ApplicationDbContext context)
        {
            _repo = repo;
            _context = context;
        }

        private FacilityResponse MapToResponse(Facility f)
        {
            return new FacilityResponse
            {
                Id = f.Id,
                OwnerId = f.OwnerId,
                Name = f.Name,
                Address = f.Address,
                Latitude = f.Location?.Y,
                Longitude = f.Location?.X,
                Status = f.Status,
                Images = f.Images.Select(i => i.ImageUrl).ToList(),
                Amenities = f.FacilityAmenities.Select(fa => new AmenityResponse { Id = fa.AmenityId, Name = fa.Amenity?.Name ?? "", IconCode = fa.Amenity?.IconCode }).ToList(),
                Courts = f.Courts.Select(c => new CourtResponse { Id = c.Id, FacilityId = c.FacilityId, CategoryId = c.CategoryId, CategoryName = c.Category?.Name ?? "", Name = c.Name, Status = c.Status, DefaultPrice = c.DefaultPrice }).ToList()
            };
        }

        public async Task<ApiResponse<IEnumerable<FacilityResponse>>> SearchFacilitiesAsync(double? lat, double? lng, double? radius, Guid? categoryId, Guid? amenityId, string? status)
        {
            IEnumerable<Facility> facilities;
            if (lat.HasValue && lng.HasValue && radius.HasValue)
            {
                facilities = await _repo.GetFacilitiesNearMeAsync(lat.Value, lng.Value, radius.Value);
                // Also apply other filters manually
                if (categoryId.HasValue) facilities = facilities.Where(f => f.Courts.Any(c => c.CategoryId == categoryId.Value));
                if (amenityId.HasValue) facilities = facilities.Where(f => f.FacilityAmenities.Any(fa => fa.AmenityId == amenityId.Value));
                if (!string.IsNullOrEmpty(status)) facilities = facilities.Where(f => f.Status == status);
            }
            else
            {
                facilities = await _repo.SearchFacilitiesAsync(categoryId, amenityId, status);
            }

            return new ApiResponse<IEnumerable<FacilityResponse>> { StatusCode = 200, Message = "Success", Data = facilities.Select(MapToResponse) };
        }

        public async Task<ApiResponse<FacilityResponse?>> GetFacilityDetailsAsync(Guid id)
        {
            var f = await _repo.GetFacilityDetailsAsync(id);
            if (f == null) return new ApiResponse<FacilityResponse?> { StatusCode = 404, Message = "Facility not found", Data = null };
            return new ApiResponse<FacilityResponse?> { StatusCode = 200, Message = "Success", Data = MapToResponse(f) };
        }

        public async Task<ApiResponse<FacilityResponse?>> CreateFacilityAsync(Guid ownerId, CreateFacilityRequest request)
        {
            using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                var facility = new Facility
                {
                    Id = Guid.NewGuid(),
                    OwnerId = ownerId,
                    Name = request.Name,
                    Address = request.Address,
                    Location = request.Latitude.HasValue && request.Longitude.HasValue ? new Point(request.Longitude.Value, request.Latitude.Value) { SRID = 4326 } : null
                };

                _context.Facilities.Add(facility);

                foreach (var img in request.ImageUrls)
                {
                    _context.FacilityImages.Add(new FacilityImage { Id = Guid.NewGuid(), FacilityId = facility.Id, ImageUrl = img });
                }

                foreach (var aid in request.AmenityIds)
                {
                    _context.FacilityAmenities.Add(new FacilityAmenity { FacilityId = facility.Id, AmenityId = aid });
                }

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return await GetFacilityDetailsAsync(facility.Id);
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                return new ApiResponse<FacilityResponse?> { StatusCode = 500, Message = ex.Message, Data = null };
            }
        }

        public async Task<ApiResponse<FacilityResponse?>> UpdateFacilityAsync(Guid facilityId, Guid ownerId, UpdateFacilityRequest request, bool isAdmin = false)
        {
            var facility = await _repo.GetFacilityDetailsAsync(facilityId);
            if (facility == null) return new ApiResponse<FacilityResponse?> { StatusCode = 404, Message = "Not found", Data = null };
            if (facility.OwnerId != ownerId && !isAdmin) return new ApiResponse<FacilityResponse?> { StatusCode = 403, Message = "Forbidden", Data = null };

            if (!string.IsNullOrEmpty(request.Name)) facility.Name = request.Name;
            if (request.Address != null) facility.Address = request.Address;
            if (request.Status != null) facility.Status = request.Status;
            if (request.Latitude.HasValue && request.Longitude.HasValue) facility.Location = new Point(request.Longitude.Value, request.Latitude.Value) { SRID = 4326 };

            if (request.ImageUrls != null)
            {
                _context.FacilityImages.RemoveRange(facility.Images);
                foreach (var img in request.ImageUrls)
                {
                    _context.FacilityImages.Add(new FacilityImage { Id = Guid.NewGuid(), FacilityId = facility.Id, ImageUrl = img });
                }
            }

            if (request.AmenityIds != null)
            {
                _context.FacilityAmenities.RemoveRange(facility.FacilityAmenities);
                foreach (var aid in request.AmenityIds)
                {
                    _context.FacilityAmenities.Add(new FacilityAmenity { FacilityId = facility.Id, AmenityId = aid });
                }
            }

            facility.ModifiedAt = DateTimeOffset.UtcNow;
            await _context.SaveChangesAsync();
            return await GetFacilityDetailsAsync(facility.Id);
        }

        public async Task<ApiResponse<IEnumerable<FacilityResponse>>> GetMyFacilitiesAsync(Guid ownerId)
        {
            var facilities = await _context.Facilities
                .AsNoTracking()
                .Include(f => f.Images)
                .Include(f => f.FacilityAmenities).ThenInclude(fa => fa.Amenity)
                .Include(f => f.Courts).ThenInclude(c => c.Category)
                .Where(f => f.OwnerId == ownerId)
                .OrderByDescending(f => f.CreateAt)
                .ToListAsync();

            var result = facilities.Select(MapToResponse).ToList();
            return new ApiResponse<IEnumerable<FacilityResponse>>
            {
                StatusCode = 200,
                Message = result.Count == 0 ? "Bạn chưa có cơ sở nào" : "Success",
                Data = result
            };
        }

        public async Task<ApiResponse<IEnumerable<FacilityBookingResponse>>> GetFacilityBookingsAsync(Guid facilityId, Guid ownerId, DateTime? date, string? status, bool isAdmin = false)
        {
            var facility = await _context.Facilities.AsNoTracking().FirstOrDefaultAsync(f => f.Id == facilityId);
            if (facility == null)
                return new ApiResponse<IEnumerable<FacilityBookingResponse>> { StatusCode = 404, Message = "Không tìm thấy cơ sở thể thao", Data = null };

            if (facility.OwnerId != ownerId && !isAdmin)
                return new ApiResponse<IEnumerable<FacilityBookingResponse>> { StatusCode = 403, Message = "Bạn không có quyền quản lý cơ sở này", Data = null };

            var query = _context.Bookings
                .AsNoTracking()
                .Include(b => b.Host)
                .Include(b => b.CourtSlot).ThenInclude(s => s.Court).ThenInclude(c => c.Category)
                .Include(b => b.Participants).ThenInclude(p => p.User)
                .Where(b => b.CourtSlot.Court.FacilityId == facilityId);

            if (date.HasValue)
            {
                var startDay = DateTime.SpecifyKind(date.Value.Date, DateTimeKind.Utc);
                var endDay = startDay.AddDays(1);
                query = query.Where(b => b.CourtSlot.StartTime >= startDay && b.CourtSlot.StartTime < endDay);
            }

            if (!string.IsNullOrWhiteSpace(status))
            {
                if (Enum.TryParse<BookingStatus>(status.Trim(), true, out var parsedStatus))
                {
                    query = query.Where(b => b.Status == parsedStatus);
                }
            }

            var bookings = await query.OrderByDescending(b => b.CourtSlot.StartTime).ToListAsync();

            var result = bookings.Select(b =>
            {
                bool isWalkIn = !string.IsNullOrEmpty(b.DynamicQRCode) && b.DynamicQRCode.StartsWith("WALKIN|", StringComparison.OrdinalIgnoreCase);
                string hostName = b.Host.FullName;
                string? hostPhone = b.Host.Phone;
                string? customerNote = null;

                if (isWalkIn)
                {
                    var parts = b.DynamicQRCode!.Split('|');
                    if (parts.Length >= 2 && !string.IsNullOrWhiteSpace(parts[1])) hostName = parts[1];
                    if (parts.Length >= 3 && !string.IsNullOrWhiteSpace(parts[2])) hostPhone = parts[2];
                    if (parts.Length >= 4 && !string.IsNullOrWhiteSpace(parts[3])) customerNote = parts[3];
                }

                return new FacilityBookingResponse
                {
                    BookingId = b.Id,
                    CourtId = b.CourtSlot.CourtId,
                    CourtName = b.CourtSlot.Court.Name,
                    SportName = b.CourtSlot.Court.Category?.Name,
                    StartTime = b.CourtSlot.StartTime,
                    EndTime = b.CourtSlot.EndTime,
                    TotalAmount = b.TotalAmount,
                    Status = b.Status.ToString(),
                    IsWalkIn = isWalkIn,
                    CustomerNote = customerNote,
                    HostId = b.HostId,
                    HostName = hostName,
                    HostPhone = hostPhone,
                    ParticipantCount = b.Participants.Count,
                    Participants = b.Participants
                        .OrderByDescending(p => p.UserId == b.HostId)
                        .Select(p => new FacilityBookingParticipantDto
                        {
                            UserId = p.UserId,
                            FullName = isWalkIn && p.UserId == b.HostId ? hostName : p.User.FullName,
                            Phone = isWalkIn && p.UserId == b.HostId ? hostPhone : p.User.Phone,
                            AmountContributed = p.AmountContributed,
                            PaymentStatus = p.PaymentStatus.ToString(),
                            IsCheckedIn = p.IsCheckedIn
                        }).ToList(),
                    CreatedAt = b.CreatedAt
                };
            }).ToList();

            return new ApiResponse<IEnumerable<FacilityBookingResponse>>
            {
                StatusCode = 200,
                Message = result.Count == 0 ? "Chưa có lượt đặt sân nào" : "Success",
                Data = result
            };
        }
    }
}
