using System.Collections.Generic;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public enum FcmSendResult { Sent, InvalidToken, Failed }

    /// <summary>Gửi push Firebase Cloud Messaging tới 1 thiết bị</summary>
    public interface IFcmClient
    {
        bool IsConfigured { get; }
        Task<FcmSendResult> SendAsync(string deviceToken, string title, string body, IReadOnlyDictionary<string, string>? data = null);
    }
}
