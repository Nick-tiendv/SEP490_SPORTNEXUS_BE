using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>
    /// Đợt giá đặc biệt (Lễ / Tết / Sale) của cơ sở. Ca thuộc đợt xét theo giờ bắt đầu ca (giờ Việt Nam), giống bảng giá giờ vàng:
    /// ngày bắt đầu trong [FromDate, ToDate], giờ bắt đầu trong [StartTime, EndTime). Giá đợt ưu tiên hơn bảng giá của sân con
    /// </summary>
    public static class PricePeriodRules
    {
        public static bool AllCourts(FacilityPricePeriod p) => p.CourtIds == null || p.CourtIds.Count == 0;

        public static bool Covers(FacilityPricePeriod p, Guid courtId, DateTime vnDate, TimeSpan vnTime) =>
            vnDate.Date >= p.FromDate.Date && vnDate.Date <= p.ToDate.Date
            && (AllCourts(p) || p.CourtIds!.Contains(courtId))
            && (p.StartTime == null || (vnTime >= p.StartTime && vnTime < p.EndTime));

        /// <summary>Giá đợt cho ca bắt đầu lúc vnTime ngày vnDate (giờ Việt Nam) của sân courtId; null nếu ca không thuộc đợt nào</summary>
        public static decimal? PriceFor(IEnumerable<FacilityPricePeriod> periods, Guid courtId, DateTime vnDate, TimeSpan vnTime) =>
            periods.FirstOrDefault(p => Covers(p, courtId, vnDate, vnTime))?.Price;

        /// <summary>2 đợt chồng nhau: chung sân (toàn cơ sở trùng mọi sân), chung ngày và chung khung giờ (cả ngày trùng mọi khung giờ)</summary>
        public static bool Overlaps(FacilityPricePeriod a, FacilityPricePeriod b) =>
            a.FromDate.Date <= b.ToDate.Date && b.FromDate.Date <= a.ToDate.Date
            && (AllCourts(a) || AllCourts(b) || a.CourtIds!.Intersect(b.CourtIds!).Any())
            && (a.StartTime == null || b.StartTime == null || (a.StartTime < b.EndTime && b.StartTime < a.EndTime));

        /// <summary>Các đợt của những cơ sở cho trước có giao với khoảng ngày [from, to] (giờ Việt Nam)</summary>
        public static Task<List<FacilityPricePeriod>> LoadAsync(ApplicationDbContext context, ICollection<Guid> facilityIds, DateTime from, DateTime to, System.Threading.CancellationToken ct = default)
        {
            var f = from.Date; var t = to.Date;
            return context.FacilityPricePeriods.AsNoTracking()
                .Where(p => facilityIds.Contains(p.FacilityId) && p.FromDate <= t && p.ToDate >= f)
                .ToListAsync(ct);
        }
    }
}
