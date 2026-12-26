using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NetTopologySuite.Geometries;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Repository;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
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
        private readonly Microsoft.Extensions.Configuration.IConfiguration _configuration;
        private readonly IFacilityRepository _repo;
        private readonly ApplicationDbContext _context; // For Transaction
        private readonly ILogger<FacilityService> _logger;
        private readonly IFileStorageService _fileStorage;

        private readonly SEP490_SPORTNEXUS_BE.Repositories.Repository.IWalletRepository _walletRepo;

        public FacilityService(IFacilityRepository repo, ApplicationDbContext context, ILogger<FacilityService> logger, IFileStorageService fileStorage, Microsoft.Extensions.Configuration.IConfiguration configuration,
            SEP490_SPORTNEXUS_BE.Repositories.Repository.IWalletRepository walletRepo)
        {
            _walletRepo = walletRepo;
            _configuration = configuration;
            _repo = repo;
            _context = context;
            _logger = logger;
            _fileStorage = fileStorage;
        }

        private FacilityResponse MapToResponse(Facility f)
        {
            return new FacilityResponse
            {
                Id = f.Id,
                OwnerId = f.OwnerId,
                Name = f.Name,
                StreetAddress = f.StreetAddress,
                ProvinceCode = f.ProvinceCode,
                WardCode = f.WardCode,
                ProvinceName = f.Province?.Name,          // nếu Include Province
                WardName = f.Ward?.Name,                  // nếu Include Ward
                Latitude = f.Location?.Y,
                Longitude = f.Location?.X,
                Description = f.Description,
                Rules = f.Rules,
                AutoGenerateSlots = f.AutoGenerateSlots,
                IsBulkDiscountEnabled = f.RecurringDiscountPercent > 0,
                RecurringDiscountPercent = f.RecurringDiscountPercent,
                Phone = f.Phone,
                OpenTime = f.OpenTime,
                CloseTime = f.CloseTime,
                Status = f.Status,
                ApprovalStatus = f.ApprovalStatus,
                RejectReason = f.RejectReason,
                IsLocked = f.IsLocked,
                IsSuspended = f.IsSuspended,
                LockedReason = f.LockedReason,
                CreateAt = f.CreateAt,
                Images = f.Images.Where(i => !i.IsDeleted).OrderByDescending(i => i.IsThumbnail).Select(i => i.ImageUrl).ToList(),
                ImageItems = f.Images.Where(i => !i.IsDeleted).OrderByDescending(i => i.IsThumbnail)
                    .Select(i => new FacilityImageResponse { Id = i.Id, Url = i.ImageUrl, IsThumbnail = i.IsThumbnail }).ToList(),
                Amenities = f.FacilityAmenities.Select(fa => new AmenityResponse { Id = fa.AmenityId, Name = fa.Amenity?.Name ?? "", IconCode = fa.Amenity?.IconCode }).ToList(),
                Courts = f.Courts.Where(c => !c.IsDeleted).OrderBy(c => c.Name).Select(c => new CourtResponse { Id = c.Id, FacilityId = c.FacilityId, CategoryId = c.CategoryId, CategoryName = c.Category?.Name ?? "", Name = c.Name, Status = c.Status, DefaultPrice = c.DefaultPrice, CourtType = c.CourtType, IsIndoor = c.IsIndoor, SurfaceType = c.SurfaceType, MaxPlayers = c.MaxPlayers, TeamSize = c.TeamSize, SlotMinutes = c.SlotMinutes, EffectiveSlotMinutes = c.SlotMinutes ?? (c.Category.DefaultSlotMinutes > 0 ? c.Category.DefaultSlotMinutes : 120) }).ToList()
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
                if (!string.IsNullOrEmpty(status)) facilities = facilities.Where(f => string.Equals(f.Status, status.Trim(), StringComparison.OrdinalIgnoreCase));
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

            var query = _context.Facilities.AsNoTracking().Where(FacilityRules.IsPublic);

            // Keyword search
            if (!string.IsNullOrWhiteSpace(request.Keyword))
            {
                var pattern = $"%{request.Keyword.Trim()}%";
                query = query.Where(f =>
                    EF.Functions.ILike(f.Name, pattern) ||
                    (f.StreetAddress != null && EF.Functions.ILike(f.StreetAddress, pattern)));
            }

            var provinceCode = Clean(request.ProvinceCode);
            if (provinceCode != null)
                query = query.Where(f => f.ProvinceCode == provinceCode);

            var wardCode = Clean(request.WardCode);
            if (wardCode != null)
                query = query.Where(f => f.WardCode == wardCode);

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
                query = query.Where(f => f.Courts.Any(c => !c.IsDeleted && c.Status == CourtStatuses.Active
                    && (categoryId == null || c.CategoryId == categoryId)
                    && (minPrice == null || c.DefaultPrice >= minPrice)
                    && (maxPrice == null || c.DefaultPrice <= maxPrice)));
            }

            // Khung giờ còn trống: cơ sở phải có ca Available (chưa tới giờ) nằm trọn trong khung, trên sân con đúng môn đang hoạt động
            var window = ResolveSlotWindow(request);
            DateTimeOffset windowFrom = default, windowTo = default;
            if (window.HasValue)
            {
                (windowFrom, windowTo) = window.Value;
                var slotCategoryId = request.CategoryId;
                var nowUtc = DateTimeOffset.UtcNow;
                query = query.Where(f => f.Courts.Any(c => !c.IsDeleted && c.Status == CourtStatuses.Active
                    && (slotCategoryId == null || c.CategoryId == slotCategoryId)
                    && _context.CourtSlots.Any(s => s.CourtId == c.Id && !s.IsDeleted && s.Status == CourtSlotStatus.Available
                        && s.StartTime >= windowFrom && s.EndTime <= windowTo && s.StartTime > nowUtc)));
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

            // Giá hiển thị / sắp xếp chỉ tính trên các sân con đúng môn đang lọc
            var priceCategoryId = request.CategoryId;
            var sortBy = (request.SortBy ?? (hasLocation ? "distance" : "newest")).Trim().ToLowerInvariant();
            // Cơ sở đang mua gói đẩy tin luôn lên đầu, sau đó mới tới tiêu chí sắp xếp người dùng chọn
            var promotedIds = PromotionService.ActiveTargetIds(_context, PromotionService.Facility);
            var promotedFirst = query.OrderByDescending(f => promotedIds.Contains(f.Id));
            IOrderedQueryable<Facility> ordered = sortBy switch
            {
                "distance" => promotedFirst.ThenBy(f => EF.Functions.Distance(f.Location!, userPoint!, true)),
                "price_asc" => promotedFirst.ThenBy(f => f.Courts.Where(c => !c.IsDeleted && c.Status == CourtStatuses.Active && (priceCategoryId == null || c.CategoryId == priceCategoryId)).Min(c => (decimal?)c.DefaultPrice)),
                "price_desc" => promotedFirst.ThenByDescending(f => f.Courts.Where(c => !c.IsDeleted && c.Status == CourtStatuses.Active && (priceCategoryId == null || c.CategoryId == priceCategoryId)).Max(c => (decimal?)c.DefaultPrice)),
                "rating" => promotedFirst.ThenByDescending(f => f.Reviews.Where(r => !r.IsDeleted && !r.IsHidden).Average(r => (double?)r.Rating) ?? 0)
                                 .ThenByDescending(f => f.Reviews.Count(r => !r.IsDeleted && !r.IsHidden)),
                _ => promotedFirst.ThenByDescending(f => f.CreateAt)
            };

            int total = await query.CountAsync();

            var rows = await ordered.ThenBy(f => f.Id)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(f => new
                {
                    f.Id,
                    f.Name,
                    f.StreetAddress,          // ← mới
                    f.ProvinceCode,           // ← mới
                    f.WardCode,               // ← mới
                    ProvinceName = f.Province.Name,
                    WardName = f.Ward.Name,
                    f.Location,
                    // Khoảng cách tới người dùng tính trong PostGIS (ST_Distance trên geography, mét)
                    DistanceMeters = userPoint != null && f.Location != null ? EF.Functions.Distance(f.Location, userPoint, true) : (double?)null,
                    f.Status,
                    IsPromoted = promotedIds.Contains(f.Id),
                    f.RecurringDiscountPercent,
                    f.OpenTime,
                    f.CloseTime,
                    Thumbnail = f.Images.Where(i => !i.IsDeleted).OrderByDescending(i => i.IsThumbnail).Select(i => i.ImageUrl).FirstOrDefault(),
                    MinPrice = f.Courts.Where(c => !c.IsDeleted && c.Status == CourtStatuses.Active && (priceCategoryId == null || c.CategoryId == priceCategoryId)).Min(c => (decimal?)c.DefaultPrice),
                    MaxPrice = f.Courts.Where(c => !c.IsDeleted && c.Status == CourtStatuses.Active && (priceCategoryId == null || c.CategoryId == priceCategoryId)).Max(c => (decimal?)c.DefaultPrice),
                    AverageRating = f.Reviews.Where(r => !r.IsDeleted && !r.IsHidden).Average(r => (double?)r.Rating),
                    ReviewCount = f.Reviews.Count(r => !r.IsDeleted && !r.IsHidden),
                    CourtCount = f.Courts.Count(c => !c.IsDeleted && c.Status == CourtStatuses.Active),
                    Sports = f.Courts.Where(c => !c.IsDeleted && c.Status == CourtStatuses.Active).Select(c => new { c.CategoryId, c.Category.Name }).ToList(),
                    Courts = f.Courts.Where(c => !c.IsDeleted).OrderBy(c => c.Name).Select(c => new CourtResponse { Id = c.Id, FacilityId = c.FacilityId, CategoryId = c.CategoryId, CategoryName = c.Category.Name, Name = c.Name, Status = c.Status, DefaultPrice = c.DefaultPrice, CourtType = c.CourtType, IsIndoor = c.IsIndoor, SurfaceType = c.SurfaceType, MaxPlayers = c.MaxPlayers, TeamSize = c.TeamSize, SlotMinutes = c.SlotMinutes, EffectiveSlotMinutes = c.SlotMinutes ?? (c.Category.DefaultSlotMinutes > 0 ? c.Category.DefaultSlotMinutes : 120) }).ToList(),
                    Amenities = f.FacilityAmenities.Select(fa => new AmenityResponse { Id = fa.AmenityId, Name = fa.Amenity.Name, IconCode = fa.Amenity.IconCode }).ToList()
                })
                .ToListAsync();

            Dictionary<Guid, int>? availableCounts = null;
            if (window.HasValue)
            {
                var pageIds = rows.Select(r => r.Id).ToList();
                var slotCategoryId = request.CategoryId;
                var nowUtc = DateTimeOffset.UtcNow;
                availableCounts = await _context.CourtSlots.AsNoTracking()
                    .Where(s => pageIds.Contains(s.Court.FacilityId) && !s.IsDeleted && s.Status == CourtSlotStatus.Available
                        && !s.Court.IsDeleted && s.Court.Status == CourtStatuses.Active && (slotCategoryId == null || s.Court.CategoryId == slotCategoryId)
                        && s.StartTime >= windowFrom && s.EndTime <= windowTo && s.StartTime > nowUtc)
                    .GroupBy(s => s.Court.FacilityId)
                    .Select(g => new { g.Key, Count = g.Count() })
                    .ToDictionaryAsync(x => x.Key, x => x.Count);
            }

            var items = rows.Select(r => new FacilitySearchItemResponse
            {
                Id = r.Id,
                Name = r.Name,
                StreetAddress = r.StreetAddress,
                ProvinceCode = r.ProvinceCode,
                WardCode = r.WardCode,
                ProvinceName = r.ProvinceName,
                WardName = r.WardName,
                Latitude = r.Location?.Y,
                Longitude = r.Location?.X,
                Status = r.Status,
                ThumbnailUrl = r.Thumbnail,
                IsPromoted = r.IsPromoted,
                IsBulkDiscountEnabled = r.RecurringDiscountPercent > 0,
                RecurringDiscountPercent = r.RecurringDiscountPercent,
                OpenTime = r.OpenTime,
                CloseTime = r.CloseTime,
                DistanceKm = r.DistanceMeters.HasValue ? Math.Round(r.DistanceMeters.Value / 1000, 2) : null,
                MinPrice = r.MinPrice,
                MaxPrice = r.MaxPrice,
                AverageRating = Math.Round(r.AverageRating ?? 0, 1),
                ReviewCount = r.ReviewCount,
                CourtCount = r.CourtCount,
                AvailableSlotCount = availableCounts == null ? null : availableCounts.GetValueOrDefault(r.Id),
                Courts = r.Courts,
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

        public async Task<ApiResponse<List<FacilityLocationResponse>>> GetLocationsAsync()
        {
            var data = await _context.Facilities
                .AsNoTracking()
                .Where(FacilityRules.IsPublic)
                .Where(f => f.ProvinceCode != null)
                .GroupBy(f => new { f.ProvinceCode, ProvinceName = f.Province.Name })
                .Select(g => new FacilityLocationResponse
                {
                    ProvinceCode = g.Key.ProvinceCode,
                    ProvinceName = g.Key.ProvinceName,
                    FacilityCount = g.Count(),
                    Wards = g.Select(x => new WardLocationDto
                    {
                        WardCode = x.WardCode,
                        WardName = x.Ward.Name
                    })
                    .Distinct()
                    .OrderBy(w => w.WardName)
                    .ToList()
                })
                .OrderByDescending(p => p.FacilityCount)
                .ThenBy(p => p.ProvinceName)
                .ToListAsync();

            return new ApiResponse<List<FacilityLocationResponse>>
            {
                StatusCode = 200,
                Message = "Success",
                Data = data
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
                    RepliedAt = r.RepliedAt,
                    CourtName = r.Court != null ? r.Court.Name : null,
                    TournamentName = r.Tournament != null ? r.Tournament.Name : null,
                    PlayedAt = r.Booking != null ? r.Booking.CourtSlot.StartTime
                        : r.LfgCard != null ? r.LfgCard.Booking.CourtSlot.StartTime
                        : r.Tournament != null ? r.Tournament.StartDate : null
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

            if (r.FromTime != null && ParseClock(r.FromTime) == null) return "fromTime phải có dạng HH:mm, từ 00:00 đến 23:59";
            if (r.ToTime != null && ParseClock(r.ToTime) == null) return "toTime phải có dạng HH:mm, từ 00:00 đến 24:00";
            var from = ParseClock(r.FromTime);
            var to = ParseClock(r.ToTime);
            if (from == TimeSpan.FromHours(24)) return "fromTime phải nhỏ hơn 24:00";
            if (from.HasValue && to.HasValue && from >= to) return "fromTime phải nhỏ hơn toTime";
            if (r.Date.HasValue && r.Date.Value.Date < VietnamTime.Today) return "Ngày tìm sân không được ở quá khứ";
            if (r.Date.HasValue && r.Date.Value.Date > VietnamTime.Today.AddDays(60)) return "Chỉ tìm được khung giờ trống trong 60 ngày tới";
            return null;
        }

        /// <summary>Giờ HH:mm (00:00 - 24:00); null nếu sai định dạng</summary>
        private static TimeSpan? ParseClock(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            var m = System.Text.RegularExpressions.Regex.Match(value.Trim(), @"^(\d{1,2}):(\d{2})$");
            if (!m.Success) return null;
            int h = int.Parse(m.Groups[1].Value), min = int.Parse(m.Groups[2].Value);
            if (min > 59 || h > 24 || (h == 24 && min != 0)) return null;
            return new TimeSpan(h, min, 0);
        }

        /// <summary>Khung giờ cần tìm ca trống (UTC); null nếu không lọc theo giờ</summary>
        private static (DateTimeOffset From, DateTimeOffset To)? ResolveSlotWindow(FacilitySearchRequest r)
        {
            if (!r.Date.HasValue && string.IsNullOrWhiteSpace(r.FromTime) && string.IsNullOrWhiteSpace(r.ToTime)) return null;
            var date = (r.Date ?? VietnamTime.Today).Date;
            var from = ParseClock(r.FromTime) ?? TimeSpan.Zero;
            var to = ParseClock(r.ToTime) ?? TimeSpan.FromHours(24);
            return (VietnamTime.ToUtc(date, from), VietnamTime.ToUtc(date, to));
        }

        public async Task<ApiResponse<FacilityResponse?>> GetFacilityDetailsAsync(Guid id, Guid? viewerId = null, bool isAdmin = false)
        {
            var f = await _repo.GetFacilityDetailsAsync(id);
            if (f == null) return new ApiResponse<FacilityResponse?> { StatusCode = 404, Message = "Không tìm thấy cơ sở thể thao", Data = null };

            // Cơ sở chưa duyệt / bị từ chối / bị khóa: người ngoài không xem được
            bool hiddenFromPublic = f.ApprovalStatus != FacilityApprovalStatuses.Approved || f.IsLocked;
            if (hiddenFromPublic && !isAdmin && viewerId != f.OwnerId)
                return new ApiResponse<FacilityResponse?> { StatusCode = 404, Message = "Không tìm thấy cơ sở thể thao", Data = null };

            var response = MapToResponse(f);
            response.IsOwnerLocked = !await _context.Accounts.AnyAsync(a => a.Id == f.OwnerId && a.IsActive);
            var ratings = _context.Set<FacilityReview>().Where(r => r.FacilityId == id && !r.IsDeleted && !r.IsHidden);
            response.ReviewCount = await ratings.CountAsync();
            response.AverageRating = Math.Round(await ratings.AverageAsync(r => (double?)r.Rating) ?? 0, 1);
            return new ApiResponse<FacilityResponse?> { StatusCode = 200, Message = "Success", Data = response };
        }

        public async Task<ApiResponse<FacilityResponse?>> CreateFacilityAsync(Guid ownerId, CreateFacilityRequest request)
        {
            if (request == null)
                return new ApiResponse<FacilityResponse?> { StatusCode = 400, Message = "Dữ liệu cơ sở không hợp lệ", Data = null };

            // Chỉ tài khoản chủ sân tạo được cơ sở: người chơi đã eKYC (để tổ chức giải) không được mở quyền quản lý cơ sở
            if (!await _context.Accounts.AnyAsync(a => a.Id == ownerId && a.RoleId == SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities.RoleIds.Owner && !a.IsDeleted))
                return new ApiResponse<FacilityResponse?> { StatusCode = 403, Message = "Chỉ tài khoản chủ sân mới được tạo cơ sở thể thao", Data = null };
            if (!await _context.Accounts.AnyAsync(a => a.Id == ownerId && a.IsActive))
                return new ApiResponse<FacilityResponse?> { StatusCode = 403, Message = AccountRules.OwnerLockedMessage, Data = null };

            // Chủ sân phải được Admin duyệt hồ sơ eKYC mới tạo được cơ sở (tắt bằng Owner:RequireVerification = false)
            if (!string.Equals(_configuration["Owner:RequireVerification"], "false", StringComparison.OrdinalIgnoreCase))
            {
                var kyc = await _context.OwnerVerifications.AsNoTracking().Where(v => v.UserId == ownerId && !v.IsDeleted)
                    .OrderByDescending(v => v.CreatedAt).Select(v => v.Status).FirstOrDefaultAsync();
                if (kyc != UserProfileService.Approved)
                    return new ApiResponse<FacilityResponse?>
                    {
                        StatusCode = 403,
                        Message = kyc == UserProfileService.Pending
                            ? "Hồ sơ xác minh của bạn đang chờ duyệt, chưa thể tạo cơ sở"
                            : "Vui lòng gửi hồ sơ xác minh danh tính (eKYC) và chờ Quản trị viên duyệt trước khi tạo cơ sở",
                        Data = null
                    };
            }

            var name = request.Name?.Trim();
            var streetAddress = request.StreetAddress?.Trim();
            var imageUrls = NormalizeImageUrls(request.ImageUrls);
            var amenityIds = (request.AmenityIds ?? new List<Guid>()).Where(id => id != Guid.Empty).Distinct().ToList();

            var description = Clean(request.Description);
            var phone = Clean(request.Phone);
            var rules = Clean(request.Rules);

            var error = ValidateName(name)
                ?? await ValidateAreaAsync(request.ProvinceCode, request.WardCode)   // ← dùng hàm mới
                ?? ValidateRules(rules)
                ?? ValidateStreetAddress(streetAddress)                              // ← đổi tên
                ?? ValidateLocation(request.Latitude, request.Longitude)
                ?? ValidateDescription(description)
                ?? ValidatePhone(phone)
                ?? ValidateOpeningHours(request.OpenTime, request.CloseTime)
                ?? ValidateRecurringDiscount(request.RecurringDiscountPercent)
                ?? ValidateImageUrls(imageUrls)
                ?? await ValidateAmenitiesAsync(amenityIds);

            if (error != null) return new ApiResponse<FacilityResponse?> { StatusCode = 400, Message = error, Data = null };

            var lowerName = name!.ToLower();
            if (await _context.Facilities.AnyAsync(f => f.OwnerId == ownerId && !f.IsDeleted && f.Name.ToLower() == lowerName))
                return new ApiResponse<FacilityResponse?> { StatusCode = 409, Message = $"Bạn đã có cơ sở tên \"{name}\"", Data = null };

            using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                var facility = new Facility
                {
                    Id = Guid.NewGuid(),
                    OwnerId = ownerId,
                    Name = name!,
                    StreetAddress = streetAddress,                    // ← mới
                    ProvinceCode = request.ProvinceCode!.Trim(),      // ← mới
                    WardCode = request.WardCode!.Trim(),              // ← mới
                    Location = request.Latitude.HasValue && request.Longitude.HasValue
                        ? new Point(request.Longitude.Value, request.Latitude.Value) { SRID = 4326 }
                        : null,
                    Description = description,
                    Phone = phone,
                    Rules = rules,
                    AutoGenerateSlots = request.AutoGenerateSlots ?? true,
                    RecurringDiscountPercent = ResolveRecurringDiscount(request.RecurringDiscountPercent, request.IsBulkDiscountEnabled, 0),
                    OpenTime = request.OpenTime,
                    CloseTime = request.CloseTime,
                    Status = FacilityStatuses.Active,
                    ApprovalStatus = FacilityApprovalStatuses.Pending
                };

                _context.Facilities.Add(facility);
                AddImages(facility.Id, imageUrls, hasThumbnail: false);
                foreach (var aid in amenityIds)
                    _context.FacilityAmenities.Add(new FacilityAmenity { FacilityId = facility.Id, AmenityId = aid });

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                var created = await GetFacilityDetailsAsync(facility.Id, ownerId);
                created.StatusCode = 201;
                created.Message = "Tạo cơ sở thành công, cơ sở đang chờ Quản trị viên duyệt";
                return created;
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                _logger.LogError(ex, "Create facility failed for owner {OwnerId}", ownerId);
                return new ApiResponse<FacilityResponse?> { StatusCode = 500, Message = "Không thể tạo cơ sở, vui lòng thử lại sau", Data = null };
            }
        }

        public async Task<ApiResponse<FacilityResponse?>> UpdateFacilityAsync(Guid facilityId, Guid ownerId, UpdateFacilityRequest request, bool isAdmin = false)
        {
            if (request == null)
                return new ApiResponse<FacilityResponse?> { StatusCode = 400, Message = "Dữ liệu cập nhật không hợp lệ", Data = null };

            var facility = await _repo.GetFacilityDetailsAsync(facilityId);
            if (facility == null) return new ApiResponse<FacilityResponse?> { StatusCode = 404, Message = "Không tìm thấy cơ sở thể thao", Data = null };
            if (facility.OwnerId != ownerId && !isAdmin) return new ApiResponse<FacilityResponse?> { StatusCode = 403, Message = "Bạn không có quyền chỉnh sửa cơ sở này", Data = null };

            // Chuỗi rỗng ở Name được hiểu là "không đổi" (giữ tương thích FE cũ)
            var name = string.IsNullOrEmpty(request.Name) ? null : request.Name.Trim();
            string? status = null;
            List<string>? imageUrls = request.ImageUrls == null ? null : NormalizeImageUrls(request.ImageUrls);
            List<Guid>? amenityIds = request.AmenityIds?.Where(id => id != Guid.Empty).Distinct().ToList();

            string? error = null;
            if (name != null) error = ValidateName(name);
            if (error == null && request.StreetAddress != null)
                error = ValidateStreetAddress(request.StreetAddress.Trim());

            // Chỉ kiểm tra khu vực khi có đổi tỉnh hoặc phường; mã còn thiếu lấy theo giá trị hiện tại
            var provinceCode = request.ProvinceCode?.Trim() ?? facility.ProvinceCode;
            var wardCode = request.WardCode?.Trim() ?? facility.WardCode;
            if (error == null && (request.ProvinceCode != null || request.WardCode != null))
                error = await ValidateAreaAsync(provinceCode, wardCode);
            if (error == null && (request.Latitude.HasValue || request.Longitude.HasValue)) error = ValidateLocation(request.Latitude, request.Longitude);
            if (error == null && request.Description != null) error = ValidateDescription(Clean(request.Description));
            if (error == null && request.Rules != null) error = ValidateRules(Clean(request.Rules));
            if (error == null && request.Phone != null) error = ValidatePhone(Clean(request.Phone));
            if (error == null && (request.OpenTime.HasValue || request.CloseTime.HasValue)) error = ValidateOpeningHours(request.OpenTime, request.CloseTime);
            if (error == null) error = ValidateRecurringDiscount(request.RecurringDiscountPercent);
            if (error == null && request.Status != null)
            {
                status = FacilityStatuses.Normalize(request.Status);
                if (status == null) error = $"Trạng thái cơ sở chỉ nhận: {string.Join(", ", FacilityStatuses.All)}";
            }
            if (error == null && imageUrls != null) error = ValidateImageUrls(imageUrls);
            if (error == null && amenityIds != null) error = await ValidateAmenitiesAsync(amenityIds);
            if (error != null) return new ApiResponse<FacilityResponse?> { StatusCode = 400, Message = error, Data = null };

            if (name != null && !string.Equals(name, facility.Name, StringComparison.OrdinalIgnoreCase))
            {
                var lowerName = name.ToLower();
                if (await _context.Facilities.AnyAsync(f => f.OwnerId == facility.OwnerId && f.Id != facility.Id && !f.IsDeleted && f.Name.ToLower() == lowerName))
                    return new ApiResponse<FacilityResponse?> { StatusCode = 409, Message = $"Chủ sân đã có cơ sở khác tên \"{name}\"", Data = null };
            }

            if (name != null) facility.Name = name;
            if (request.StreetAddress != null) facility.StreetAddress = request.StreetAddress.Trim();
            facility.ProvinceCode = provinceCode;
            facility.WardCode = wardCode;
            if (request.Description != null) facility.Description = Clean(request.Description);
            if (request.Phone != null) facility.Phone = Clean(request.Phone);
            if (request.Rules != null) facility.Rules = Clean(request.Rules);
            if (request.AutoGenerateSlots.HasValue) facility.AutoGenerateSlots = request.AutoGenerateSlots.Value;
            facility.RecurringDiscountPercent = ResolveRecurringDiscount(request.RecurringDiscountPercent, request.IsBulkDiscountEnabled, facility.RecurringDiscountPercent);
            bool hoursChanged = request.OpenTime.HasValue && request.CloseTime.HasValue
                && (request.OpenTime != facility.OpenTime || request.CloseTime != facility.CloseTime);
            if (request.OpenTime.HasValue && request.CloseTime.HasValue)
            {
                facility.OpenTime = request.OpenTime;
                facility.CloseTime = request.CloseTime;
            }
            if (status != null) facility.Status = status;
            if (request.Latitude.HasValue && request.Longitude.HasValue) facility.Location = new Point(request.Longitude.Value, request.Latitude.Value) { SRID = 4326 };

            if (imageUrls != null)
            {
                // Xóa mềm ảnh cũ (giống xóa 1 ảnh) rồi thêm danh sách mới
                foreach (var image in facility.Images)
                {
                    image.IsDeleted = true;
                    image.IsThumbnail = false;
                }
                AddImages(facility.Id, imageUrls, hasThumbnail: false);
            }

            if (amenityIds != null)
            {
                _context.FacilityAmenities.RemoveRange(facility.FacilityAmenities);
                foreach (var aid in amenityIds)
                    _context.FacilityAmenities.Add(new FacilityAmenity { FacilityId = facility.Id, AmenityId = aid });
            }

            // Chủ sân sửa lại cơ sở bị từ chối: tự động gửi duyệt lại
            bool resubmitted = false;
            if (!isAdmin && facility.ApprovalStatus == FacilityApprovalStatuses.Rejected)
            {
                facility.ApprovalStatus = FacilityApprovalStatuses.Pending;
                facility.RejectReason = null;
                facility.ReviewedAt = null;
                facility.ReviewedById = null;
                resubmitted = true;
            }

            facility.ModifiedAt = DateTimeOffset.UtcNow;
            await _context.SaveChangesAsync();

            var updated = await GetFacilityDetailsAsync(facility.Id, ownerId, isAdmin);
            updated.Message = resubmitted ? "Cập nhật cơ sở thành công, cơ sở đã được gửi lại để Quản trị viên duyệt" : "Cập nhật cơ sở thành công";
            if (hoursChanged)
                updated.Message += ". Giờ mở cửa mới áp dụng cho các ca sinh từ bây giờ; ca đã sinh giữ nguyên (dùng \"Áp dụng lại từ ngày\" cho từng sân con để cập nhật các ca còn trống)";
            if (updated.Data != null) updated.Data.SlotConfigChanged = hoursChanged;
            return updated;
        }

        private const int MaxImages = 10;

        private static List<string> NormalizeImageUrls(IEnumerable<string>? urls) =>
            (urls ?? Enumerable.Empty<string>()).Where(u => !string.IsNullOrWhiteSpace(u)).Select(u => u.Trim()).Distinct().ToList();

        private static string? ValidateName(string? name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "Vui lòng nhập tên cơ sở";
            if (name.Length < 2 || name.Length > 200) return "Tên cơ sở phải từ 2 đến 200 ký tự";
            return null;
        }

        private static string? ValidateStreetAddress(string? streetAddress)
        {
            if (string.IsNullOrWhiteSpace(streetAddress)) return "Vui lòng nhập số nhà, tên đường";
            if (streetAddress.Length > 250) return "Địa chỉ đường không được vượt quá 250 ký tự";
            return null;
        }

        private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

        /// <summary>
        /// Kiểm tra mã tỉnh + mã phường có tồn tại trong danh mục không.
        /// Trả về thông báo lỗi, null = hợp lệ.
        /// </summary>
        private async Task<string?> ValidateAreaAsync(string? provinceCode, string? wardCode, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(provinceCode))
                return "Mã tỉnh/thành phố là bắt buộc";

            if (string.IsNullOrWhiteSpace(wardCode))
                return "Mã phường/xã là bắt buộc";

            if (provinceCode.Length > 10)
                return "Mã tỉnh/thành phố tối đa 10 ký tự";

            if (wardCode.Length > 10)
                return "Mã phường/xã tối đa 10 ký tự";

            var provinceExists = await _context.Provinces
                .AnyAsync(p => p.Code == provinceCode, cancellationToken);

            if (!provinceExists)
                return $"Mã tỉnh/thành phố '{provinceCode}' không tồn tại trong danh mục";

            var wardExists = await _context.Wards
                .AnyAsync(w => w.Code == wardCode && w.ProvinceCode == provinceCode, cancellationToken);

            if (!wardExists)
                return $"Mã phường/xã '{wardCode}' không thuộc tỉnh/thành phố '{provinceCode}' hoặc không tồn tại trong danh mục";

            return null;
        }

        private static string? ValidateRules(string? rules) =>
            rules != null && rules.Length > 4000 ? "Nội quy không được vượt quá 4000 ký tự" : null;

        private static string? ValidateDescription(string? description) =>
            description != null && description.Length > 2000 ? "Mô tả không được vượt quá 2000 ký tự" : null;

        private static readonly System.Text.RegularExpressions.Regex PhoneRegex = new(@"^(0|\+84)[0-9]{8,10}$");

        private static string? ValidatePhone(string? phone) =>
            phone != null && !PhoneRegex.IsMatch(phone.Replace(" ", "").Replace(".", "")) ? "Số điện thoại không hợp lệ" : null;

        private static int MaxRecurringDiscountPercent => RuntimeSettings.Int(SettingKeys.RecurringDiscountMaxPercent);
        /// <summary>Mức giảm khi FE cũ chỉ gửi IsBulkDiscountEnabled = true</summary>
        private const int LegacyBulkDiscountPercent = 10;

        private static string? ValidateRecurringDiscount(int? percent) =>
            percent is int p && (p < 0 || p > MaxRecurringDiscountPercent)
                ? $"Mức giảm gói định kỳ phải từ 0 đến {MaxRecurringDiscountPercent}%"
                : null;

        /// <summary>RecurringDiscountPercent ưu tiên; FE cũ gửi IsBulkDiscountEnabled: true = giữ mức đang có (hoặc 10%), false = 0%</summary>
        private static int ResolveRecurringDiscount(int? percent, bool? legacyEnabled, int current) =>
            percent ?? legacyEnabled switch
            {
                true => current > 0 ? current : Math.Min(LegacyBulkDiscountPercent, MaxRecurringDiscountPercent),
                false => 0,
                null => current
            };

        private static string? ValidateOpeningHours(TimeSpan? open, TimeSpan? close)
        {
            if (open.HasValue != close.HasValue) return "Vui lòng truyền đủ cả giờ mở cửa và giờ đóng cửa";
            if (!open.HasValue) return null;
            if (open < TimeSpan.Zero || close > TimeSpan.FromHours(24)) return "Giờ mở / đóng cửa phải nằm trong khoảng 00:00 - 24:00";
            if (open >= close) return "Giờ mở cửa phải trước giờ đóng cửa";
            return null;
        }

        private static string? ValidateLocation(double? lat, double? lng)
        {
            if (lat.HasValue != lng.HasValue) return "Vui lòng truyền đủ cả latitude và longitude";
            if (lat.HasValue && (lat < -90 || lat > 90)) return "latitude phải nằm trong khoảng -90 đến 90";
            if (lng.HasValue && (lng < -180 || lng > 180)) return "longitude phải nằm trong khoảng -180 đến 180";
            return null;
        }

        private static string? ValidateImageUrls(List<string> urls)
        {
            if (urls.Count > MaxImages) return $"Mỗi cơ sở tối đa {MaxImages} ảnh";
            foreach (var url in urls)
            {
                if (url.Length > 1000 || !Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                    return $"Link ảnh không hợp lệ: {url}";
            }
            return null;
        }

        private async Task<string?> ValidateAmenitiesAsync(List<Guid> amenityIds)
        {
            if (amenityIds.Count == 0) return null;
            var found = await _context.Amenities.CountAsync(a => amenityIds.Contains(a.Id) && !a.IsDeleted);
            return found == amenityIds.Count ? null : "Có tiện ích không tồn tại hoặc đã bị xóa";
        }

        /// <summary>Thêm ảnh; ảnh đầu tiên làm ảnh đại diện nếu cơ sở chưa có</summary>
        private void AddImages(Guid facilityId, List<string> urls, bool hasThumbnail)
        {
            foreach (var url in urls)
            {
                _context.FacilityImages.Add(new FacilityImage { Id = Guid.NewGuid(), FacilityId = facilityId, ImageUrl = url, IsThumbnail = !hasThumbnail });
                hasThumbnail = true;
            }
        }

        public async Task<ApiResponse<IEnumerable<FacilityResponse>>> GetMyFacilitiesAsync(Guid ownerId)
        {
            var facilities = await _context.Facilities
                .AsNoTracking()
                .Include(f => f.Province)
                .Include(f => f.Ward)
                .Include(f => f.Images.Where(i => !i.IsDeleted))
                .Include(f => f.FacilityAmenities).ThenInclude(fa => fa.Amenity)
                .Include(f => f.Courts.Where(c => !c.IsDeleted)).ThenInclude(c => c.Category)
                .AsSplitQuery()
                .Where(f => f.OwnerId == ownerId && !f.IsDeleted)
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
                // Ngày lọc là ngày theo giờ Việt Nam
                var startDay = VietnamTime.StartOfDayUtc(date.Value);
                var endDay = startDay.AddDays(1);
                query = query.Where(b => b.CourtSlot.StartTime >= startDay && b.CourtSlot.StartTime < endDay);
            }

            if (!string.IsNullOrWhiteSpace(status))
            {
                if (!Enum.TryParse<BookingStatus>(status.Trim(), true, out var parsedStatus) || !Enum.IsDefined(parsedStatus))
                    return new ApiResponse<IEnumerable<FacilityBookingResponse>> { StatusCode = 400, Message = $"Trạng thái đơn chỉ nhận: {string.Join(", ", Enum.GetNames<BookingStatus>())}", Data = null };
                query = query.Where(b => b.Status == parsedStatus);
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

        // =========================================================================
        // CHỦ SÂN: ĐÓNG CƠ SỞ, ẢNH, TIỆN ÍCH
        // =========================================================================

        private static readonly HashSet<string> AllowedImageTypes = new(StringComparer.OrdinalIgnoreCase) { "image/jpeg", "image/png", "image/webp" };
        private const long MaxImageBytes = 5 * 1024 * 1024;

        /// <summary>Lấy cơ sở (chưa xóa) để chủ sân thao tác; trả lỗi 404 / 403 nếu không hợp lệ</summary>
        private async Task<(Facility? Facility, int Status, string? Error)> GetOwnedFacilityAsync(Guid facilityId, Guid ownerId, bool includeImages = false)
        {
            var query = _context.Facilities.AsQueryable();
            if (includeImages) query = query.Include(f => f.Images.Where(i => !i.IsDeleted));
            var facility = await query.FirstOrDefaultAsync(f => f.Id == facilityId && !f.IsDeleted);
            if (facility == null) return (null, 404, "Không tìm thấy cơ sở thể thao");
            if (facility.OwnerId != ownerId) return (null, 403, "Bạn không có quyền quản lý cơ sở này");
            return (facility, 200, null);
        }

        public async Task<ApiResponse<object?>> CloseFacilityAsync(Guid facilityId, Guid ownerId)
        {
            var (facility, status, error) = await GetOwnedFacilityAsync(facilityId, ownerId);
            if (facility == null) return new ApiResponse<object?> { StatusCode = status, Message = error!, Data = null };

            var now = DateTimeOffset.UtcNow;
            // Khóa các ca chưa kết thúc của cơ sở (luồng đặt sân cũng khóa ca) rồi mới đếm đơn: không có đơn mới chen vào giữa lúc kiểm tra và lúc đóng
            using var transaction = await _context.Database.BeginTransactionAsync();
            await _context.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM \"CourtSlots\" WHERE \"CourtId\" IN (SELECT \"Id\" FROM \"Courts\" WHERE \"FacilityId\" = {facilityId}) AND \"IsDeleted\" = false AND \"EndTime\" > {now} ORDER BY \"Id\" FOR UPDATE");
            int upcoming = await _context.Bookings.CountAsync(b => b.CourtSlot.Court.FacilityId == facilityId && !b.IsDeleted
                && b.Status != BookingStatus.CANCELLED && b.CourtSlot.EndTime > now);
            if (upcoming > 0)
                return new ApiResponse<object?> { StatusCode = 400, Message = $"Cơ sở đang có {upcoming} đơn đặt sắp tới. Vui lòng hủy và hoàn tiền các đơn này trước khi đóng cơ sở", Data = null };

            int tournaments = await _context.Tournaments.CountAsync(t => t.FacilityId == facilityId && !t.IsDeleted && t.Status != TournamentStatus.FINISHED && t.Status != TournamentStatus.CANCELLED);
            if (tournaments > 0)
                return new ApiResponse<object?> { StatusCode = 400, Message = $"Cơ sở đang có {tournaments} giải đấu chưa kết thúc, không thể đóng", Data = null };

            int shopOrders = await _context.ProductOrders.CountAsync(o => o.FacilityId == facilityId && !o.IsDeleted
                && (o.Status == ProductOrderStatuses.Pending || o.Status == ProductOrderStatuses.Ready));
            if (shopOrders > 0)
                return new ApiResponse<object?> { StatusCode = 400, Message = $"Cơ sở còn {shopOrders} đơn mua tại sân chưa giao. Vui lòng giao hoặc hủy các đơn này trước khi đóng cơ sở", Data = null };

            // Xóa mềm: ca tương lai chưa đặt, sân con, cơ sở. Lịch sử đặt sân / đánh giá giữ nguyên
            int removedSlots = await _context.CourtSlots
                .Where(s => s.Court.FacilityId == facilityId && !s.IsDeleted && s.StartTime > now && s.Status != CourtSlotStatus.Booked)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.IsDeleted, true));
            int removedCourts = await _context.Courts
                .Where(c => c.FacilityId == facilityId && !c.IsDeleted)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.IsDeleted, true).SetProperty(x => x.Status, CourtStatuses.Inactive));

            facility.IsDeleted = true;
            facility.Status = FacilityStatuses.Inactive;
            facility.ModifiedAt = now;
            // Gói đẩy tin cơ sở còn hạn: kết thúc và hoàn phần ngày chưa dùng
            await PromotionService.EndAndRefundAsync(_context, _walletRepo, PromotionService.Facility, facility.Id);
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            return new ApiResponse<object?>
            {
                StatusCode = 200,
                Message = "Đã đóng cơ sở",
                Data = new { FacilityId = facilityId, RemovedCourts = removedCourts, RemovedFutureSlots = removedSlots }
            };
        }

        public async Task<ApiResponse<List<FacilityImageResponse>?>> UploadImagesAsync(Guid facilityId, Guid ownerId, List<UploadFileRequest> files)
        {
            if (files == null || files.Count == 0) return Fail<List<FacilityImageResponse>?>(400, "Vui lòng chọn ít nhất 1 ảnh");
            foreach (var file in files)
            {
                if (file.Length <= 0) return Fail<List<FacilityImageResponse>?>(400, $"Ảnh \"{file.FileName}\" bị rỗng");
                if (file.Length > MaxImageBytes) return Fail<List<FacilityImageResponse>?>(400, $"Ảnh \"{file.FileName}\" vượt quá 5MB");
                if (!AllowedImageTypes.Contains(file.ContentType ?? "")) return Fail<List<FacilityImageResponse>?>(400, "Chỉ hỗ trợ ảnh định dạng JPG, PNG hoặc WEBP");
            }

            var (facility, status, error) = await GetOwnedFacilityAsync(facilityId, ownerId, includeImages: true);
            if (facility == null) return Fail<List<FacilityImageResponse>?>(status, error!);

            int current = facility.Images.Count;
            if (current + files.Count > MaxImages)
                return Fail<List<FacilityImageResponse>?>(400, $"Mỗi cơ sở tối đa {MaxImages} ảnh (hiện có {current} ảnh)");

            var urls = new List<string>();
            try
            {
                foreach (var file in files)
                    urls.Add(await _fileStorage.UploadImageAsync(file.Stream, file.FileName, $"sportnexus/facilities/{facilityId}", squareCrop: false));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Upload facility images failed for facility {FacilityId}", facilityId);
                return Fail<List<FacilityImageResponse>?>(500, "Tải ảnh lên thất bại, vui lòng thử lại sau");
            }

            bool hasThumbnail = facility.Images.Any(i => i.IsThumbnail);
            var added = new List<FacilityImage>();
            foreach (var url in urls)
            {
                var image = new FacilityImage { Id = Guid.NewGuid(), FacilityId = facilityId, ImageUrl = url, IsThumbnail = !hasThumbnail };
                hasThumbnail = true;
                _context.FacilityImages.Add(image);
                added.Add(image);
            }
            facility.ModifiedAt = DateTimeOffset.UtcNow;
            await _context.SaveChangesAsync();

            return new ApiResponse<List<FacilityImageResponse>?>
            {
                StatusCode = 201,
                Message = $"Đã tải lên {added.Count} ảnh",
                Data = added.Select(i => new FacilityImageResponse { Id = i.Id, Url = i.ImageUrl, IsThumbnail = i.IsThumbnail }).ToList()
            };
        }

        public async Task<ApiResponse<List<FacilityImageResponse>?>> DeleteImageAsync(Guid facilityId, Guid ownerId, Guid imageId)
        {
            var (facility, status, error) = await GetOwnedFacilityAsync(facilityId, ownerId, includeImages: true);
            if (facility == null) return Fail<List<FacilityImageResponse>?>(status, error!);

            var image = facility.Images.FirstOrDefault(i => i.Id == imageId);
            if (image == null) return Fail<List<FacilityImageResponse>?>(404, "Không tìm thấy ảnh của cơ sở");

            image.IsDeleted = true;
            // Xóa ảnh đại diện thì ảnh còn lại đầu tiên làm ảnh đại diện
            if (image.IsThumbnail)
            {
                image.IsThumbnail = false;
                var next = facility.Images.FirstOrDefault(i => i.Id != imageId);
                if (next != null) next.IsThumbnail = true;
            }
            facility.ModifiedAt = DateTimeOffset.UtcNow;
            await _context.SaveChangesAsync();

            return new ApiResponse<List<FacilityImageResponse>?> { StatusCode = 200, Message = "Đã xóa ảnh", Data = MapImages(facility) };
        }

        public async Task<ApiResponse<List<FacilityImageResponse>?>> SetThumbnailAsync(Guid facilityId, Guid ownerId, Guid imageId)
        {
            var (facility, status, error) = await GetOwnedFacilityAsync(facilityId, ownerId, includeImages: true);
            if (facility == null) return Fail<List<FacilityImageResponse>?>(status, error!);

            var image = facility.Images.FirstOrDefault(i => i.Id == imageId);
            if (image == null) return Fail<List<FacilityImageResponse>?>(404, "Không tìm thấy ảnh của cơ sở");

            foreach (var i in facility.Images) i.IsThumbnail = i.Id == imageId;
            facility.ModifiedAt = DateTimeOffset.UtcNow;
            await _context.SaveChangesAsync();

            return new ApiResponse<List<FacilityImageResponse>?> { StatusCode = 200, Message = "Đã đặt ảnh đại diện", Data = MapImages(facility) };
        }

        public async Task<ApiResponse<List<AmenityResponse>?>> UpdateAmenitiesAsync(Guid facilityId, Guid ownerId, UpdateFacilityAmenitiesRequest request)
        {
            var amenityIds = (request?.AmenityIds ?? new List<Guid>()).Where(id => id != Guid.Empty).Distinct().ToList();
            var error = await ValidateAmenitiesAsync(amenityIds);
            if (error != null) return Fail<List<AmenityResponse>?>(400, error);

            var (facility, status, ownError) = await GetOwnedFacilityAsync(facilityId, ownerId);
            if (facility == null) return Fail<List<AmenityResponse>?>(status, ownError!);

            // Xóa cũ + thêm mới trong 1 transaction: lưu lỗi thì không mất tiện ích cũ
            using var transaction = await _context.Database.BeginTransactionAsync();
            await _context.FacilityAmenities.Where(fa => fa.FacilityId == facilityId).ExecuteDeleteAsync();
            foreach (var aid in amenityIds)
                _context.FacilityAmenities.Add(new FacilityAmenity { FacilityId = facilityId, AmenityId = aid });
            facility.ModifiedAt = DateTimeOffset.UtcNow;
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            var data = await _context.FacilityAmenities.AsNoTracking().Where(fa => fa.FacilityId == facilityId)
                .Select(fa => new AmenityResponse { Id = fa.AmenityId, Name = fa.Amenity.Name, IconCode = fa.Amenity.IconCode })
                .OrderBy(a => a.Name)
                .ToListAsync();
            return new ApiResponse<List<AmenityResponse>?> { StatusCode = 200, Message = "Đã cập nhật tiện ích", Data = data };
        }

        private static List<FacilityImageResponse> MapImages(Facility facility) =>
            facility.Images.Where(i => !i.IsDeleted).OrderByDescending(i => i.IsThumbnail)
                .Select(i => new FacilityImageResponse { Id = i.Id, Url = i.ImageUrl, IsThumbnail = i.IsThumbnail }).ToList();

        private static ApiResponse<T> Fail<T>(int statusCode, string message) => new() { StatusCode = statusCode, Message = message, Data = default };
    }
}
