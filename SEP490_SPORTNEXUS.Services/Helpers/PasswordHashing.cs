using System;
using System.Security.Cryptography;
using System.Text;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>
    /// Băm mật khẩu bằng PBKDF2 (HMAC-SHA512, 100.000 vòng, salt ngẫu nhiên 16 byte), cùng thông số với ASP.NET Core Identity.
    /// Chuỗi lưu: PBKDF2-SHA512${số vòng}${salt base64}${hash base64}.
    /// Mật khẩu cũ băm SHA-256 không salt (64 ký tự hex) vẫn đăng nhập được; đăng nhập đúng thì needsRehash = true để băm lại bằng PBKDF2
    /// </summary>
    public static class PasswordHashing
    {
        private const string Prefix = "PBKDF2-SHA512";
        private const int Iterations = 100_000;
        private const int SaltBytes = 16;
        private const int HashBytes = 32;

        public static string Hash(string password)
        {
            var salt = RandomNumberGenerator.GetBytes(SaltBytes);
            var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA512, HashBytes);
            return $"{Prefix}${Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
        }

        public static bool Verify(string? password, string? stored) => Verify(password, stored, out _);

        /// <summary>Mật khẩu đúng thì true; needsRehash = true khi chuỗi lưu là dạng cũ (SHA-256) hoặc ít vòng hơn hiện tại</summary>
        public static bool Verify(string? password, string? stored, out bool needsRehash)
        {
            needsRehash = false;
            if (string.IsNullOrEmpty(password) || string.IsNullOrEmpty(stored)) return false;

            var parts = stored.Split('$');
            if (parts.Length == 4 && parts[0] == Prefix)
            {
                if (!int.TryParse(parts[1], out var iterations) || iterations <= 0) return false;
                byte[] salt, expected;
                try
                {
                    salt = Convert.FromBase64String(parts[2]);
                    expected = Convert.FromBase64String(parts[3]);
                }
                catch (FormatException) { return false; }
                if (expected.Length == 0) return false;
                var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA512, expected.Length);
                if (!CryptographicOperations.FixedTimeEquals(actual, expected)) return false;
                needsRehash = iterations < Iterations;
                return true;
            }

            // Dạng cũ: SHA-256 hex, không salt
            if (stored.Length == 64)
            {
                var legacy = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(password))).ToLowerInvariant();
                if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(legacy), Encoding.ASCII.GetBytes(stored.ToLowerInvariant()))) return false;
                needsRehash = true;
                return true;
            }
            return false;
        }
    }
}
