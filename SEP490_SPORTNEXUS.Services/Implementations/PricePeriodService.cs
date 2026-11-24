using Microsoft.EntityFrameworkCore;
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
    /// <summary>
    /// Đợt giá đặc biệt của cơ sở. Tạo / sửa / xóa đợt thì tính lại giá các ca trống (Available) chưa tới giờ nằm trong đợt
    /// (cũ và mới): thuộc đợt → giá đợt, không còn thuộc đợt nào → bảng giá sân con / giá mặc định. Ca đã đặt / đang giữ chỗ /
    /// đang khóa / giữ cho giải giữ nguyên giá. Không cho 2 đợt chồng nhau trên cùng sân, cùng ngày, cùng khung giờ
    /// </summary>
    public class PricePeriodService : IPricePeriodService
    {
        private const int MaxNameLength = 100;
        private const decimal MaxPrice = 100_000_000m;

        private readonly ApplicationDbContext _context;

        public PricePeriodService(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<ApiResponse<List<PricePeriodResponse>?>> GetAsync(Guid facilityId, Guid ownerId, DateTime? from, DateTime? to, Guid? courtId)
        {
            if (from.HasValue && to.HasValue && from.Value.Date > to.Value.Date) return Fail<List<PricePeriodResponse>?>(400, "Ngày bắt đầu không được sau ngày kết thúc");
            var error = await CheckFacilityAsync<List<PricePeriodResponse>?>(facilityId, ownerId);
            if (error != null) return error;

            var query = _context.FacilityPricePeriods.AsNoTracking().Where(p => p.FacilityId == facilityId);
            if (from.HasValue) { var f = from.Value.Date; query = query.Where(p => p.ToDate >= f); }
            if (to.HasValue) { var t = to.Value.Date; query = query.Where(p => p.FromDate <= t); }
            var periods = (await query.OrderBy(p => p.FromDate).ThenBy(p => p.StartTime).ToListAsync())
                .Where(p => courtId == null || PricePeriodRules.AllCourts(p) || p.CourtIds!.Contains(courtId.Value))
                .Select(p => Fill(new PricePeriodResponse(), p)).ToList();
            return new ApiResponse<List<PricePeriodResponse>?> { StatusCode = 200, Message = "Success", Data = periods };
        }

        public async Task<ApiResponse<PricePeriodChangeResponse?>> CreateAsync(Guid facilityId, Guid ownerId, PricePeriodRequest request)
        {
            var today = VietnamTime.Today;
            var invalid = Validate(request);
            if (invalid == null && request.FromDate.Date < today) invalid = "Ngày bắt đầu không được trước hôm nay";
            if (invalid != null) return Fail<PricePeriodChangeResponse?>(400, invalid);
            var error = await CheckFacilityAsync<PricePeriodChangeResponse?>(facilityId, ownerId);
            if (error != null) return error;

            using var tx = await _context.Database.BeginTransactionAsync();
            await LockFacilityAsync(facilityId);
            var period = new FacilityPricePeriod { Id = Guid.NewGuid(), FacilityId = facilityId, CreatedAt = DateTimeOffset.UtcNow };
            Apply(period, request);
            var conflict = await CheckAsync(period);
            if (conflict != null) return conflict;

            _context.FacilityPricePeriods.Add(period);
            await _context.SaveChangesAsync();
            var (updated, skipped) = await ReapplyAsync(facilityId, new[] { period });
            await tx.CommitAsync();
            return Result(201, $"Đã tạo đợt giá '{period.Name}': đổi giá {updated} ca trống, giữ nguyên {skipped} ca đã có khách / đang khóa", period, updated, skipped);
        }

        public async Task<ApiResponse<PricePeriodChangeResponse?>> UpdateAsync(Guid facilityId, Guid periodId, Guid ownerId, PricePeriodRequest request)
        {
            var invalid = Validate(request);
            if (invalid != null) return Fail<PricePeriodChangeResponse?>(400, invalid);
            var error = await CheckFacilityAsync<PricePeriodChangeResponse?>(facilityId, ownerId);
            if (error != null) return error;

            using var tx = await _context.Database.BeginTransactionAsync();
            await LockFacilityAsync(facilityId);
            var period = await _context.FacilityPricePeriods.FirstOrDefaultAsync(p => p.Id == periodId && p.FacilityId == facilityId);
            if (period == null) return Fail<PricePeriodChangeResponse?>(404, "Không tìm thấy đợt giá");

            var today = VietnamTime.Today;
            if (period.ToDate.Date < today) return Fail<PricePeriodChangeResponse?>(400, "Đợt giá đã kết thúc, không thể sửa");
            if (period.FromDate.Date < today)
            {
                // Đang diễn ra: giữ nguyên ngày bắt đầu đã qua, chỉ đổi giá các ca từ bây giờ trở đi
                if (request.FromDate.Date != period.FromDate.Date)
                    return Fail<PricePeriodChangeResponse?>(400, $"Đợt giá đang diễn ra, không thể đổi ngày bắt đầu ({period.FromDate:dd/MM/yyyy})");
                if (request.ToDate.Date < today) return Fail<PricePeriodChangeResponse?>(400, "Ngày kết thúc không được trước hôm nay");
            }
            else if (request.FromDate.Date < today) return Fail<PricePeriodChangeResponse?>(400, "Ngày bắt đầu không được trước hôm nay");

            var old = Copy(period);
            Apply(period, request);
            var conflict = await CheckAsync(period);
            if (conflict != null) return conflict;

            await _context.SaveChangesAsync();
            var (updated, skipped) = await ReapplyAsync(facilityId, new[] { old, period });
            await tx.CommitAsync();
            return Result(200, $"Đã cập nhật đợt giá '{period.Name}': đổi giá {updated} ca trống, giữ nguyên {skipped} ca đã có khách / đang khóa", period, updated, skipped);
        }

        public async Task<ApiResponse<PricePeriodChangeResponse?>> DeleteAsync(Guid facilityId, Guid periodId, Guid ownerId)
        {
            var error = await CheckFacilityAsync<PricePeriodChangeResponse?>(facilityId, ownerId);
            if (error != null) return error;

            using var tx = await _context.Database.BeginTransactionAsync();
            await LockFacilityAsync(facilityId);
            var period = await _context.FacilityPricePeriods.FirstOrDefaultAsync(p => p.Id == periodId && p.FacilityId == facilityId);
            if (period == null) return Fail<PricePeriodChangeResponse?>(404, "Không tìm thấy đợt giá");
            if (period.ToDate.Date < VietnamTime.Today) return Fail<PricePeriodChangeResponse?>(400, "Đợt giá đã kết thúc, không thể xóa");

            _context.FacilityPricePeriods.Remove(period);
            await _context.SaveChangesAsync();
            var (updated, skipped) = await ReapplyAsync(facilityId, new[] { period });
            await tx.CommitAsync();
            return Result(200, $"Đã xóa đợt giá '{period.Name}': trả giá thường cho {updated} ca trống, giữ nguyên {skipped} ca đã có khách / đang khóa", period, updated, skipped);
        }

        private static string? Validate(PricePeriodRequest? r)
        {
            if (r == null) return "Dữ liệu đợt giá không hợp lệ";
            var name = r.Name?.Trim();
            if (string.IsNullOrEmpty(name)) return "Vui lòng nhập tên đợt giá";
            if (name.Length > MaxNameLength) return $"Tên đợt giá tối đa {MaxNameLength} ký tự";
            if (r.FromDate == default || r.ToDate == default) return "Vui lòng chọn ngày bắt đầu và ngày kết thúc";
            if (r.ToDate.Date < r.FromDate.Date) return "Ngày kết thúc không được trước ngày bắt đầu";
            if (r.StartTime.HasValue != r.EndTime.HasValue) return "Vui lòng nhập đủ giờ bắt đầu và giờ kết thúc (hoặc bỏ trống cả 2 để áp dụng cả ngày)";
            if (r.StartTime.HasValue && (r.StartTime < TimeSpan.Zero || r.EndTime > TimeSpan.FromHours(24) || r.EndTime <= r.StartTime))
                return "Khung giờ không hợp lệ (giờ kết thúc phải sau giờ bắt đầu, trong khoảng 00:00 - 24:00)";
            if (r.Price <= 0 || r.Price > MaxPrice) return $"Giá mỗi ca phải lớn hơn 0 và không vượt quá {MaxPrice:N0} Điểm";
            return null;
        }

        private async Task<ApiResponse<T>?> CheckFacilityAsync<T>(Guid facilityId, Guid ownerId)
        {
            var ownerOf = await _context.Facilities.AsNoTracking().Where(f => f.Id == facilityId && !f.IsDeleted).Select(f => (Guid?)f.OwnerId).FirstOrDefaultAsync();
            if (ownerOf == null) return Fail<T>(404, "Không tìm thấy cơ sở thể thao");
            if (ownerOf != ownerId) return Fail<T>(403, "Bạn không có quyền quản lý đợt giá của cơ sở này");
            return null;
        }

        /// <summary>Xếp hàng các thao tác đợt giá của cùng 1 cơ sở để kiểm tra chồng lấn không bị chạy song song</summary>
        private Task LockFacilityAsync(Guid facilityId) =>
            _context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Facilities\" WHERE \"Id\" = {facilityId} FOR UPDATE");

        /// <summary>Sân con phải thuộc cơ sở; không chồng với đợt khác (409)</summary>
        private async Task<ApiResponse<PricePeriodChangeResponse?>?> CheckAsync(FacilityPricePeriod period)
        {
            var courts = await _context.Courts.AsNoTracking().Where(c => c.FacilityId == period.FacilityId)
                .Select(c => new { c.Id, c.Name, c.IsDeleted }).ToListAsync();
            if (!PricePeriodRules.AllCourts(period) && period.CourtIds!.Any(id => !courts.Any(c => c.Id == id && !c.IsDeleted)))
                return Fail<PricePeriodChangeResponse?>(400, "Có sân con không thuộc cơ sở này hoặc đã bị xóa");

            var others = await _context.FacilityPricePeriods.AsNoTracking()
                .Where(p => p.FacilityId == period.FacilityId && p.Id != period.Id && p.FromDate <= period.ToDate && p.ToDate >= period.FromDate)
                .OrderBy(p => p.FromDate).ToListAsync();
            var existing = others.FirstOrDefault(p => PricePeriodRules.Overlaps(p, period));
            if (existing == null) return null;

            string who;
            if (PricePeriodRules.AllCourts(existing)) who = "Toàn cơ sở";
            else
            {
                var ids = PricePeriodRules.AllCourts(period) ? existing.CourtIds! : existing.CourtIds!.Intersect(period.CourtIds!).ToList();
                who = string.Join(", ", ids.Select(id => courts.FirstOrDefault(c => c.Id == id)?.Name ?? "Sân đã xóa"));
            }
            var time = existing.StartTime.HasValue ? $", khung giờ {Hm(existing.StartTime.Value)} - {Hm(existing.EndTime!.Value)}" : "";
            return Fail<PricePeriodChangeResponse?>(409, $"{who} đã có đợt '{existing.Name}' từ {existing.FromDate:dd/MM/yyyy} đến {existing.ToDate:dd/MM/yyyy}{time}");
        }

        /// <summary>
        /// Tính lại giá các ca chưa tới giờ thuộc 1 trong các đợt <paramref name="touched"/> (bản cũ và / hoặc mới) theo các đợt hiện có.
        /// Gọi trong transaction, sau khi đã lưu thay đổi của đợt. Khóa ca (FOR UPDATE) để không đổi giá ca vừa được đặt
        /// </summary>
        private async Task<(int Updated, int Skipped)> ReapplyAsync(Guid facilityId, IReadOnlyCollection<FacilityPricePeriod> touched)
        {
            var now = DateTimeOffset.UtcNow;
            var from = touched.Min(p => p.FromDate).Date;
            var to = touched.Max(p => p.ToDate).Date;
            var fromUtc = VietnamTime.StartOfDayUtc(from);
            var toUtc = VietnamTime.StartOfDayUtc(to.AddDays(1));

            var courts = (await _context.Courts.AsNoTracking().Where(c => c.FacilityId == facilityId && !c.IsDeleted)
                .Select(c => new { c.Id, c.DefaultPrice, c.PriceRulesJson }).ToListAsync())
                .ToDictionary(c => c.Id, c => (c.DefaultPrice, Rules: SlotPriceRules.Parse(c.PriceRulesJson)));
            var courtIds = courts.Keys.ToArray();
            var periods = await PricePeriodRules.LoadAsync(_context, new[] { facilityId }, from, to);

            var slots = await _context.CourtSlots
                .FromSqlInterpolated($"SELECT * FROM \"CourtSlots\" WHERE \"CourtId\" = ANY({courtIds}) AND \"IsDeleted\" = false AND \"StartTime\" >= {fromUtc} AND \"StartTime\" < {toUtc} AND \"StartTime\" > {now} ORDER BY \"Id\" FOR UPDATE")
                .ToListAsync();

            int updated = 0, skipped = 0;
            foreach (var slot in slots)
            {
                var vn = VietnamTime.ToVietnam(slot.StartTime);
                if (!touched.Any(p => PricePeriodRules.Covers(p, slot.CourtId, vn.Date, vn.TimeOfDay))) continue;
                if (slot.Status != CourtSlotStatus.Available) { skipped++; continue; }

                var court = courts[slot.CourtId];
                var price = PricePeriodRules.PriceFor(periods, slot.CourtId, vn.Date, vn.TimeOfDay)
                    ?? SlotPriceRules.PriceFor(court.Rules, vn.DayOfWeek, vn.TimeOfDay, court.DefaultPrice);
                if (slot.Price == price) continue;
                slot.Price = price;
                updated++;
            }
            if (updated > 0) await _context.SaveChangesAsync();
            return (updated, skipped);
        }

        private static void Apply(FacilityPricePeriod p, PricePeriodRequest r)
        {
            p.Name = r.Name!.Trim();
            p.FromDate = DateTime.SpecifyKind(r.FromDate.Date, DateTimeKind.Unspecified);
            p.ToDate = DateTime.SpecifyKind(r.ToDate.Date, DateTimeKind.Unspecified);
            p.CourtIds = r.CourtIds == null || r.CourtIds.Count == 0 ? null : r.CourtIds.Distinct().ToList();
            p.StartTime = r.StartTime;
            p.EndTime = r.EndTime;
            p.Price = r.Price;
        }

        private static FacilityPricePeriod Copy(FacilityPricePeriod p) => new()
        {
            Id = p.Id, FacilityId = p.FacilityId, Name = p.Name, FromDate = p.FromDate, ToDate = p.ToDate,
            CourtIds = p.CourtIds?.ToList(), StartTime = p.StartTime, EndTime = p.EndTime, Price = p.Price, CreatedAt = p.CreatedAt
        };

        private static T Fill<T>(T dto, FacilityPricePeriod p) where T : PricePeriodResponse
        {
            dto.Id = p.Id; dto.FacilityId = p.FacilityId; dto.Name = p.Name; dto.FromDate = p.FromDate; dto.ToDate = p.ToDate;
            dto.CourtIds = p.CourtIds?.ToList() ?? new List<Guid>(); dto.StartTime = p.StartTime; dto.EndTime = p.EndTime;
            dto.Price = p.Price; dto.CreatedAt = p.CreatedAt;
            return dto;
        }

        private static ApiResponse<PricePeriodChangeResponse?> Result(int code, string message, FacilityPricePeriod p, int updated, int skipped)
        {
            var dto = Fill(new PricePeriodChangeResponse(), p);
            dto.UpdatedSlots = updated;
            dto.SkippedBookedSlots = skipped;
            return new ApiResponse<PricePeriodChangeResponse?> { StatusCode = code, Message = message, Data = dto };
        }

        private static string Hm(TimeSpan t) => $"{(int)t.TotalHours:00}:{t.Minutes:00}";

        private static ApiResponse<T> Fail<T>(int statusCode, string message) => new() { StatusCode = statusCode, Message = message, Data = default };
    }
}
