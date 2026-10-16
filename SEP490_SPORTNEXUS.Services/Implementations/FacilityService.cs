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

        public async Task<ApiResponse<PagedResponse<FacilitySearchItemResponse>?>> SearchFacilitiesAdvancedAsync(FacilitySearchRequest request)
        {
            var error = ValidateSearchRequest(request);
            if (error != null) return new ApiResponse<PagedResponse<FacilitySearchItemResponse>?> { StatusCode = 400, Message = error, Data = null };

            int page = request.Page < 1 ? 1 : request.Page;
            int pageSize = request.PageSize < 1 ? 10 : Math.Min(request.PageSize, 50);
            bool hasLocation = request.Lat.HasValue && request.Lng.HasValue;
            var userPoint = hasLocation ? new Point(request.Lng!.Value, request.Lat!.Value) { SRID = 4326 } : null;

            var query = _context.Facilities.AsNoTracking().Where(f => !f.IsDeleted && f.Status.ToLower() == "active");

            if (!string.IsNullOrWhiteSpace(request.Keyword))
            {
                var pattern = $"%{request.Keyword.Trim()}%";
                query = query.Where(f => EF.Functions.ILike(f.Name, pattern) || (f.Address != null && EF.Functions.ILike(f.Address, pattern)));
            }

            if (request.AmenityIds != null)
            {
                foreach (var amenityId in request.AmenityIds.Distinct())
                    query = query.Where(f => f.FacilityAmenities.Any(fa => fa.AmenityId == amenityId));
            }

            // Môn thể thao + khoảng giá áp dụng trên cùng 1 sân con: phải có sân đúng môn VÀ nằm trong khoảng giá
            if (request.CategoryId.HasValue || request.MinPrice.HasValue || request.MaxPrice.HasValue)
            {
                var categoryId = request.CategoryId;
                var minPrice = request.MinPrice;
                var maxPrice = request.MaxPrice;
                query = query.Where(f => f.Courts.Any(c => !c.IsDeleted && c.Status.ToLower() == "active"
                    && (categoryId == null || c.CategoryId == categoryId)
                    && (minPrice == null || c.DefaultPrice >= minPrice)
                    && (maxPrice == null || c.DefaultPrice <= maxPrice)));
            }

            if (request.MinRating.HasValue)
            {
                var minRating = request.MinRating.Value;
                query = query.Where(f => (f.Reviews.Where(r => !r.IsDeleted && !r.IsHidden).Average(r => (double?)r.Rating) ?? 0) >= minRating);
            }

            if (hasLocation)
            {
                query = query.Where(f => f.Location != null);
                if (request.RadiusKm.HasValue)
                {
                    var radiusMeters = request.RadiusKm.Value * 1000;
                    // useSpheroid = true: tính theo geography (mét) thay vì độ của geometry
                    query = query.Where(f => EF.Functions.IsWithinDistance(f.Location!, userPoint!, radiusMeters, true));
                }
            }

            var sortBy = (request.SortBy ?? (hasLocation ? "distance" : "newest")).Trim().ToLowerInvariant();
            IOrderedQueryable<Facility> ordered = sortBy switch
            {
                "distance" => query.OrderBy(f => EF.Functions.Distance(f.Location!, userPoint!, true)),
                "price_asc" => query.OrderBy(f => f.Courts.Where(c => !c.IsDeleted && c.Status.ToLower() == "active").Min(c => (decimal?)c.DefaultPrice)),
                "price_desc" => query.OrderByDescending(f => f.Courts.Where(c => !c.IsDeleted && c.Status.ToLower() == "active").Max(c => (decimal?)c.DefaultPrice)),
                "rating" => query.OrderByDescending(f => f.Reviews.Where(r => !r.IsDeleted && !r.IsHidden).Average(r => (double?)r.Rating) ?? 0)
                                 .ThenByDescending(f => f.Reviews.Count(r => !r.IsDeleted && !r.IsHidden)),
                _ => query.OrderByDescending(f => f.CreateAt)
            };

            int total = await query.CountAsync();

            var rows = await ordered.ThenBy(f => f.Id)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(f => new
                {
                    f.Id,
                    f.Name,
                    f.Address,
                    f.Location,
                    f.Status,
                    Thumbnail = f.Images.Where(i => !i.IsDeleted).OrderByDescending(i => i.IsThumbnail).Select(i => i.ImageUrl).FirstOrDefault(),
                    MinPrice = f.Courts.Where(c => !c.IsDeleted && c.Status.ToLower() == "active").Min(c => (decimal?)c.DefaultPrice),
                    MaxPrice = f.Courts.Where(c => !c.IsDeleted && c.Status.ToLower() == "active").Max(c => (decimal?)c.DefaultPrice),
                    AverageRating = f.Reviews.Where(r => !r.IsDeleted && !r.IsHidden).Average(r => (double?)r.Rating),
                    ReviewCount = f.Reviews.Count(r => !r.IsDeleted && !r.IsHidden),
                    CourtCount = f.Courts.Count(c => !c.IsDeleted && c.Status.ToLower() == "active"),
                    Sports = f.Courts.Where(c => !c.IsDeleted && c.Status.ToLower() == "active").Select(c => new { c.CategoryId, c.Category.Name }).ToList(),
                    Amenities = f.FacilityAmenities.Select(fa => new AmenityResponse { Id = fa.AmenityId, Name = fa.Amenity.Name, IconCode = fa.Amenity.IconCode }).ToList()
                })
                .ToListAsync();

            var items = rows.Select(r => new FacilitySearchItemResponse
            {
                Id = r.Id,
                Name = r.Name,
                Address = r.Address,
                Latitude = r.Location?.Y,
                Longitude = r.Location?.X,
                Status = r.Status,
                ThumbnailUrl = r.Thumbnail,
                DistanceKm = hasLocation && r.Location != null
                    ? Math.Round(HaversineKm(request.Lat!.Value, request.Lng!.Value, r.Location.Y, r.Location.X), 2)
                    : null,
                MinPrice = r.MinPrice,
                MaxPrice = r.MaxPrice,
                AverageRating = Math.Round(r.AverageRating ?? 0, 1),
                ReviewCount = r.ReviewCount,
                CourtCount = r.CourtCount,
                Sports = r.Sports.GroupBy(s => s.CategoryId).Select(g => new SportCategoryResponse { Id = g.Key, Name = g.First().Name }).ToList(),
                Amenities = r.Amenities
            }).ToList();

            return new ApiResponse<PagedResponse<FacilitySearchItemResponse>?>
            {
                StatusCode = 200,
                Message = total == 0 ? "Không tìm thấy sân phù hợp" : "Success",
                Data = new PagedResponse<FacilitySearchItemResponse> { Page = page, PageSize = pageSize, TotalItems = total, Items = items }
            };
        }

        public async Task<ApiResponse<FacilityReviewPageResponse?>> GetFacilityReviewsAsync(Guid facilityId, int? rating, int page, int pageSize)
        {
            if (rating.HasValue && (rating < 1 || rating > 5))
                return new ApiResponse<FacilityReviewPageResponse?> { StatusCode = 400, Message = "Số sao lọc phải từ 1 đến 5", Data = null };

            page = page < 1 ? 1 : page;
            pageSize = pageSize < 1 ? 10 : Math.Min(pageSize, 50);

            var exists = await _context.Facilities.AnyAsync(f => f.Id == facilityId && !f.IsDeleted);
            if (!exists)
                return new ApiResponse<FacilityReviewPageResponse?> { StatusCode = 404, Message = "Không tìm thấy cơ sở thể thao", Data = null };

            var baseQuery = _context.Set<FacilityReview>().AsNoTracking().Where(r => r.FacilityId == facilityId && !r.IsDeleted && !r.IsHidden);

            var distribution = await baseQuery.GroupBy(r => r.Rating).Select(g => new { Rating = g.Key, Count = g.Count() }).ToListAsync();
            int totalReviews = distribution.Sum(d => d.Count);
            double average = totalReviews == 0 ? 0 : Math.Round(distribution.Sum(d => d.Rating * d.Count) / (double)totalReviews, 1);

            var filtered = rating.HasValue ? baseQuery.Where(r => r.Rating == rating.Value) : baseQuery;
            int totalItems = rating.HasValue ? distribution.Where(d => d.Rating == rating.Value).Sum(d => d.Count) : totalReviews;

            var items = await filtered
                .OrderByDescending(r => r.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(r => new FacilityReviewResponse
                {
                    Id = r.Id,
                    UserId = r.UserId,
                    UserFullName = r.User.FullName,
                    UserAvatarUrl = r.User.AvatarUrl,
                    Rating = r.Rating,
                    Comment = r.Comment,
                    CreatedAt = r.CreatedAt,
                    OwnerReply = r.OwnerReply,
                    RepliedAt = r.RepliedAt
                })
                .ToListAsync();

            return new ApiResponse<FacilityReviewPageResponse?>
            {
                StatusCode = 200,
                Message = totalReviews == 0 ? "Sân này chưa có đánh giá nào" : "Success",
                Data = new FacilityReviewPageResponse
                {
                    Page = page,
                    PageSize = pageSize,
                    TotalItems = totalItems,
                    Items = items,
                    AverageRating = average,
                    TotalReviews = totalReviews,
                    RatingDistribution = Enumerable.Range(1, 5).ToDictionary(s => s, s => distribution.FirstOrDefault(d => d.Rating == s)?.Count ?? 0)
                }
            };
        }

        private static string? ValidateSearchRequest(FacilitySearchRequest r)
        {
            if (r.Lat.HasValue != r.Lng.HasValue) return "Vui lòng truyền đủ cả lat và lng";
            if (r.Lat.HasValue && (r.Lat < -90 || r.Lat > 90)) return "lat phải nằm trong khoảng -90 đến 90";
            if (r.Lng.HasValue && (r.Lng < -180 || r.Lng > 180)) return "lng phải nằm trong khoảng -180 đến 180";
            if (r.RadiusKm.HasValue && !r.Lat.HasValue) return "Lọc theo bán kính cần truyền vị trí lat/lng";
            if (r.RadiusKm.HasValue && (r.RadiusKm <= 0 || r.RadiusKm > 100)) return "Bán kính phải lớn hơn 0 và không quá 100 km";
            if (r.MinPrice < 0 || r.MaxPrice < 0) return "Giá không được âm";
            if (r.MinPrice.HasValue && r.MaxPrice.HasValue && r.MinPrice > r.MaxPrice) return "minPrice không được lớn hơn maxPrice";
            if (r.MinRating.HasValue && (r.MinRating < 1 || r.MinRating > 5)) return "minRating phải từ 1 đến 5";

            var sort = r.SortBy?.Trim().ToLowerInvariant();
            if (sort != null && sort is not ("distance" or "price_asc" or "price_desc" or "rating" or "newest"))
                return "sortBy chỉ nhận: distance, price_asc, price_desc, rating, newest";
            if (sort == "distance" && !r.Lat.HasValue) return "Sắp xếp theo khoảng cách cần truyền vị trí lat/lng";
            return null;
        }

        private static double HaversineKm(double lat1, double lng1, double lat2, double lng2)
        {
            const double R = 6371.0;
            double dLat = (lat2 - lat1) * Math.PI / 180;
            double dLng = (lng2 - lng1) * Math.PI / 180;
            double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                       Math.Cos(lat1 * Math.PI / 180) * Math.Cos(lat2 * Math.PI / 180) *
                       Math.Sin(dLng / 2) * Math.Sin(dLng / 2);
            return R * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        }

        public async Task<ApiResponse<FacilityResponse?>> GetFacilityDetailsAsync(Guid id)
        {
            var f = await _repo.GetFacilityDetailsAsync(id);
            if (f == null) return new ApiResponse<FacilityResponse?> { StatusCode = 404, Message = "Facility not found", Data = null };

            var response = MapToResponse(f);
            var ratings = _context.Set<FacilityReview>().Where(r => r.FacilityId == id && !r.IsDeleted && !r.IsHidden);
            response.ReviewCount = await ratings.CountAsync();
            response.AverageRating = Math.Round(await ratings.AverageAsync(r => (double?)r.Rating) ?? 0, 1);
            return new ApiResponse<FacilityResponse?> { StatusCode = 200, Message = "Success", Data = response };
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
