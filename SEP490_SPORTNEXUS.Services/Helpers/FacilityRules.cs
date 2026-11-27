using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using System;
using System.Linq.Expressions;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>Luật dùng chung: cơ sở nào được hiện công khai, sân con nào được nhận đặt</summary>
    public static class FacilityRules
    {
        /// <summary>
        /// Cơ sở hiện trong tìm kiếm / danh sách công khai: chưa xóa, đang hoạt động, đã được duyệt, không bị khóa
        /// và chủ sân không bị Admin khóa (chủ sân bị khóa: cơ sở ngừng nhận đặt mới, đơn đã có vẫn vận hành)
        /// </summary>
        public static readonly Expression<Func<Facility, bool>> IsPublic =
            f => !f.IsDeleted && f.Status == FacilityStatuses.Active
                 && f.ApprovalStatus == FacilityApprovalStatuses.Approved && !f.IsLocked && f.Owner.IsActive;

        /// <summary>Sân con đang nhận đặt (sân con và cơ sở của nó đều đang hoạt động, cơ sở đã duyệt, không bị khóa, chủ sân không bị khóa)</summary>
        public static readonly Expression<Func<Court, bool>> IsBookable =
            c => !c.IsDeleted && c.Status == CourtStatuses.Active
                 && !c.Facility.IsDeleted && c.Facility.Status == FacilityStatuses.Active
                 && c.Facility.ApprovalStatus == FacilityApprovalStatuses.Approved && !c.Facility.IsLocked && c.Facility.Owner.IsActive;
    }
}
