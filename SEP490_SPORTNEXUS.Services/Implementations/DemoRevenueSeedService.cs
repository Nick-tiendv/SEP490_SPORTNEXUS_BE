using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Bookings;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Socials;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Seed dữ liệu doanh thu lịch sử để trình diễn biểu đồ so sánh kỳ: từ tháng 1/2025 tới hết quý gần nhất đã qua của năm nay,
    /// chỉ cho các cơ sở được chỉ định. Mỗi (cơ sở, tháng) chỉ seed 1 lần (đơn seed đánh dấu DynamicQRCode = "SEEDREV|cơ sở|yyyyMM|..."),
    /// chạy lại sẽ bỏ qua tháng đã có. Mỗi đơn ghi đủ giao dịch ví (nạp tiền, tạm giữ, chuyển cho chủ sân, hoàn tiền) và cập nhật số dư
    /// tương ứng, nên đối soát ví (WalletReconciliationService) không bị lệch. Gồm: đơn lẻ đã chơi, gói định kỳ 4 buổi, đơn của kèo LFG,
    /// đơn bị khách hủy có giữ phí. Số liệu sinh ngẫu nhiên cố định theo (cơ sở, tháng), có mùa vụ và năm sau tăng trưởng so với năm trước
    /// </summary>
    public class DemoRevenueSeedService : IDemoRevenueSeedService
    {
        public const string Marker = "SEEDREV|";
        private const int MaxFacilities = 20;
        private const int MaxCourtsPerFacility = 4;
        private const int DemoPlayers = 6;
        private const string DemoEmailDomain = "@seed.sportnexus.local";
        // Hệ số mùa vụ theo tháng (Tết tháng 2 vắng, hè đông)
        private static readonly double[] Season = { 0.85, 0.7, 0.95, 1.0, 1.05, 1.15, 1.2, 1.15, 1.0, 1.0, 1.05, 1.1 };

        private readonly ApplicationDbContext _context;
        private readonly IConfiguration _configuration;

        public DemoRevenueSeedService(ApplicationDbContext context, IConfiguration configuration)
        {
            _context = context;
            _configuration = configuration;
        }

        public async Task<ApiResponse<SeedRevenueHistoryResponse?>> SeedAsync(SeedRevenueHistoryRequest request, DateTimeOffset now)
        {
            var ids = (request?.FacilityIds ?? new List<Guid>()).Where(id => id != Guid.Empty).Distinct().ToList();
            if (ids.Count == 0) return Fail(400, "Vui lòng chọn ít nhất 1 cơ sở demo (facilityIds)");
            if (ids.Count > MaxFacilities) return Fail(400, $"Chỉ seed tối đa {MaxFacilities} cơ sở mỗi lần");

            var facilities = await _context.Facilities.AsNoTracking().Where(f => ids.Contains(f.Id) && !f.IsDeleted)
                .Select(f => new
                {
                    f.Id, f.OwnerId, f.ApprovalStatus,
                    Courts = _context.Courts.Where(c => c.FacilityId == f.Id && !c.IsDeleted && c.Status == CourtStatuses.Active)
                        .OrderBy(c => c.Name).Select(c => new { c.Id, c.DefaultPrice }).Take(MaxCourtsPerFacility).ToList()
                }).ToListAsync();
            var missing = ids.Except(facilities.Select(f => f.Id)).ToList();
            if (missing.Count > 0) return Fail(404, $"Không tìm thấy cơ sở: {string.Join(", ", missing)}");
            var invalid = facilities.Where(f => f.ApprovalStatus != FacilityApprovalStatuses.Approved || f.Courts.Count == 0).Select(f => f.Id).ToList();
            if (invalid.Count > 0) return Fail(400, $"Cơ sở chưa được duyệt hoặc chưa có sân con đang hoạt động: {string.Join(", ", invalid)}");

            var months = Months(now);
            var feePercent = await PlatformSettings.GetBookingFeePercentAsync(_context, _configuration);
            var players = await EnsurePlayersAsync();
            var result = new SeedRevenueHistoryResponse();

            foreach (var f in facilities)
            {
                bool seededAny = false;
                foreach (var month in months)
                {
                    string prefix = $"{Marker}{f.Id:N}|{month:yyyyMM}|";
                    if (await _context.Bookings.AnyAsync(b => b.DynamicQRCode != null && b.DynamicQRCode.StartsWith(prefix)))
                    {
                        result.MonthsSkipped++;
                        continue;
                    }
                    using var tx = await _context.Database.BeginTransactionAsync();
                    var wallets = await _context.Wallets.Where(w => players.Contains(w.UserId) || w.UserId == f.OwnerId).ToDictionaryAsync(w => w.UserId);
                    if (!wallets.ContainsKey(f.OwnerId))
                    {
                        var w = new Wallet { Id = Guid.NewGuid(), UserId = f.OwnerId };
                        _context.Wallets.Add(w);
                        wallets[f.OwnerId] = w;
                    }
                    var month1 = new MonthSeeder(_context, wallets, players, f.OwnerId, feePercent, prefix, month,
                        new Random(StableSeed(f.Id, month)));
                    foreach (var c in f.Courts) await month1.SeedCourtAsync(c.Id, c.DefaultPrice > 0 ? c.DefaultPrice : 150_000m, YearFactor(month));
                    await _context.SaveChangesAsync();
                    await tx.CommitAsync();
                    _context.ChangeTracker.Clear();

                    month1.AddTo(result);
                    result.MonthsSeeded++;
                    seededAny = true;
                }
                if (seededAny) result.FacilitiesSeeded++;
            }

            return new ApiResponse<SeedRevenueHistoryResponse?>
            {
                StatusCode = 200,
                Message = result.MonthsSeeded == 0
                    ? "Các cơ sở đã được seed đủ trước đó, không tạo thêm dữ liệu"
                    : $"Đã seed {result.MonthsSeeded} tháng cho {result.FacilitiesSeeded} cơ sở ({result.BookingsCreated} đơn)",
                Data = result
            };
        }

        /// <summary>Tháng 1/2025 tới tháng cuối của quý gần nhất đã kết thúc (giờ Việt Nam)</summary>
        public static List<DateTime> Months(DateTimeOffset now)
        {
            var vn = VietnamTime.ToVietnam(now);
            var quarterStart = new DateTime(vn.Year, (vn.Month - 1) / 3 * 3 + 1, 1);
            var list = new List<DateTime>();
            for (var m = new DateTime(2025, 1, 1); m < quarterStart; m = m.AddMonths(1)) list.Add(m);
            return list;
        }

        /// <summary>Hạt giống ngẫu nhiên cố định theo (cơ sở, tháng): chạy ở máy / lần nào cũng ra cùng số liệu</summary>
        private static int StableSeed(Guid facilityId, DateTime month) =>
            BitConverter.ToInt32(facilityId.ToByteArray(), 0) ^ ((month.Year * 100 + month.Month) * 7919);

        /// <summary>2026 tăng trưởng khoảng 18% so với 2025, tăng dần trong năm</summary>
        private static double YearFactor(DateTime month) => month.Year <= 2025 ? 1.0 + month.Month * 0.01 : 1.18 + month.Month * 0.012;

        /// <summary>Khách demo đứng tên các đơn seed (không đăng nhập được: mật khẩu không hợp lệ)</summary>
        private async Task<List<Guid>> EnsurePlayersAsync()
        {
            var emails = Enumerable.Range(1, DemoPlayers).Select(i => $"demo.player{i}{DemoEmailDomain}").ToList();
            var existing = await _context.Accounts.Where(a => emails.Contains(a.Email)).ToDictionaryAsync(a => a.Email, a => a.Id);
            var ids = new List<Guid>();
            for (int i = 1; i <= DemoPlayers; i++)
            {
                var email = emails[i - 1];
                if (existing.TryGetValue(email, out var id)) { ids.Add(id); continue; }
                var acc = new Account
                {
                    Id = Guid.NewGuid(), Username = $"seed_demo_player{i}", Phone = $"099900000{i}", Email = email,
                    PasswordHash = "!seed-demo-no-login", HasPassword = false, FullName = $"Khách demo {i}", RoleId = RoleIds.Player,
                    OnboardingCompletedAt = DateTimeOffset.UtcNow
                };
                _context.Accounts.Add(acc);
                _context.Wallets.Add(new Wallet { Id = Guid.NewGuid(), UserId = acc.Id });
                ids.Add(acc.Id);
            }
            await _context.SaveChangesAsync();
            _context.ChangeTracker.Clear();
            return ids;
        }

        private static ApiResponse<SeedRevenueHistoryResponse?> Fail(int code, string message) => new() { StatusCode = code, Message = message };

        /// <summary>Sinh dữ liệu của 1 cơ sở trong 1 tháng</summary>
        private sealed class MonthSeeder
        {
            private readonly ApplicationDbContext _ctx;
            private readonly Dictionary<Guid, Wallet> _wallets;
            private readonly List<Guid> _players;
            private readonly Guid _ownerId;
            private readonly decimal _feePercent;
            private readonly string _prefix;
            private readonly DateTime _month;
            private readonly Random _rnd;
            private int _seq, _bookings, _packages, _lfg, _cancelled;
            private decimal _ownerEarnings, _fees;

            public MonthSeeder(ApplicationDbContext ctx, Dictionary<Guid, Wallet> wallets, List<Guid> players, Guid ownerId, decimal feePercent, string prefix, DateTime month, Random rnd)
            {
                _ctx = ctx; _wallets = wallets; _players = players; _ownerId = ownerId; _feePercent = feePercent; _prefix = prefix; _month = month; _rnd = rnd;
            }

            public void AddTo(SeedRevenueHistoryResponse r)
            {
                r.BookingsCreated += _bookings; r.RecurringPackagesCreated += _packages; r.LfgCardsCreated += _lfg; r.CancelledBookingsCreated += _cancelled;
                r.OwnerEarnings += _ownerEarnings; r.PlatformFees += _fees;
            }

            public async Task SeedCourtAsync(Guid courtId, decimal basePrice, double yearFactor)
            {
                var monthStartUtc = VietnamTime.StartOfDayUtc(_month);
                var monthEndUtc = VietnamTime.StartOfDayUtc(_month.AddMonths(1));
                var taken = (await _ctx.CourtSlots.AsNoTracking()
                    .Where(s => s.CourtId == courtId && !s.IsDeleted && s.StartTime >= monthStartUtc && s.StartTime < monthEndUtc)
                    .Select(s => s.StartTime).ToListAsync()).ToHashSet();
                int days = DateTime.DaysInMonth(_month.Year, _month.Month);

                // Gói định kỳ: 4 buổi cùng thứ + giờ, giảm 10%
                var groupId = Guid.NewGuid();
                int hour = 18 + _rnd.Next(0, 3);
                int firstDay = 1 + _rnd.Next(0, Math.Max(1, days - 21));
                var package = Enumerable.Range(0, 4).Select(i => Start(firstDay + i * 7, hour)).ToList();
                if (package.All(t => !taken.Contains(t)))
                {
                    decimal original = Price(basePrice, hour);
                    foreach (var t in package) { taken.Add(t); Completed(courtId, t, original, Math.Round(original * 0.9m / 1000m, 0) * 1000m, groupId, isLfg: false); }
                    _packages++;
                }

                int singles = (int)Math.Round(22 * Season[_month.Month - 1] * yearFactor * (0.9 + _rnd.NextDouble() * 0.2));
                for (int i = 0; i < singles + 2; i++)
                {
                    if (!TryPick(days, taken, out var start, out int h)) continue;
                    decimal price = Price(basePrice, h);
                    if (i >= singles) { Completed(courtId, start, price, price, null, isLfg: true); continue; }
                    // Khoảng 8% đơn bị khách hủy, chủ sân giữ phí 50% hoặc 20%
                    if (_rnd.NextDouble() < 0.08) Cancelled(courtId, start, price, _rnd.NextDouble() < 0.5 ? 50m : 80m);
                    else Completed(courtId, start, price, price, null, isLfg: false);
                }
            }

            private bool TryPick(int days, HashSet<DateTimeOffset> taken, out DateTimeOffset start, out int hour)
            {
                for (int attempt = 0; attempt < 20; attempt++)
                {
                    hour = 6 + _rnd.Next(0, 16);
                    start = Start(1 + _rnd.Next(0, days), hour);
                    if (taken.Add(start)) return true;
                }
                start = default; hour = 0;
                return false;
            }

            private DateTimeOffset Start(int day, int hour) => VietnamTime.ToUtc(new DateTime(_month.Year, _month.Month, Math.Min(day, DateTime.DaysInMonth(_month.Year, _month.Month))), TimeSpan.FromHours(hour));

            /// <summary>Giờ cao điểm (từ 17h) đắt hơn 30%</summary>
            private static decimal Price(decimal basePrice, int hour) => Math.Round(basePrice * (hour >= 17 ? 1.3m : 1m) / 1000m, 0) * 1000m;

            private Guid Player() => _players[_rnd.Next(_players.Count)];

            private (Booking Booking, BookingParticipant Host) NewBooking(Guid courtId, DateTimeOffset start, decimal original, decimal amount, Guid? groupId, bool cancelled)
            {
                var hostId = Player();
                var slot = new CourtSlot { Id = Guid.NewGuid(), CourtId = courtId, StartTime = start, EndTime = start.AddHours(1), Price = amount, Status = cancelled ? CourtSlotStatus.Available : CourtSlotStatus.Booked };
                var booking = new Booking
                {
                    Id = Guid.NewGuid(), HostId = hostId, CourtSlotId = slot.Id, CourtSlot = slot, OriginalAmount = original, TotalAmount = amount,
                    DiscountType = groupId.HasValue && original != amount ? BookingService.BulkBookingDiscountType : null, RecurringGroupId = groupId,
                    DynamicQRCode = $"{_prefix}{++_seq}", CreatedAt = start.AddDays(-(1 + _rnd.Next(0, 6))), PaidAmount = amount
                };
                var host = new BookingParticipant { Id = Guid.NewGuid(), BookingId = booking.Id, UserId = hostId, AmountContributed = amount, PaymentStatus = PaymentStatus.RELEASED, IsCheckedIn = !cancelled };
                _ctx.CourtSlots.Add(slot);
                _ctx.Bookings.Add(booking);
                _ctx.BookingParticipants.Add(host);
                // Khách nạp tiền rồi trả tiền đặt sân (tạm giữ)
                Tx(hostId, TransactionType.DEPOSIT, amount, "SUCCESS", null, booking.CreatedAt.AddMinutes(-5));
                Tx(hostId, TransactionType.FREEZE, amount, BookingPayoutHelper.HoldStatus, booking.Id, booking.CreatedAt);
                return (booking, host);
            }

            private void Completed(Guid courtId, DateTimeOffset start, decimal original, decimal amount, Guid? groupId, bool isLfg)
            {
                var (b, _) = NewBooking(courtId, start, original, amount, groupId, cancelled: false);
                b.Status = BookingStatus.CHECKED_IN;
                b.SettledAt = start.AddHours(1).AddHours(24);
                Settle(b, b.HostId, amount, 0, b.SettledAt.Value);
                _bookings++;
                if (isLfg)
                {
                    _ctx.LfgCards.Add(new LfgCard
                    {
                        Id = Guid.NewGuid(), HostId = b.HostId, BookingId = b.Id, TotalSlots = 3, SlotsNeeded = 0, PricePerPerson = Math.Floor(amount / 4),
                        Status = LfgCardStatus.FILLED, Description = "Dữ liệu demo", CreatedAt = b.CreatedAt
                    });
                    _lfg++;
                }
            }

            private void Cancelled(Guid courtId, DateTimeOffset start, decimal amount, decimal retainedPercent)
            {
                var (b, _) = NewBooking(courtId, start, amount, amount, null, cancelled: true);
                var cancelAt = start.AddDays(-(1 + _rnd.Next(0, 5)));
                if (cancelAt <= b.CreatedAt) cancelAt = b.CreatedAt.AddHours(2);
                decimal refund = Math.Round(amount * (100m - retainedPercent) / 100m, 0);
                b.Status = BookingStatus.CANCELLED;
                b.SettledAt = cancelAt;
                Tx(b.HostId, TransactionType.REFUND, refund, "REFUNDED", b.Id, cancelAt);
                Settle(b, b.HostId, amount, refund, cancelAt);
                _ctx.BookingCancellations.Add(new BookingCancellation
                {
                    Id = Guid.NewGuid(), BookingId = b.Id, CancelledBy = b.HostId, Reason = "Dữ liệu demo: khách hủy đơn",
                    RefundAmount = refund, PenaltyAmount = amount - refund, CreatedAt = cancelAt,
                    PolicyTier = retainedPercent >= 50m ? BookingCancelPolicy.TierRefund50 : BookingCancelPolicy.TierRefund80
                });
                _bookings++;
                _cancelled++;
            }

            /// <summary>Tiền đang giữ: phần hoàn về ví khách, phần còn lại chuyển cho chủ sân (trừ phí nền tảng)</summary>
            private void Settle(Booking b, Guid hostId, decimal amount, decimal refund, DateTimeOffset at)
            {
                var payer = _wallets[hostId];
                payer.Balance += refund; // nạp amount, giữ amount, hoàn refund
                decimal toOwner = amount - refund;
                if (toOwner > 0) Tx(hostId, TransactionType.RELEASE, toOwner, BookingPayoutHelper.ReleaseStatus, b.Id, at);
                decimal fee = toOwner > 0 ? Math.Min(toOwner, BookingPayoutHelper.FeeOf(b, _feePercent)) : 0m;
                decimal earning = toOwner - fee;
                b.RefundedAmount = refund;
                b.PlatformFee = fee;
                b.OwnerEarning = earning;
                if (earning > 0)
                {
                    _wallets[_ownerId].Balance += earning;
                    Tx(_ownerId, TransactionType.DEPOSIT, earning, BookingPayoutHelper.EarningStatus, b.Id, at);
                }
                _ownerEarnings += earning;
                _fees += fee;
            }

            private void Tx(Guid userId, TransactionType type, decimal amount, string status, Guid? referenceId, DateTimeOffset at) =>
                _ctx.Transactions.Add(new Transaction
                {
                    Id = Guid.NewGuid(), WalletId = _wallets[userId].Id, Type = type, Amount = amount, Status = status, ReferenceId = referenceId,
                    CreatedAt = at, Note = "Dữ liệu demo"
                });
        }
    }
}
