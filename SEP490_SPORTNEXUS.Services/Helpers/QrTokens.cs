using System;
using System.Security.Cryptography;
using System.Text;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>
    /// Mã QR check-in. Mã tĩnh là chuỗi ngẫu nhiên (không suy ra được từ id đơn / id người chơi), sinh mới mỗi lần đặt sân / nhận suất / đăng ký giải.
    /// Mã động (đổi mỗi 30 giây, chống chụp màn hình gửi người khác) được ký HMAC bằng khóa máy chủ: TICKET_{participantId}_{window}_{chữ ký}
    /// </summary>
    public static class QrTokens
    {
        public const string BookingPrefix = "BK";
        public const string LfgPrefix = "LFG";
        public const string TournamentPrefix = "TN";
        public const string DynamicPrefix = "TICKET_";
        /// <summary>Độ dài một khung thời gian của mã động (giây)</summary>
        public const int DynamicWindowSeconds = 30;

        public static string New(string prefix) => $"{prefix}-{Base64Url(RandomNumberGenerator.GetBytes(18))}";

        public static string Dynamic(Guid participantId, string staticCode, string signingKey, DateTimeOffset? now = null)
        {
            long window = (now ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds() / DynamicWindowSeconds;
            return $"{DynamicPrefix}{participantId:N}_{window}_{Sign(participantId, staticCode, window, signingKey)}";
        }

        /// <summary>Tách mã động; trả về false nếu sai định dạng</summary>
        public static bool TryParseDynamic(string code, out Guid participantId, out long window, out string signature)
        {
            participantId = Guid.Empty; window = 0; signature = "";
            if (!code.StartsWith(DynamicPrefix, StringComparison.Ordinal)) return false;
            var parts = code[DynamicPrefix.Length..].Split('_', 3); // chữ ký base64url có thể chứa '_'
            return parts.Length == 3 && Guid.TryParseExact(parts[0], "N", out participantId) && long.TryParse(parts[1], out window)
                && (signature = parts[2]).Length > 0;
        }

        /// <summary>Mã động hợp lệ trong khung hiện tại hoặc khung liền trước (tối đa khoảng 60 giây)</summary>
        public static bool VerifyDynamic(Guid participantId, string staticCode, long window, string signature, string signingKey, DateTimeOffset? now = null)
        {
            long current = (now ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds() / DynamicWindowSeconds;
            if (window != current && window != current - 1) return false;
            var expected = Encoding.ASCII.GetBytes(Sign(participantId, staticCode, window, signingKey));
            return CryptographicOperations.FixedTimeEquals(expected, Encoding.ASCII.GetBytes(signature));
        }

        private static string Sign(Guid participantId, string staticCode, long window, string signingKey)
        {
            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(signingKey));
            var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes($"{participantId:N}:{staticCode}:{window}"));
            return Base64Url(hash)[..22];
        }

        private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
