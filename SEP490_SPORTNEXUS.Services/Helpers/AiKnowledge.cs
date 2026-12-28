using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.AiAssistant;
using SEP490_SPORTNEXUS_BE.Services.Implementations;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>
    /// Nội dung trợ lý AI dùng để trả lời (bảng AiKnowledgeEntries): bộ có sẵn của hệ thống và biến {{TênBiến}}.
    /// Biến lấy giá trị cấu hình đang áp dụng nên Admin đổi quy tắc thì câu trả lời đổi theo, không phải sửa chữ
    /// </summary>
    public static class AiKnowledge
    {
        public sealed record DefaultEntry(string Key, string Kind, string Title, string Content);

        private static readonly Regex Placeholder = new(@"\{\{\s*(\w+)\s*\}\}");
        private static readonly NumberFormatInfo Vn = new() { NumberGroupSeparator = ".", NumberDecimalSeparator = "," };

        /// <summary>Biến ghép từ nhiều cấu hình; ngoài ra mọi cấu hình công khai đều dùng được bằng chính key của nó</summary>
        private static readonly IReadOnlyDictionary<string, (string Label, Func<string> Value)> Computed = new Dictionary<string, (string, Func<string>)>
        {
            ["RefundTiers"] = ("Các mức hoàn tiền khi người chơi hủy đặt sân", () => BookingCancelPolicy.TiersLabel),
            ["LfgLockLabel"] = ("Kèo chốt người trước giờ chơi", () => LfgRules.LockLabel),
            ["LfgExpiredHostRefundPercent"] = ("Kèo tự hủy vì thiếu người: phần tiền sân chủ kèo được hoàn (%)", () => Number(100m - BookingSettlementService.LfgExpiredHostPenaltyPercent))
        };

        private static string Number(decimal v) => v.ToString("#,0.##", Vn);

        /// <summary>Giá trị đang áp dụng của biến; null = không có biến này (cấu hình nội bộ cũng không dùng được vì câu trả lời ai cũng xem được)</summary>
        private static string? ValueOf(string name) =>
            Computed.TryGetValue(name, out var c) ? c.Value()
            : RuntimeSettings.ByKey.TryGetValue(name, out var def) && def.IsPublic ? Number(RuntimeSettings.Get(name)) : null;

        public static string Render(string text) => Placeholder.Replace(text, m => ValueOf(m.Groups[1].Value) ?? m.Value);

        /// <summary>Biến đầu tiên viết sai tên trong đoạn chữ; null = không có</summary>
        public static string? UnknownPlaceholder(string text) => Placeholder.Matches(text).Select(m => m.Groups[1].Value).FirstOrDefault(n => ValueOf(n) == null);

        /// <summary>Mọi biến dùng được: tên, ý nghĩa, đơn vị, giá trị hiện tại</summary>
        public static IEnumerable<(string Name, string Label, string Unit, string Value)> Placeholders() =>
            Computed.Select(c => (c.Key, c.Value.Label, "", c.Value.Value()))
                .Concat(RuntimeSettings.Definitions.Where(d => d.IsPublic)
                    .Select(d => (d.Key, $"{RuntimeSettings.GroupLabels[d.Group]} - {d.Label}", d.Unit, Number(RuntimeSettings.Get(d.Key)))));

        /// <summary>
        /// Nội dung đang bật, theo thứ tự hiển thị. Nội dung có sẵn chưa được ghi vào DB thì lấy từ code,
        /// nên trợ lý không bị mất kiến thức khi chưa chạy bước tạo sẵn; đã có dòng trong DB (kể cả Admin tắt / xóa) thì theo DB
        /// </summary>
        public static async Task<List<AiKnowledgeEntry>> LoadActiveAsync(ApplicationDbContext context)
        {
            var rows = await context.AiKnowledgeEntries.AsNoTracking().Where(e => !e.IsDeleted || e.DefaultKey != null).ToListAsync();
            return rows.Where(e => !e.IsDeleted && e.IsActive).Concat(Missing(rows.Select(e => e.DefaultKey)))
                .OrderBy(e => e.DisplayOrder).ThenBy(e => e.CreatedAt).ToList();
        }

        /// <summary>Ghi nội dung có sẵn còn thiếu vào DB (gọi lúc khởi động); nội dung Admin đã sửa hoặc xóa thì giữ nguyên</summary>
        public static async Task<int> EnsureDefaultsAsync(ApplicationDbContext context)
        {
            var missing = Missing(await context.AiKnowledgeEntries.Where(e => e.DefaultKey != null).Select(e => e.DefaultKey).ToListAsync());
            context.AiKnowledgeEntries.AddRange(missing);
            await context.SaveChangesAsync();
            return missing.Count;
        }

        private static List<AiKnowledgeEntry> Missing(IEnumerable<string?> existing)
        {
            var keys = existing.ToHashSet();
            return Defaults.Select((d, i) => (Entry: d, Order: i + 1)).Where(x => !keys.Contains(x.Entry.Key)).Select(x => new AiKnowledgeEntry
            {
                Id = Guid.NewGuid(), DefaultKey = x.Entry.Key, Kind = x.Entry.Kind, Title = x.Entry.Title, Content = x.Entry.Content, DisplayOrder = x.Order
            }).ToList();
        }

        public static readonly IReadOnlyList<DefaultEntry> Defaults = new List<DefaultEntry>
        {
            new("GREETING", AiKnowledgeEntry.Greeting, "Lời chào",
                "Xin chào! Mình là trợ lý SportNexus. Mình có thể tìm sân còn trống, tìm kèo LFG đang thiếu người hoặc hướng dẫn bạn dùng app. Bạn muốn chơi gì hôm nay?"),
            new("SUGGEST_COURT", AiKnowledgeEntry.Suggestion, "Tìm sân cầu lông tối nay ở Quận 7", ""),
            new("SUGGEST_LFG", AiKnowledgeEntry.Suggestion, "Có kèo pickleball nào cuối tuần không?", ""),
            new("SUGGEST_PRICE", AiKnowledgeEntry.Suggestion, "Sân bóng đá dưới 300k ngày mai", ""),
            new("SUGGEST_REFUND", AiKnowledgeEntry.Suggestion, "Hủy đặt sân thì có được hoàn Điểm không?", ""),
            new("BOOKING", AiKnowledgeEntry.Knowledge, "Đặt sân",
                "chọn cơ sở → chọn sân con và ca (thời lượng ca do chủ sân cài cho từng sân, mặc định 120 phút) → thanh toán bằng ví. Có thể đặt nhiều ca liên tiếp (tối đa {{BookingMaxSlotsPerOrder}} ca). Giá mỗi ca do chủ sân đặt và có thể khác nhau theo khung giờ / ngày trong tuần."),
            new("PRICE_PERIOD", AiKnowledgeEntry.Knowledge, "Đợt giá đặc biệt",
                "chủ sân có thể đặt giá riêng cho các dịp Lễ, Tết, khuyến mãi trong một khoảng ngày. Giá đợt chỉ áp cho ca còn trống chưa tới giờ; ca đã đặt giữ nguyên giá lúc đặt. Giá hiển thị khi đặt là giá cuối cùng."),
            new("SPLIT_PAYMENT", AiKnowledgeEntry.Knowledge, "Chia tiền",
                "người đặt trả phần của mình, mời bạn bè góp phần còn lại trong {{BookingSplitPaymentMinutes}} phút (không quá giờ bắt đầu); quá hạn chưa đủ thì đơn tự hủy và hoàn tiền."),
            new("PLAYER_CANCEL", AiKnowledgeEntry.Knowledge, "Người chơi hủy đặt sân (tính theo thời gian còn lại tới giờ chơi)",
                "{{RefundTiers}}. Gói đặt định kỳ (nhiều tuần) chỉ hủy được cả gói và không hủy được khi còn dưới {{BookingCancelLateRefundHours}} giờ tới buổi đầu. Đơn chia tiền chưa đủ người góp thì hủy luôn được hoàn 100%. Hủy muộn hoặc hủy quá nhiều lần trong {{BookingBanCountWindowDays}} ngày sẽ bị tạm khóa quyền đặt sân {{BookingBanDays}} ngày và trừ điểm Fair Play."),
            new("OWNER_CANCEL", AiKnowledgeEntry.Knowledge, "Chủ sân hủy đơn của bạn",
                "bạn luôn được hoàn 100% và được tặng mã giảm giá {{OwnerCancelVoucherPercent}}% (dùng trong {{CompensationVoucherValidityDays}} ngày); chủ sân phải chọn lý do hủy và bị phạt tiền, trừ điểm Fair Play (nặng hơn nếu hủy sát giờ hoặc lý do không chính đáng)."),
            new("ESCROW", AiKnowledgeEntry.Knowledge, "Giữ tiền đặt sân",
                "tiền đặt sân được giữ an toàn tới {{BookingComplaintHours}} giờ sau khi chơi xong (hạn khiếu nại) mới chuyển cho chủ sân."),
            new("WALLET", AiKnowledgeEntry.Knowledge, "Ví",
                "nạp tiền qua chuyển khoản / quét mã VietQR (PayOS), tối thiểu {{WalletMinDeposit}} Điểm. Rút tiền về ngân hàng (lưu tài khoản ngân hàng trước, Admin duyệt và chuyển khoản thủ công): chủ sân tối thiểu {{WithdrawalOwnerMin}} Điểm, không mất phí (cơ sở đang bị tạm ngưng thì chưa rút được); người chơi phải đã xác minh danh tính (eKYC) được duyệt, tối thiểu {{WithdrawalPlayerMin}} Điểm, phí {{WithdrawalPlayerFee}} Điểm / giao dịch trừ vào số rút. Bị từ chối hoặc tự hủy yêu cầu thì được trả lại đủ, gồm cả phí."),
            new("LFG", AiKnowledgeEntry.Knowledge, "Ghép kèo (LFG)",
                "chủ kèo đặt sân rồi mở kèo tìm người (trợ lý có thể gợi ý ca trống và mở kèo giúp khi người dùng xác nhận; kèo phải mở trước giờ chơi ít nhất {{LfgLockLabel}}); người chơi nhận suất, tiền phần mình được giữ và tính vào tiền sân. Kèo chốt người {{LfgLockLabel}} trước giờ chơi: chưa đủ thì tự hủy, người tham gia được hoàn 100% còn chủ kèo chỉ được hoàn {{LfgExpiredHostRefundPercent}}% tiền sân (phần còn lại là phí giữ sân cho chủ sân), trừ khi chủ kèo chốt sớm và tự gánh suất trống; người tham gia rời kèo được hoàn theo bậc thang như hủy đơn ({{RefundTiers}}; sau mốc chốt không hoàn). Chủ kèo không rời được mà phải hủy kèo: tiền sân hoàn theo cùng bậc thang, bị trừ {{FairPlayLfgHostCancelPenalty}} điểm Fair Play, người tham gia được hoàn 100% và nhận mã giảm {{LfgHostCancelVoucherPercent}}%. Hệ thống gợi ý kèo hợp với trình độ, lịch rảnh và khu vực bạn khai trong khảo sát."),
            new("FACILITY_REVIEW", AiKnowledgeEntry.Knowledge, "Đánh giá sân",
                "chơi xong (đã check-out) thì mỗi lượt chơi (đơn đặt sân, kèo đã nhận suất, giải đã thi đấu) được đánh giá sân 1 lần, 1-5 sao; chỉ được sửa 1 lần trong {{FacilityReviewEditHours}} giờ kể từ lúc đánh giá; đã xóa đánh giá thì không đánh giá lại lượt chơi đó."),
            new("FAIR_PLAY", AiKnowledgeEntry.Knowledge, "Fair Play",
                "sau trận người chơi chấm nhau 1-5 sao; vắng mặt / đến trễ / hủy sát giờ bị trừ điểm; điểm quá thấp sẽ không nhận được suất ghép kèo."),
            new("TOURNAMENT", AiKnowledgeEntry.Knowledge, "Giải đấu",
                "mỗi giải là 1 giải độc lập (không có giải tổng / bảng con). Chủ sân tổ chức tại sân mình hoặc người chơi đứng ra tổ chức; mọi giải đều phải được Admin duyệt mới hiện công khai, Ban tổ chức không phải chủ sân phải nộp hợp đồng thuê sân. Giải có cấp Ao làng (không xét Elo), Bán chuyên và Chuyên nghiệp (xét Elo). Đánh đơn đăng ký cá nhân; môn đồng đội và đánh đôi phải có đội. Rút đăng ký trước hạn đăng ký được hoàn 100% lệ phí, sau hạn vẫn rút được nhưng không hoàn; giải đã bắt đầu thi đấu thì không rút được. Giải bị hủy thì hoàn lệ phí. Lệ phí được giữ tới khi giải kết thúc. Elo chỉ thay đổi qua trận giải."),
            new("COMPLAINT", AiKnowledgeEntry.Knowledge, "Có vấn đề với sân / đơn đặt",
                "gửi khiếu nại trong mục Khiếu nại, chủ sân phải phản hồi trong {{FacilitySuspensionOwnerResponseHours}} giờ; quá hạn không phản hồi thì cơ sở bị tạm ngưng nhận đặt sân mới cho tới khi Admin phân xử xong. Admin xử lý và có thể hoàn tiền.")
        };
    }
}
