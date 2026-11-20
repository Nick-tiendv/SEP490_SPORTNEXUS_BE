using System.IO;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface IFileStorageService
    {
        /// <summary>
        /// Upload ảnh lên storage, trả về URL công khai (https).
        /// squareCrop = true: cắt vuông 512x512 (avatar, logo); false: giữ tỉ lệ, thu nhỏ tối đa 1600px (ảnh bài viết)
        /// </summary>
        Task<string> UploadImageAsync(Stream stream, string fileName, string folder, string? publicId = null, bool squareCrop = true);

        /// <summary>
        /// Upload ảnh riêng tư (giấy tờ eKYC): không có link công khai. Trả về mã lưu dạng "auth:{publicId}",
        /// dùng ResolveUrl để lấy link có chữ ký khi cần xem
        /// </summary>
        Task<string> UploadPrivateImageAsync(Stream stream, string fileName, string folder);

        /// <summary>Upload file tài liệu giữ nguyên nội dung (PDF điều lệ giải...), trả về URL công khai (https)</summary>
        Task<string> UploadDocumentAsync(Stream stream, string fileName, string folder);

        /// <summary>Link xem ảnh: mã "auth:..." thành link có chữ ký hết hạn sau 10 phút; link công khai (dữ liệu cũ) trả nguyên</summary>
        string ResolveUrl(string stored);
    }
}
