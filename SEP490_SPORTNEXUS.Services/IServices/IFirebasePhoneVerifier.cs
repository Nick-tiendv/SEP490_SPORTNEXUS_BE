using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public record FirebasePhoneResult(bool Success, string? Phone, string? Error)
    {
        public static FirebasePhoneResult Ok(string phone) => new(true, phone, null);
        public static FirebasePhoneResult Fail(string error) => new(false, null, error);
    }

    /// <summary>Kiểm tra Firebase ID token (Firebase Phone Auth) và lấy số điện thoại đã xác thực (dạng 0xxxxxxxxx)</summary>
    public interface IFirebasePhoneVerifier
    {
        bool IsConfigured { get; }
        Task<FirebasePhoneResult> VerifyAsync(string? idToken);
    }
}
