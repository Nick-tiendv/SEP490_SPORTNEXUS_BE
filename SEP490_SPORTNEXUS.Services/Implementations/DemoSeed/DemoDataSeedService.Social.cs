using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Socials;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.System;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using static SEP490_SPORTNEXUS_BE.Services.Implementations.DemoSeed.DemoSeedContent;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations.DemoSeed
{
    /// <summary>Hồ sơ người chơi, đội, giải đấu, cộng đồng, đánh giá, sản phẩm, gói đẩy tin, rút tiền, khiếu nại, thông báo</summary>
    public partial class DemoDataSeedService
    {
        private readonly Dictionary<Guid, List<string>> _playerSports = new();

        private static readonly Dictionary<string, (double Lat, double Lng)> CityCenter = new()
        {
            ["79"] = (10.7769, 106.7009), ["01"] = (21.0285, 105.8542), ["48"] = (16.0544, 108.2022)
        };

        private static readonly string[] SkillLevels = { "BEGINNER", "INTERMEDIATE", "ADVANCED", "PROFESSIONAL" };

        // ================== Hồ sơ người chơi ==================

        private void SeedProfiles()
        {
            foreach (var p in _players)
            {
                var citySports = _facilities.Where(f => f.Approved && f.City == _city[p.Id]).SelectMany(f => f.Def.Courts.Select(c => c.Sport)).Distinct().ToList();
                var sports = PickMany(citySports, 1 + _rnd.Next(0, Math.Min(3, citySports.Count)));
                _playerSports[p.Id] = sports;
                foreach (var s in sports)
                {
                    string level = SkillLevels[Math.Min(3, _rnd.Next(0, 3) + (_rnd.NextDouble() < 0.15 ? 1 : 0))];
                    string formats = s switch { Football => "5,7", Basketball => "3,5", Volleyball => "6", _ => _rnd.NextDouble() < 0.5 ? "DOUBLES" : "SINGLES,DOUBLES" };
                    _context.UserSportProfiles.Add(new UserSportProfile
                    {
                        Id = Guid.NewGuid(), UserId = p.Id, SportCategoryId = _sports[s].Id, SkillLevel = level, PreferredFormats = formats, CreatedAt = p.OnboardingCompletedAt!.Value
                    });
                    _context.SportRatings.Add(new SportRating
                    {
                        Id = Guid.NewGuid(), OwnerType = EloRules.OwnerUser, OwnerId = p.Id, SportCategoryId = _sports[s].Id, RatingType = EloRules.Personal,
                        Rating = EloRules.StartingRating(level) + _rnd.Next(-30, 70), RatedMatches = _rnd.Next(0, 14), UpdatedAt = _now.AddDays(-_rnd.Next(1, 30))
                    });
                }
                var center = CityCenter[_city[p.Id]];
                _context.UserPreferences.Add(new UserPreference
                {
                    Id = Guid.NewGuid(), UserId = p.Id, Latitude = center.Lat + (_rnd.NextDouble() - 0.5) * 0.06, Longitude = center.Lng + (_rnd.NextDouble() - 0.5) * 0.06,
                    RadiusKm = 5 + 5 * _rnd.Next(0, 3), MaxPricePerHour = 100_000m * (2 + _rnd.Next(0, 4)),
                    Goal = Pick(new[] { "EXCHANGE", "TRAINING", "COMPETITION" }), Frequency = Pick(new[] { "RARELY", "WEEKLY_1_2", "WEEKLY_3_PLUS" }),
                    UpdatedAt = p.OnboardingCompletedAt!.Value
                });
                // Rảnh 2 buổi tối trong tuần + sáng cuối tuần
                int d1 = 1 + _rnd.Next(0, 5);
                _context.UserAvailabilities.Add(new UserAvailability { Id = Guid.NewGuid(), UserId = p.Id, DayOfWeek = d1, StartTime = new TimeOnly(18, 0), EndTime = new TimeOnly(21, 0) });
                _context.UserAvailabilities.Add(new UserAvailability { Id = Guid.NewGuid(), UserId = p.Id, DayOfWeek = (d1 + 2) % 5 + 1, StartTime = new TimeOnly(18, 0), EndTime = new TimeOnly(21, 0) });
                _context.UserAvailabilities.Add(new UserAvailability { Id = Guid.NewGuid(), UserId = p.Id, DayOfWeek = _rnd.Next(0, 2) == 0 ? 0 : 6, StartTime = new TimeOnly(6, 0), EndTime = new TimeOnly(10, 0) });
            }
        }

        // ================== Đội ==================

        private sealed record TeamDef(string Name, string Sport, string City, int Members, string Level, string Description);

        private static readonly TeamDef[] TeamDefs =
        {
            new("FC Phú Nhuận", Football, "79", 5, "INTERMEDIATE", "Đội bóng phong trào khu Phú Nhuận, đá sân 5 tối thứ 4 và chủ nhật."),
            new("Gò Vấp United", Football, "79", 5, "ADVANCED", "Tập hợp anh em yêu bóng đá Gò Vấp, nhiều năm đá giải phong trào."),
            new("FC Sài Gòn Xanh", Football, "79", 5, "INTERMEDIATE", "Đội bóng dân văn phòng quận 1, đá vui là chính."),
            new("Bình Thạnh Warriors", Football, "79", 5, "BEGINNER", "Đội mới thành lập, đang tìm thêm thành viên."),
            new("Pickle Sài Gòn", Pickleball, "79", 2, "INTERMEDIATE", "Cặp đôi pickleball đôi nam nữ."),
            new("Thủ Đức Smash", Pickleball, "79", 2, "ADVANCED", "Đôi pickleball tập luyện tại Thủ Đức Riverside."),
            new("Dink Masters", Pickleball, "79", 2, "BEGINNER", "Mới chơi nhưng rất máu lửa."),
            new("CLB Cầu Lông Cầu Giấy", Badminton, "01", 6, "INTERMEDIATE", "CLB cầu lông giao lưu sáng thứ 7 tại Cầu Giấy."),
            new("Hoàng Mai Ballers", Basketball, "01", 5, "INTERMEDIATE", "Đội bóng rổ 5x5, tập 2 buổi mỗi tuần."),
            new("Bóng Chuyền Sơn Trà", Volleyball, "48", 6, "BEGINNER", "Đội bóng chuyền bãi biển và trong nhà ở Đà Nẵng."),
        };

        private sealed class SeedTeam
        {
            public Team Team = null!;
            public TeamDef Def = null!;
            public List<Guid> Members = new();
            public Guid CaptainId => Team.CreatedById;
        }

        private List<SeedTeam> SeedTeams()
        {
            var result = new List<SeedTeam>();
            var usedFootball = new HashSet<Guid>();
            int logo = 0;
            foreach (var d in TeamDefs)
            {
                var pool = PlayersIn(d.City);
                // Cầu thủ bóng đá không trùng giữa các đội (cùng đá chung 1 giải)
                var members = d.Sport == Football ? PickMany(pool.Where(p => p.Gender == "MALE").Concat(pool).Distinct().ToList(), d.Members, pool.Where(p => usedFootball.Contains(p.Id)))
                    : PickMany(pool, d.Members);
                if (members.Count < Math.Min(2, d.Members)) continue;
                if (d.Sport == Football) foreach (var m in members) usedFootball.Add(m.Id);
                var created = _now.AddDays(-(30 + _rnd.Next(0, 20)));
                var team = new Team
                {
                    Id = Guid.NewGuid(), Name = d.Name, Description = d.Description, SportCategoryId = _sports[d.Sport].Id, SkillLevel = d.Level,
                    CreatedById = members[0].Id, CreateAt = created,
                    LogoUrl = logo < DemoSeedImages.Team.Length ? DemoSeedImages.Team[logo++] : Pick(DemoSeedImages.ActionPool(d.Sport))
                };
                _context.Teams.Add(team);
                var st = new SeedTeam { Team = team, Def = d };
                for (int i = 0; i < members.Count; i++)
                {
                    _context.TeamMembers.Add(new TeamMember { Id = Guid.NewGuid(), TeamId = team.Id, AccountId = members[i].Id, JoinedAt = created.AddHours(i * 3) });
                    st.Members.Add(members[i].Id);
                }
                _context.SportRatings.Add(new SportRating
                {
                    Id = Guid.NewGuid(), OwnerType = EloRules.OwnerTeam, OwnerId = team.Id, SportCategoryId = _sports[d.Sport].Id, RatingType = EloRules.Team,
                    Rating = EloRules.StartingRating(d.Level) + _rnd.Next(-20, 40), RatedMatches = _rnd.Next(0, 6), UpdatedAt = created
                });
                result.Add(st);
            }
            // Vài lời mời vào đội đang chờ trả lời
            foreach (var st in result.Where(t => t.Def.Sport is Badminton or Basketball or Volleyball))
            {
                var invitee = PickMany(PlayersIn(st.Def.City), 1, _players.Where(p => st.Members.Contains(p.Id))).FirstOrDefault();
                if (invitee == null) continue;
                _context.TeamInvitations.Add(new TeamInvitation
                {
                    Id = Guid.NewGuid(), TeamId = st.Team.Id, InviteeId = invitee.Id, InvitedById = st.CaptainId, Status = TeamInvitationStatus.PENDING,
                    Message = $"Mời bạn tham gia {st.Team.Name}, cuối tuần này tập cùng nhé!", CreatedAt = _now.AddHours(-_rnd.Next(2, 40)), ExpiresAt = _now.AddDays(5)
                });
                Count("TeamInvitations");
            }
            _counts["Teams"] = result.Count;
            return result;
        }

        // ================== Giải đấu ==================

        private sealed class MatchInfo
        {
            public BracketMatch Match = null!;
            public TournamentParticipant P1 = null!, P2 = null!;
            public SeedTeam? Loser;
        }

        private Tournament? _t1, _t3;
        private Tournament? _t2Child;
        private readonly List<MatchInfo> _t2Semis = new();
        private TournamentStaff? _t2Referee;

        private Tournament NewTournament(SeedFacility f, string sport, string name, TournamentCategoryType type,
            int max, decimal fee, DateTimeOffset start, DateTimeOffset end, DateTimeOffset deadline, string image, string tier, string purpose,
            int? minTeam, int? maxTeam, string rules, decimal[] prizes)
        {
            var created = deadline.AddDays(-20) < _now ? deadline.AddDays(-20) : _now.AddDays(-7);
            var tour = new Tournament
            {
                Id = Guid.NewGuid(), FacilityId = f.Entity.Id, OrganizerId = f.OwnerId, ApprovalStatus = TournamentApprovalStatuses.Approved,
                Tier = tier, Purpose = purpose, CategoryId = _sports[sport].Id, Name = name, CategoryType = type, MaxParticipants = max, MinParticipants = 2,
                EntryFee = fee, Status = TournamentStatus.OPEN, MinTeamSize = minTeam, MaxTeamSize = maxTeam, StartDate = start, EndDate = end, RegistrationDeadline = deadline,
                ImageUrl = image, Rules = rules, Format = "Knockout", DefaultBracketFormat = "Knockout", CreatedAt = created, MatchComplaintMinutes = 15
            };
            _context.Tournaments.Add(tour);
            string[] pos = { "Giải Nhất", "Giải Nhì", "Giải Ba" };
            for (int i = 0; i < prizes.Length; i++)
                _context.TournamentPrizes.Add(new TournamentPrize { Id = Guid.NewGuid(), TournamentId = tour.Id, Position = pos[i], RewardAmount = prizes[i] });
            Count("Tournaments");
            return tour;
        }

        private TournamentParticipant Register(Tournament child, Guid payerId, Guid? teamId, DateTimeOffset at)
        {
            var p = new TournamentParticipant
            {
                Id = Guid.NewGuid(), TournamentId = child.Id, UserId = teamId.HasValue ? null : payerId, TeamId = teamId,
                PaymentStatus = PaymentStatus.PAID, QrCode = QrTokens.New(QrTokens.TournamentPrefix)
            };
            _context.TournamentParticipants.Add(p);
            _ledger.Hold(payerId, child.EntryFee, "SUCCESS", child.Id, at);
            Count("TournamentParticipants");
            return p;
        }

        private BracketMatch Match(Tournament child, int index, TournamentParticipant? p1, TournamentParticipant? p2, string status, Guid? slotId = null)
        {
            int depth = (int)Math.Floor(Math.Log2(index));
            int players = 1 << (depth + 1);
            var m = new BracketMatch
            {
                Id = Guid.NewGuid(), TournamentId = child.Id, MatchIndex = index, Stage = BracketStages.Knockout, Status = status,
                RoundName = players switch { 2 => "Chung kết", 4 => "Bán kết", 8 => "Tứ kết", _ => $"Vòng 1/{players / 2}" },
                Participant1Id = p1?.Id, Participant2Id = p2?.Id, CourtSlotId = slotId
            };
            _context.BracketMatches.Add(m);
            return m;
        }

        /// <summary>Lượt điểm danh 1 trận của vé giải (điểm danh theo từng trận); check-out khi trận có kết quả</summary>
        private void MatchCheckIn(BracketMatch m, TournamentParticipant p, Guid facilityId, DateTimeOffset at, DateTimeOffset? outAt, Guid? scannedById)
        {
            _context.CheckInLogs.Add(new CheckInLog
            {
                Id = Guid.NewGuid(), FacilityId = facilityId, TournamentParticipantId = p.Id, BracketMatchId = m.Id, ScannedById = scannedById,
                CheckedInAt = at, CheckedOutAt = outAt, CheckOutType = outAt == null ? null : CheckOutType.MATCH_END
            });
        }

        private void Score(BracketMatch m, params (int A, int B)[] sets)
        {
            for (int i = 0; i < sets.Length; i++)
                _context.MatchScoreDetails.Add(new MatchScoreDetail { Id = Guid.NewGuid(), BracketMatchId = m.Id, SetNumber = i + 1, ScoreP1 = sets[i].A, ScoreP2 = sets[i].B });
        }

        /// <summary>Quyết toán bảng đấu đã xong: lệ phí đang giữ chuyển cho Ban tổ chức (trừ phí nền tảng)</summary>
        private void SettleTournament(Tournament child, IEnumerable<Guid> payers, DateTimeOffset at)
        {
            decimal total = 0;
            foreach (var u in payers) { _ledger.Release(u, child.EntryFee, "TOURNAMENT_FEE", child.Id, at); total += child.EntryFee; }
            child.PlatformFee = Math.Round(total * _feePercent / 100m, 0);
            _ledger.Deposit(child.OrganizerId, total - child.PlatformFee, "TOURNAMENT_FEE", child.Id, at);
            child.SettledAt = at;
        }

        private void SeedTournaments(List<SeedTeam> teams)
        {
            SeedFacility F(string name) => _facilities.First(f => f.Def.Name == name);
            const string rulesBadminton = "Thi đấu theo luật cầu lông BWF: 3 set, mỗi set 21 điểm (rally point). VĐV có mặt trước giờ thi đấu 15 phút, quá 10 phút không có mặt bị xử thua. Cầu thi đấu do BTC cung cấp.";
            const string rulesFootball = "Sân 5 người, 2 hiệp x 20 phút, nghỉ giữa hiệp 5 phút. Mỗi đội đăng ký tối đa 10 cầu thủ. Thẻ đỏ treo giò 1 trận. Hòa ở vòng loại trực tiếp đá luân lưu 5 quả.";
            const string rulesPickleball = "Luật USA Pickleball, mỗi trận 1 game 11 điểm (cách biệt 2). Bán kết và chung kết đánh 2/3 game. Bóng thi đấu do BTC cung cấp.";
            const string rulesTennis = "Luật ITF, mỗi trận 1 set 6 game (tie-break 7 điểm khi 6-6), chung kết 3 set. VĐV tự chuẩn bị vợt, bóng do BTC cung cấp.";

            // ---- T1: Cầu lông đơn nam đã kết thúc 20 ngày trước, đã quyết toán ----
            {
                var f = F("Trung Tâm Cầu Lông Bình Thạnh");
                var day = _today.AddDays(-20);
                var start = VietnamTime.ToUtc(day, TimeSpan.FromHours(8));
                var child = NewTournament(f, Badminton, "Giải Cầu Lông Mở Rộng Bình Thạnh " + day.Year, TournamentCategoryType.SINGLES,
                    8, 100_000, start, start.AddHours(9), start.AddDays(-3), DemoSeedImages.BadmintonAction[2], TournamentTiers.Amateur, TournamentPurposes.Exchange,
                    null, null, rulesBadminton, new[] { 1_000_000m, 500_000m, 300_000m });
                _t1 = child;
                var players = PickMany(PlayersIn("79").Where(p => p.Gender == "MALE").ToList(), 8);
                var ps = players.Select((p, i) => Register(child, p.Id, null, start.AddDays(-10 + i * 0.5))).ToList();
                foreach (var p in ps) p.IsCheckedIn = true;
                // Tứ kết 4-7, bán kết 2-3, chung kết 1
                var winners = new Dictionary<int, TournamentParticipant>();
                var t = start;
                void Play(int idx, TournamentParticipant a, TournamentParticipant b)
                {
                    var m = Match(child, idx, a, b, "FINISHED");
                    bool aWins = _rnd.NextDouble() < 0.55;
                    int lose1 = 12 + _rnd.Next(0, 8), lose2 = 10 + _rnd.Next(0, 10);
                    if (_rnd.NextDouble() < 0.3) Score(m, aWins ? (21, lose1) : (lose1, 21), aWins ? (lose2, 21) : (21, lose2), aWins ? (21, 18) : (18, 21));
                    else Score(m, aWins ? (21, lose1) : (lose1, 21), aWins ? (21, lose2) : (lose2, 21));
                    m.WinnerId = (aWins ? a : b).Id;
                    t = t.AddMinutes(50);
                    m.FinishedAt = t;
                    m.RatingAppliedAt = t.AddMinutes(16);
                    winners[idx] = aWins ? a : b;
                    // Chủ sân tự tổ chức nên tự quét mã của từng trận, khoảng 10 phút trước trận
                    MatchCheckIn(m, a, f.Entity.Id, t.AddMinutes(-60), t, child.OrganizerId);
                    MatchCheckIn(m, b, f.Entity.Id, t.AddMinutes(-58), t, child.OrganizerId);
                }
                for (int i = 0; i < 4; i++) Play(4 + i, ps[2 * i], ps[2 * i + 1]);
                Play(2, winners[4], winners[5]);
                Play(3, winners[6], winners[7]);
                Play(1, winners[2], winners[3]);
                child.Status = TournamentStatus.FINISHED;
                SettleTournament(child, players.Select(p => p.Id), start.AddHours(10));
            }

            // ---- T2: Bóng đá sân 5 đội, đang đá (đã xong 2 trận bán kết, chung kết sắp tới) ----
            {
                var f = F("Sân Bóng Mini Phú Nhuận");
                var footballTeams = teams.Where(t => t.Def.Sport == Football && t.Def.City == "79").Take(4).ToList();
                if (footballTeams.Count == 4)
                {
                    var start = VietnamTime.ToUtc(_today.AddDays(-3), TimeSpan.FromHours(18));
                    var finalCourt = f.Courts.First(c => c.Group.TeamSize == 5);
                    var finalSlot = TakeUpcoming(finalCourt, 3, 6);
                    var end = finalSlot?.EndTime ?? start.AddDays(7);
                    var child = NewTournament(f, Football, "Phú Nhuận Cup " + _today.Year, TournamentCategoryType.PREMADE_TEAMS,
                        4, 500_000, start, end, start.AddDays(-2), DemoSeedImages.FootballAction[0], TournamentTiers.Amateur, TournamentPurposes.Commercial,
                        5, 10, rulesFootball, new[] { 3_000_000m, 1_500_000m });
                    _t2Child = child;
                    var ps = footballTeams.Select((t, i) => Register(child, t.CaptainId, t.Team.Id, start.AddDays(-8 + i))).ToList();
                    foreach (var p in ps) p.IsCheckedIn = true;
                    child.Status = TournamentStatus.IN_PROGRESS;

                    // Trọng tài (có tài khoản, không thuộc đội nào) và người nhập điểm
                    var inTeams = footballTeams.SelectMany(t => t.Members).ToHashSet();
                    var refAcc = PlayersIn("79").FirstOrDefault(p => !inTeams.Contains(p.Id) && p.Gender == "MALE");
                    _t2Referee = new TournamentStaff
                    {
                        Id = Guid.NewGuid(), TournamentId = child.Id, FullName = refAcc?.FullName ?? "Trần Văn Trọng", Phone = refAcc?.Phone ?? "0938999001",
                        Role = TournamentStaffRoles.Referee, AccountId = refAcc?.Id, Note = "Trọng tài chính các trận", CreatedAt = start.AddDays(-5)
                    };
                    _context.TournamentStaffs.Add(_t2Referee);
                    _context.TournamentStaffs.Add(new TournamentStaff
                    {
                        Id = Guid.NewGuid(), TournamentId = child.Id, FullName = "Nguyễn Thị Bích", Phone = "0938999002", Role = TournamentStaffRoles.Referee,
                        Note = "Ghi biên bản, nhập tỉ số", CreatedAt = start.AddDays(-5)
                    });
                    // Nhân sự điểm danh (có tài khoản, quét mã QR của từng trận ở bàn BTC)
                    var checkInAcc = PlayersIn("79").FirstOrDefault(p => !inTeams.Contains(p.Id) && p.Id != refAcc?.Id);
                    if (checkInAcc != null)
                        _context.TournamentStaffs.Add(new TournamentStaff
                        {
                            Id = Guid.NewGuid(), TournamentId = child.Id, FullName = checkInAcc.FullName, Phone = checkInAcc.Phone ?? "0938999003",
                            Role = TournamentStaffRoles.CheckIn, AccountId = checkInAcc.Id, Note = "Bàn điểm danh", CreatedAt = start.AddDays(-5)
                        });

                    var semiCourt = finalCourt;
                    TournamentParticipant PlaySemi(int idx, int a, int b, int day, (int, int) score)
                    {
                        var vnDay = _today.AddDays(-day);
                        int slotIndex = (int)((TimeSpan.FromHours(19.5) - f.Def.Open).TotalMinutes / semiCourt.Group.SlotMinutes);
                        var slot = PastSlot(semiCourt, vnDay, slotIndex, CourtSlotStatus.Reserved);
                        var m = Match(child, idx, ps[a], ps[b], "FINISHED", slot?.Id);
                        Score(m, score);
                        var winner = score.Item1 > score.Item2 ? ps[a] : ps[b];
                        m.WinnerId = winner.Id;
                        m.FinishedAt = (slot?.EndTime ?? VietnamTime.ToUtc(vnDay, TimeSpan.FromHours(21)));
                        // 2 đội được điểm danh trận này ở bàn BTC khoảng 20 phút trước giờ đá
                        var checkInAt = (slot?.StartTime ?? m.FinishedAt.Value.AddHours(-1)).AddMinutes(-20);
                        MatchCheckIn(m, ps[a], f.Entity.Id, checkInAt, m.FinishedAt, checkInAcc?.Id ?? child.OrganizerId);
                        MatchCheckIn(m, ps[b], f.Entity.Id, checkInAt.AddMinutes(3), m.FinishedAt, checkInAcc?.Id ?? child.OrganizerId);
                        _context.MatchOfficials.Add(new MatchOfficial { Id = Guid.NewGuid(), BracketMatchId = m.Id, TournamentStaffId = _t2Referee.Id });
                        _t2Semis.Add(new MatchInfo { Match = m, P1 = ps[a], P2 = ps[b], Loser = footballTeams[score.Item1 > score.Item2 ? b : a] });
                        return winner;
                    }
                    var w1 = PlaySemi(2, 0, 1, 2, (4, 2));
                    var w2 = PlaySemi(3, 2, 3, 1, (2, 3));
                    if (finalSlot != null) finalSlot.Status = CourtSlotStatus.Reserved;
                    var final = Match(child, 1, w1, w2, "SCHEDULED", finalSlot?.Id);
                    _context.MatchOfficials.Add(new MatchOfficial { Id = Guid.NewGuid(), BracketMatchId = final.Id, TournamentStaffId = _t2Referee.Id });
                }
            }

            // ---- T3: Pickleball đang mở đăng ký (2 giải cùng đợt: đôi nam nữ theo đội, đơn mở rộng) ----
            {
                var f = F("Pickleball Thủ Đức Riverside");
                var start = VietnamTime.ToUtc(_today.AddDays(16), TimeSpan.FromHours(7));
                var deadline = VietnamTime.ToUtc(_today.AddDays(10), TimeSpan.FromHours(23));
                var name = "Giải Pickleball Thủ Đức Open " + start.Year;
                var doubles = NewTournament(f, Pickleball, name + " - Đôi nam nữ", TournamentCategoryType.PREMADE_TEAMS,
                    8, 200_000, start, start.AddHours(11), deadline, DemoSeedImages.PickleballCourt[2], TournamentTiers.Amateur, TournamentPurposes.Exchange,
                    2, 2, rulesPickleball, new[] { 2_000_000m, 1_000_000m, 500_000m });
                doubles.CreatedAt = _now.AddDays(-6);
                _t3 = doubles;
                var singles = NewTournament(f, Pickleball, name + " - Đơn mở rộng", TournamentCategoryType.SINGLES, 16, 100_000, start, start.AddHours(11), deadline,
                    DemoSeedImages.PickleballCourt[2], TournamentTiers.Amateur, TournamentPurposes.Exchange, null, null, rulesPickleball, new[] { 1_000_000m, 500_000m });
                singles.CreatedAt = doubles.CreatedAt;
                int i = 0;
                foreach (var t in teams.Where(t => t.Def.Sport == Pickleball)) Register(doubles, t.CaptainId, t.Team.Id, _now.AddDays(-5 + i++));
                foreach (var p in PickMany(PlayersIn("79"), 5)) Register(singles, p.Id, null, _now.AddDays(-4).AddHours(_rnd.Next(0, 80)));
            }

            // ---- T4: Tennis Hà Nội đang mở đăng ký ----
            {
                var f = F("Sân Tennis Tây Hồ");
                var start = VietnamTime.ToUtc(_today.AddDays(20), TimeSpan.FromHours(7));
                var child = NewTournament(f, Tennis, "Giải Tennis Tây Hồ Mùa Đông " + start.Year, TournamentCategoryType.SINGLES,
                    16, 150_000, start, start.AddDays(1).AddHours(10), start.AddDays(-5), DemoSeedImages.Trophy[2], TournamentTiers.SemiPro, TournamentPurposes.Development,
                    null, null, rulesTennis, new[] { 2_500_000m, 1_200_000m, 600_000m });
                child.CreatedAt = _now.AddDays(-8);
                foreach (var p in PickMany(PlayersIn("01").Where(p => p.Gender == "MALE").ToList(), 4)) Register(child, p.Id, null, _now.AddDays(-6).AddHours(_rnd.Next(0, 120)));
            }
        }

        // ================== Đánh giá cơ sở ==================

        private void SeedReviews()
        {
            foreach (var f in _facilities.Where(f => f.Approved))
            {
                var hosts = _played.Where(p => p.Court.Facility == f && p.Booking.Status == BookingStatus.CHECKED_IN)
                    .GroupBy(p => p.Booking.HostId).Select(g => g.First()).OrderBy(_ => _rnd.Next()).Take(2 + _rnd.Next(0, 4)).ToList();
                foreach (var sb in hosts)
                {
                    int rating = _rnd.NextDouble() < 0.6 ? 5 : _rnd.NextDouble() < 0.7 ? 4 : 3;
                    var at = sb.Slot.EndTime.AddHours(2 + _rnd.Next(0, 20));
                    bool reply = _rnd.NextDouble() < 0.5;
                    _context.FacilityReviews.Add(new FacilityReview
                    {
                        Id = Guid.NewGuid(), FacilityId = f.Entity.Id, UserId = sb.Booking.HostId, BookingId = sb.Booking.Id, CourtId = sb.Court.Entity.Id, Rating = rating,
                        Comment = rating >= 4 ? Pick(ReviewGood) : Pick(ReviewMixed), CreatedAt = at,
                        OwnerReply = reply ? (rating >= 4 ? Pick(new[] { OwnerReplies[0], OwnerReplies[2] }) : OwnerReplies[1]) : null,
                        RepliedAt = reply ? at.AddHours(5) : null
                    });
                    Count("FacilityReviews");
                }
            }
        }

        // ================== Cộng đồng ==================

        private void SeedCommunity()
        {
            var posts = new List<CommunityPost>();
            for (int i = 0; i < Posts.Length; i++)
            {
                var def = Posts[i];
                var authors = _players.Where(p => _playerSports[p.Id].Contains(def.Sport)).ToList();
                var author = authors.Count > 0 ? Pick(authors) : Pick(_players);
                var pool = DemoSeedImages.ActionPool(def.Sport);
                var post = new CommunityPost
                {
                    Id = Guid.NewGuid(), AuthorId = author.Id, Content = def.Content, SportCategoryId = _sports[def.Sport].Id,
                    MediaUrls = def.WithImage ? PickMany(pool, 1 + (_rnd.NextDouble() < 0.3 ? 1 : 0)) : new List<string>(),
                    CreatedAt = _now.AddDays(-(Posts.Length - i) * 1.3).AddHours(-_rnd.Next(0, 10))
                };
                if (def.Content.Contains("nhận suất") && _openCards.Count > 0) post.LfgCardId = _openCards.FirstOrDefault(c => c.PricePerPerson > 0)?.Id;
                if (def.Content.Contains("Giải cầu lông") && _t1 != null) post.TournamentId = _t1.Id;
                _context.CommunityPosts.Add(post);
                posts.Add(post);
            }

            foreach (var post in posts)
            {
                var commenters = PickMany(_players, 1 + _rnd.Next(0, 5), _players.Where(p => p.Id == post.AuthorId));
                PostComment? first = null;
                foreach (var c in commenters)
                {
                    var at = post.CreatedAt.AddHours(1 + _rnd.Next(0, 30));
                    if (at > _now) at = _now.AddMinutes(-_rnd.Next(5, 300));
                    var cm = new PostComment { Id = Guid.NewGuid(), PostId = post.Id, UserId = c.Id, Content = Pick(Comments), CreatedAt = at };
                    _context.PostComments.Add(cm);
                    first ??= cm;
                    Count("PostComments");
                }
                if (first != null && _rnd.NextDouble() < 0.5)
                {
                    _context.PostComments.Add(new PostComment
                    {
                        Id = Guid.NewGuid(), PostId = post.Id, UserId = post.AuthorId, ParentCommentId = first.Id, CreatedAt = first.CreatedAt.AddMinutes(20) < _now ? first.CreatedAt.AddMinutes(20) : _now,
                        Content = Pick(new[] { "Cảm ơn bạn nhé!", "Ok bạn, hẹn gặp ở sân!", "Mình inbox rồi đó." })
                    });
                    Count("PostComments");
                }
                foreach (var r in PickMany(_players, 3 + _rnd.Next(0, 13)))
                {
                    var at = post.CreatedAt.AddMinutes(10 + _rnd.Next(0, 2000));
                    _context.PostReactions.Add(new PostReaction { Id = Guid.NewGuid(), PostId = post.Id, UserId = r.Id, CreatedAt = at > _now ? _now : at });
                    Count("PostReactions");
                }
            }
            _counts["CommunityPosts"] = posts.Count;
        }

        // ================== Sản phẩm tại quầy ==================

        private void SeedProducts()
        {
            foreach (var f in _facilities.Where(f => f.Approved))
            {
                void Add(string name, string desc, decimal price, int stock, string? image) =>
                    _context.Products.Add(new Product
                    {
                        Id = Guid.NewGuid(), FacilityId = f.Entity.Id, Name = name, Description = desc, Price = price, Stock = stock, ImageUrl = image, CreatedAt = f.Entity.CreateAt.AddDays(1)
                    });
                Add("Nước suối 500ml", "Nước suối đóng chai ướp lạnh", 10_000, 200, DemoSeedImages.ProductWater[0]);
                Add("Nước điện giải", "Bổ sung khoáng chất sau khi vận động", 20_000, 100, DemoSeedImages.ProductWater[2]);
                var sports = f.Def.Courts.Select(c => c.Sport).Distinct().ToList();
                if (sports.Contains(Badminton))
                {
                    Add("Ống cầu lông 12 quả", "Cầu lông lông vũ, tốc độ 77", 280_000, 40, DemoSeedImages.ProductShuttle[0]);
                    Add("Thuê vợt cầu lông", "Giá thuê 1 vợt / ca", 30_000, 20, DemoSeedImages.ProductShuttle[1]);
                }
                if (sports.Contains(Pickleball))
                {
                    Add("Thuê bộ vợt pickleball", "2 vợt + 3 bóng, giá thuê / ca", 50_000, 15, DemoSeedImages.PickleballGear[0]);
                    Add("Bóng pickleball (hộp 3 quả)", "Bóng thi đấu ngoài trời", 90_000, 30, DemoSeedImages.PickleballGear[2]);
                }
                if (sports.Contains(Football)) Add("Bóng đá số 5", "Bóng khâu tay, dùng cho sân cỏ nhân tạo", 350_000, 10, DemoSeedImages.ProductBall[1]);
                if (sports.Contains(Tennis)) Add("Thuê vợt tennis", "Giá thuê 1 vợt / ca", 50_000, 10, DemoSeedImages.ProductTennis[0]);
                if (sports.Contains(Basketball)) Add("Bóng rổ số 7", "Bóng da PU dùng trong nhà và ngoài trời", 450_000, 8, DemoSeedImages.ProductBall[2]);
                Count("Products", 2 + sports.Count);
            }
        }

        // ================== Gói đẩy tin ==================

        private async Task SeedPromotionsAsync()
        {
            var packages = await _context.PromotionPackages.Where(p => !p.IsDeleted && p.IsActive).ToListAsync();
            void Buy(string targetType, Guid targetId, Guid ownerId, int daysAgo)
            {
                var pkg = packages.Where(p => p.TargetType == targetType).OrderByDescending(p => p.DurationDays).FirstOrDefault();
                if (pkg == null) return;
                var start = _now.AddDays(-daysAgo);
                var promo = new Promotion
                {
                    Id = Guid.NewGuid(), PackageId = pkg.Id, OwnerId = ownerId, TargetType = targetType, TargetId = targetId, Price = pkg.Price,
                    StartAt = start, EndAt = start.AddDays(pkg.DurationDays), CreatedAt = start
                };
                _context.Promotions.Add(promo);
                _ledger.Pay(ownerId, pkg.Price, "PROMOTION", promo.Id, start);
                Count("Promotions");
            }
            var f0 = _facilities.First(f => f.Def.Name == "Cầu Lông Tân Định");
            var f2 = _facilities.First(f => f.Def.Name == "Sân Bóng Mini Phú Nhuận");
            Buy("FACILITY", f0.Entity.Id, f0.OwnerId, 2);
            Buy("FACILITY", f2.Entity.Id, f2.OwnerId, 1);
            if (_t3 != null) Buy("TOURNAMENT", _t3.Id, _t3.OrganizerId, 3);
        }

        // ================== Rút tiền ==================

        private void SeedWithdrawals()
        {
            void Withdraw(Account a, decimal wanted, string status, int daysAgo, string? rejectReason = null)
            {
                var w = _ledger.W(a.Id);
                bool isPlayer = a.RoleId == RoleIds.Player;
                // Người chơi nạp thêm trước khi rút nếu số dư không đủ (tiền thưởng / hoàn tiền thường nằm sẵn trong ví)
                if (isPlayer && w.Balance < wanted + 100_000m)
                    _ledger.Deposit(a.Id, wanted, "SUCCESS", null, _now.AddDays(-daysAgo).AddHours(-3), "Nạp tiền qua PayOS", "DEMO-" + _rnd.Next(100000, 999999));
                decimal amount = Math.Min(wanted, Math.Floor(w.Balance * 0.5m / 100_000m) * 100_000m);
                if (amount < 100_000m) return;
                var at = _now.AddDays(-daysAgo);
                var req = new WithdrawalRequest
                {
                    Id = Guid.NewGuid(), UserId = a.Id, Amount = amount, Fee = isPlayer ? WithdrawalService.PlayerWithdrawalFee : 0,
                    BankName = a.BankName!, BankAccountNumber = a.BankAccountNumber!, BankAccountHolder = a.BankAccountHolder!, Status = status, CreatedAt = at
                };
                _context.WithdrawalRequests.Add(req);
                _ledger.Hold(a.Id, amount, "WITHDRAW_HOLD", req.Id, at);
                if (status == WithdrawalService.Completed)
                {
                    req.ProcessedById = _admin.Id; req.ProcessedAt = at.AddHours(6); req.BankTransactionRef = "FT" + _rnd.Next(10000000, 99999999);
                    _ledger.Release(a.Id, amount - req.Fee, "WITHDRAWN", req.Id, req.ProcessedAt.Value, $"Mã giao dịch ngân hàng: {req.BankTransactionRef}");
                    _ledger.Release(a.Id, req.Fee, WithdrawalService.FeeStatus, req.Id, req.ProcessedAt.Value);
                }
                else if (status == WithdrawalService.Rejected)
                {
                    req.ProcessedById = _admin.Id; req.ProcessedAt = at.AddHours(4); req.RejectReason = rejectReason;
                    _ledger.Unhold(a.Id, amount, "WITHDRAW_REJECTED", req.Id, req.ProcessedAt.Value);
                }
                Count("WithdrawalRequests");
            }
            Withdraw(_owners[0], 5_000_000, WithdrawalService.Completed, 9);
            Withdraw(_owners[2], 3_000_000, WithdrawalService.Pending, 1);
            Withdraw(_owners[1], 2_000_000, WithdrawalService.Completed, 4);
            Withdraw(_players[0], 500_000, WithdrawalService.Completed, 6);
            Withdraw(_players[1], 300_000, WithdrawalService.Rejected, 3, "Tên chủ tài khoản không khớp với họ tên trên SportNexus");
            Withdraw(_players[22], 400_000, WithdrawalService.Pending, 0);
        }

        // ================== Khiếu nại ==================

        private void SeedReports()
        {
            void Add(SystemReport r) { _context.SystemReports.Add(r); Count("SystemReports"); }

            // Khiếu nại cơ sở: chủ sân đã phản hồi, chờ Admin xử lý
            var fb = _played.FirstOrDefault(p => p.Court.Facility.Def.Name == "Sân Bóng Gò Vấp Arena" && p.Slot.StartTime > _now.AddDays(-6));
            if (fb != null)
                Add(new SystemReport
                {
                    Id = Guid.NewGuid(), ReporterId = fb.Booking.HostId, TargetType = ReportTargetType.FACILITY, FacilityId = fb.Court.Facility.Entity.Id,
                    Reason = "OWNER_BAD_ATTITUDE", Description = "Nhân viên trực sân nói chuyện thiếu tôn trọng khi đội mình hỏi mượn thêm bóng, còn tắt đèn sân sớm 5 phút.",
                    Status = ReportStatus.OWNER_RESPONDED, CreatedAt = fb.Slot.EndTime.AddHours(1),
                    OwnerResponse = "Sân xin lỗi về thái độ của nhân viên. Sân đã nhắc nhở nhân viên và sẽ tặng đội bạn 1 giờ đá miễn phí lần sau.",
                    OwnerRespondedAt = fb.Slot.EndTime.AddHours(8), UpdatedAt = fb.Slot.EndTime.AddHours(8)
                });

            // Khiếu nại đơn đặt sân cũ: Admin đã xử lý, không hoàn tiền
            var old = _played.FirstOrDefault(p => p.Court.Group.Sport == Badminton && p.Slot.StartTime < _now.AddDays(-20) && p.Booking.SettledAt != null);
            if (old != null)
                Add(new SystemReport
                {
                    Id = Guid.NewGuid(), ReporterId = old.Booking.HostId, TargetType = ReportTargetType.BOOKING, BookingId = old.Booking.Id, FacilityId = old.Court.Facility.Entity.Id,
                    Reason = "POOR_COURT_CONDITION", Description = "Thảm sân bị bong mép ở góc lưới, dễ trượt chân.", RequestedRefundPercentage = 30,
                    Status = ReportStatus.RESOLVED_NO_REFUND, CreatedAt = old.Slot.EndTime.AddHours(2),
                    OwnerResponse = "Sân đã dán lại thảm ngay trong tối hôm đó, các ca sau không còn tình trạng này.", OwnerRespondedAt = old.Slot.EndTime.AddHours(10),
                    AdminNote = "Chủ sân đã khắc phục kịp thời, lỗi không ảnh hưởng nghiêm trọng tới trận đấu. Không hoàn tiền.", ResolvedByAdminId = _admin.Id,
                    ResolvedAt = old.Slot.EndTime.AddDays(1), AppliedRefundPercentage = 0, UpdatedAt = old.Slot.EndTime.AddDays(1)
                });

            // Báo cáo người chơi bỏ kèo: chờ Admin xử lý
            var lfgPlayer = _players[5];
            Add(new SystemReport
            {
                Id = Guid.NewGuid(), ReporterId = _players[3].Id, TargetType = ReportTargetType.USER, TargetUserId = lfgPlayer.Id, Reason = "NO_SHOW_LFG",
                Description = "Bạn này nhận suất kèo nhưng không đến, nhắn tin cũng không trả lời khiến đội thiếu người.", Status = ReportStatus.PENDING, CreatedAt = _now.AddHours(-20)
            });

            // Báo cáo bài viết: Admin bác (bài không vi phạm)
            var post = _context.ChangeTracker.Entries<CommunityPost>().Select(e => e.Entity).FirstOrDefault(p => p.Content.Contains("bán lại vợt"));
            if (post != null)
                Add(new SystemReport
                {
                    Id = Guid.NewGuid(), ReporterId = _players[8].Id, TargetType = ReportTargetType.COMMUNITY_POST, TargetObjectId = post.Id, Reason = "SPAM_OR_INAPPROPRIATE_POST",
                    Description = "Bài viết mua bán, không liên quan tới thể thao cộng đồng.", Status = ReportStatus.REJECTED, CreatedAt = post.CreatedAt.AddHours(3),
                    AdminNote = "Bài rao vặt dụng cụ thể thao được phép đăng trong cộng đồng.", ResolvedByAdminId = _admin.Id, ResolvedAt = post.CreatedAt.AddDays(1)
                });

            // Khiếu nại kết quả trận (giải bóng đá đang diễn ra)
            if (_t2Child != null && _t2Semis.Count == 2 && _t2Referee != null)
            {
                var s1 = _t2Semis[0];
                var r1 = s1.Loser!.Members[1 % s1.Loser.Members.Count];
                var created1 = s1.Match.FinishedAt!.Value.AddMinutes(8);
                Add(new SystemReport
                {
                    Id = Guid.NewGuid(), ReporterId = r1, TargetType = ReportTargetType.MATCH, TargetObjectId = s1.Match.Id, FacilityId = _t2Child.FacilityId,
                    Reason = "WRONG_MATCH_RESULT", Description = "Bàn thắng thứ 4 của đối thủ có dấu hiệu việt vị và bóng đã ra ngoài biên trước đó, đề nghị xem lại kết quả.",
                    Status = ReportStatus.OWNER_RESPONDED, CreatedAt = created1,
                    RefereeNote = "Tình huống bàn thắng thứ 4: bóng chưa ra hết đường biên, sân 5 người không áp dụng luật việt vị. Giữ nguyên kết quả.",
                    RefereeSubmittedAt = created1.AddHours(2), RefereeUserId = _t2Referee.AccountId,
                    OrganizerDecisionNote = "Căn cứ biên bản trọng tài, BTC giữ nguyên kết quả 4-2.", OrganizerDecidedAt = created1.AddHours(5),
                    IsEscalatedToAdmin = true, EscalatedReason = "Đội mình có video quay lại tình huống, mong Admin xem xét khách quan.", EscalatedAt = created1.AddHours(9),
                    UpdatedAt = created1.AddHours(9)
                });

                var s2 = _t2Semis[1];
                var r2 = s2.Loser!.Members[0];
                var created2 = s2.Match.FinishedAt!.Value.AddMinutes(5);
                Add(new SystemReport
                {
                    Id = Guid.NewGuid(), ReporterId = r2, TargetType = ReportTargetType.MATCH, TargetObjectId = s2.Match.Id, FacilityId = _t2Child.FacilityId,
                    Reason = "MATCH_MISCONDUCT", Description = "Cầu thủ số 7 đội bạn có hành vi phạm lỗi thô bạo nhưng không bị thẻ, ảnh hưởng tới kết quả trận.",
                    Status = ReportStatus.PENDING, CreatedAt = created2,
                    RefereeNote = "Xác nhận có 1 pha phạm lỗi nguy hiểm ở phút 32, trọng tài đã thổi phạt và nhắc nhở. Không đủ mức thẻ đỏ.",
                    RefereeSubmittedAt = created2.AddHours(1), RefereeUserId = _t2Referee.AccountId, UpdatedAt = created2.AddHours(1)
                });
            }
        }

        // ================== Thông báo ==================

        private void SeedNotifications()
        {
            void N(Guid user, string type, string title, string body, string? refType, Guid? refId, DateTimeOffset at, bool read)
            {
                if (at > _now) at = _now.AddMinutes(-1);
                _context.NotificationLogs.Add(new NotificationLog
                {
                    Id = Guid.NewGuid(), UserId = user, Type = type, Title = title, Body = body, ReferenceType = refType, ReferenceId = refId,
                    CreatedAt = at, IsRead = read, ReadAt = read ? at.AddMinutes(30) : null
                });
                Count("NotificationLogs");
            }
            foreach (var p in _players)
                N(p.Id, NotificationTypes.System, "Chào mừng bạn đến với SportNexus!", "Hoàn tất hồ sơ, đặt sân và tìm kèo phù hợp với trình độ của bạn ngay hôm nay.", null, null, p.CreateAt.AddMinutes(1), true);
            foreach (var sb in _upcoming)
            {
                var vn = VietnamTime.Format(sb.Slot.StartTime);
                N(sb.Booking.HostId, NotificationTypes.Booking, "Đặt sân thành công", $"Bạn đã đặt {sb.Court.Entity.Name} tại {sb.Court.Facility.Def.Name} lúc {vn}.",
                    NotificationReferenceTypes.Booking, sb.Booking.Id, sb.Booking.CreatedAt.AddMinutes(1), _rnd.NextDouble() < 0.6);
                N(sb.Court.Facility.OwnerId, NotificationTypes.Booking, "Có đơn đặt sân mới", $"{_players.First(p => p.Id == sb.Booking.HostId).FullName} đã đặt {sb.Court.Entity.Name} lúc {vn}.",
                    NotificationReferenceTypes.Booking, sb.Booking.Id, sb.Booking.CreatedAt.AddMinutes(1), _rnd.NextDouble() < 0.5);
            }
            foreach (var card in _openCards)
                N(card.HostId, NotificationTypes.Lfg, "Có người nhận suất kèo", $"Kèo của bạn còn {card.SlotsNeeded} suất trống.", NotificationReferenceTypes.LfgCard, card.Id, _now.AddHours(-3), false);
            foreach (var t in _context.ChangeTracker.Entries<TournamentParticipant>().Select(e => e.Entity).ToList())
            {
                var tour = _context.ChangeTracker.Entries<Tournament>().Select(e => e.Entity).First(x => x.Id == t.TournamentId);
                if (tour.Status != TournamentStatus.OPEN || t.UserId == null) continue;
                N(t.UserId.Value, NotificationTypes.Tournament, "Đăng ký giải thành công", $"Bạn đã đăng ký bảng \"{tour.Name}\". Lệ phí {tour.EntryFee:N0}đ đang được tạm giữ tới khi giải kết thúc.",
                    NotificationReferenceTypes.Tournament, tour.Id, _now.AddDays(-3), _rnd.NextDouble() < 0.5);
            }
            foreach (var o in _owners)
                N(o.Id, NotificationTypes.System, "Mẹo cho chủ sân", "Cài đặt đợt giá đặc biệt (Lễ, Tết, khuyến mãi) trong mục Quản lý giá để tự động áp dụng cho các ca sân.", null, null, _now.AddDays(-2), false);
        }
    }
}
