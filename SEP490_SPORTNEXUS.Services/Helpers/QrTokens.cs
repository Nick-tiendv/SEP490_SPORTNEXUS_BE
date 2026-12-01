using System;
using System.Security.Cryptography;
using System.Text;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>
    /// Mã QR check-in. Mã tĩnh là chuỗi ngẫu nhiên (không suy ra được từ id đơn / id người chơi), sinh mới mỗi lần đặt sân / nhận suất / đăng ký giải.
    /// Mã động (đổi mỗi 30 giây, chống chụp màn hình gửi người khác) được ký HMAC bằng khóa máy chủ: {tiền tố loại vé}{participantId}_{window}_{chữ ký}.
    /// Tiền tố: TICKET_ (vé đặt sân), TICKETL_ (vé kèo LFG), TICKETT_ (vé giải đấu). Quét vé chỉ nhận mã động; mã tĩnh chỉ là khóa ký, không đưa cho người dùng
    /// </summary>
    public static class QrTokens
    {
        public const string BookingPrefix = "BK";
        public const string LfgPrefix = "LFG";
        public const string TournamentPrefix = "TN";
        public const string DynamicPrefix = "TICKET_";
        public const string DynamicLfgPrefix = "TICKETL_";
        public const string DynamicTournamentPrefix = "TICKETT_";
        /// <summary>Mã QR của 1 trận trên vé giải: TM-{matchId + participantId (base64url)}.{chữ ký}</summary>
        public const string TournamentMatchPrefix = "TM";
        /// <summary>Độ dài một khung thời gian của mã động (giây)</summary>
        public const int DynamicWindowSeconds = 30;

        public enum TicketKind { Booking, Lfg, Tournament }

        public static string New(string prefix) => $"{prefix}-{Base64Url(RandomNumberGenerator.GetBytes(18))}";

        public static string Dynamic(Guid participantId, string staticCode, string signingKey, DateTimeOffset? now = null, TicketKind kind = TicketKind.Booking)
        {
            long window = (now ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds() / DynamicWindowSeconds;
            return $"{PrefixOf(kind)}{participantId:N}_{window}_{Sign(participantId, staticCode, window, signingKey)}";
        }

        private static string PrefixOf(TicketKind kind) => kind switch
        {
            TicketKind.Lfg => DynamicLfgPrefix,
            TicketKind.Tournament => DynamicTournamentPrefix,
            _ => DynamicPrefix
        };

        /// <summary>Tách mã động vé đặt sân; trả về false nếu sai định dạng hoặc là vé loại khác</summary>
        public static bool TryParseDynamic(string code, out Guid participantId, out long window, out string signature)
            => TryParseDynamic(code, out var kind, out participantId, out window, out signature) && kind == TicketKind.Booking;

        /// <summary>Tách mã động của mọi loại vé; trả về false nếu sai định dạng</summary>
        public static bool TryParseDynamic(string code, out TicketKind kind, out Guid participantId, out long window, out string signature)
        {
            kind = TicketKind.Booking; participantId = Guid.Empty; window = 0; signature = "";
            string prefix;
            if (code.StartsWith(DynamicLfgPrefix, StringComparison.Ordinal)) { kind = TicketKind.Lfg; prefix = DynamicLfgPrefix; }
            else if (code.StartsWith(DynamicTournamentPrefix, StringComparison.Ordinal)) { kind = TicketKind.Tournament; prefix = DynamicTournamentPrefix; }
            else if (code.StartsWith(DynamicPrefix, StringComparison.Ordinal)) prefix = DynamicPrefix;
            else return false;
            var parts = code[prefix.Length..].Split('_', 3); // chữ ký base64url có thể chứa '_'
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

        /// <summary>
        /// Mã QR cố định của 1 trận trên vé giải (mỗi trận 1 mã): ký HMAC trên trận + người tham gia + mã tĩnh của vé,
        /// nên không suy ra được nếu không có khóa máy chủ và đổi theo khi vé được cấp mã mới
        /// </summary>
        public static string MatchTicket(Guid matchId, Guid participantId, string staticCode, string signingKey)
        {
            var ids = new byte[32];
            matchId.ToByteArray().CopyTo(ids, 0);
            participantId.ToByteArray().CopyTo(ids, 16);
            return $"{TournamentMatchPrefix}-{Base64Url(ids)}.{SignMatch(matchId, participantId, staticCode, signingKey)}";
        }

        /// <summary>Tách mã QR trận TM-...; false nếu sai định dạng</summary>
        public static bool TryParseMatchTicket(string code, out Guid matchId, out Guid participantId, out string signature)
        {
            matchId = Guid.Empty; participantId = Guid.Empty; signature = "";
            if (!code.StartsWith(TournamentMatchPrefix + "-", StringComparison.Ordinal)) return false;
            var parts = code[(TournamentMatchPrefix.Length + 1)..].Split('.');
            if (parts.Length != 2 || parts[1].Length == 0) return false;
            byte[] ids;
            try { ids = Convert.FromBase64String(parts[0].Replace('-', '+').Replace('_', '/') + "="); }
            catch (FormatException) { return false; }
            if (ids.Length != 32) return false;
            matchId = new Guid(ids.AsSpan(0, 16));
            participantId = new Guid(ids.AsSpan(16, 16));
            signature = parts[1];
            return true;
        }

        public static bool VerifyMatchTicket(Guid matchId, Guid participantId, string staticCode, string signature, string signingKey) =>
            CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(SignMatch(matchId, participantId, staticCode, signingKey)), Encoding.ASCII.GetBytes(signature));

        private static string SignMatch(Guid matchId, Guid participantId, string staticCode, string signingKey)
        {
            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(signingKey));
            return Base64Url(hmac.ComputeHash(Encoding.UTF8.GetBytes($"match:{matchId:N}:{participantId:N}:{staticCode}")))[..22];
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
