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
    /// các ca sau bị xóa mềm. Dùng cho kèo LFG nhiều ca (kèo luôn gắn với đúng 1 đơn sân) và đổi ca 60 phút cũ sang 120 phút.
    /// </summary>
    public static class CourtSlotMerger
    {
        /// <summary>Thời lượng 1 ca mặc định (phút) khi môn chưa cài</summary>
        public const int DefaultSlotMinutes = 120;
        public const int MinSlotMinutes = 15;
        public const int MaxSlotMinutes = 480;
        public const int SlotStepMinutes = 15;

        /// <summary>Thời lượng ca đang áp dụng: chủ sân chọn cho sân, chưa chọn thì theo môn, môn chưa cài thì 120 phút</summary>
        public static int EffectiveMinutes(int? courtMinutes, int? sportMinutes) =>
            courtMinutes is int c && c >= MinSlotMinutes && c <= MaxSlotMinutes ? c
            : sportMinutes is int s && s >= MinSlotMinutes && s <= MaxSlotMinutes ? s : DefaultSlotMinutes;

        /// <summary>Thông tin để hoàn tác khi bước sau (đặt sân) thất bại</summary>
        public record Undo(Guid FirstId, DateTimeOffset FirstEnd, decimal FirstPrice, List<Guid> RemovedIds);

        /// <summary>
        /// Khóa và gộp <paramref name="count"/> ca liên tiếp bắt đầu từ <paramref name="firstSlotId"/> (cùng sân, nối liền, đều trống).
        /// Gọi trong transaction của người gọi. count = 1 thì không đổi gì.
        /// </summary>
        public static async Task<(CourtSlot? Slot, Undo? Undo, string? Error)> MergeAsync(ApplicationDbContext context, Guid firstSlotId, int count)
        {
            var first = await context.CourtSlots.FirstOrDefaultAsync(s => s.Id == firstSlotId && !s.IsDeleted);
            if (first == null) return (null, null, "Không tìm thấy ca sân.");
            if (count <= 1) return (first, null, null);

            var slots = await context.CourtSlots
                .FromSqlInterpolated($"SELECT * FROM \"CourtSlots\" WHERE \"CourtId\" = {first.CourtId} AND \"IsDeleted\" = false AND \"StartTime\" >= {first.StartTime} ORDER BY \"StartTime\" LIMIT {count} FOR UPDATE")
                .ToListAsync();
            if (slots.Count < count) return (null, null, $"Sân không đủ {count} ca liên tiếp từ {VietnamTime.Format(first.StartTime)}.");
            for (int i = 0; i < slots.Count; i++)
            {
                if (slots[i].Status != CourtSlotStatus.Available)
                    return (null, null, $"Ca {VietnamTime.Format(slots[i].StartTime, "HH:mm")} - {VietnamTime.Format(slots[i].EndTime, "HH:mm")} đã có người đặt hoặc đang khóa.");
                if (i > 0 && slots[i].StartTime != slots[i - 1].EndTime)
                    return (null, null, $"Các ca không liên tiếp nhau (ngắt quãng lúc {VietnamTime.Format(slots[i - 1].EndTime, "HH:mm")}).");
            }

            first = slots[0];
            var undo = new Undo(first.Id, first.EndTime, first.Price, slots.Skip(1).Select(s => s.Id).ToList());
            first.EndTime = slots[^1].EndTime;
            first.Price = slots.Sum(s => s.Price);
            foreach (var s in slots.Skip(1)) s.IsDeleted = true;
            await context.SaveChangesAsync();
            return (first, undo, null);
        }

        /// <summary>Tách lại ca đã gộp (khi đặt sân sau khi gộp thất bại); chỉ tách khi ca gộp vẫn còn trống</summary>
        public static async Task UndoAsync(ApplicationDbContext context, Undo undo)
        {
            var first = await context.CourtSlots.FirstOrDefaultAsync(s => s.Id == undo.FirstId);
            if (first == null || first.Status != CourtSlotStatus.Available) return;
            first.EndTime = undo.FirstEnd;
            first.Price = undo.FirstPrice;
            var removed = await context.CourtSlots.Where(s => undo.RemovedIds.Contains(s.Id)).ToListAsync();
            foreach (var s in removed) s.IsDeleted = false;
            await context.SaveChangesAsync();
        }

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
