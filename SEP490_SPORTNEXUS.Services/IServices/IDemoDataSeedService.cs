using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface IDemoDataSeedService
    {
        /// <summary>Sinh bộ dữ liệu mẫu đầy đủ (tài khoản, cơ sở, sân, ca, đặt sân, kèo, đội, giải, cộng đồng, ví...). Chạy lại không tạo trùng. dryRun = chạy rồi rollback</summary>
        Task<ApiResponse<DemoDataSeedResponse?>> SeedAsync(DateTimeOffset now, bool dryRun = false);
    }

    public class DemoDataSeedResponse
    {
        public string Password { get; set; } = null!;
        public List<string> SampleLogins { get; set; } = new();
        public Dictionary<string, int> Counts { get; set; } = new();
        /// <summary>Số ví mẫu bị lệch khi đối soát (0 = khớp)</summary>
        public int WalletIssues { get; set; }
        public List<string> WalletIssueDetails { get; set; } = new();
    }
}
