using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>
    /// Hồ sơ giải đấu nộp theo từng ô riêng (mỗi ô 1 file PDF, điền theo file mẫu tải về):
    /// RULES điều lệ giải (bắt buộc), STAFF_LIST danh sách Ban tổ chức / trọng tài, PLAN kế hoạch tổ chức,
    /// CONTRACT hợp đồng thuê sân (bắt buộc khi Ban tổ chức không phải chủ sân).
    /// Lưu kèm tên file gốc người dùng chọn để Admin thấy khi duyệt. Đồng bộ ngược sang RulesFileUrls / ContractFileUrl cho FE cũ
    /// </summary>
    public static class TournamentDocuments
    {
        public const string Rules = "RULES";
        public const string StaffList = "STAFF_LIST";
        public const string Plan = "PLAN";
        public const string Contract = "CONTRACT";

        /// <summary>Dung lượng tối đa mỗi file (cùng giới hạn của POST /api/v1/uploads/documents)</summary>
        public const int MaxSizeMb = 5;

        public sealed record Definition(string Type, string Label, string Description, bool Required, string? RequiredNote, string TemplateFileName, string TemplateDownloadName);

        public static readonly IReadOnlyList<Definition> Definitions = new[]
        {
            new Definition(Rules, "Điều lệ giải", "Thể lệ, thể thức, luật thi đấu, cách xếp hạng, giải thưởng", true, null,
                "dieu-le-giai.docx", "Mau_Dieu_le_giai.docx"),
            new Definition(StaffList, "Danh sách Ban tổ chức / trọng tài", "Họ tên, vai trò, số điện thoại của Ban tổ chức, trọng tài, y tế", false, null,
                "danh-sach-ban-to-chuc.docx", "Mau_Danh_sach_Ban_to_chuc.docx"),
            new Definition(Plan, "Kế hoạch tổ chức", "Lịch trình từng ngày, phân sân, phương án an toàn / thời tiết", false, null,
                "ke-hoach-to-chuc.docx", "Mau_Ke_hoach_to_chuc.docx"),
            new Definition(Contract, "Hợp đồng thuê sân", "Hợp đồng đã ký với chủ sân (bản scan PDF)", false, "Bắt buộc khi Ban tổ chức không phải chủ sân của cơ sở",
                "hop-dong-thue-san.docx", "Mau_Hop_dong_thue_san.docx"),
        };

        /// <summary>Tài liệu chỉ Admin, Ban tổ chức, chủ sân được xem (điều lệ thì ai cũng xem)</summary>
        public static bool IsRestricted(string type) => type != Rules;

        public static Definition? Find(string? type) =>
            Definitions.FirstOrDefault(d => string.Equals(d.Type, type?.Trim(), StringComparison.OrdinalIgnoreCase));

        public sealed class Item
        {
            public string Type { get; set; } = null!;
            public string Url { get; set; } = null!;
            public string FileName { get; set; } = null!;
        }

        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

        public static string Serialize(List<Item> items) => JsonSerializer.Serialize(items, Json);

        /// <summary>Đọc hồ sơ đã lưu; giải tạo trước khi có hồ sơ theo ô thì dựng từ RulesFileUrls (RULES) và ContractFileUrl (CONTRACT)</summary>
        public static List<Item> Read(string? json, IEnumerable<string>? legacyRulesUrls, string? legacyContractUrl)
        {
            if (!string.IsNullOrWhiteSpace(json))
            {
                try { return JsonSerializer.Deserialize<List<Item>>(json, Json) ?? new(); }
                catch (JsonException) { }
            }
            var items = (legacyRulesUrls ?? Enumerable.Empty<string>()).Select(u => new Item { Type = Rules, Url = u, FileName = FileNameFromUrl(u) }).ToList();
            if (!string.IsNullOrWhiteSpace(legacyContractUrl)) items.Add(new Item { Type = Contract, Url = legacyContractUrl, FileName = FileNameFromUrl(legacyContractUrl) });
            return items;
        }

        public static List<TournamentDocumentResponse> ToResponse(List<Item> items, bool canSeeRestricted) =>
            items.Where(i => canSeeRestricted || !IsRestricted(i.Type))
                .OrderBy(i => Definitions.ToList().FindIndex(d => d.Type == i.Type))
                .Select(i => new TournamentDocumentResponse { Type = i.Type, Label = Find(i.Type)?.Label ?? i.Type, Url = i.Url, FileName = i.FileName })
                .ToList();

        /// <summary>Tên file trong link Cloudinary (bỏ hậu tố ngẫu nhiên Cloudinary thêm vào) khi không có tên gốc</summary>
        public static string FileNameFromUrl(string url)
        {
            try
            {
                var name = Uri.UnescapeDataString(Path.GetFileName(new Uri(url).AbsolutePath));
                return string.IsNullOrWhiteSpace(name) ? "tai-lieu" : name;
            }
            catch (UriFormatException) { return "tai-lieu"; }
        }

        /// <summary>
        /// Kiểm tra hồ sơ gửi lên: loại hợp lệ, mỗi loại tối đa 1 file, link http/https, tên file .pdf (tối đa 255 ký tự), có điều lệ.
        /// null = không gửi (giữ cách cũ)
        /// </summary>
        public static (List<Item>? Items, string? Error) Validate(List<TournamentDocumentRequest>? docs)
        {
            if (docs == null) return (null, null);
            var items = new List<Item>();
            foreach (var d in docs)
            {
                if (d == null) continue;
                var def = Find(d.Type);
                if (def == null) return (null, $"Loại tài liệu '{d.Type}' không hợp lệ. Chỉ nhận: {string.Join(", ", Definitions.Select(x => x.Type))}.");
                if (string.IsNullOrWhiteSpace(d.Url)) continue;
                if (items.Any(i => i.Type == def.Type)) return (null, $"Mỗi ô \"{def.Label}\" chỉ nộp 1 file.");
                var url = d.Url.Trim();
                if (url.Length > 1000 || !Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                    return (null, $"File \"{def.Label}\" phải là link http/https (tối đa 1000 ký tự) trả về từ POST /api/v1/uploads/documents.");
                var fileName = string.IsNullOrWhiteSpace(d.FileName) ? FileNameFromUrl(url) : Path.GetFileName(d.FileName.Trim());
                if (fileName.Length > 255) return (null, $"Tên file \"{def.Label}\" tối đa 255 ký tự.");
                if (!fileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                    return (null, $"File \"{def.Label}\" phải là file PDF (điền theo file mẫu rồi xuất ra PDF).");
                items.Add(new Item { Type = def.Type, Url = url, FileName = fileName });
            }
            if (!items.Any(i => i.Type == Rules)) return (null, "Vui lòng nộp file Điều lệ giải (PDF, điền theo file mẫu).");
            return (items, null);
        }
    }
}
