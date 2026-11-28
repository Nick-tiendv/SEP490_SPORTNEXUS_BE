using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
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
    public class AdminFacilityService : IAdminFacilityService
    {
        private static readonly ReportStatus[] OpenReportStatuses = { ReportStatus.PENDING, ReportStatus.OWNER_RESPONDED };

        private readonly ApplicationDbContext _context;
        private readonly IBookingService _bookingService;
        private readonly INotificationService _notificationService;
        private readonly ILogger<AdminFacilityService> _logger;
        private readonly IOwnerDashboardService _ownerDashboard;

        private readonly SEP490_SPORTNEXUS_BE.Repositories.Repository.IWalletRepository _walletRepo;

        public AdminFacilityService(ApplicationDbContext context, IBookingService bookingService, INotificationService notificationService, ILogger<AdminFacilityService> logger,
            IOwnerDashboardService ownerDashboard, SEP490_SPORTNEXUS_BE.Repositories.Repository.IWalletRepository walletRepo)
        {
            _walletRepo = walletRepo;
            _context = context;
            _bookingService = bookingService;
            _notificationService = notificationService;
            _logger = logger;
            _ownerDashboard = ownerDashboard;
        }

        public async Task<ApiResponse<PagedResponse<AdminFacilityListItemResponse>?>> GetFacilitiesAsync(AdminFacilityFilterRequest filter)
        {
            filter ??= new AdminFacilityFilterRequest();
            int page = filter.Page < 1 ? 1 : filter.Page;
            int pageSize = filter.PageSize < 1 ? 20 : Math.Min(filter.PageSize, 100);

            var query = _context.Facilities.AsNoTracking().Where(f => f.IsDeleted == filter.IsDeleted);

            if (!string.IsNullOrWhiteSpace(filter.Status))
            {
                var status = FacilityStatuses.Normalize(filter.Status);
                if (status == null) return Fail<PagedResponse<AdminFacilityListItemResponse>?>(400, $"status chỉ nhận: {string.Join(", ", FacilityStatuses.All)}");
                query = query.Where(f => f.Status == status);
            }
            if (!string.IsNullOrWhiteSpace(filter.ApprovalStatus))
            {
                var approval = FacilityApprovalStatuses.Normalize(filter.ApprovalStatus);
                if (approval == null) return Fail<PagedResponse<AdminFacilityListItemResponse>?>(400, $"approvalStatus chỉ nhận: {string.Join(", ", FacilityApprovalStatuses.All)}");
                query = query.Where(f => f.ApprovalStatus == approval);
            }
            if (filter.IsLocked.HasValue) query = query.Where(f => f.IsLocked == filter.IsLocked.Value);
            if (filter.IsSuspended.HasValue) query = query.Where(f => f.IsSuspended == filter.IsSuspended.Value);
            if (filter.OwnerId.HasValue) query = query.Where(f => f.OwnerId == filter.OwnerId.Value);
            if (!string.IsNullOrWhiteSpace(filter.Keyword))
            {
                var keyword = filter.Keyword.Trim();
                var pattern = $"%{keyword}%";
                query = query.Where(f => EF.Functions.ILike(f.Name, pattern)
                    || (f.StreetAddress != null && EF.Functions.ILike(f.StreetAddress, pattern))
                    || EF.Functions.ILike(f.Owner.FullName, pattern)
                    || EF.Functions.ILike(f.Owner.Email, pattern)
                    || f.Owner.Phone.Contains(keyword));
            }

            var sortBy = (filter.SortBy ?? "newest").Trim().ToLowerInvariant();
            if (sortBy is not ("newest" or "oldest" or "name" or "rating" or "bookings"))
                return Fail<PagedResponse<AdminFacilityListItemResponse>?>(400, "sortBy chỉ nhận: newest, oldest, name, rating, bookings");

            IOrderedQueryable<Facility> ordered = sortBy switch
            {
                "oldest" => query.OrderBy(f => f.CreateAt),
                "name" => query.OrderBy(f => f.Name),
                "rating" => query.OrderByDescending(f => f.Reviews.Where(r => !r.IsDeleted && !r.IsHidden).Average(r => (double?)r.Rating) ?? 0),
                "bookings" => query.OrderByDescending(f => _context.Bookings.Count(b => b.CourtSlot.Court.FacilityId == f.Id && !b.IsDeleted)),
                _ => query.OrderByDescending(f => f.CreateAt)
            };

            int total = await query.CountAsync();
            var rows = await ordered.ThenBy(f => f.Id)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(f => new
                {
                    Item = new AdminFacilityListItemResponse
                    {
                        Id = f.Id,
                        Name = f.Name,
                        StreetAddress = f.StreetAddress,
                        ProvinceCode = f.ProvinceCode,
                        WardCode = f.WardCode,
                        ProvinceName = f.Province.Name,
                        WardName = f.Ward.Name,
                        ThumbnailUrl = f.Images.Where(i => !i.IsDeleted).OrderByDescending(i => i.IsThumbnail).Select(i => i.ImageUrl).FirstOrDefault(),
                        OwnerId = f.OwnerId,
                        OwnerName = f.Owner.FullName,
                        OwnerPhone = f.Owner.Phone,
                        Status = f.Status,
                        ApprovalStatus = f.ApprovalStatus,
                        IsLocked = f.IsLocked,
                        IsSuspended = f.IsSuspended,
                        LockedReason = f.LockedReason,
                        IsDeleted = f.IsDeleted,
                        CreateAt = f.CreateAt,
                        CourtCount = f.Courts.Count(c => !c.IsDeleted),
                        ReviewCount = f.Reviews.Count(r => !r.IsDeleted && !r.IsHidden),
                        TotalBookings = _context.Bookings.Count(b => b.CourtSlot.Court.FacilityId == f.Id && !b.IsDeleted),
                        OpenReportCount = _context.SystemReports.Count(r => r.FacilityId == f.Id && !r.IsDeleted && OpenReportStatuses.Contains(r.Status))
                    },
                    Rating = f.Reviews.Where(r => !r.IsDeleted && !r.IsHidden).Average(r => (double?)r.Rating)
                })
                .ToListAsync();

            var items = rows.Select(r => { r.Item.AverageRating = Math.Round(r.Rating ?? 0, 1); return r.Item; }).ToList();
            return new ApiResponse<PagedResponse<AdminFacilityListItemResponse>?>
            {
                StatusCode = 200,
                Message = total == 0 ? "Không có cơ sở nào phù hợp" : "Success",
                Data = new PagedResponse<AdminFacilityListItemResponse> { Page = page, PageSize = pageSize, TotalItems = total, Items = items }
            };
        }

        public async Task<ApiResponse<AdminFacilityDetailResponse?>> GetFacilityDetailAsync(Guid facilityId)
        {
            // Admin xem được cả cơ sở đã xóa
            var f = await _context.Facilities.AsNoTracking()
                .Include(x => x.Owner)
                .Include(x => x.Province)
                .Include(x => x.Ward)
                .Include(x => x.Images.Where(i => !i.IsDeleted))
                .Include(x => x.FacilityAmenities).ThenInclude(fa => fa.Amenity)
                .Include(x => x.Courts.Where(c => !c.IsDeleted)).ThenInclude(c => c.Category)
                .AsSplitQuery()
                .FirstOrDefaultAsync(x => x.Id == facilityId);
            if (f == null) return Fail<AdminFacilityDetailResponse?>(404, "Không tìm thấy cơ sở thể thao");

            var now = DateTimeOffset.UtcNow;
            var bookings = _context.Bookings.Where(b => b.CourtSlot.Court.FacilityId == facilityId && !b.IsDeleted);
            var reports = _context.SystemReports.Where(r => r.FacilityId == facilityId && !r.IsDeleted);
            var reviews = _context.FacilityReviews.Where(r => r.FacilityId == facilityId && !r.IsDeleted && !r.IsHidden);
            var adminIds = new[] { f.ReviewedById, f.LockedById }.Where(id => id.HasValue).Select(id => id!.Value).ToList();
            var adminNames = await _context.Accounts.AsNoTracking().Where(a => adminIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => a.FullName);

            var res = new AdminFacilityDetailResponse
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
                ModifiedAt = f.ModifiedAt,
                IsDeleted = f.IsDeleted,
                Images = f.Images.OrderByDescending(i => i.IsThumbnail).Select(i => i.ImageUrl).ToList(),
                ImageItems = f.Images.OrderByDescending(i => i.IsThumbnail).Select(i => new FacilityImageResponse { Id = i.Id, Url = i.ImageUrl, IsThumbnail = i.IsThumbnail }).ToList(),
                Amenities = f.FacilityAmenities.Select(fa => new AmenityResponse { Id = fa.AmenityId, Name = fa.Amenity.Name, IconCode = fa.Amenity.IconCode }).ToList(),
                Courts = f.Courts.OrderBy(c => c.Name).Select(c => new CourtResponse
                {
                    Id = c.Id, FacilityId = c.FacilityId, CategoryId = c.CategoryId, CategoryName = c.Category?.Name ?? "",
                    Name = c.Name, Status = c.Status, DefaultPrice = c.DefaultPrice,
                    CourtType = c.CourtType, IsIndoor = c.IsIndoor, SurfaceType = c.SurfaceType, MaxPlayers = c.MaxPlayers, TeamSize = c.TeamSize,
                    SlotMinutes = c.SlotMinutes, EffectiveSlotMinutes = c.SlotMinutes ?? (c.Category.DefaultSlotMinutes > 0 ? c.Category.DefaultSlotMinutes : 120)
                }).ToList(),
                OwnerName = f.Owner.FullName,
                OwnerEmail = f.Owner.Email,
                OwnerPhone = f.Owner.Phone,
                OwnerAvatarUrl = f.Owner.AvatarUrl,
                OwnerIsActive = f.Owner.IsActive,
                ReviewedAt = f.ReviewedAt,
                ReviewedById = f.ReviewedById,
                ReviewedByName = f.ReviewedById.HasValue ? adminNames.GetValueOrDefault(f.ReviewedById.Value) : null,
                LockedAt = f.LockedAt,
                LockedById = f.LockedById,
                LockedByName = f.LockedById.HasValue ? adminNames.GetValueOrDefault(f.LockedById.Value) : null,
                ReviewCount = await reviews.CountAsync(),
                AverageRating = Math.Round(await reviews.AverageAsync(r => (double?)r.Rating) ?? 0, 1),
                Stats = new AdminFacilityStatsDto
                {
                    TotalBookings = await bookings.CountAsync(),
                    UpcomingBookings = await bookings.CountAsync(b => b.Status != BookingStatus.CANCELLED && b.CourtSlot.EndTime > now),
                    CancelledBookings = await bookings.CountAsync(b => b.Status == BookingStatus.CANCELLED),
                    Revenue = await bookings.Where(b => b.Status == BookingStatus.PAID || b.Status == BookingStatus.CHECKED_IN).SumAsync(b => (decimal?)b.TotalAmount) ?? 0,
                    TotalReports = await reports.CountAsync(),
                    OpenReports = await reports.CountAsync(r => OpenReportStatuses.Contains(r.Status)),
                    TotalTournaments = await _context.Tournaments.CountAsync(t => t.FacilityId == facilityId && !t.IsDeleted)
                }
            };
            return new ApiResponse<AdminFacilityDetailResponse?> { StatusCode = 200, Message = "Success", Data = res };
        }

        /// <summary>
        /// Thống kê từng sân con của cơ sở trong kỳ: dùng lại đúng cách tính của dashboard chủ sân (đơn tính theo ngày chơi, giờ Việt Nam;
        /// doanh thu = đơn đã thanh toán / check-in + phí hủy giữ lại) để số liệu Admin và chủ sân khớp nhau
        /// </summary>
        public async Task<ApiResponse<AdminCourtStatisticsResponse?>> GetCourtStatisticsAsync(Guid facilityId, DateTime? from, DateTime? to)
        {
            var facility = await _context.Facilities.AsNoTracking().Where(f => f.Id == facilityId)
                .Select(f => new { f.OwnerId, f.Name, f.IsDeleted }).FirstOrDefaultAsync();
            if (facility == null) return new() { StatusCode = 404, Message = "Không tìm thấy cơ sở thể thao" };
            if (facility.IsDeleted) return new() { StatusCode = 400, Message = "Cơ sở đã bị xóa, không có thống kê sân con" };

            var res = await _ownerDashboard.GetDashboardAsync(facility.OwnerId, new OwnerDashboardRequest { FacilityId = facilityId, From = from, To = to });
            if (res.StatusCode != 200 || res.Data == null) return new() { StatusCode = res.StatusCode, Message = res.Message };
            var d = res.Data;
            return new()
            {
                StatusCode = 200,
                Message = d.RevenueByCourt.Count == 0 ? "Cơ sở chưa có sân con" : "Success",
                Data = new AdminCourtStatisticsResponse
                {
                    FacilityId = facilityId, FacilityName = facility.Name, From = d.From, To = d.To,
                    TotalBookings = d.TotalBookings, CancelledBookings = d.CancelledBookings, TotalRevenue = d.TotalRevenue, OccupancyRate = d.OccupancyRate,
                    Courts = d.RevenueByCourt
                }
            };
        }

        public async Task<ApiResponse<AdminFacilityStatisticsResponse>> GetStatisticsAsync()
        {
            var all = _context.Facilities.AsNoTracking();
            var alive = all.Where(f => !f.IsDeleted);
            var vnNow = DateTimeOffset.UtcNow.ToOffset(VietnamTime.Offset);
            var monthStart = VietnamTime.StartOfDayUtc(new DateTime(vnNow.Year, vnNow.Month, 1));

            var byArea = await alive
                .GroupBy(f => f.Province.Name)
                .Select(g => new FacilityAreaStatItem { Area = g.Key, Count = g.Count() })
                .OrderByDescending(x => x.Count).ThenBy(x => x.Area)
                .Take(10)
                .ToListAsync();

            var topRevenue = await _context.Bookings.AsNoTracking()
                .Where(b => !b.IsDeleted && (b.Status == BookingStatus.PAID || b.Status == BookingStatus.CHECKED_IN) && !b.CourtSlot.Court.Facility.IsDeleted)
                .GroupBy(b => new { b.CourtSlot.Court.FacilityId, b.CourtSlot.Court.Facility.Name, OwnerName = b.CourtSlot.Court.Facility.Owner.FullName })
                .Select(g => new FacilityRankItem { FacilityId = g.Key.FacilityId, FacilityName = g.Key.Name, OwnerName = g.Key.OwnerName, Revenue = g.Sum(b => b.TotalAmount) })
                .OrderByDescending(x => x.Revenue)
                .Take(5)
                .ToListAsync();

            var topRated = await alive
                .Where(f => f.Reviews.Any(r => !r.IsDeleted && !r.IsHidden))
                .Select(f => new
                {
                    f.Id, f.Name, OwnerName = f.Owner.FullName,
                    Rating = f.Reviews.Where(r => !r.IsDeleted && !r.IsHidden).Average(r => (double)r.Rating),
                    Count = f.Reviews.Count(r => !r.IsDeleted && !r.IsHidden)
                })
                .OrderByDescending(x => x.Rating).ThenByDescending(x => x.Count)
                .Take(5)
                .ToListAsync();

            var mostReported = await _context.SystemReports.AsNoTracking()
                .Where(r => !r.IsDeleted && r.FacilityId != null && !r.Facility!.IsDeleted)
                .GroupBy(r => new { FacilityId = r.FacilityId!.Value, r.Facility!.Name, OwnerName = r.Facility.Owner.FullName })
                .Select(g => new FacilityRankItem { FacilityId = g.Key.FacilityId, FacilityName = g.Key.Name, OwnerName = g.Key.OwnerName, ReportCount = g.Count() })
                .OrderByDescending(x => x.ReportCount)
                .Take(5)
                .ToListAsync();

            var data = new AdminFacilityStatisticsResponse
            {
                TotalFacilities = await alive.CountAsync(),
                PublicFacilities = await all.Where(FacilityRules.IsPublic).CountAsync(),
                InactiveFacilities = await alive.CountAsync(f => f.Status == FacilityStatuses.Inactive),
                PendingApproval = await alive.CountAsync(f => f.ApprovalStatus == FacilityApprovalStatuses.Pending),
                Rejected = await alive.CountAsync(f => f.ApprovalStatus == FacilityApprovalStatuses.Rejected),
                Locked = await alive.CountAsync(f => f.IsLocked),
                Suspended = await alive.CountAsync(f => f.IsSuspended),
                Deleted = await all.CountAsync(f => f.IsDeleted),
                NewThisMonth = await alive.CountAsync(f => f.CreateAt >= monthStart),
                TotalCourts = await _context.Courts.CountAsync(c => !c.IsDeleted && !c.Facility.IsDeleted),
                TotalOwners = await alive.Select(f => f.OwnerId).Distinct().CountAsync(),
                ByArea = byArea,
                TopByRevenue = topRevenue,
                TopRated = topRated.Select(x => new FacilityRankItem
                {
                    FacilityId = x.Id, FacilityName = x.Name, OwnerName = x.OwnerName, AverageRating = Math.Round(x.Rating, 1), ReviewCount = x.Count
                }).ToList(),
                MostReported = mostReported
            };
            return new ApiResponse<AdminFacilityStatisticsResponse> { StatusCode = 200, Message = "Success", Data = data };
        }

        public async Task<ApiResponse<object?>> ApproveAsync(Guid adminId, Guid facilityId)
        {
            var facility = await _context.Facilities.FirstOrDefaultAsync(f => f.Id == facilityId && !f.IsDeleted);
            if (facility == null) return Fail<object?>(404, "Không tìm thấy cơ sở thể thao");
            if (facility.ApprovalStatus == FacilityApprovalStatuses.Approved) return Fail<object?>(400, "Cơ sở đã được duyệt trước đó");
            // Bị từ chối: chủ sân phải sửa lại thông tin (cơ sở tự về chờ duyệt) rồi Admin mới duyệt
            if (facility.ApprovalStatus == FacilityApprovalStatuses.Rejected)
                return Fail<object?>(400, "Cơ sở đã bị từ chối, chờ chủ sân chỉnh sửa và gửi duyệt lại");
            if (!await OwnerActiveAsync(facility.OwnerId)) return Fail<object?>(400, OwnerLockedMessage);

            facility.ApprovalStatus = FacilityApprovalStatuses.Approved;
            facility.RejectReason = null;
            facility.ReviewedAt = DateTimeOffset.UtcNow;
            facility.ReviewedById = adminId;
            await _context.SaveChangesAsync();

            await NotifyOwnerAsync(facility.OwnerId, "Cơ sở đã được duyệt",
                $"Cơ sở \"{facility.Name}\" đã được Quản trị viên duyệt và đang hiển thị công khai cho người chơi đặt sân.", facility.Id);
            return new ApiResponse<object?> { StatusCode = 200, Message = "Đã duyệt cơ sở", Data = new { facility.Id, facility.ApprovalStatus } };
        }

        public async Task<ApiResponse<object?>> RejectAsync(Guid adminId, Guid facilityId, RejectFacilityRequest request)
        {
            var reason = request?.Reason?.Trim();
            if (string.IsNullOrWhiteSpace(reason)) return Fail<object?>(400, "Vui lòng nhập lý do từ chối");

            var facility = await _context.Facilities.FirstOrDefaultAsync(f => f.Id == facilityId && !f.IsDeleted);
            if (facility == null) return Fail<object?>(404, "Không tìm thấy cơ sở thể thao");
            if (facility.ApprovalStatus != FacilityApprovalStatuses.Pending)
                return Fail<object?>(400, facility.ApprovalStatus == FacilityApprovalStatuses.Approved
                    ? "Cơ sở đã được duyệt, nếu vi phạm hãy dùng chức năng khóa cơ sở"
                    : "Cơ sở đã bị từ chối trước đó");

            facility.ApprovalStatus = FacilityApprovalStatuses.Rejected;
            facility.RejectReason = reason;
            facility.ReviewedAt = DateTimeOffset.UtcNow;
            facility.ReviewedById = adminId;
            await _context.SaveChangesAsync();

            await NotifyOwnerAsync(facility.OwnerId, "Cơ sở chưa được duyệt",
                $"Cơ sở \"{facility.Name}\" chưa được duyệt. Lý do: {reason}. Bạn hãy chỉnh sửa thông tin, cơ sở sẽ tự động được gửi duyệt lại.", facility.Id);
            return new ApiResponse<object?> { StatusCode = 200, Message = "Đã từ chối cơ sở", Data = new { facility.Id, facility.ApprovalStatus, facility.RejectReason } };
        }

        public async Task<ApiResponse<object?>> LockAsync(Guid adminId, Guid facilityId, LockFacilityRequest request)
        {
            var reason = request?.Reason?.Trim();
            if (string.IsNullOrWhiteSpace(reason)) return Fail<object?>(400, "Vui lòng nhập lý do khóa cơ sở");

            var facility = await _context.Facilities.FirstOrDefaultAsync(f => f.Id == facilityId && !f.IsDeleted);
            if (facility == null) return Fail<object?>(404, "Không tìm thấy cơ sở thể thao");
            if (facility.IsLocked) return Fail<object?>(400, "Cơ sở đang bị khóa");

            facility.IsLocked = true;
            facility.LockedReason = reason;
            facility.LockedAt = DateTimeOffset.UtcNow;
            facility.LockedById = adminId;
            decimal promotionRefunded;
            await using (var tx = await _context.Database.BeginTransactionAsync())
            {
                // Lượt đẩy tin cơ sở còn hạn: kết thúc và hoàn phần ngày chưa dùng cho chủ sân
                promotionRefunded = await PromotionService.EndAndRefundAsync(_context, _walletRepo, PromotionService.Facility, facility.Id);
                await _context.SaveChangesAsync();
                await tx.CommitAsync();
            }

            // Tùy chọn: hủy + hoàn tiền 100% các đơn sắp tới (mỗi đơn 1 giao dịch riêng, đơn lỗi không ảnh hưởng đơn khác)
            int cancelled = 0, failed = 0;
            var now = DateTimeOffset.UtcNow;
            var upcomingIds = await _context.Bookings
                .Where(b => b.CourtSlot.Court.FacilityId == facilityId && !b.IsDeleted
                    && (b.Status == BookingStatus.PENDING || b.Status == BookingStatus.PAID) && b.CourtSlot.StartTime > now)
                .Select(b => b.Id)
                .ToListAsync();

            if (request!.CancelUpcomingBookings)
            {
                foreach (var bookingId in upcomingIds)
                {
                    var res = await _bookingService.AdminCancelBookingAsync(adminId, bookingId, new AdminCancelBookingRequest
                    {
                        Reason = reason,
                        ReasonTag = "Cơ sở bị khóa",
                        RefundPercentage = 100m
                    });
                    if (res.StatusCode == 200) cancelled++;
                    else
                    {
                        failed++;
                        _logger.LogWarning("Cancel booking {BookingId} when locking facility {FacilityId} failed: {Message}", bookingId, facilityId, res.Message);
                    }
                }
            }

            await NotifyOwnerAsync(facility.OwnerId, "Cơ sở bị khóa",
                $"Cơ sở \"{facility.Name}\" đã bị Quản trị viên khóa. Lý do: {reason}. Cơ sở tạm ẩn khỏi tìm kiếm và không nhận đặt mới."
                + (cancelled > 0 ? $" {cancelled} đơn đặt sắp tới đã được hủy và hoàn tiền cho khách." : "")
                + (promotionRefunded > 0 ? $" Gói đẩy tin đang chạy đã kết thúc, hoàn {promotionRefunded:N0} Điểm phần chưa dùng về ví." : ""), facility.Id);

            // Giữ đơn: báo người đặt các đơn sắp tới (đơn vẫn hiệu lực nhưng cơ sở đang bị khóa)
            if (!request.CancelUpcomingBookings && upcomingIds.Count > 0)
                await NotifyKeptBookingsAsync(facility, upcomingIds);

            // Giải chưa kết thúc tại cơ sở: tạm hoãn (khóa) theo cơ sở, mở khóa cơ sở thì mở lại
            int postponed = await SetFacilityTournamentsLockAsync(facility, true, reason);

            var message = "Đã khóa cơ sở";
            if (postponed > 0) message += $", tạm hoãn {postponed} giải đấu tại cơ sở";
            if (request.CancelUpcomingBookings) message += $", hủy và hoàn tiền {cancelled} đơn sắp tới" + (failed > 0 ? $" ({failed} đơn hủy lỗi, vui lòng xử lý thủ công)" : "");
            else if (upcomingIds.Count > 0) message += $". Còn {upcomingIds.Count} đơn sắp tới vẫn giữ nguyên";

            return new ApiResponse<object?>
            {
                StatusCode = 200,
                Message = message,
                Data = new { facility.Id, facility.IsLocked, facility.LockedReason, UpcomingBookings = upcomingIds.Count, CancelledBookings = cancelled, FailedCancellations = failed, PostponedTournaments = postponed, PromotionRefunded = promotionRefunded }
            };
        }

        public async Task<ApiResponse<object?>> UnlockAsync(Guid adminId, Guid facilityId)
        {
            var facility = await _context.Facilities.FirstOrDefaultAsync(f => f.Id == facilityId && !f.IsDeleted);
            if (facility == null) return Fail<object?>(404, "Không tìm thấy cơ sở thể thao");
            if (!facility.IsLocked) return Fail<object?>(400, "Cơ sở không bị khóa");
            if (!await OwnerActiveAsync(facility.OwnerId)) return Fail<object?>(400, OwnerLockedMessage);

            facility.IsLocked = false;
            facility.LockedReason = null;
            facility.LockedAt = null;
            facility.LockedById = null;
            facility.ModifiedAt = DateTimeOffset.UtcNow;
            await _context.SaveChangesAsync();

            await NotifyOwnerAsync(facility.OwnerId, "Cơ sở đã được mở khóa",
                $"Cơ sở \"{facility.Name}\" đã được Quản trị viên mở khóa và có thể nhận đặt sân trở lại.", facility.Id);
            int resumed = await SetFacilityTournamentsLockAsync(facility, false, null);
            return new ApiResponse<object?>
            {
                StatusCode = 200,
                Message = resumed > 0 ? $"Đã mở khóa cơ sở, mở lại {resumed} giải đấu đã tạm hoãn" : "Đã mở khóa cơ sở",
                Data = new { facility.Id, facility.IsLocked, ResumedTournaments = resumed }
            };
        }

        /// <summary>Lý do khóa giải khi cơ sở bị khóa; mở khóa cơ sở chỉ mở lại các giải bị khóa theo lý do này</summary>
        public const string FacilityLockPrefix = "Tạm hoãn do cơ sở bị khóa";

        /// <summary>
        /// Khóa cơ sở: khóa (tạm hoãn) các giải chưa kết thúc tại cơ sở, chưa bị khóa. Mở khóa cơ sở: mở lại các giải bị khóa theo cơ sở.
        /// Báo ban tổ chức và người đã đăng ký. Trả về số giải đã đổi
        /// </summary>
        private async Task<int> SetFacilityTournamentsLockAsync(Facility facility, bool locked, string? reason)
        {
            var tours = locked
                ? await _context.Tournaments.Where(t => t.FacilityId == facility.Id && !t.IsDeleted && !t.IsLocked
                    && (t.Status == TournamentStatus.OPEN || t.Status == TournamentStatus.IN_PROGRESS)).ToListAsync()
                : await _context.Tournaments.Where(t => t.FacilityId == facility.Id && !t.IsDeleted && t.IsLocked
                    && t.LockReason != null && t.LockReason.StartsWith(FacilityLockPrefix)).ToListAsync();
            if (tours.Count == 0) return 0;
            foreach (var t in tours)
            {
                t.IsLocked = locked;
                t.LockReason = locked ? $"{FacilityLockPrefix}: {reason}" : null;
            }
            await _context.SaveChangesAsync();

            foreach (var t in tours)
            {
                var userIds = await _context.TournamentParticipants.AsNoTracking()
                    .Where(p => !p.IsDeleted && p.UserId != null && p.TournamentId == t.Id)
                    .Select(p => p.UserId!.Value).Distinct().ToListAsync();
                if (!userIds.Contains(t.OrganizerId)) userIds.Add(t.OrganizerId);
                string title = locked ? "Giải đấu tạm hoãn" : "Giải đấu tiếp tục";
                string body = locked
                    ? $"Giải \"{t.Name}\" tạm hoãn vì cơ sở \"{facility.Name}\" bị Quản trị viên khóa (lý do: {reason}). Giải tạm ẩn và ngừng nhận đăng ký cho tới khi cơ sở mở lại."
                    : $"Cơ sở \"{facility.Name}\" đã mở lại, giải \"{t.Name}\" tiếp tục và hiển thị trở lại.";
                foreach (var userId in userIds)
                {
                    try { await _notificationService.SendAndLogNotificationAsync(userId, title, body, NotificationTypes.Tournament, NotificationReferenceTypes.Tournament, t.Id); }
                    catch (Exception ex) { _logger.LogWarning(ex, "Notify {UserId} about tournament {TournamentId} failed", userId, t.Id); }
                }
            }
            return tours.Count;
        }

        public const string OwnerLockedMessage = "Tài khoản chủ sân đang bị khóa, hãy mở khóa tài khoản chủ sân trước";

        private Task<bool> OwnerActiveAsync(Guid ownerId) =>
            _context.Accounts.AnyAsync(a => a.Id == ownerId && a.IsActive && !a.IsDeleted);

        /// <summary>Khóa cơ sở nhưng giữ đơn: báo người đặt từng đơn sắp tới (đơn app; đơn walk-in khách không có tài khoản thì bỏ qua)</summary>
        private async Task NotifyKeptBookingsAsync(Facility facility, List<Guid> bookingIds)
        {
            var rows = await _context.Bookings.AsNoTracking()
                .Where(b => bookingIds.Contains(b.Id) && b.HostId != facility.OwnerId)
                .Select(b => new { b.Id, b.HostId, b.CourtSlot.StartTime, CourtName = b.CourtSlot.Court.Name })
                .ToListAsync();
            foreach (var b in rows)
            {
                try
                {
                    await _notificationService.SendAndLogNotificationAsync(b.HostId, "Cơ sở bạn đặt đang tạm khóa",
                        $"Cơ sở \"{facility.Name}\" đang bị Quản trị viên tạm khóa. Đơn của bạn tại {b.CourtName} ({VietnamTime.Format(b.StartTime)}) vẫn được giữ; "
                        + "vui lòng liên hệ chủ sân trước khi tới hoặc gửi khiếu nại nếu không được phục vụ.",
                        NotificationTypes.Booking, NotificationReferenceTypes.Booking, b.Id);
                }
                catch (Exception ex) { _logger.LogWarning(ex, "Notify booking {BookingId} about facility lock failed", b.Id); }
            }
        }

        private async Task NotifyOwnerAsync(Guid ownerId, string title, string body, Guid facilityId)
        {
            try
            {
                await _notificationService.SendAndLogNotificationAsync(ownerId, title, body, NotificationTypes.System, NotificationReferenceTypes.Facility, facilityId);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Notify owner {OwnerId} about facility {FacilityId} failed", ownerId, facilityId);
            }
        }

        private static ApiResponse<T> Fail<T>(int statusCode, string message) => new() { StatusCode = statusCode, Message = message, Data = default };
    }
}
