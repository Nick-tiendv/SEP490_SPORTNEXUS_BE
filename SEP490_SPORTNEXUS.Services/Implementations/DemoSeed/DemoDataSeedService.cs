using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using NetTopologySuite.Geometries;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.MasterData;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using static SEP490_SPORTNEXUS_BE.Services.Implementations.DemoSeed.DemoSeedContent;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations.DemoSeed
{
    /// <summary>
    /// Sinh bộ dữ liệu mẫu tiếng Việt cho demo: Admin / chủ sân / người chơi, cơ sở (ảnh đúng môn trên Cloudinary), sân con, bảng giá giờ vàng,
    /// đợt giá đặc biệt, ca sân, đơn đặt (đã chơi / sắp tới / đã hủy / gói định kỳ), kèo LFG, đội, giải đấu (đã xong / đang đá có khiếu nại
    /// trận / đang mở đăng ký), cộng đồng, đánh giá, Fair Play, ví (nạp, tạm giữ, chuyển chủ sân, rút tiền), khiếu nại, thông báo.
    /// Mọi thay đổi số dư đều ghi Transaction tương ứng nên đối soát ví khớp. Toàn bộ chạy trong 1 transaction; đã seed rồi thì không làm gì.
    /// Tài khoản mẫu có email đuôi @gmail.com (<username>@gmail.com), mật khẩu chung <see cref="DemoSeedContent.Password"/>.
    /// </summary>
    public partial class DemoDataSeedService : IDemoDataSeedService
    {
        private const int UpcomingDays = 14;
        private const int HistoryDays = 45;

        private readonly ApplicationDbContext _context;
        private readonly IConfiguration _configuration;
        private readonly ICourtSlotService _slotService;
        private readonly IWalletReconciliationService _reconciliation;

        private readonly Random _rnd = new(2026);
        private DateTimeOffset _now;
        private DateTime _today;
        private decimal _feePercent;
        private Ledger _ledger = null!;
        private readonly Dictionary<string, int> _counts = new();

        // Dữ liệu dùng chung giữa các bước
        private Account _admin = null!;
        private readonly List<Account> _owners = new();
        private readonly List<Account> _players = new();
        private readonly Dictionary<Guid, string> _city = new();
        private readonly Dictionary<string, SportCategory> _sports = new();
        private readonly List<SeedFacility> _facilities = new();

        public DemoDataSeedService(ApplicationDbContext context, IConfiguration configuration, ICourtSlotService slotService, IWalletReconciliationService reconciliation)
        {
            _context = context;
            _configuration = configuration;
            _slotService = slotService;
            _reconciliation = reconciliation;
        }

        /// <summary>Cơ sở mẫu kèm sân con và thông tin cần cho các bước sau</summary>
        private sealed class SeedFacility
        {
            public FacilityDef Def = null!;
            public Facility Entity = null!;
            public Guid OwnerId;
            public string City = null!;
            public List<SeedCourt> Courts = new();
            public bool Approved => !Def.Pending;
        }

        private sealed class SeedCourt
        {
            public Court Entity = null!;
            public CourtGroup Group = null!;
            public SeedFacility Facility = null!;
            /// <summary>Ca còn trống sắp tới (sau khi sinh ca), theo giờ bắt đầu</summary>
            public List<CourtSlot> Upcoming = new();
            public HashSet<DateTimeOffset> PastTaken = new();
        }

        public async Task<ApiResponse<DemoDataSeedResponse?>> SeedAsync(DateTimeOffset now, bool dryRun = false)
        {
            var firstOwnerEmail = Owners[0].Username + EmailDomain;
            if (await _context.Accounts.AnyAsync(a => a.Email == firstOwnerEmail))
                return new ApiResponse<DemoDataSeedResponse?> { StatusCode = 409, Message = "Dữ liệu mẫu đã được seed trước đó (đã có tài khoản " + firstOwnerEmail + "), không tạo thêm." };

            var people = new[] { Admin }.Concat(Owners).Concat(Players).ToList();
            var usernames = people.Select(p => p.Username).ToList();
            var phones = people.Select(p => p.Phone).ToList();
            var emails = people.Select(p => p.Username + EmailDomain).ToList();
            var clash = await _context.Accounts.Where(a => usernames.Contains(a.Username) || phones.Contains(a.Phone) || emails.Contains(a.Email))
                .Select(a => a.Username).FirstOrDefaultAsync();
            if (clash != null)
                return new ApiResponse<DemoDataSeedResponse?> { StatusCode = 409, Message = $"Tài khoản \"{clash}\" trùng tên đăng nhập / SĐT / email với dữ liệu mẫu, không thể seed." };

            _now = now;
            _today = VietnamTime.ToVietnam(now).Date;
            _feePercent = await PlatformSettings.GetBookingFeePercentAsync(_context, _configuration);

            int issues = -1;
            List<string> issueDetails = new();
            var strategy = _context.Database.CreateExecutionStrategy();
            await strategy.ExecuteAsync(async () =>
            {
                using var tx = await _context.Database.BeginTransactionAsync();
                _ledger = new Ledger(_context);

                // Bước 1: danh mục, tài khoản, cơ sở, sân con, đợt giá → lưu để sinh ca
                await LoadMasterDataAsync();
                CreateAccounts();
                CreateFacilities();
                CreatePricePeriods();
                await _context.SaveChangesAsync();

                // Bước 2: sinh ca sắp tới bằng chính job của hệ thống (bảng giá giờ vàng + đợt giá đặc biệt)
                int generated = 0;
                foreach (var c in _facilities.Where(f => f.Approved).SelectMany(f => f.Courts))
                    generated += await _slotService.AutoGenerateUpcomingSlotsAsync(now, UpcomingDays, default, c.Entity.Id);
                _counts["CourtSlots (sinh tự động)"] = generated;
                await LoadUpcomingSlotsAsync();

                // Bước 3: hoạt động
                SeedProfiles();
                SeedTopUps();
                SeedBookingHistory();
                SeedUpcomingBookings();
                SeedRecurringPackages();
                SeedLfg();
                var teams = SeedTeams();
                SeedTournaments(teams);
                SeedReviews();
                SeedCommunity();
                SeedProducts();
                await SeedPromotionsAsync();
                // Nạp bù đầu kỳ cho ví nào chi tiêu vượt số đã nạp, trước khi tạo yêu cầu rút tiền
                _ledger.EnsureNonNegative(_players.Concat(_owners).Select(a => a.Id), _now.AddDays(-HistoryDays - 1));
                SeedWithdrawals();
                SeedReports();
                SeedNotifications();
                _ledger.EnsureNonNegative(_players.Concat(_owners).Select(a => a.Id), _now.AddDays(-HistoryDays - 1));

                await _context.SaveChangesAsync();

                // Đối soát ví của tài khoản mẫu ngay trong transaction (dryRun vẫn kiểm tra được)
                var demoIds = _players.Concat(_owners).Select(a => a.Id).ToHashSet();
                var rec = await _reconciliation.ReconcileAsync(null, true);
                var bad = rec.Data?.Wallets.Where(w => demoIds.Contains(w.UserId) && w.Issues.Count > 0).ToList();
                issues = bad?.Count ?? -1;
                issueDetails = bad?.Take(10).Select(w => $"{w.FullName}: {string.Join("; ", w.Issues.Select(i => i.Code + " " + i.Message))}").ToList() ?? new();

                if (dryRun) await tx.RollbackAsync(); else await tx.CommitAsync();
            });
            _context.ChangeTracker.Clear();

            return new ApiResponse<DemoDataSeedResponse?>
            {
                StatusCode = 200,
                Message = (dryRun ? "[Chạy thử, đã rollback] " : "") + (issues == 0 ? "Đã seed dữ liệu mẫu, đối soát ví khớp." : $"Đã seed dữ liệu mẫu, có {issues} ví mẫu lệch đối soát."),
                Data = new DemoDataSeedResponse
                {
                    Password = Password,
                    SampleLogins = new List<string> { Admin.Username, Owners[0].Username, Owners[2].Username, Players[0].Username, Players[22].Username },
                    Counts = _counts,
                    WalletIssues = issues,
                    WalletIssueDetails = issueDetails
                }
            };
        }

        // ================== Danh mục ==================

        private async Task LoadMasterDataAsync()
        {
            var cats = await _context.SportCategories.Where(c => !c.IsDeleted).ToListAsync();
            string Key(SportCategory c)
            {
                if (!string.IsNullOrEmpty(c.ScoringRule)) return c.ScoringRule.ToUpperInvariant();
                var n = c.Name.Trim().ToLowerInvariant();
                return n switch { "bóng đá" => Football, "bóng rổ" => Basketball, "cầu lông" => Badminton, "bóng chuyền" => Volleyball, "tennis" => Tennis, "pickleball" => Pickleball, _ => n };
            }
            foreach (var c in cats) _sports.TryAdd(Key(c), c);
            var defaults = new (string Key, string Name, int Minutes)[]
            {
                (Badminton, "Cầu lông", 120), (Pickleball, "Pickleball", 120), (Football, "Bóng đá", 120),
                (Tennis, "Tennis", 120), (Basketball, "Bóng rổ", 120), (Volleyball, "Bóng chuyền", 90)
            };
            foreach (var d in defaults.Where(d => !_sports.ContainsKey(d.Key)))
            {
                var c = new SportCategory { Id = Guid.NewGuid(), Name = d.Name, ScoringRule = d.Key == Football || d.Key == Basketball ? null : d.Key, DefaultSlotMinutes = d.Minutes };
                _context.SportCategories.Add(c);
                _sports[d.Key] = c;
            }

            var amenityNames = new Dictionary<string, string>
            {
                ["wifi"] = "Wifi miễn phí", ["parking"] = "Bãi gửi xe", ["shower"] = "Phòng tắm", ["water"] = "Nước uống",
                ["equipment"] = "Cho thuê vợt / bóng", ["light"] = "Đèn chiếu sáng ban đêm", ["canteen"] = "Căng tin", ["air_conditioner"] = "Máy lạnh"
            };
            var amenities = await _context.Amenities.Where(a => !a.IsDeleted && a.IconCode != null).ToListAsync();
            _amenities = amenities.GroupBy(a => a.IconCode!).ToDictionary(g => g.Key, g => g.First().Id);
            foreach (var (code, name) in amenityNames.Where(kv => !_amenities.ContainsKey(kv.Key)).Select(kv => (kv.Key, kv.Value)))
            {
                var a = new Amenity { Id = Guid.NewGuid(), Name = name, IconCode = code };
                _context.Amenities.Add(a);
                _amenities[code] = a.Id;
            }
        }

        private Dictionary<string, Guid> _amenities = new();

        // ================== Tài khoản ==================

        private static string Hash(string password)
        {
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(password));
            return Convert.ToHexString(bytes).ToLowerInvariant();
        }

        private Account NewAccount(Person p, Guid roleId, string? avatar, DateTimeOffset createdAt)
        {
            var acc = new Account
            {
                Id = Guid.NewGuid(), Username = p.Username, Email = p.Username + EmailDomain, Phone = p.Phone, FullName = p.FullName,
                Gender = p.Gender, Bio = p.Bio, AvatarUrl = avatar, PasswordHash = Hash(Password), HasPassword = true, RoleId = roleId,
                IsActive = true, IsPhoneVerified = true, IsEmailVerified = true, CreateAt = createdAt, FairPlayScore = 100m
            };
            _context.Accounts.Add(acc);
            return acc;
        }

        private void CreateAccounts()
        {
            var created = _now.AddDays(-HistoryDays - 15);
            _admin = NewAccount(Admin, RoleIds.Admin, DemoSeedImages.AvatarMale[0], created);

            int male = 1, female = 0;
            string? Avatar(Person p, int index)
            {
                // Khoảng 1/4 tài khoản không đặt ảnh đại diện (như người dùng thật)
                if (index % 4 == 3) return null;
                return p.Gender == "MALE"
                    ? (male < DemoSeedImages.AvatarMale.Length ? DemoSeedImages.AvatarMale[male++] : null)
                    : (female < DemoSeedImages.AvatarFemale.Length ? DemoSeedImages.AvatarFemale[female++] : null);
            }

            for (int i = 0; i < Owners.Length; i++)
            {
                var o = NewAccount(Owners[i], RoleIds.Owner, Avatar(Owners[i], 0), created.AddDays(i));
                o.BankName = "Vietcombank";
                o.BankAccountNumber = $"00710000{i + 1:D5}";
                o.BankAccountHolder = RemoveDiacritics(o.FullName).ToUpperInvariant();
                _owners.Add(o);
            }
            string[] cities = { "79", "01", "48" };
            for (int i = 0; i < Players.Length; i++)
            {
                var p = NewAccount(Players[i], RoleIds.Player, Avatar(Players[i], i), created.AddDays(i % 20));
                p.OnboardingCompletedAt = p.CreateAt.AddMinutes(10);
                p.FairPlayScore = i % 9 == 4 ? 82m : i % 13 == 7 ? 74m : 92m + (i % 8);
                // 60% người chơi ở TP.HCM, 25% Hà Nội, 15% Đà Nẵng
                _city[p.Id] = i % 20 < 12 ? cities[0] : i % 20 < 17 ? cities[1] : cities[2];
                // Tài khoản ngân hàng nhận tiền của vài người chơi có yêu cầu rút tiền
                if (i is 0 or 1 or 22)
                {
                    p.BankName = "Techcombank";
                    p.BankAccountNumber = "1903" + p.Phone[^8..];
                    p.BankAccountHolder = RemoveDiacritics(p.FullName).ToUpperInvariant();
                }
                _players.Add(p);
            }
            _counts["Accounts"] = 1 + _owners.Count + _players.Count;
        }

        private static string RemoveDiacritics(string s)
        {
            var norm = s.Replace('Đ', 'D').Replace('đ', 'd').Normalize(NormalizationForm.FormD);
            return new string(norm.Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark).ToArray());
        }

        private List<Account> PlayersIn(string city) => _players.Where(p => _city[p.Id] == city).ToList();

        private T Pick<T>(IReadOnlyList<T> list) => list[_rnd.Next(list.Count)];

        private List<T> PickMany<T>(IReadOnlyList<T> list, int n, IEnumerable<T>? exclude = null)
        {
            var ex = exclude?.ToHashSet() ?? new HashSet<T>();
            return list.Where(x => !ex.Contains(x)).OrderBy(_ => _rnd.Next()).Take(n).ToList();
        }

        // ================== Cơ sở, sân con ==================

        private void CreateFacilities()
        {
            var imageCursor = new Dictionary<string, int>();
            foreach (var def in Facilities)
            {
                var ownerId = _owners[def.Owner].Id;
                var f = new Facility
                {
                    Id = Guid.NewGuid(), OwnerId = ownerId, Name = def.Name, ProvinceCode = def.Province, WardCode = def.Ward, StreetAddress = def.Street,
                    Location = new Point(def.Lng, def.Lat) { SRID = 4326 }, Phone = def.Phone, OpenTime = def.Open, CloseTime = def.Close,
                    Description = def.Description, Status = FacilityStatuses.Active, AutoGenerateSlots = true, RecurringDiscountPercent = def.RecurringDiscount,
                    Rules = "- Có mặt trước giờ chơi 10 phút để check-in bằng mã QR.\n- Mang giày chuyên dụng, không mang giày đế đen làm bẩn sân.\n- Không hút thuốc, không mang đồ ăn vào khu vực sân.\n- Hủy đơn theo chính sách hoàn tiền của SportNexus.",
                    ApprovalStatus = def.Pending ? FacilityApprovalStatuses.Pending : FacilityApprovalStatuses.Approved,
                    ReviewedAt = def.Pending ? null : _now.AddDays(-HistoryDays - 10), ReviewedById = def.Pending ? null : _admin.Id,
                    CreateAt = def.Pending ? _now.AddDays(-1) : _now.AddDays(-HistoryDays - 12)
                };
                _context.Facilities.Add(f);
                var sf = new SeedFacility { Def = def, Entity = f, OwnerId = ownerId, City = def.Province };

                // Ảnh: lấy lần lượt từ kho ảnh đúng môn của các sân con (ảnh đầu là ảnh đại diện)
                var sportsHere = def.Courts.Select(c => c.Sport).Distinct().ToList();
                var images = new List<string>();
                for (int k = 0; images.Count < 4 && k < 12; k++)
                {
                    var sport = sportsHere[k % sportsHere.Count];
                    var pool = DemoSeedImages.FacilityPool(sport);
                    imageCursor.TryGetValue(sport, out int cur);
                    var url = pool[cur % pool.Length];
                    imageCursor[sport] = cur + 1;
                    if (!images.Contains(url)) images.Add(url);
                }
                for (int k = 0; k < images.Count; k++)
                    _context.FacilityImages.Add(new FacilityImage { Id = Guid.NewGuid(), FacilityId = f.Id, ImageUrl = images[k], IsThumbnail = k == 0 });
                foreach (var code in def.Amenities.Where(_amenities.ContainsKey))
                    _context.FacilityAmenities.Add(new FacilityAmenity { FacilityId = f.Id, AmenityId = _amenities[code] });

                int idx = 1;
                foreach (var g in def.Courts)
                {
                    for (int n = 0; n < g.Count; n++, idx++)
                    {
                        // Bảng giá: giờ vàng 17h - 21h ngày thường, cả ngày cuối tuần (khung giờ vàng cuối tuần ưu tiên trước)
                        var rules = new List<SlotPriceRule>
                        {
                            new() { DaysOfWeek = new List<DayOfWeek> { DayOfWeek.Saturday, DayOfWeek.Sunday }, StartTime = TimeSpan.Zero, EndTime = TimeSpan.FromHours(24), Price = g.WeekendPrice },
                            new() { DaysOfWeek = null, StartTime = TimeSpan.FromHours(17), EndTime = TimeSpan.FromHours(21), Price = g.PeakPrice },
                        };
                        var court = new Court
                        {
                            Id = Guid.NewGuid(), FacilityId = f.Id, CategoryId = _sports[g.Sport].Id, Name = $"{g.NamePrefix} {(def.Courts.Length > 1 ? idx : n + 1)}",
                            Status = CourtStatuses.Active, DefaultPrice = g.Price, CourtType = g.CourtType, IsIndoor = g.Indoor, SurfaceType = g.Surface,
                            MaxPlayers = g.MaxPlayers, TeamSize = g.TeamSize, SlotMinutes = g.SlotMinutes, PriceRulesJson = SlotPriceRules.Serialize(rules)
                        };
                        _context.Courts.Add(court);
                        sf.Courts.Add(new SeedCourt { Entity = court, Group = g, Facility = sf });
                    }
                }
                _facilities.Add(sf);
            }
            _counts["Facilities"] = _facilities.Count;
            _counts["Courts"] = _facilities.Sum(f => f.Courts.Count);
        }

        /// <summary>Ngày lễ kế tiếp (tính từ hôm nay)</summary>
        private DateTime Next(int month, int day)
        {
            var d = new DateTime(_today.Year, month, day);
            return d < _today ? d.AddYears(1) : d;
        }

        private DateTime NextBlackFriday()
        {
            for (int y = _today.Year; ; y++)
            {
                var d = new DateTime(y, 11, 1);
                while (d.DayOfWeek != DayOfWeek.Friday) d = d.AddDays(1);
                d = d.AddDays(21);
                if (d >= _today) return d;
            }
        }

        private DateTime NextLunarNewYear()
        {
            var tet = new[] { new DateTime(2026, 2, 17), new DateTime(2027, 2, 6), new DateTime(2028, 1, 26), new DateTime(2029, 2, 13), new DateTime(2030, 2, 3) };
            return tet.FirstOrDefault(d => d.AddDays(3) >= _today, tet[^1]);
        }

        private void CreatePricePeriods()
        {
            void Add(SeedFacility f, string name, DateTime from, DateTime to, TimeSpan? start, TimeSpan? end, decimal price, Func<SeedCourt, bool>? courts = null)
            {
                _context.FacilityPricePeriods.Add(new FacilityPricePeriod
                {
                    Id = Guid.NewGuid(), FacilityId = f.Entity.Id, Name = name, FromDate = from, ToDate = to, StartTime = start, EndTime = end, Price = price,
                    CourtIds = courts == null ? null : f.Courts.Where(courts).Select(c => c.Entity.Id).ToList(), CreatedAt = _now.AddDays(-5)
                });
                _counts["PricePeriods"] = _counts.GetValueOrDefault("PricePeriods") + 1;
            }
            SeedFacility F(string name) => _facilities.First(f => f.Def.Name == name);

            var xmas = Next(12, 24);
            var newYear = Next(12, 31);
            var bf = NextBlackFriday();
            var tet = NextLunarNewYear();
            Add(F("Cầu Lông Tân Định"), "Giáng sinh " + xmas.Year, xmas, xmas.AddDays(1), TimeSpan.FromHours(17), TimeSpan.FromHours(22), 130_000);
            Add(F("Trung Tâm Cầu Lông Bình Thạnh"), "Giáng sinh " + xmas.Year, xmas, xmas.AddDays(1), TimeSpan.FromHours(17), TimeSpan.FromHours(22), 140_000);
            Add(F("Pickleball Thảo Điền Club"), "Black Friday - đồng giá", bf, bf, null, null, 99_000);
            Add(F("Pickleball Thủ Đức Riverside"), "Black Friday - đồng giá", bf, bf, null, null, 99_000);
            Add(F("Sân Bóng Mini Phú Nhuận"), "Tết Dương lịch " + newYear.AddDays(1).Year, newYear, newYear.AddDays(1), null, null, 550_000, c => c.Group.TeamSize == 5);
            Add(F("Sân Bóng Gò Vấp Arena"), "Tết Dương lịch " + newYear.AddDays(1).Year, newYear, newYear.AddDays(1), null, null, 520_000, c => c.Group.TeamSize == 5);
            Add(F("Cầu Lông Cầu Giấy Star"), "Tết Nguyên Đán " + tet.Year, tet.AddDays(-1), tet.AddDays(4), null, null, 150_000);
            Add(F("Sân Tennis Tây Hồ"), "Giáng sinh " + xmas.Year, xmas, xmas.AddDays(1), TimeSpan.FromHours(16), TimeSpan.FromHours(22), 450_000);
            Add(F("Pickleball Sơn Trà Beach"), "Tết Nguyên Đán " + tet.Year, tet.AddDays(-1), tet.AddDays(4), null, null, 180_000);
        }

        private async Task LoadUpcomingSlotsAsync()
        {
            var courtIds = _facilities.SelectMany(f => f.Courts).Select(c => c.Entity.Id).ToList();
            var slots = await _context.CourtSlots.Where(s => courtIds.Contains(s.CourtId) && !s.IsDeleted && s.Status == CourtSlotStatus.Available && s.StartTime > _now)
                .OrderBy(s => s.StartTime).ToListAsync();
            var byCourt = slots.ToLookup(s => s.CourtId);
            foreach (var c in _facilities.SelectMany(f => f.Courts)) c.Upcoming = byCourt[c.Entity.Id].ToList();
        }

        // ================== Ví ==================

        /// <summary>Sổ ví: mọi thay đổi số dư đi kèm 1 Transaction đúng quy ước của WalletTransactionDisplay / đối soát ví</summary>
        private sealed class Ledger
        {
            private readonly ApplicationDbContext _ctx;
            private readonly Dictionary<Guid, Wallet> _wallets = new();
            public int Count;
            public Ledger(ApplicationDbContext ctx) { _ctx = ctx; }

            public Wallet W(Guid userId)
            {
                if (!_wallets.TryGetValue(userId, out var w))
                {
                    w = new Wallet { Id = Guid.NewGuid(), UserId = userId };
                    _ctx.Wallets.Add(w);
                    _wallets[userId] = w;
                }
                return w;
            }

            private Transaction Tx(Guid userId, TransactionType type, decimal amount, string status, Guid? refId, DateTimeOffset at, string? note)
            {
                var t = new Transaction { Id = Guid.NewGuid(), WalletId = W(userId).Id, Type = type, Amount = amount, Status = status, ReferenceId = refId, CreatedAt = at, Note = note };
                _ctx.Transactions.Add(t);
                Count++;
                return t;
            }

            /// <summary>Tiền vào số dư khả dụng</summary>
            public void Deposit(Guid u, decimal a, string status, Guid? refId, DateTimeOffset at, string? note = null, string? externalRef = null)
            {
                if (a <= 0) return;
                W(u).Balance += a;
                Tx(u, TransactionType.DEPOSIT, a, status, refId, at, note).ExternalRef = externalRef;
            }
            /// <summary>Số dư khả dụng → tạm giữ</summary>
            public void Hold(Guid u, decimal a, string status, Guid? refId, DateTimeOffset at)
            {
                if (a <= 0) return;
                W(u).Balance -= a; W(u).FrozenBalance += a;
                Tx(u, TransactionType.FREEZE, a, status, refId, at, null);
            }
            /// <summary>Tiền tạm giữ chuyển đi</summary>
            public void Release(Guid u, decimal a, string status, Guid? refId, DateTimeOffset at, string? note = null)
            {
                if (a <= 0) return;
                W(u).FrozenBalance -= a;
                Tx(u, TransactionType.RELEASE, a, status, refId, at, note);
            }
            /// <summary>Tiền tạm giữ trả lại số dư khả dụng</summary>
            public void Unhold(Guid u, decimal a, string status, Guid? refId, DateTimeOffset at)
            {
                if (a <= 0) return;
                W(u).FrozenBalance -= a; W(u).Balance += a;
                Tx(u, TransactionType.REFUND, a, status, refId, at, null);
            }
            /// <summary>Trả tiền từ số dư khả dụng</summary>
            public void Pay(Guid u, decimal a, string status, Guid? refId, DateTimeOffset at)
            {
                if (a <= 0) return;
                W(u).Balance -= a;
                Tx(u, TransactionType.PAYOUT, a, status, refId, at, null);
            }

            /// <summary>Người chơi nào bị âm / quá ít tiền thì ghi thêm 1 lần nạp ở đầu kỳ</summary>
            public void EnsureNonNegative(IEnumerable<Guid> users, DateTimeOffset at)
            {
                foreach (var u in users)
                {
                    var w = W(u);
                    if (w.Balance < 150_000m)
                    {
                        decimal topUp = Math.Ceiling((150_000m - w.Balance + 500_000m) / 100_000m) * 100_000m;
                        Deposit(u, topUp, "SUCCESS", null, at, "Nạp tiền qua PayOS", "DEMO-" + u.ToString("N")[..10]);
                    }
                }
            }
        }

        private void SeedTopUps()
        {
            foreach (var p in _players)
            {
                decimal amount = 500_000m * (2 + _rnd.Next(0, 7));
                _ledger.Deposit(p.Id, amount, "SUCCESS", null, p.CreateAt.AddDays(1), "Nạp tiền qua PayOS", "DEMO-" + _rnd.Next(100000, 999999));
                if (_rnd.NextDouble() < 0.5)
                    _ledger.Deposit(p.Id, 500_000m, "SUCCESS", null, _now.AddDays(-_rnd.Next(3, 20)), "Nạp tiền qua PayOS", "DEMO-" + _rnd.Next(100000, 999999));
            }
            foreach (var o in _owners) _ledger.W(o.Id);
            _ledger.W(_admin.Id);
        }

        private void Count(string key, int n = 1) => _counts[key] = _counts.GetValueOrDefault(key) + n;
    }
}
