using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>
    /// Gộp các ca trống liền nhau của 1 sân con thành 1 ca dài: ca đầu kéo dài tới giờ kết thúc ca cuối, giá = tổng giá,
    /// các ca sau bị xóa mềm. Dùng để đổi ca 60 phút cũ sang thời lượng của môn (kèo LFG nhiều ca gộp ca trong luồng đặt sân).
    /// </summary>
    public static class CourtSlotMerger
    {
        /// <summary>Thời lượng 1 ca mặc định (phút) khi môn chưa cài</summary>
        public const int DefaultSlotMinutes = 120;
        public const int MinSlotMinutes = 30;
        public const int MaxSlotMinutes = 120;
        public const int SlotStepMinutes = 30;

        /// <summary>Thời lượng ca hợp lệ: bội số 30 phút, từ 30 đến 120 phút (30 / 60 / 90 / 120)</summary>
        public static bool IsValidMinutes(int minutes) =>
            minutes >= MinSlotMinutes && minutes <= MaxSlotMinutes && minutes % SlotStepMinutes == 0;

        /// <summary>Thời lượng ca đang áp dụng: chủ sân chọn cho sân, chưa chọn thì theo môn, môn chưa cài (hoặc giá trị cũ không còn hợp lệ) thì 120 phút</summary>
        public static int EffectiveMinutes(int? courtMinutes, int? sportMinutes) =>
            courtMinutes is int c && IsValidMinutes(c) ? c
            : sportMinutes is int s && IsValidMinutes(s) ? s : DefaultSlotMinutes;

        /// <summary>
        /// Đổi các ca trống sắp tới ngắn hơn thời lượng của môn (vd ca 60 phút cũ) thành ca đúng thời lượng bằng cách gộp các ca trống
        /// liền nhau đủ thời lượng. Ca đã có người đặt / đang khóa / giữ cho giải giữ nguyên. Trả về số ca mới sau khi gộp.
        /// </summary>
        public static async Task<int> MergeUpcomingToSportLengthAsync(ApplicationDbContext context, DateTimeOffset now)
        {
            var courts = await context.Courts.AsNoTracking().Where(c => !c.IsDeleted)
                .Select(c => new { c.Id, Minutes = c.SlotMinutes ?? c.Category.DefaultSlotMinutes }).ToListAsync();
            int merged = 0;
            foreach (var court in courts)
            {
                var target = TimeSpan.FromMinutes(court.Minutes > 0 ? court.Minutes : DefaultSlotMinutes);
                var slots = await context.CourtSlots.Where(s => s.CourtId == court.Id && !s.IsDeleted && s.StartTime > now)
                    .OrderBy(s => s.StartTime).ToListAsync();
                int i = 0;
                while (i < slots.Count)
                {
                    var group = new List<CourtSlot> { slots[i] };
                    var length = slots[i].EndTime - slots[i].StartTime;
                    int j = i + 1;
                    while (length < target && j < slots.Count && slots[j].StartTime == group[^1].EndTime
                        && slots[j].Status == CourtSlotStatus.Available && group[0].Status == CourtSlotStatus.Available
                        && VietnamTime.ToVietnam(slots[j].StartTime).Date == VietnamTime.ToVietnam(group[0].StartTime).Date)
                    {
                        group.Add(slots[j]); length += slots[j].EndTime - slots[j].StartTime; j++;
                    }
                    if (group.Count > 1 && length == target)
                    {
                        group[0].EndTime = group[^1].EndTime;
                        group[0].Price = group.Sum(s => s.Price);
                        foreach (var s in group.Skip(1)) s.IsDeleted = true;
                        merged++;
                        i = j;
                    }
                    else i++;
                }
                await context.SaveChangesAsync();
            }
            return merged;
        }
    }
}
