using Microsoft.Extensions.Configuration;
using System;
using System.Security.Cryptography;
using System.Text;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>
    /// Mã hóa dữ liệu cá nhân nhạy cảm khi lưu (số CCCD): AES-256-GCM, khóa Security:PiiKey (base64 32 byte).
    /// Chưa cấu hình khóa thì dẫn xuất từ Jwt:Key (chỉ nên dùng khi phát triển).
    /// Hash (HMAC-SHA256) dùng để tìm trùng mà không cần giải mã. Giá trị cũ chưa mã hóa vẫn đọc được
    /// </summary>
    public static class PiiProtector
    {
        private const string Prefix = "enc:v1:";

        private static byte[] Key(IConfiguration configuration)
        {
            var b64 = configuration["Security:PiiKey"];
            if (!string.IsNullOrWhiteSpace(b64))
            {
                try
                {
                    var key = Convert.FromBase64String(b64);
                    if (key.Length == 32) return key;
                }
                catch (FormatException) { }
            }
            return SHA256.HashData(Encoding.UTF8.GetBytes("sportnexus-pii|" + (configuration["Jwt:Key"] ?? "dev")));
        }

        public static string Encrypt(string plain, IConfiguration configuration)
        {
            var nonce = RandomNumberGenerator.GetBytes(12);
            var data = Encoding.UTF8.GetBytes(plain);
            var cipher = new byte[data.Length];
            var tag = new byte[16];
            using (var aes = new AesGcm(Key(configuration), 16)) aes.Encrypt(nonce, data, cipher, tag);
            var all = new byte[12 + cipher.Length + 16];
            nonce.CopyTo(all, 0); cipher.CopyTo(all, 12); tag.CopyTo(all, 12 + cipher.Length);
            return Prefix + Convert.ToBase64String(all);
        }

        /// <summary>Giải mã; giá trị không có tiền tố (dữ liệu cũ) trả nguyên</summary>
        public static string Decrypt(string stored, IConfiguration configuration)
        {
            if (!stored.StartsWith(Prefix, StringComparison.Ordinal)) return stored;
            var all = Convert.FromBase64String(stored[Prefix.Length..]);
            var cipher = all.AsSpan(12, all.Length - 28);
            var plain = new byte[cipher.Length];
            using (var aes = new AesGcm(Key(configuration), 16)) aes.Decrypt(all.AsSpan(0, 12), cipher, all.AsSpan(all.Length - 16), plain);
            return Encoding.UTF8.GetString(plain);
        }

        public static string Hash(string plain, IConfiguration configuration) =>
            Convert.ToHexString(HMACSHA256.HashData(Key(configuration), Encoding.UTF8.GetBytes(plain)));
    }
}
