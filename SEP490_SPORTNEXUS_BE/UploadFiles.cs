using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.AspNetCore.Http;

namespace SEP490_SPORTNEXUS_BE.API
{
    /// <summary>Đọc file multipart cho các API upload</summary>
    public static class UploadFiles
    {
        /// <summary>
        /// Tất cả file gửi dưới field "file" hoặc "files", theo thứ tự gửi. Tham số IFormFile chỉ lấy file đầu khi gửi nhiều file cùng tên "file",
        /// nên đọc thẳng từ form; không có form (gọi trực tiếp) thì dùng file / files đã bind
        /// </summary>
        public static List<IFormFile> Collect(HttpRequest request, IFormFile? file = null, IEnumerable<IFormFile>? files = null)
        {
            if (request.HasFormContentType)
                return request.Form.Files
                    .Where(f => (f.Name.Equals("file", StringComparison.OrdinalIgnoreCase) || f.Name.Equals("files", StringComparison.OrdinalIgnoreCase))
                        // ô chọn file để trống: trình duyệt vẫn gửi 1 phần rỗng không tên
                        && !(f.Length == 0 && string.IsNullOrEmpty(f.FileName)))
                    .ToList();
            var all = new List<IFormFile>();
            if (file != null) all.Add(file);
            if (files != null) all.AddRange(files);
            return all;
        }

        /// <summary>
        /// Content-type chuẩn của file: "image/jpg", "image/pjpeg" → "image/jpeg"; trống / "application/octet-stream" (app mobile hay gửi)
        /// → đoán theo đuôi file (.jpg .jpeg .png .webp .pdf); còn lại giữ nguyên để bên kiểm tra từ chối
        /// </summary>
        public static string ContentType(IFormFile f) => NormalizeContentType(f.ContentType, f.FileName);

        public static string NormalizeContentType(string? contentType, string? fileName)
        {
            var type = (contentType ?? "").Split(';')[0].Trim().ToLowerInvariant();
            if (type is "image/jpg" or "image/pjpeg") return "image/jpeg";
            if (type is not ("" or "application/octet-stream")) return type;
            return Path.GetExtension(fileName ?? "").ToLowerInvariant() switch
            {
                ".jpg" or ".jpeg" => "image/jpeg",
                ".png" => "image/png",
                ".webp" => "image/webp",
                ".pdf" => "application/pdf",
                _ => type
            };
        }
    }
}
