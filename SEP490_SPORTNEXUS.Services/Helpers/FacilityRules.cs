using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using System;
using System.Linq.Expressions;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>Luật dùng chung: cơ sở nào được hiện công khai, sân con nào được nhận đặt</summary>
    public static class FacilityRules
    {
        /// <summary>Cơ sở hiện trong tìm kiếm / danh sách công khai</summary>
        public static readonly Expression<Func<Facility, bool>> IsPublic =
            f => !f.IsDeleted && f.Status == FacilityStatuses.Active;

        /// <summary>Sân con đang nhận đặt (sân con và cơ sở của nó đều đang hoạt động)</summary>
        public static readonly Expression<Func<Court, bool>> IsBookable =
            c => !c.IsDeleted && c.Status == CourtStatuses.Active
                 && !c.Facility.IsDeleted && c.Facility.Status == FacilityStatuses.Active;
    }
}
