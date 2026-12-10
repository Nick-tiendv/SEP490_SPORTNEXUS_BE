using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.Implementations.DemoSeed;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Demo / test: lấp suất còn trống của giải đang mở đăng ký. Mỗi suất đi qua đúng luồng đăng ký thật (RegisterTournamentAsync):
    /// trừ lệ phí vào ví (giải đội: ví đội trưởng), kiểm tra Elo / hạn đăng ký / trùng người như người chơi tự bấm đăng ký; ai không qua thì bỏ qua.
    /// Lấy trước tài khoản người chơi có sẵn đủ điều kiện và đủ tiền (giải đội: đội có sẵn cùng môn, đủ số thành viên).
    /// createTeams = true: còn thiếu thì tự tạo tài khoản người chơi demo trông như thật (nạp sẵn 2.000.000đ) và lập đội mới
    /// từ người chơi chưa thuộc đội nào của môn
    /// </summary>
    public class DemoTournamentFillService : IDemoTournamentFillService
    {
        private const int MaxPerCall = 128;
        public const string DemoPassword = "Demo@123";
        public const decimal DemoStartingBalance = 2_000_000m;
        private readonly ApplicationDbContext _context;
        private readonly ITournamentService _tournaments;
        private readonly Random _rnd = new();

        public DemoTournamentFillService(ApplicationDbContext context, ITournamentService tournaments)
        {
            _context = context;
            _tournaments = tournaments;
        }

        /// <summary>Kết quả của 1 lần lấp</summary>
        private sealed class FillRun
        {
            public int Added, AddedUsers, CreatedTeams, CreatedAccounts, Skipped;
            public List<string> SkipReasons { get; } = new();
        }

        public async Task<ApiResponse<object?>> FillAsync(Guid tournamentId, int? count, bool createTeams = false)
        {
            var tour = await _context.Tournaments.FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);
            if (tour == null) return Res(404, "Giải đấu không tồn tại.");
            if (tour.Status != TournamentStatus.OPEN || tour.IsLocked || tour.ApprovalStatus != TournamentApprovalStatuses.Approved)
                return Res(400, "Chỉ lấp người cho giải đã duyệt, đang mở đăng ký và không bị khóa.");
            if (tour.Purpose == TournamentPurposes.Internal)
                return Res(400, "Giải nội bộ chỉ tham gia qua lời mời của Ban tổ chức, không lấp người tự động được.");
            if (tour.RegistrationDeadline.HasValue && DateTimeOffset.UtcNow > tour.RegistrationDeadline)
                return Res(400, "Giải đã hết hạn đăng ký.");
            if (count is < 1) return Res(400, "count phải từ 1 trở lên.");

            bool isTeam = tour.CategoryType == TournamentCategoryType.PREMADE_TEAMS;
            var existing = await _context.TournamentParticipants.Where(p => p.TournamentId == tournamentId && !p.IsDeleted)
                .Select(p => new { p.Id, p.UserId, p.TeamId }).ToListAsync();
            int registered = isTeam ? existing.Select(p => p.TeamId ?? p.Id).Distinct().Count() : existing.Count;
            int free = tour.MaxParticipants > 0 ? tour.MaxParticipants - registered : MaxPerCall;
            if (free <= 0) return Res(400, "Giải đã đủ suất.");
            int want = Math.Min(Math.Min(count ?? free, free), MaxPerCall);

            // Không lấy Ban tổ chức, nhân sự giải và người đã đăng ký
            var excluded = existing.Where(p => p.UserId.HasValue).Select(p => p.UserId!.Value).ToHashSet();
            excluded.Add(tour.OrganizerId);
            foreach (var id in await _context.TournamentStaffs.Where(s => s.TournamentId == tournamentId && !s.IsDeleted && s.AccountId != null)
                         .Select(s => s.AccountId!.Value).ToListAsync())
                excluded.Add(id);

            var run = new FillRun();
            if (!isTeam) await FillPlayersAsync(tour, want, excluded, createTeams, run);
            else await FillTeamsAsync(tour, want, excluded, existing.Where(p => p.TeamId.HasValue).Select(p => p.TeamId!.Value).ToHashSet(), createTeams, run);

            string unit = isTeam ? "đội" : "người";
            string notes = (run.CreatedTeams > 0 ? $" Đã lập mới {run.CreatedTeams} đội." : "")
                + (run.CreatedAccounts > 0 ? $" Đã tạo mới {run.CreatedAccounts} tài khoản người chơi (mật khẩu {DemoPassword}, ví nạp sẵn {DemoStartingBalance:N0}đ)." : "")
                + (run.Skipped > 0 ? $" Bỏ qua {run.Skipped} lượt không đăng ký được: {string.Join(" | ", run.SkipReasons)}" : "");
            var message = run.Added == 0
                ? $"Không thêm được {unit} nào." + (createTeams ? "" : $" Không còn {unit} có sẵn đủ điều kiện và đủ tiền lệ phí; bật tự tạo để tạo thêm.") + notes
                : $"Đã thêm {run.Added} {unit} vào giải" + (run.Added < want ? $", còn thiếu {want - run.Added} {unit}" : "") + "." + notes;
            return Res(run.Added == 0 ? 400 : 200, message, new
            {
                added = run.Added, addedUsers = run.AddedUsers, requested = want, registeredBefore = registered, maxParticipants = tour.MaxParticipants,
                createdTeams = run.CreatedTeams, createdAccounts = run.CreatedAccounts, skipped = run.Skipped, entryFee = tour.EntryFee
            });
        }

        // ================== Giải đơn / ghép đôi ngẫu nhiên ==================

        private async Task FillPlayersAsync(Tournament tour, int want, HashSet<Guid> excluded, bool create, FillRun run)
        {
            var candidates = await EligiblePlayers(tour, excluded, requireFee: true)
                .OrderBy(a => a.Username).Select(a => a.Id).Take(want * 3).ToListAsync();
            foreach (var id in candidates)
            {
                if (run.Added >= want) break;
                await TryRegisterAsync(tour, id, null, 1, run);
            }
            if (create && run.Added < want)
                foreach (var id in await CreatePlayersAsync(tour, want - run.Added, run))
                    await TryRegisterAsync(tour, id, null, 1, run);
        }

        // ================== Giải đội ==================

        private async Task FillTeamsAsync(Tournament tour, int want, HashSet<Guid> excluded, HashSet<Guid> registeredTeams, bool create, FillRun run)
        {
            var sport = await _context.SportCategories.AsNoTracking().Where(s => s.Id == tour.CategoryId)
                .Select(s => new { s.MinTeamSize, s.MaxTeamSize }).FirstOrDefaultAsync();
            int minSize = Math.Max(1, tour.MinTeamSize ?? sport?.MinTeamSize ?? 1);
            int? maxSize = tour.MaxTeamSize ?? sport?.MaxTeamSize;
            decimal fee = tour.EntryFee;
            var used = new HashSet<Guid>(excluded);

            // 1. Đội có sẵn cùng môn, đủ số thành viên, đội trưởng đủ tiền lệ phí
            var teams = await _context.Teams.AsNoTracking()
                .Where(t => t.SportCategoryId == tour.CategoryId && !t.IsDeleted && !t.IsLocked && !t.IsAutoGenerated && !registeredTeams.Contains(t.Id))
                .Where(t => fee <= 0 || _context.Wallets.Any(w => w.UserId == t.CreatedById && w.Balance >= fee))
                .OrderBy(t => t.Name)
                .Select(t => new { t.Id, t.CreatedById, Members = t.Members.Where(m => !m.IsDeleted && m.Account.IsActive).Select(m => m.AccountId).ToList() })
                .ToListAsync();
            foreach (var team in teams)
            {
                if (run.Added >= want) break;
                var members = team.Members.Append(team.CreatedById).Distinct().ToList();
                if (members.Count < minSize || (maxSize is > 0 && members.Count > maxSize) || members.Any(used.Contains)) continue;
                if (await TryRegisterAsync(tour, team.CreatedById, team.Id, members.Count, run)) used.UnionWith(members);
            }
            if (!create || run.Added >= want) return;

            // 2. Lập đội mới từ người chơi chưa thuộc đội nào của môn (đội trưởng phải đủ tiền lệ phí), thiếu người thì tạo tài khoản
            int teamsNeeded = want - run.Added;
            var inSportTeam = _context.TeamMembers.Where(m => !m.IsDeleted && !m.Team.IsDeleted && m.Team.SportCategoryId == tour.CategoryId).Select(m => m.AccountId);
            var pool = await EligiblePlayers(tour, used, requireFee: false)
                .Where(a => !inSportTeam.Contains(a.Id))
                .OrderBy(a => a.Username)
                .Select(a => new { a.Id, Rich = fee <= 0 || _context.Wallets.Any(w => w.UserId == a.Id && w.Balance >= fee) })
                .Take(teamsNeeded * minSize).ToListAsync();
            var rich = new Queue<Guid>(pool.Where(p => p.Rich).Select(p => p.Id));
            var poor = new Queue<Guid>(pool.Where(p => !p.Rich).Select(p => p.Id));
            var takenNames = (await _context.Teams.Where(t => t.SportCategoryId == tour.CategoryId && !t.IsDeleted).Select(t => t.Name).ToListAsync()).ToHashSet();

            for (int i = 0; i < teamsNeeded; i++)
            {
                var members = new List<Guid>();
                members.Add(rich.Count > 0 ? rich.Dequeue() : (await CreatePlayersAsync(tour, 1, run))[0]);
                while (members.Count < minSize && (poor.Count > 0 || rich.Count > 0))
                    members.Add(poor.Count > 0 ? poor.Dequeue() : rich.Dequeue());
                if (members.Count < minSize) members.AddRange(await CreatePlayersAsync(tour, minSize - members.Count, run));

                var team = new Team
                {
                    Id = Guid.NewGuid(), Name = TeamName(takenNames), SportCategoryId = tour.CategoryId, CreatedById = members[0],
                    Description = Pick(TeamDescriptions), LogoUrl = _rnd.Next(4) == 0 ? null : Pick(DemoSeedImages.Team),
                    CreateAt = DateTimeOffset.UtcNow.AddDays(-_rnd.Next(3, 60))
                };
                _context.Teams.Add(team);
                foreach (var m in members)
                    _context.TeamMembers.Add(new TeamMember { Id = Guid.NewGuid(), TeamId = team.Id, AccountId = m, JoinedAt = team.CreateAt });
                await _context.SaveChangesAsync();
                // Elo đội khởi đầu = trung bình Elo cá nhân thành viên, như khi người chơi tự tạo đội
                await SportRatingHelper.RecalculateTeamAsync(_context, team.Id);
                var teamRating = _context.SportRatings.Local.FirstOrDefault(r => r.OwnerType == EloRules.OwnerTeam && r.OwnerId == team.Id);
                if (teamRating != null) teamRating.RatedMatches = RatedMatchesFor(tour);
                await _context.SaveChangesAsync();
                run.CreatedTeams++;
                used.UnionWith(members);
                await TryRegisterAsync(tour, members[0], team.Id, members.Count, run);
            }
        }

        // ================== Dùng chung ==================

        /// <summary>Người chơi có sẵn đủ điều kiện đăng ký: đã làm khảo sát, có Elo môn của giải (đúng khoảng Elo nếu giải xét Elo), đủ tiền lệ phí nếu requireFee</summary>
        private IQueryable<Account> EligiblePlayers(Tournament tour, HashSet<Guid> excluded, bool requireFee)
        {
            var excludedIds = excluded.ToList();
            bool rated = tour.Tier != TournamentTiers.Amateur;
            int? min = rated ? tour.MinRating : null, max = rated ? tour.MaxRating : null, matches = rated ? tour.MinRatedMatches : null;
            decimal fee = tour.EntryFee;
            var now = DateTimeOffset.UtcNow;
            return _context.Accounts.AsNoTracking()
                .Where(a => a.RoleId == RoleIds.Player && a.IsActive && !a.IsDeleted && a.OnboardingCompletedAt != null && !excludedIds.Contains(a.Id)
                    && (a.TournamentBannedUntil == null || a.TournamentBannedUntil < now))
                .Where(a => _context.SportRatings.Any(r => r.OwnerType == EloRules.OwnerUser && r.OwnerId == a.Id && r.SportCategoryId == tour.CategoryId
                    && r.RatingType == EloRules.Personal && (min == null || r.Rating >= min) && (max == null || r.Rating <= max)
                    && (matches == null || r.RatedMatches >= matches)))
                .Where(a => !requireFee || fee <= 0 || _context.Wallets.Any(w => w.UserId == a.Id && w.Balance >= fee));
        }

        /// <summary>Đăng ký qua luồng thật (trừ lệ phí, thông báo...); không qua thì ghi lý do và bỏ qua</summary>
        private async Task<bool> TryRegisterAsync(Tournament tour, Guid userId, Guid? teamId, int users, FillRun run)
        {
            var r = await _tournaments.RegisterTournamentAsync(userId, tour.Id, teamId);
            if (r.StatusCode == 200)
            {
                run.Added++;
                run.AddedUsers += users;
                return true;
            }
            run.Skipped++;
            if (run.SkipReasons.Count < 3 && !run.SkipReasons.Contains(r.Message)) run.SkipReasons.Add(r.Message);
            return false;
        }

        private int RatedMatchesFor(Tournament tour) => tour.Tier != TournamentTiers.Amateur && tour.MinRatedMatches is > 0 ? tour.MinRatedMatches.Value : 0;

        /// <summary>
        /// Tạo tài khoản người chơi trông như thật: họ tên tiếng Việt, ảnh đại diện, số điện thoại / email / tên đăng nhập theo tên,
        /// đã làm khảo sát (môn + trình độ + lịch rảnh), có Elo môn của giải (nằm trong khoảng Elo giải yêu cầu), ví nạp sẵn 2.000.000đ có giao dịch nạp tiền
        /// </summary>
        private async Task<List<Guid>> CreatePlayersAsync(Tournament tour, int count, FillRun run)
        {
            var people = new List<(string FullName, string Gender, string Username, string Phone)>();
            var usernames = new HashSet<string>();
            var phones = new HashSet<string>();
            for (int attempt = 0; people.Count < count && attempt < 5; attempt++)
            {
                var batch = new List<(string FullName, string Gender, string Username, string Phone)>();
                while (people.Count + batch.Count < count)
                {
                    var (fullName, gender, given, family) = RandomName();
                    string username = $"{Ascii(given)}.{Ascii(family)}{_rnd.Next(1, 100):D2}";
                    string phone = Pick(PhonePrefixes) + _rnd.Next(0, 10_000_000).ToString("D7");
                    if (usernames.Add(username) && phones.Add(phone)) batch.Add((fullName, gender, username, phone));
                }
                var names = batch.Select(b => b.Username).ToList();
                var nums = batch.Select(b => b.Phone).ToList();
                var emails = names.Select(n => n + "@gmail.com").ToList();
                var clash = await _context.Accounts.Where(a => names.Contains(a.Username) || nums.Contains(a.Phone) || emails.Contains(a.Email))
                    .Select(a => new { a.Username, a.Phone, a.Email }).ToListAsync();
                people.AddRange(batch.Where(b => !clash.Any(c => c.Username == b.Username || c.Phone == b.Phone || c.Email == b.Username + "@gmail.com")));
            }

            string hash = PasswordHashing.Hash(DemoPassword);
            bool rated = tour.Tier != TournamentTiers.Amateur;
            int lo = Math.Max(EloRules.MinRating, rated ? tour.MinRating ?? EloRules.MinRating : EloRules.MinRating);
            int hi = Math.Max(lo, rated ? tour.MaxRating ?? lo + 400 : 1450);
            var ids = new List<Guid>();
            foreach (var p in people)
            {
                var createdAt = DateTimeOffset.UtcNow.AddDays(-_rnd.Next(30, 400)).AddMinutes(-_rnd.Next(0, 1440));
                var avatars = p.Gender == "MALE" ? DemoSeedImages.AvatarMale : DemoSeedImages.AvatarFemale;
                var acc = new Account
                {
                    Id = Guid.NewGuid(), Username = p.Username, Email = p.Username + "@gmail.com", Phone = p.Phone, FullName = p.FullName, Gender = p.Gender,
                    AvatarUrl = _rnd.Next(4) == 0 ? null : Pick(avatars), PasswordHash = hash, HasPassword = true, RoleId = RoleIds.Player,
                    IsActive = true, IsPhoneVerified = true, IsEmailVerified = true, CreateAt = createdAt, OnboardingCompletedAt = createdAt.AddMinutes(_rnd.Next(5, 60)),
                    FairPlayScore = _rnd.Next(85, 101)
                };
                _context.Accounts.Add(acc);

                var wallet = new Wallet { Id = Guid.NewGuid(), UserId = acc.Id, Balance = DemoStartingBalance };
                _context.Wallets.Add(wallet);
                _context.Transactions.Add(new Transaction
                {
                    Id = Guid.NewGuid(), WalletId = wallet.Id, Type = TransactionType.DEPOSIT, Amount = DemoStartingBalance, Status = "SUCCESS",
                    ExternalRef = _rnd.NextInt64(100_000_000_000, 999_999_999_999).ToString(), Note = "Nạp tiền vào ví", CreatedAt = createdAt.AddDays(1)
                });

                int rating = (int)Math.Round(_rnd.Next(lo, hi + 1) / 5.0) * 5;
                rating = Math.Clamp(rating, lo, hi);
                _context.SportRatings.Add(new SportRating
                {
                    Id = Guid.NewGuid(), OwnerType = EloRules.OwnerUser, OwnerId = acc.Id, SportCategoryId = tour.CategoryId,
                    RatingType = EloRules.Personal, Rating = rating, RatedMatches = RatedMatchesFor(tour), UpdatedAt = createdAt
                });
                _context.UserSportProfiles.Add(new UserSportProfile { Id = Guid.NewGuid(), UserId = acc.Id, SportCategoryId = tour.CategoryId, SkillLevel = EloRules.LevelOf(rating) });
                // Lịch rảnh: 2 buổi tối trong tuần + 1 buổi sáng cuối tuần
                foreach (var day in new[] { _rnd.Next(1, 4), _rnd.Next(4, 6) })
                    _context.UserAvailabilities.Add(new UserAvailability { Id = Guid.NewGuid(), UserId = acc.Id, DayOfWeek = day, StartTime = new TimeOnly(18, 0), EndTime = new TimeOnly(21, 0) });
                _context.UserAvailabilities.Add(new UserAvailability { Id = Guid.NewGuid(), UserId = acc.Id, DayOfWeek = _rnd.Next(2) == 0 ? 0 : 6, StartTime = new TimeOnly(6, 0), EndTime = new TimeOnly(9, 0) });
                ids.Add(acc.Id);
            }
            await _context.SaveChangesAsync();
            run.CreatedAccounts += ids.Count;
            return ids;
        }

        private (string FullName, string Gender, string Given, string Family) RandomName()
        {
            bool male = _rnd.Next(5) != 0; // giải thể thao: khoảng 80% nam
            string family = Pick(FamilyNames);
            string middle = Pick(male ? MaleMiddleNames : FemaleMiddleNames);
            string given = Pick(male ? MaleGivenNames : FemaleGivenNames);
            return ($"{family} {middle} {given}", male ? "MALE" : "FEMALE", given, family);
        }

        private string TeamName(HashSet<string> taken)
        {
            for (int i = 0; i < 20; i++)
            {
                string name = $"{Pick(TeamPrefixes)} {Pick(TeamWords)}";
                if (taken.Add(name)) return name;
            }
            string fallback;
            do fallback = $"{Pick(TeamPrefixes)} {Pick(TeamWords)} {_rnd.Next(2, 100)}"; while (!taken.Add(fallback));
            return fallback;
        }

        private T Pick<T>(IReadOnlyList<T> items) => items[_rnd.Next(items.Count)];

        /// <summary>Bỏ dấu tiếng Việt, viết thường (dùng cho tên đăng nhập / email)</summary>
        private static string Ascii(string text)
        {
            var normalized = text.Replace('đ', 'd').Replace('Đ', 'D').Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder();
            foreach (var c in normalized)
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && c != ' ') sb.Append(char.ToLowerInvariant(c));
            return sb.ToString();
        }

        private static readonly string[] FamilyNames = { "Nguyễn", "Trần", "Lê", "Phạm", "Hoàng", "Huỳnh", "Phan", "Vũ", "Võ", "Đặng", "Bùi", "Đỗ", "Hồ", "Ngô", "Dương", "Lý", "Trương", "Đinh", "Mai", "Tạ" };
        private static readonly string[] MaleMiddleNames = { "Văn", "Minh", "Quốc", "Đức", "Hoàng", "Thanh", "Gia", "Tuấn", "Hữu", "Công", "Anh", "Ngọc", "Trung", "Thành" };
        private static readonly string[] FemaleMiddleNames = { "Thị", "Ngọc", "Thu", "Minh", "Thanh", "Phương", "Bảo", "Kim", "Hoài", "Mỹ" };
        private static readonly string[] MaleGivenNames = { "An", "Bảo", "Bình", "Cường", "Dũng", "Duy", "Đạt", "Hải", "Hiếu", "Hoàng", "Hùng", "Huy", "Khang", "Khánh", "Khoa", "Kiên", "Lâm", "Long", "Lực", "Minh", "Nam", "Nghĩa", "Nhân", "Phát", "Phong", "Phúc", "Quân", "Quang", "Sơn", "Tài", "Tâm", "Thắng", "Thịnh", "Toàn", "Trí", "Trung", "Tuấn", "Tùng", "Việt", "Vinh" };
        private static readonly string[] FemaleGivenNames = { "Anh", "Châu", "Chi", "Diệp", "Giang", "Hà", "Hân", "Hương", "Lan", "Linh", "Mai", "My", "Ngân", "Ngọc", "Nhi", "Như", "Oanh", "Phương", "Quyên", "Thảo", "Trang", "Trâm", "Uyên", "Vy", "Yến" };
        private static readonly string[] PhonePrefixes = { "090", "093", "089", "070", "079", "077", "076", "078", "091", "094", "088", "083", "084", "085", "081", "082", "086", "096", "097", "098", "032", "033", "034", "035", "036", "037", "038", "039" };
        private static readonly string[] TeamPrefixes = { "FC", "CLB", "Đội" };
        private static readonly string[] TeamWords =
        {
            "Sấm Sét", "Bão Lửa", "Rồng Xanh", "Đại Bàng", "Phượng Hoàng", "Tia Chớp", "Hải Âu", "Sói Bạc", "Hổ Vằn", "Gió Lốc", "Bình Minh", "Hừng Đông",
            "Sao Mai", "Kim Cương", "Thanh Xuân", "Anh Em", "Văn Phòng", "Tự Do", "Chiến Binh", "Mặt Trời", "Phú Nhuận", "Gò Vấp", "Thủ Đức", "Bình Thạnh",
            "Tân Bình", "Cầu Giấy", "Đống Đa", "Hải Châu", "Sơn Trà", "Kỳ Lân", "Báo Đen", "Cá Mập", "Lốc Xoáy", "Ngựa Ô", "Hỏa Long", "Thiên Ưng"
        };
        private static readonly string?[] TeamDescriptions =
        {
            "Đội giao lưu cuối tuần, chơi vui vẻ là chính.", "Anh em cùng công ty, tập luyện tối thứ 3 và thứ 5.", "Đội phong trào, tìm đối giao hữu thường xuyên.",
            "Tập hợp anh em yêu thể thao trong khu, sẵn sàng tham gia giải.", "Đội mới thành lập, mong được cọ xát nhiều hơn.", null
        };

        private static ApiResponse<object?> Res(int status, string message, object? data = null) => new() { StatusCode = status, Message = message, Data = data };
    }
}
