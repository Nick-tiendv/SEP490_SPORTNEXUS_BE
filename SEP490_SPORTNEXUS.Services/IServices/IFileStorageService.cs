using System.IO;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface IFileStorageService
    {
        /// <summary>
        /// Upload ảnh lên storage, trả về URL công khai (https)
        /// </summary>
        Task<string> UploadImageAsync(Stream stream, string fileName, string folder, string? publicId = null);
    }
}
