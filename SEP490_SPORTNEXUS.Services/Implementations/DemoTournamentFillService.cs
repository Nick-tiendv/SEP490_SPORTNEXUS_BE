using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.Implementations.DemoSeed;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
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
    /// từ người chơi chưa thuộc đội nào của môn.
    /// Ai được kéo vào / tạo mới mà chưa làm khảo sát ban đầu hoặc khảo sát lấy Elo của môn thì làm thay qua đúng service người chơi dùng
    /// (SaveOnboardingAsync, SubmitAsync), câu trả lời chọn sao cho Elo nằm trong khoảng giải yêu cầu
    /// </summary>
    public class DemoTournamentFillService : IDemoTournamentFillService
    {
        private const int MaxPerCall = 128;
        public const string DemoPassword = "Demo@123";
        public const decimal DemoStartingBalance = 2_000_000m;
        private readonly ApplicationDbContext _context;
        private readonly ITournamentService _tournaments;
        private readonly ISkillRatingService _skills;
        private readonly IUserProfileService _profiles;
        private readonly Random _rnd = new();
        /// <summary>Bộ câu hỏi khảo sát Elo của môn và vị trí cơ sở tổ chức giải (đọc 1 lần mỗi lượt lấp)</summary>
        private List<SkillAssessmentRules.FormQuestion>? _form;
        private (double Lat, double Lng)? _home;

        public DemoTournamentFillService(ApplicationDbContext context, ITournamentService tournaments, ISkillRatingService skills, IUserProfileService profiles)
        {
            _context = context;
            _tournaments = tournaments;
            _skills = skills;
            _profiles = profiles;
        }

        /// <summary>Kết quả của 1 lần lấp</summary>
        private sealed class FillRun
        {
            public int Added, AddedUsers, CreatedTeams, CreatedAccounts, Surveyed, Skipped;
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
                + (run.Surveyed > 0 ? $" Đã làm khảo sát ban đầu / khảo sát Elo cho {run.Surveyed} tài khoản." : "")
                + (run.Skipped > 0 ? $" Bỏ qua {run.Skipped} lượt không đăng ký được: {string.Join(" | ", run.SkipReasons)}" : "");
            var message = run.Added == 0
                ? $"Không thêm được {unit} nào." + (createTeams ? "" : $" Không còn {unit} có sẵn đủ điều kiện và đủ tiền lệ phí; bật tự tạo để tạo thêm.") + notes
                : $"Đã thêm {run.Added} {unit} vào giải" + (run.Added < want ? $", còn thiếu {want - run.Added} {unit}" : "") + "." + notes;
            return Res(run.Added == 0 ? 400 : 200, message, new
            {
                added = run.Added, addedUsers = run.AddedUsers, requested = want, registeredBefore = registered, maxParticipants = tour.MaxParticipants,
                createdTeams = run.CreatedTeams, createdAccounts = run.CreatedAccounts, surveyed = run.Surveyed, skipped = run.Skipped, entryFee = tour.EntryFee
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
                if (await EnsureSurveysAsync(tour, id, run)) await TryRegisterAsync(tour, id, null, 1, run);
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
                bool ready = true;
                foreach (var m in members) ready = ready && await EnsureSurveysAsync(tour, m, run);
                if (ready && await TryRegisterAsync(tour, team.CreatedById, team.Id, members.Count, run)) used.UnionWith(members);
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

            // Lấy người kế tiếp trong hàng đã làm xong khảo sát (chưa làm thì làm thay); không ai thì null
            async Task<Guid?> NextAsync(Queue<Guid> queue)
            {
                while (queue.Count > 0)
                {
                    var id = queue.Dequeue();
                    if (await EnsureSurveysAsync(tour, id, run)) return id;
                }
                return null;
            }

            for (int i = 0; i < teamsNeeded; i++)
            {
                var members = new List<Guid>();
                var captain = await NextAsync(rich) ?? (await CreatePlayersAsync(tour, 1, run)).Cast<Guid?>().FirstOrDefault();
                if (captain == null) break;
                members.Add(captain.Value);
                while (members.Count < minSize && (await NextAsync(poor) ?? await NextAsync(rich)) is Guid next) members.Add(next);
                if (members.Count < minSize) members.AddRange(await CreatePlayersAsync(tour, minSize - members.Count, run));
                if (members.Count < minSize) break;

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

        /// <summary>
        /// Người chơi có sẵn kéo vào được: chưa có Elo môn của giải (sẽ làm khảo sát thay) hoặc có Elo đúng khoảng giải xét,
        /// đủ tiền lệ phí nếu requireFee
        /// </summary>
        private IQueryable<Account> EligiblePlayers(Tournament tour, HashSet<Guid> excluded, bool requireFee)
        {
            var excludedIds = excluded.ToList();
            bool rated = tour.Tier != TournamentTiers.Amateur;
            int? min = rated ? tour.MinRating : null, max = rated ? tour.MaxRating : null, matches = rated ? tour.MinRatedMatches : null;
            decimal fee = tour.EntryFee;
            var now = DateTimeOffset.UtcNow;
            return _context.Accounts.AsNoTracking()
                .Where(a => a.RoleId == RoleIds.Player && a.IsActive && !a.IsDeleted && !excludedIds.Contains(a.Id)
                    && (a.TournamentBannedUntil == null || a.TournamentBannedUntil < now))
                .Where(a => !_context.SportRatings.Any(r => r.OwnerType == EloRules.OwnerUser && r.OwnerId == a.Id && r.SportCategoryId == tour.CategoryId && r.RatingType == EloRules.Personal)
                    || _context.SportRatings.Any(r => r.OwnerType == EloRules.OwnerUser && r.OwnerId == a.Id && r.SportCategoryId == tour.CategoryId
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
            return Skip(run, r.Message);
        }

        private static bool Skip(FillRun run, string message)
        {
            run.Skipped++;
            if (run.SkipReasons.Count < 3 && !run.SkipReasons.Contains(message)) run.SkipReasons.Add(message);
            return false;
        }

        // ================== Khảo sát ban đầu + khảo sát lấy Elo ==================

        /// <summary>
        /// Người chơi chưa làm khảo sát ban đầu (môn, trình độ, lịch rảnh, khu vực...) hoặc khảo sát toàn diện lấy Elo của môn thì làm thay
        /// qua đúng service người chơi dùng; đã làm rồi thì giữ nguyên. Giải yêu cầu số trận giải tối thiểu thì ghi sẵn số trận đó vào Elo mới
        /// </summary>
        private async Task<bool> EnsureSurveysAsync(Tournament tour, Guid userId, FillRun run)
        {
            var acc = await _context.Accounts.AsNoTracking().Where(a => a.Id == userId).Select(a => new { a.Gender, a.OnboardingCompletedAt }).FirstAsync();
            bool hasElo = await _context.SportRatings.AnyAsync(r => r.OwnerType == EloRules.OwnerUser && r.OwnerId == userId
                && r.SportCategoryId == tour.CategoryId && r.RatingType == EloRules.Personal);
            if (acc.OnboardingCompletedAt != null && hasElo) return true;

            var (answers, techniques, rating) = await PickAnswersAsync(tour);
            if (acc.OnboardingCompletedAt == null)
            {
                var res = await _profiles.SaveOnboardingAsync(userId, await OnboardingFor(tour, acc.Gender, rating, answers));
                if (res.StatusCode != 200) return Skip(run, "Khảo sát ban đầu: " + res.Message);
            }
            if (!hasElo)
            {
                var res = await _skills.SubmitAsync(userId, tour.CategoryId, new SubmitSkillAssessmentRequest { Answers = answers, Techniques = techniques });
                if (res.StatusCode != 201) return Skip(run, "Khảo sát Elo: " + res.Message);
                int matches = RatedMatchesFor(tour);
                if (matches > 0)
                {
                    var elo = await _context.SportRatings.FirstAsync(r => r.OwnerType == EloRules.OwnerUser && r.OwnerId == userId
                        && r.SportCategoryId == tour.CategoryId && r.RatingType == EloRules.Personal);
                    elo.RatedMatches = matches;
                    await _context.SaveChangesAsync();
                }
            }
            run.Surveyed++;
            return true;
        }

        /// <summary>
        /// Câu trả lời khảo sát Elo trông như người thật (các câu cùng 1 mức trình độ, lệch nhẹ ngẫu nhiên, không mâu thuẫn),
        /// chọn sao cho Elo khởi đầu rơi vào khoảng giải yêu cầu (tối đa 1400: trên mức này cần bằng chứng Admin duyệt)
        /// </summary>
        private async Task<(Dictionary<string, string> Answers, Dictionary<string, int> Techniques, int Rating)> PickAnswersAsync(Tournament tour)
        {
            if (_form == null)
            {
                var sport = await _context.SportCategories.AsNoTracking().Where(s => s.Id == tour.CategoryId).Select(s => new { s.ScoringRule, s.Name }).FirstAsync();
                _form = await SkillRatingService.LoadFormAsync(_context, SportScoringRules.EffectiveRule(sport.ScoringRule, sport.Name));
            }
            bool rated = tour.Tier != TournamentTiers.Amateur;
            int lo = Math.Max(EloRules.MinRating, rated ? tour.MinRating ?? EloRules.MinRating : EloRules.MinRating);
            int hi = Math.Max(lo, Math.Min(EloRules.UnverifiedCap, rated ? tour.MaxRating ?? EloRules.UnverifiedCap : EloRules.UnverifiedCap));
            int target = _rnd.Next(lo, hi + 1);

            (Dictionary<string, string>, Dictionary<string, int>, int)? best = null;
            int bestGap = int.MaxValue;
            for (int i = 0; i < 200 && bestGap > 10; i++)
            {
                double level = Math.Clamp((target - EloRules.MinRating) / (double)(EloRules.MaxStartingRating - EloRules.MinRating) + (_rnd.NextDouble() - 0.5) * 0.3, 0, 1);
                var answers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                var techniques = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                foreach (var q in _form)
                {
                    if (q.IsScale) techniques[q.Code] = Math.Clamp((int)Math.Round(1 + level * 4) + _rnd.Next(-1, 2), 1, 5);
                    else if (q.Options.Count > 0)
                    {
                        var options = q.Options.OrderBy(o => o.Points).ToList();
                        answers[q.Code] = options[Math.Clamp((int)Math.Round(level * (options.Count - 1)) + _rnd.Next(-1, 2), 0, options.Count - 1)].Value;
                    }
                }
                // Chưa từng đánh giải thì không có thành tích / giải gần đây; đã đánh giải thì có thành tích (như Validate yêu cầu)
                if (answers.TryGetValue("TOURNAMENT_LEVEL", out var tournamentLevel))
                {
                    if (tournamentLevel == "NONE")
                    {
                        if (answers.ContainsKey("BEST_RESULT")) answers["BEST_RESULT"] = "NONE";
                        if (answers.ContainsKey("RECENT_TOURNAMENTS")) answers["RECENT_TOURNAMENTS"] = "ZERO";
                    }
                    else if (answers.TryGetValue("BEST_RESULT", out var result) && result == "NONE")
                        answers["BEST_RESULT"] = _form.First(q => q.Code == "BEST_RESULT").Options.OrderBy(o => o.Points).Select(o => o.Value).FirstOrDefault(v => v != "NONE") ?? result;
                }
                if (SkillAssessmentRules.Validate(answers, techniques, _form) != null) continue;
                var score = SkillAssessmentRules.Score(answers, techniques, _form);
                int assigned = Math.Min(score.ComputedRating, EloRules.UnverifiedCap);
                int gap = Math.Abs(assigned - target) + (assigned < lo || assigned > hi ? 10_000 : 0) + (score.Flags.Count > 0 ? 100_000 : 0);
                if (gap < bestGap) { best = (answers, techniques, assigned); bestGap = gap; }
            }
            return best ?? (new(), new(), lo);
        }

        /// <summary>Khảo sát ban đầu: môn của giải + trình độ theo Elo, lịch rảnh, khu vực quanh cơ sở tổ chức giải, mục tiêu, tần suất</summary>
        private async Task<OnboardingRequest> OnboardingFor(Tournament tour, string? gender, int rating, Dictionary<string, string> answers)
        {
            if (_home == null)
            {
                var point = await _context.Facilities.AsNoTracking().Where(f => f.Id == tour.FacilityId).Select(f => f.Location).FirstOrDefaultAsync();
                _home = point == null ? (10.7769, 106.7009) : (point.Y, point.X);
            }
            string? format = tour.CategoryType switch
            {
                TournamentCategoryType.PREMADE_TEAMS => tour.MinTeamSize is >= 1 and <= SportTeamFormats.MaxTeamSize ? tour.MinTeamSize.ToString() : null,
                TournamentCategoryType.RANDOM_DOUBLES => "DOUBLES",
                _ => "SINGLES"
            };
            var availability = new List<AvailabilityItem>
            {
                new() { DayOfWeek = _rnd.Next(1, 3), StartTime = "18:00", EndTime = "21:00" },
                new() { DayOfWeek = _rnd.Next(3, 6), StartTime = "18:30", EndTime = "21:30" },
                new() { DayOfWeek = _rnd.Next(2) == 0 ? 0 : 6, StartTime = "06:00", EndTime = "09:00" }
            };
            string[] frequencies = { "RARELY", "WEEKLY_1_2", "WEEKLY_3_PLUS" };
            return new OnboardingRequest
            {
                Gender = gender,
                Sports = new() { new() { SportCategoryId = tour.CategoryId, SkillLevel = EloRules.LevelOf(rating), PreferredFormats = format == null ? null : new() { format } } },
                Availability = availability,
                Latitude = Math.Round(_home.Value.Lat + (_rnd.NextDouble() - 0.5) * 0.06, 6),
                Longitude = Math.Round(_home.Value.Lng + (_rnd.NextDouble() - 0.5) * 0.06, 6),
                RadiusKm = _rnd.Next(3, 16),
                MaxPricePerHour = Pick(new[] { 150_000m, 200_000m, 250_000m, 300_000m, 400_000m, 500_000m }),
                Goal = Pick(new[] { "EXCHANGE", "TRAINING", "COMPETITION" }),
                Frequency = answers.TryGetValue("FREQUENCY", out var f) && frequencies.Contains(f) ? f : Pick(frequencies)
            };
        }

        private int RatedMatchesFor(Tournament tour) => tour.Tier != TournamentTiers.Amateur && tour.MinRatedMatches is > 0 ? tour.MinRatedMatches.Value : 0;

        /// <summary>
        /// Tạo tài khoản người chơi trông như thật: họ tên tiếng Việt, ảnh đại diện, số điện thoại / email / tên đăng nhập theo tên,
        /// ví nạp sẵn 2.000.000đ có giao dịch nạp tiền; sau đó làm khảo sát ban đầu + khảo sát Elo của môn (EnsureSurveysAsync).
        /// Trả về những tài khoản đã làm xong khảo sát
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
            var ids = new List<Guid>();
            foreach (var p in people)
            {
                var createdAt = DateTimeOffset.UtcNow.AddDays(-_rnd.Next(30, 400)).AddMinutes(-_rnd.Next(0, 1440));
                var avatars = p.Gender == "MALE" ? DemoSeedImages.AvatarMale : DemoSeedImages.AvatarFemale;
                var acc = new Account
                {
                    Id = Guid.NewGuid(), Username = p.Username, Email = p.Username + "@gmail.com", Phone = p.Phone, FullName = p.FullName, Gender = p.Gender,
                    AvatarUrl = _rnd.Next(4) == 0 ? null : Pick(avatars), PasswordHash = hash, HasPassword = true, RoleId = RoleIds.Player,
                    IsActive = true, IsPhoneVerified = true, IsEmailVerified = true, CreateAt = createdAt,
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

                ids.Add(acc.Id);
            }
            await _context.SaveChangesAsync();
            run.CreatedAccounts += ids.Count;
            var ready = new List<Guid>();
            foreach (var id in ids)
                if (await EnsureSurveysAsync(tour, id, run)) ready.Add(id);
            return ready;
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
