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
    }
}
