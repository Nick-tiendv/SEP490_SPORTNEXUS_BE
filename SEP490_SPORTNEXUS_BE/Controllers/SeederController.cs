using Microsoft.AspNetCore.Mvc;
using SEP490_SPORTNEXUS_BE.Repositories;
using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Hosting;

namespace SEP490_SPORTNEXUS_BE.API.Controllers
{
    /// <summary>Sinh dữ liệu giả để test: chỉ chạy ở môi trường Development và chỉ Admin được gọi</summary>
    [Route("api/v1/seeder")]
    [ApiController]
    [Authorize(Roles = "Admin")]
    [ApiExplorerSettings(IgnoreApi = true)]
    public class SeederController : ControllerBase
    {
        private readonly ApplicationDbContext _context;
        private readonly Microsoft.AspNetCore.Hosting.IWebHostEnvironment _env;

        public SeederController(ApplicationDbContext context, Microsoft.AspNetCore.Hosting.IWebHostEnvironment env)
        {
            _context = context;
            _env = env;
        }

        /// <summary>
        /// Seed doanh thu lịch sử (1/2025 tới hết quý gần nhất đã qua) cho các cơ sở demo được chỉ định, để biểu đồ so sánh kỳ có số liệu.
        /// Chạy lại không tạo trùng (bỏ qua tháng đã seed). Chỉ chạy ở Development, hoặc khi bật cấu hình Seed:DemoHistoryEnabled = true
        /// </summary>
        [HttpPost("revenue-history")]
        public async Task<IActionResult> SeedRevenueHistory([FromBody] SEP490_SPORTNEXUS_BE.Services.RequestModel.SeedRevenueHistoryRequest request,
            [FromServices] SEP490_SPORTNEXUS_BE.Services.IServices.IDemoRevenueSeedService seeder,
            [FromServices] Microsoft.Extensions.Configuration.IConfiguration configuration)
        {
            bool enabled = _env.IsDevelopment() || string.Equals(configuration["Seed:DemoHistoryEnabled"], "true", StringComparison.OrdinalIgnoreCase);
            if (!enabled) return NotFound();
            var res = await seeder.SeedAsync(request, DateTimeOffset.UtcNow);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Lấp suất còn trống của 1 giải đang mở đăng ký bằng tài khoản người chơi có sẵn (giải đội: đội có sẵn cùng môn đủ thành viên).
        /// count bỏ trống = lấp đủ. createTeams=true: thiếu thì tự tạo đội mới / tài khoản demo (demo_fill_NNN, mật khẩu Demo@123).
        /// Không trừ ví, không hoàn tiền khi hủy. Chạy ở Development, hoặc khi bật cấu hình Seed:TournamentFillEnabled = true
        /// </summary>
        [HttpPost("tournaments/{id:guid}/fill-participants")]
        public async Task<IActionResult> FillTournament(Guid id, [FromQuery] int? count, [FromQuery] bool createTeams,
            [FromServices] SEP490_SPORTNEXUS_BE.Services.IServices.IDemoTournamentFillService filler,
            [FromServices] Microsoft.Extensions.Configuration.IConfiguration configuration)
        {
            bool enabled = _env.IsDevelopment() || string.Equals(configuration["Seed:TournamentFillEnabled"], "true", StringComparison.OrdinalIgnoreCase);
            if (!enabled) return NotFound();
            var res = await filler.FillAsync(id, count, createTeams);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Seed bộ dữ liệu mẫu đầy đủ (tài khoản demo, cơ sở có ảnh đúng môn, sân, ca, đặt sân, kèo, đội, giải, cộng đồng, ví, khiếu nại...).
        /// Đã seed rồi thì trả 409, không tạo trùng. ?dryRun=true: chạy thử rồi rollback (xem số lượng, đối soát ví). Chỉ chạy ở Development
        /// </summary>
        [HttpPost("run")]
        public async Task<IActionResult> RunSeeder([FromServices] SEP490_SPORTNEXUS_BE.Services.IServices.IDemoDataSeedService seeder, [FromQuery] bool dryRun = false)
        {
            if (!_env.IsDevelopment()) return NotFound();
            var res = await seeder.SeedAsync(DateTimeOffset.UtcNow, dryRun);
            return StatusCode(res.StatusCode, res);
        }
    }
}
