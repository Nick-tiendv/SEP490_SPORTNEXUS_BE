using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Repositories.Repository;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    public class TournamentService : ITournamentService
    {
        private readonly ApplicationDbContext _context;
        private readonly ITournamentRepository _tourRepo;
        private readonly IBracketMatchRepository _bracketRepo;
        private readonly IWalletRepository _walletRepo;
        private readonly INotificationService _notificationService;

        public TournamentService(
            ApplicationDbContext context,
            ITournamentRepository tourRepo,
            IBracketMatchRepository bracketRepo,
            IWalletRepository walletRepo,
            INotificationService notificationService)
        {
            _notificationService = notificationService;
            _context = context;
            _tourRepo = tourRepo;
            _bracketRepo = bracketRepo;
            _walletRepo = walletRepo;
        }

        #region Helpers

        /// <summary>Người dùng thật đứng sau các suất thi đấu: VĐV đơn hoặc toàn bộ thành viên (kể cả đội trưởng) của đội</summary>
        private async Task<List<Guid>> GetParticipantUserIdsAsync(IEnumerable<Guid> participantIds)
        {
            var ids = participantIds.Distinct().ToList();
            var rows = await _context.TournamentParticipants.AsNoTracking()
                .Where(p => ids.Contains(p.Id) && !p.IsDeleted)
                .Select(p => new
                {
                    p.UserId,
                    CaptainId = p.Team != null ? (Guid?)p.Team.CreatedById : null,
                    Members = p.Team != null ? p.Team.Members.Where(m => !m.IsDeleted).Select(m => m.AccountId).ToList() : new List<Guid>()
                })
                .ToListAsync();
            return rows.SelectMany(r => r.Members.Append(r.UserId ?? Guid.Empty).Append(r.CaptainId ?? Guid.Empty))
                .Where(id => id != Guid.Empty)
                .Distinct()
                .ToList();
        }

        /// <summary>Thông báo nhóm TOURNAMENT trỏ tới giải; lỗi gửi không làm hỏng nghiệp vụ</summary>
        private async Task NotifyTournamentAsync(IEnumerable<Guid> userIds, string title, string body, Guid tournamentId)
        {
            foreach (var userId in userIds.Distinct())
            {
                try
                {
                    await _notificationService.SendAndLogNotificationAsync(userId, title, body, NotificationTypes.Tournament, NotificationReferenceTypes.Tournament, tournamentId);
                }
                catch
                {
                    // Thông báo là phụ
                }
            }
        }

        private static string GetCategoryTypeName(TournamentCategoryType type) => type switch
        {
            TournamentCategoryType.SINGLES => "─Éß║Ñu ─æ╞ín (C├í nh├ón)",
            TournamentCategoryType.PREMADE_TEAMS => "─Éß║Ñu ─æß╗Öi / ─É├┤i cß╗æ ─æß╗ïnh",
            TournamentCategoryType.RANDOM_DOUBLES => "─Éß║Ñu ─æ├┤i bß╗æc th─âm ngß║½u nhi├¬n",
            _ => type.ToString()
        };

        private static string GetRegistrationGuide(TournamentCategoryType type) => type switch
        {
            TournamentCategoryType.SINGLES => "─É─âng k├╜ c├í nh├ón (kh├┤ng cß║ºn chß╗ìn ─æß╗Öi)",
            TournamentCategoryType.PREMADE_TEAMS => "Bß║»t buß╗Öc ─æ─âng k├╜ theo ─Éß╗Öi (cß║ºn truyß╗ün teamId cß╗ºa ─æß╗Öi bß║ín)",
            TournamentCategoryType.RANDOM_DOUBLES => "─É─âng k├╜ c├í nh├ón, Ban tß╗ò chß╗⌐c sß║╜ bß╗æc th─âm chia cß║╖p ngß║½u nhi├¬n khi chß╗æt danh s├ích",
            _ => ""
        };

        #endregion

        #region CourtOwner Flow

        public async Task<ApiResponse<object?>> CreateTournamentAsync(Guid ownerId, CreateTournamentRequest request)
        {
            // Validate facility existence and ownership
            var facility = await _context.Facilities.FirstOrDefaultAsync(f => f.Id == request.FacilityId && !f.IsDeleted);
            if (facility == null)
            {
                return new ApiResponse<object?> { StatusCode = 404, Message = "C╞í sß╗ƒ thß╗â thao kh├┤ng tß╗ôn tß║íi." };
            }

            if (facility.OwnerId != ownerId)
            {
                return new ApiResponse<object?> { StatusCode = 403, Message = "Bß║ín kh├┤ng c├│ quyß╗ün tß║ío giß║úi ─æß║Ñu cho c╞í sß╗ƒ n├áy." };
            }

            // Cơ sở chưa được duyệt hoặc đang bị khóa thì không được tổ chức giải
            if (facility.ApprovalStatus != FacilityApprovalStatuses.Approved || facility.IsLocked)
            {
                return new ApiResponse<object?> { StatusCode = 400, Message = facility.IsLocked ? "Cơ sở đang bị khóa, không thể tạo giải đấu." : "Cơ sở chưa được Quản trị viên duyệt, không thể tạo giải đấu." };
            }

            if (request.Children == null || !request.Children.Any())
            {
                return new ApiResponse<object?> { StatusCode = 400, Message = "Giß║úi ─æß║Ñu cß║ºn ├¡t nhß║Ñt mß╗Öt bß║úng ─æß║Ñu con (hß║íng mß╗Ñc thi ─æß║Ñu)." };
            }

            foreach (var child in request.Children)
            {
                if (child.MaxParticipants < 2)
                {
                    return new ApiResponse<object?> { StatusCode = 400, Message = $"Bß║úng ─æß║Ñu '{child.Name}' phß║úi c├│ sß╗æ l╞░ß╗úng ng╞░ß╗¥i/─æß╗Öi tham gia tß╗æi ─æa tß╗½ 2 trß╗ƒ l├¬n." };
                }
            }

            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var parentId = Guid.NewGuid();
                var parent = new Tournament
                {
                    Id = parentId,
                    FacilityId = request.FacilityId,
                    CategoryId = request.CategoryId,
                    Name = request.Name,
                    CategoryType = TournamentCategoryType.SINGLES, // Dummy for parent wrapper
                    MaxParticipants = 0,
                    Status = TournamentStatus.OPEN
                };
                _context.Tournaments.Add(parent);

                foreach (var childDto in request.Children)
                {
                    var childId = Guid.NewGuid();
                    var child = new Tournament
                    {
                        Id = childId,
                        ParentTournamentId = parentId,
                        FacilityId = request.FacilityId,
                        CategoryId = request.CategoryId,
                        Name = childDto.Name,
                        CategoryType = childDto.CategoryType,
                        MaxParticipants = childDto.MaxParticipants,
                        EntryFee = childDto.EntryFee,
                        Status = TournamentStatus.OPEN
                    };
                    _context.Tournaments.Add(child);

                    if (childDto.Prizes != null)
                    {
                        foreach (var p in childDto.Prizes)
                        {
                            _context.TournamentPrizes.Add(new TournamentPrize
                            {
                                Id = Guid.NewGuid(),
                                TournamentId = childId,
                                Position = p.Position,
                                RewardAmount = p.RewardAmount
                            });
                        }
                    }
                }

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return new ApiResponse<object?>
                {
                    StatusCode = 201,
                    Message = "Tß║ío Giß║úi ─æß║Ñu th├ánh c├┤ng.",
                    Data = new { parentId }
                };
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                return new ApiResponse<object?> { StatusCode = 500, Message = ex.Message };
            }
        }

        public async Task<ApiResponse<object?>> GetMyTournamentsAsync(Guid ownerId)
        {
            try
            {
                var ownerFacilityIds = await _context.Facilities
                    .Where(f => f.OwnerId == ownerId && !f.IsDeleted)
                    .Select(f => f.Id)
                    .ToListAsync();

                if (!ownerFacilityIds.Any())
                {
                    return new ApiResponse<object?> { StatusCode = 200, Message = "Success", Data = new List<MyTournamentOwnerResponse>() };
                }

                var parents = await _context.Tournaments
                    .Include(t => t.Facility)
                    .Where(t => ownerFacilityIds.Contains(t.FacilityId) && !t.ParentTournamentId.HasValue && !t.IsDeleted)
                    .OrderByDescending(t => t.Id)
                    .ToListAsync();

                var parentIds = parents.Select(p => p.Id).ToList();

                var children = await _context.Tournaments
                    .Include(t => t.Prizes.Where(pr => !pr.IsDeleted))
                    .Where(t => t.ParentTournamentId.HasValue && parentIds.Contains(t.ParentTournamentId.Value) && !t.IsDeleted)
                    .ToListAsync();

                var childIds = children.Select(c => c.Id).ToList();
                var participantCounts = await _context.TournamentParticipants
                    .Where(p => childIds.Contains(p.TournamentId) && !p.IsDeleted)
                    .GroupBy(p => p.TournamentId)
                    .Select(g => new { TournamentId = g.Key, Count = g.Count() })
                    .ToDictionaryAsync(x => x.TournamentId, x => x.Count);

                var categoryIds = parents.Select(p => p.CategoryId).Distinct().ToList();
                var categories = await _context.SportCategories
                    .Where(c => categoryIds.Contains(c.Id))
                    .ToDictionaryAsync(c => c.Id, c => c.Name);

                var result = parents.Select(parent =>
                {
                    var parentChildren = children.Where(c => c.ParentTournamentId == parent.Id).ToList();
                    var childDtos = parentChildren.Select(c => new TournamentChildResponse
                    {
                        Id = c.Id,
                        Name = c.Name,
                        CategoryType = c.CategoryType.ToString(),
                        CategoryTypeName = GetCategoryTypeName(c.CategoryType),
                        RegistrationGuide = GetRegistrationGuide(c.CategoryType),
                        Format = c.Format,
                        MaxParticipants = c.MaxParticipants,
                        CurrentParticipants = participantCounts.GetValueOrDefault(c.Id, 0),
                        EntryFee = c.EntryFee,
                        Status = c.Status.ToString(),
                        Prizes = c.Prizes.Select(pr => new TournamentPrizeResponse
                        {
                            Id = pr.Id,
                            Position = pr.Position,
                            RewardAmount = pr.RewardAmount
                        }).ToList()
                    }).ToList();

                    return new MyTournamentOwnerResponse
                    {
                        Id = parent.Id,
                        Name = parent.Name,
                        Status = parent.Status.ToString(),
                        FacilityId = parent.FacilityId,
                        FacilityName = parent.Facility?.Name ?? "",
                        CategoryId = parent.CategoryId,
                        CategoryName = categories.GetValueOrDefault(parent.CategoryId),
                        TotalChildren = childDtos.Count,
                        TotalParticipants = childDtos.Sum(c => c.CurrentParticipants),
                        Children = childDtos
                    };
                }).ToList();

                return new ApiResponse<object?> { StatusCode = 200, Message = "Success", Data = result };
            }
            catch (Exception ex)
            {
                return new ApiResponse<object?> { StatusCode = 500, Message = ex.Message };
            }
        }

        public async Task<ApiResponse<object?>> ExecuteRandomPairingAsync(Guid tournamentId, Guid ownerId, bool isAdmin = false)
        {
            var tour = await _context.Tournaments
                .Include(t => t.Facility)
                .FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);

            if (tour == null)
                return new ApiResponse<object?> { StatusCode = 404, Message = "Giß║úi ─æß║Ñu kh├┤ng tß╗ôn tß║íi." };

            if (tour.Facility.OwnerId != ownerId && !isAdmin)
                return new ApiResponse<object?> { StatusCode = 403, Message = "Bß║ín kh├┤ng c├│ quyß╗ün thao t├íc tr├¬n giß║úi ─æß║Ñu cß╗ºa c╞í sß╗ƒ n├áy." };

            if (tour.Status != TournamentStatus.OPEN)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Giß║úi ─æß║Ñu kh├┤ng ß╗ƒ trß║íng th├íi mß╗ƒ ─æ─âng k├╜." };

            if (tour.CategoryType != TournamentCategoryType.RANDOM_DOUBLES)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Bß║úng ─æß║Ñu n├áy kh├┤ng phß║úi thß╗â thß╗⌐c gh├⌐p ─æ├┤i ngß║½u nhi├¬n (RANDOM_DOUBLES)." };

            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var players = await _context.TournamentParticipants
                    .Include(p => p.User)
                    .Where(p => p.TournamentId == tournamentId && !p.TeamId.HasValue && !p.IsDeleted)
                    .ToListAsync();

                if (players.Count < 2)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Cß║ºn tß╗æi thiß╗âu 2 ng╞░ß╗¥i ch╞íi ─æß╗â gh├⌐p ─æ├┤i." };

                if (players.Count % 2 != 0)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Sß╗æ l╞░ß╗úng ng╞░ß╗¥i ch╞íi lß║╗, kh├┤ng thß╗â gh├⌐p ─æ├┤i ho├án hß║úo." };

                // Shuffle ngß║½u nhi├¬n
                var random = new Random();
                players = players.OrderBy(_ => random.Next()).ToList();

                for (int i = 0; i < players.Count; i += 2)
                {
                    var p1 = players[i];
                    var p2 = players[i + 1];

                    var p1Name = p1.User?.FullName ?? "V─ÉV 1";
                    var p2Name = p2.User?.FullName ?? "V─ÉV 2";

                    // Tß║ío Team mß╗¢i ─æß║íi diß╗çn cho cß║╖p ─æ├┤i
                    var team = new Team
                    {
                        Id = Guid.NewGuid(),
                        Name = $"Cß║╖p ─æ├┤i: {p1Name} & {p2Name}",
                        CreatedById = p1.UserId!.Value,
                        CreateAt = DateTimeOffset.UtcNow
                    };
                    _context.Teams.Add(team);

                    // Th├¬m cß║ú hai V─ÉV v├áo danh s├ích th├ánh vi├¬n cß╗ºa Team
                    _context.TeamMembers.Add(new TeamMember
                    {
                        Id = Guid.NewGuid(),
                        TeamId = team.Id,
                        AccountId = p1.UserId!.Value,
                        JoinedAt = DateTimeOffset.UtcNow
                    });

                    _context.TeamMembers.Add(new TeamMember
                    {
                        Id = Guid.NewGuid(),
                        TeamId = team.Id,
                        AccountId = p2.UserId!.Value,
                        JoinedAt = DateTimeOffset.UtcNow
                    });

                    // Cß║¡p nhß║¡t TeamId cho cß║ú hai TournamentParticipant p1 v├á p2 (giß╗» nguy├¬n m├ú v├⌐ v├á trß║íng th├íi)
                    p1.TeamId = team.Id;
                    p2.TeamId = team.Id;
                    _context.TournamentParticipants.Update(p1);
                    _context.TournamentParticipants.Update(p2);
                }

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return new ApiResponse<object?> { StatusCode = 200, Message = "Bß╗æc th─âm gh├⌐p ─æ├┤i ngß║½u nhi├¬n ho├án tß║Ñt. C├íc ─æß╗Öi thi ─æß║Ñu ─æ├ú ─æ╞░ß╗úc tß║ío th├ánh c├┤ng." };
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                return new ApiResponse<object?> { StatusCode = 500, Message = ex.Message };
            }
        }

        public async Task<ApiResponse<object?>> GenerateBracketAsync(Guid tournamentId, Guid ownerId, bool isAdmin = false)
        {
            var tour = await _context.Tournaments
                .Include(t => t.Facility)
                .FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);

            if (tour == null)
                return new ApiResponse<object?> { StatusCode = 404, Message = "Giß║úi ─æß║Ñu kh├┤ng tß╗ôn tß║íi." };

            if (tour.Facility.OwnerId != ownerId && !isAdmin)
                return new ApiResponse<object?> { StatusCode = 403, Message = "Bß║ín kh├┤ng c├│ quyß╗ün thao t├íc tr├¬n giß║úi ─æß║Ñu cß╗ºa c╞í sß╗ƒ n├áy." };

            if (tour.Status != TournamentStatus.OPEN)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Giß║úi ─æß║Ñu kh├┤ng ß╗ƒ trß║íng th├íi mß╗ƒ ─æ─âng k├╜ (─æ├ú chß╗æt nh├ính hoß║╖c kß║┐t th├║c)." };

            var existingMatches = await _context.BracketMatches.AnyAsync(m => m.TournamentId == tournamentId);
            if (existingMatches)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Giß║úi ─æß║Ñu n├áy ─æ├ú sinh s╞í ─æß╗ô nh├ính ─æß║Ñu tr╞░ß╗¢c ─æ├│." };

            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var participants = await _context.TournamentParticipants
                    .Where(p => p.TournamentId == tournamentId && !p.IsDeleted)
                    .ToListAsync();

                // Gom nh├│m theo TeamId (nß║┐u l├á giß║úi ─æß║Ñu ─æß╗Öi/─æ├┤i) hoß║╖c theo ParticipantId (nß║┐u ─æß║Ñu ─æ╞ín)
                var distinctCompetitors = participants
                    .GroupBy(p => p.TeamId.HasValue ? p.TeamId.Value : p.Id)
                    .Select(g => g.First())
                    .ToList();

                if (distinctCompetitors.Count < 2)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Kh├┤ng ─æß╗º sß╗æ l╞░ß╗úng V─ÉV / ─æß╗Öi ─æß╗â xß║┐p lß╗ïch thi ─æß║Ñu (tß╗æi thiß╗âu 2)." };

                int numTeams = distinctCompetitors.Count;
                int totalMatches = numTeams - 1;

                var matches = new List<BracketMatch>();
                // Create empty matches for future rounds
                for (int i = 1; i <= totalMatches - (numTeams / 2); i++)
                {
                    matches.Add(new BracketMatch
                    {
                        Id = Guid.NewGuid(),
                        TournamentId = tournamentId,
                        MatchIndex = i,
                        RoundName = $"Round {i}",
                        Status = "PENDING"
                    });
                }

                // Create first round matches and assign teams
                int firstRoundStartIndex = totalMatches - (numTeams / 2) + 1;
                int pIndex = 0;
                for (int i = firstRoundStartIndex; i <= totalMatches; i++)
                {
                    matches.Add(new BracketMatch
                    {
                        Id = Guid.NewGuid(),
                        TournamentId = tournamentId,
                        MatchIndex = i,
                        RoundName = "First Round",
                        Participant1Id = distinctCompetitors[pIndex].Id,
                        Participant2Id = distinctCompetitors[pIndex + 1].Id,
                        Status = "SCHEDULED"
                    });
                    pIndex += 2;
                }

                _context.BracketMatches.AddRange(matches);

                // Chß╗æt sß╗ò: Cß║¡p nhß║¡t trß║íng th├íi giß║úi ─æß║Ñu sang IN_PROGRESS ─æß╗â chß║╖n ng╞░ß╗¥i ch╞íi nß╗Öp tiß╗ün ─æ─âng k├╜ tiß║┐p
                tour.Status = TournamentStatus.IN_PROGRESS;
                _context.Tournaments.Update(tour);

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                await NotifyTournamentAsync(await GetParticipantUserIdsAsync(participants.Select(p => p.Id)), "Giải đấu đã bắt đầu",
                    $"{tour.Name} đã chốt danh sách và có sơ đồ thi đấu. Hãy xem lịch thi đấu của bạn.", tour.Id);

                return new ApiResponse<object?>
                {
                    StatusCode = 200,
                    Message = $"Chß╗æt sß╗ò v├á sinh nh├ính ─æß║Ñu th├ánh c├┤ng vß╗¢i {matches.Count} trß║¡n ─æß║Ñu ({numTeams} ─æß║Ñu thß╗º/─æß╗Öi). Trß║íng th├íi giß║úi ─æß║Ñu chuyß╗ân sang IN_PROGRESS."
                };
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                return new ApiResponse<object?> { StatusCode = 500, Message = ex.Message };
            }
        }

        public async Task<ApiResponse<object?>> AddParticipantAsync(Guid ownerId, Guid tournamentId, AddTournamentParticipantRequest request, bool isAdmin = false)
        {
            var tour = await _context.Tournaments
                .Include(t => t.Facility)
                .FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);

            if (tour == null)
                return new ApiResponse<object?> { StatusCode = 404, Message = "Bß║úng ─æß║Ñu kh├┤ng tß╗ôn tß║íi." };

            if (tour.Facility.OwnerId != ownerId && !isAdmin)
                return new ApiResponse<object?> { StatusCode = 403, Message = "Bß║ín kh├┤ng c├│ quyß╗ün quß║ún l├╜ giß║úi ─æß║Ñu cß╗ºa c╞í sß╗ƒ n├áy." };

            if (tour.Status != TournamentStatus.OPEN)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Bß║úng ─æß║Ñu kh├┤ng ß╗ƒ trß║íng th├íi mß╗ƒ ─æ─âng k├╜." };

            if (!tour.ParentTournamentId.HasValue)
            {
                var hasChildren = await _context.Tournaments.AnyAsync(t => t.ParentTournamentId == tournamentId && !t.IsDeleted);
                if (hasChildren)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Vui l├▓ng th├¬m vß║¡n ─æß╗Öng vi├¬n v├áo bß║úng ─æß║Ñu con cß╗Ñ thß╗â." };
            }

            if (tour.CategoryType == TournamentCategoryType.PREMADE_TEAMS)
            {
                if (!request.TeamId.HasValue)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Vui l├▓ng chß╗ìn ─Éß╗Öi (teamId) ─æß╗â th├¬m v├áo bß║úng ─æß║Ñu thß╗â thß╗⌐c ─æß╗Öi/─æ├┤i cß╗æ ─æß╗ïnh." };

                var team = await _context.Teams
                    .Include(t => t.Members).ThenInclude(m => m.Account)
                    .FirstOrDefaultAsync(t => t.Id == request.TeamId.Value && !t.IsDeleted);

                if (team == null)
                    return new ApiResponse<object?> { StatusCode = 404, Message = "─Éß╗Öi thi ─æß║Ñu kh├┤ng tß╗ôn tß║íi." };

                if (team.IsLocked)
                    return new ApiResponse<object?> { StatusCode = 403, Message = $"Đội '{team.Name}' đang bị Quản trị viên khóa, không thể thêm vào giải đấu." };

                var teamAlreadyJoined = await _context.TournamentParticipants
                    .AnyAsync(p => p.TournamentId == tournamentId && p.TeamId == team.Id && !p.IsDeleted);

                if (teamAlreadyJoined)
                    return new ApiResponse<object?> { StatusCode = 400, Message = $"─Éß╗Öi '{team.Name}' ─æ├ú c├│ trong danh s├ích bß║úng ─æß║Ñu n├áy." };

                var memberIds = team.Members.Where(m => !m.IsDeleted).Select(m => m.AccountId).ToList();
                if (!memberIds.Contains(team.CreatedById)) memberIds.Insert(0, team.CreatedById);
                memberIds = memberIds.Distinct().ToList();

                var addedParticipants = new List<TournamentParticipant>();
                foreach (var mId in memberIds)
                {
                    var pId = Guid.NewGuid();
                    var p = new TournamentParticipant
                    {
                        Id = pId,
                        TournamentId = tournamentId,
                        UserId = mId,
                        TeamId = team.Id,
                        PaymentStatus = PaymentStatus.PAID,
                        QrCode = $"TOURNAMENT:{tournamentId}:{pId}:{mId}",
                        IsCheckedIn = false,
                        IsDeleted = false
                    };
                    _context.TournamentParticipants.Add(p);
                    addedParticipants.Add(p);
                }

                await _context.SaveChangesAsync();

                return new ApiResponse<object?>
                {
                    StatusCode = 200,
                    Message = $"Th├¬m ─æß╗Öi '{team.Name}' vß╗¢i {addedParticipants.Count} th├ánh vi├¬n v├áo bß║úng ─æß║Ñu th├ánh c├┤ng.",
                    Data = new
                    {
                        teamId = team.Id,
                        teamName = team.Name,
                        totalMembers = addedParticipants.Count
                    }
                };
            }
            else
            {
                Account? user = null;
                if (request.UserId.HasValue)
                {
                    user = await _context.Accounts.FirstOrDefaultAsync(a => a.Id == request.UserId.Value && !a.IsDeleted);
                }
                else if (!string.IsNullOrEmpty(request.Phone))
                {
                    user = await _context.Accounts.FirstOrDefaultAsync(a => a.Phone == request.Phone && !a.IsDeleted);
                }

                if (user == null)
                    return new ApiResponse<object?> { StatusCode = 404, Message = "Kh├┤ng t├¼m thß║Ñy th├┤ng tin vß║¡n ─æß╗Öng vi├¬n (vui l├▓ng cung cß║Ñp userId hoß║╖c phone hß╗úp lß╗ç)." };

                var alreadyJoined = await _context.TournamentParticipants
                    .AnyAsync(p => p.TournamentId == tournamentId && p.UserId == user.Id && !p.IsDeleted);

                if (alreadyJoined)
                    return new ApiResponse<object?> { StatusCode = 400, Message = $"Vß║¡n ─æß╗Öng vi├¬n '{user.FullName}' ─æ├ú c├│ trong danh s├ích bß║úng ─æß║Ñu n├áy." };

                var pId = Guid.NewGuid();
                var participant = new TournamentParticipant
                {
                    Id = pId,
                    TournamentId = tournamentId,
                    UserId = user.Id,
                    TeamId = null,
                    PaymentStatus = PaymentStatus.PAID,
                    QrCode = $"TOURNAMENT:{tournamentId}:{pId}:{user.Id}",
                    IsCheckedIn = false,
                    IsDeleted = false
                };
                _context.TournamentParticipants.Add(participant);

                await _context.SaveChangesAsync();

                return new ApiResponse<object?>
                {
                    StatusCode = 200,
                    Message = $"Th├¬m vß║¡n ─æß╗Öng vi├¬n '{user.FullName}' v├áo bß║úng ─æß║Ñu th├ánh c├┤ng.",
                    Data = new
                    {
                        participantId = pId,
                        userId = user.Id,
                        fullName = user.FullName,
                        phone = user.Phone
                    }
                };
            }
        }

        public async Task<ApiResponse<object?>> RemoveParticipantAsync(Guid ownerId, Guid tournamentId, Guid participantId, bool isAdmin = false)
        {
            var tour = await _context.Tournaments
                .Include(t => t.Facility)
                .FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);

            if (tour == null)
                return new ApiResponse<object?> { StatusCode = 404, Message = "Bß║úng ─æß║Ñu kh├┤ng tß╗ôn tß║íi." };

            if (tour.Facility.OwnerId != ownerId && !isAdmin)
                return new ApiResponse<object?> { StatusCode = 403, Message = "Bß║ín kh├┤ng c├│ quyß╗ün quß║ún l├╜ giß║úi ─æß║Ñu cß╗ºa c╞í sß╗ƒ n├áy." };

            if (tour.Status != TournamentStatus.OPEN)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Kh├┤ng thß╗â x├│a ng╞░ß╗¥i tham gia khi giß║úi ─æß║Ñu ─æ├ú chß╗æt s╞í ─æß╗ô nh├ính hoß║╖c ─æang diß╗àn ra." };

            var participant = await _context.TournamentParticipants
                .Include(p => p.User)
                .Include(p => p.Team)
                .FirstOrDefaultAsync(p => p.Id == participantId && p.TournamentId == tournamentId && !p.IsDeleted);

            if (participant == null)
                return new ApiResponse<object?> { StatusCode = 404, Message = "Kh├┤ng t├¼m thß║Ñy ng╞░ß╗¥i tham gia trong bß║úng ─æß║Ñu n├áy." };

            if (participant.TeamId.HasValue)
            {
                var teamParticipants = await _context.TournamentParticipants
                    .Where(p => p.TournamentId == tournamentId && p.TeamId == participant.TeamId.Value && !p.IsDeleted)
                    .ToListAsync();

                foreach (var tp in teamParticipants)
                {
                    tp.IsDeleted = true;
                }
                _context.TournamentParticipants.UpdateRange(teamParticipants);
            }
            else
            {
                participant.IsDeleted = true;
                _context.TournamentParticipants.Update(participant);
            }

            await _context.SaveChangesAsync();

            var displayName = participant.Team?.Name ?? participant.User?.FullName ?? "Ng╞░ß╗¥i tham gia";
            return new ApiResponse<object?>
            {
                StatusCode = 200,
                Message = $"─É├ú x├│a '{displayName}' khß╗Åi danh s├ích bß║úng ─æß║Ñu th├ánh c├┤ng."
            };
        }

        public async Task<ApiResponse<object?>> CheckInParticipantAsync(Guid ownerId, Guid tournamentId, CheckInTournamentRequest request, bool isAdmin = false)
        {
            var tour = await _context.Tournaments
                .Include(t => t.Facility)
                .FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);

            if (tour == null)
                return new ApiResponse<object?> { StatusCode = 404, Message = "Bß║úng ─æß║Ñu kh├┤ng tß╗ôn tß║íi." };

            if (tour.Facility.OwnerId != ownerId && !isAdmin)
                return new ApiResponse<object?> { StatusCode = 403, Message = "Bß║ín kh├┤ng c├│ quyß╗ün quß║ún l├╜ giß║úi ─æß║Ñu cß╗ºa c╞í sß╗ƒ n├áy." };

            Guid targetParticipantId = Guid.Empty;

            if (request.ParticipantId.HasValue)
            {
                targetParticipantId = request.ParticipantId.Value;
            }
            else if (!string.IsNullOrEmpty(request.QrCode))
            {
                var qr = request.QrCode.Trim();
                if (qr.StartsWith("TOURNAMENT:"))
                {
                    var parts = qr.Split(':');
                    // Format: TOURNAMENT:{tourId}:{participantId}:{userId}
                    if (parts.Length >= 3 && Guid.TryParse(parts[2], out var parsedId))
                    {
                        targetParticipantId = parsedId;
                    }
                }
                else if (Guid.TryParse(qr, out var directGuid))
                {
                    targetParticipantId = directGuid;
                }
            }

            if (targetParticipantId == Guid.Empty)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Vui l├▓ng cung cß║Ñp m├ú QR v├⌐ hoß║╖c ID ng╞░ß╗¥i tham gia (participantId) hß╗úp lß╗ç ─æß╗â ─æiß╗âm danh." };

            var participant = await _context.TournamentParticipants
                .Include(p => p.User)
                .Include(p => p.Team)
                .Include(p => p.Tournament)
                .FirstOrDefaultAsync(p => p.Id == targetParticipantId && p.TournamentId == tournamentId && !p.IsDeleted);

            if (participant == null)
                return new ApiResponse<object?> { StatusCode = 404, Message = "Kh├┤ng t├¼m thß║Ñy th├┤ng tin ─æ─âng k├╜ hß╗úp lß╗ç trong bß║úng ─æß║Ñu n├áy." };

            if (participant.IsCheckedIn || participant.PaymentStatus == PaymentStatus.CHECKED_IN)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Người tham gia này đã được điểm danh trước đó." };

            if (participant.PaymentStatus != PaymentStatus.PAID)
                return new ApiResponse<object?> { StatusCode = 400, Message = $"Trạng thái thanh toán của người tham gia là '{participant.PaymentStatus}', chưa thể điểm danh thi đấu." };

            participant.PaymentStatus = PaymentStatus.CHECKED_IN;
            participant.IsCheckedIn = true;
            _context.TournamentParticipants.Update(participant);

            _context.CheckInLogs.Add(new SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities.CheckInLog
            {
                Id = Guid.NewGuid(),
                FacilityId = tour.FacilityId,
                TournamentParticipantId = participant.Id,
                CheckedInAt = DateTimeOffset.UtcNow
            });

            await _context.SaveChangesAsync();

            var displayName = participant.User?.FullName ?? participant.Team?.Name ?? "V─ÉV";
            return new ApiResponse<object?>
            {
                StatusCode = 200,
                Message = $"─Éiß╗âm danh th├ánh c├┤ng cho '{displayName}'.",
                Data = new
                {
                    participantId = participant.Id,
                    userId = participant.UserId,
                    fullName = participant.User?.FullName,
                    phone = participant.User?.Phone,
                    teamId = participant.TeamId,
                    teamName = participant.Team?.Name,
                    tournamentId = participant.TournamentId,
                    tournamentName = participant.Tournament.Name,
                    isCheckedIn = true,
                    checkedInAt = DateTimeOffset.UtcNow
                }
            };
        }

        #endregion

        #region General & Player Flow

        public async Task<ApiResponse<object?>> GetTournamentsAsync(Guid? facilityId = null, Guid? categoryId = null, string? status = null)
        {
            try
            {
                var query = _context.Tournaments
                    .Include(t => t.Facility)
                    .Where(t => !t.ParentTournamentId.HasValue && !t.IsDeleted);

                if (facilityId.HasValue)
                {
                    query = query.Where(t => t.FacilityId == facilityId.Value);
                }

                if (categoryId.HasValue)
                {
                    query = query.Where(t => t.CategoryId == categoryId.Value);
                }

                if (!string.IsNullOrEmpty(status) && Enum.TryParse<TournamentStatus>(status, true, out var tourStatus))
                {
                    query = query.Where(t => t.Status == tourStatus);
                }

                var parents = await query.OrderByDescending(t => t.Id).ToListAsync();
                var parentIds = parents.Select(p => p.Id).ToList();

                var childrenCounts = await _context.Tournaments
                    .Where(t => t.ParentTournamentId.HasValue && parentIds.Contains(t.ParentTournamentId.Value) && !t.IsDeleted)
                    .GroupBy(t => t.ParentTournamentId!.Value)
                    .Select(g => new { ParentId = g.Key, Count = g.Count() })
                    .ToDictionaryAsync(x => x.ParentId, x => x.Count);

                var categoryIds = parents.Select(p => p.CategoryId).Distinct().ToList();
                var categories = await _context.SportCategories
                    .Where(c => categoryIds.Contains(c.Id))
                    .ToDictionaryAsync(c => c.Id, c => c.Name);

                var response = parents.Select(t => new TournamentListResponse
                {
                    Id = t.Id,
                    Name = t.Name,
                    Status = t.Status.ToString(),
                    Format = t.Format,
                    FacilityId = t.FacilityId,
                    FacilityName = t.Facility?.Name,
                    FacilityAddress = t.Facility?.Address,
                    CategoryId = t.CategoryId,
                    CategoryName = categories.GetValueOrDefault(t.CategoryId),
                    TotalSubTournaments = childrenCounts.GetValueOrDefault(t.Id, 0)
                }).ToList();

                return new ApiResponse<object?> { StatusCode = 200, Message = "Success", Data = response };
            }
            catch (Exception ex)
            {
                return new ApiResponse<object?> { StatusCode = 500, Message = ex.Message };
            }
        }

        public async Task<ApiResponse<object?>> GetTournamentDetailAsync(Guid tournamentId)
        {
            try
            {
                var tour = await _context.Tournaments
                    .Include(t => t.Facility)
                    .Include(t => t.Prizes.Where(p => !p.IsDeleted))
                    .FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);

                if (tour == null)
                    return new ApiResponse<object?> { StatusCode = 404, Message = "Giß║úi ─æß║Ñu kh├┤ng tß╗ôn tß║íi." };

                var category = await _context.SportCategories.FirstOrDefaultAsync(c => c.Id == tour.CategoryId);

                // If this is a Parent tournament
                if (!tour.ParentTournamentId.HasValue)
                {
                    var children = await _context.Tournaments
                        .Include(t => t.Prizes.Where(p => !p.IsDeleted))
                        .Where(t => t.ParentTournamentId == tour.Id && !t.IsDeleted)
                        .ToListAsync();

                    var childIds = children.Select(c => c.Id).ToList();
                    var participantCounts = await _context.TournamentParticipants
                        .Where(p => childIds.Contains(p.TournamentId) && !p.IsDeleted)
                        .GroupBy(p => p.TournamentId)
                        .Select(g => new { TournamentId = g.Key, Count = g.Count() })
                        .ToDictionaryAsync(x => x.TournamentId, x => x.Count);

                    var childDtos = children.Select(c => new TournamentChildResponse
                    {
                        Id = c.Id,
                        Name = c.Name,
                        CategoryType = c.CategoryType.ToString(),
                        CategoryTypeName = GetCategoryTypeName(c.CategoryType),
                        RegistrationGuide = GetRegistrationGuide(c.CategoryType),
                        Format = c.Format,
                        MaxParticipants = c.MaxParticipants,
                        CurrentParticipants = participantCounts.GetValueOrDefault(c.Id, 0),
                        EntryFee = c.EntryFee,
                        Status = c.Status.ToString(),
                        Prizes = c.Prizes.Select(pr => new TournamentPrizeResponse
                        {
                            Id = pr.Id,
                            Position = pr.Position,
                            RewardAmount = pr.RewardAmount
                        }).ToList()
                    }).ToList();

                    var response = new TournamentDetailResponse
                    {
                        Id = tour.Id,
                        Name = tour.Name,
                        Status = tour.Status.ToString(),
                        Format = tour.Format,
                        FacilityId = tour.FacilityId,
                        FacilityName = tour.Facility?.Name,
                        FacilityAddress = tour.Facility?.Address,
                        CategoryId = tour.CategoryId,
                        CategoryName = category?.Name,
                        SportRulesDescription = category?.RulesDescription,
                        CategoryType = tour.CategoryType.ToString(),
                        CategoryTypeName = GetCategoryTypeName(tour.CategoryType),
                        RegistrationGuide = GetRegistrationGuide(tour.CategoryType),
                        MaxParticipants = tour.MaxParticipants,
                        CurrentParticipants = childDtos.Sum(c => c.CurrentParticipants),
                        EntryFee = tour.EntryFee,
                        Prizes = tour.Prizes.Select(pr => new TournamentPrizeResponse
                        {
                            Id = pr.Id,
                            Position = pr.Position,
                            RewardAmount = pr.RewardAmount
                        }).ToList(),
                        Children = childDtos
                    };

                    return new ApiResponse<object?> { StatusCode = 200, Message = "Success", Data = response };
                }
                else
                {
                    // This is a Child tournament
                    var parent = await _context.Tournaments.FirstOrDefaultAsync(t => t.Id == tour.ParentTournamentId.Value);
                    var currentParticipants = await _context.TournamentParticipants
                        .CountAsync(p => p.TournamentId == tour.Id && !p.IsDeleted);

                    var response = new TournamentDetailResponse
                    {
                        Id = tour.Id,
                        Name = tour.Name,
                        Status = tour.Status.ToString(),
                        Format = tour.Format,
                        FacilityId = tour.FacilityId,
                        FacilityName = tour.Facility?.Name,
                        FacilityAddress = tour.Facility?.Address,
                        CategoryId = tour.CategoryId,
                        CategoryName = category?.Name,
                        SportRulesDescription = category?.RulesDescription,
                        ParentTournamentId = tour.ParentTournamentId,
                        ParentTournamentName = parent?.Name,
                        CategoryType = tour.CategoryType.ToString(),
                        CategoryTypeName = GetCategoryTypeName(tour.CategoryType),
                        RegistrationGuide = GetRegistrationGuide(tour.CategoryType),
                        MaxParticipants = tour.MaxParticipants,
                        CurrentParticipants = currentParticipants,
                        EntryFee = tour.EntryFee,
                        Prizes = tour.Prizes.Select(pr => new TournamentPrizeResponse
                        {
                            Id = pr.Id,
                            Position = pr.Position,
                            RewardAmount = pr.RewardAmount
                        }).ToList(),
                        Children = new List<TournamentChildResponse>()
                    };

                    return new ApiResponse<object?> { StatusCode = 200, Message = "Success", Data = response };
                }
            }
            catch (Exception ex)
            {
                return new ApiResponse<object?> { StatusCode = 500, Message = ex.Message };
            }
        }

        public async Task<ApiResponse<object?>> GetTournamentParticipantsAsync(Guid tournamentId, Guid? currentUserId = null)
        {
            try
            {
                var tour = await _context.Tournaments
                    .Include(t => t.Facility)
                    .FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);

                if (tour == null)
                    return new ApiResponse<object?> { StatusCode = 404, Message = "Giß║úi ─æß║Ñu kh├┤ng tß╗ôn tß║íi." };

                var targetIds = new List<Guid> { tournamentId };
                if (!tour.ParentTournamentId.HasValue)
                {
                    // If parent, collect all children tournament IDs
                    var childIds = await _context.Tournaments
                        .Where(t => t.ParentTournamentId == tournamentId && !t.IsDeleted)
                        .Select(t => t.Id)
                        .ToListAsync();
                    targetIds.AddRange(childIds);
                }

                var participants = await _context.TournamentParticipants
                    .Include(p => p.User)
                    .Include(p => p.Team!).ThenInclude(t => t.Members!).ThenInclude(m => m.Account!)
                    .Where(p => targetIds.Contains(p.TournamentId) && !p.IsDeleted)
                    .ToListAsync();

                var response = participants.Select(p => new TournamentParticipantResponse
                {
                    ParticipantId = p.Id,
                    TournamentId = p.TournamentId,
                    UserId = p.UserId,
                    FullName = p.User?.FullName,
                    Username = p.User?.Username,
                    Phone = p.User?.Phone,
                    AvatarUrl = p.User?.AvatarUrl,
                    TeamId = p.TeamId,
                    TeamName = p.Team?.Name,
                    PaymentStatus = p.PaymentStatus.ToString(),
                    QrCode = $"TOURNAMENT:{p.TournamentId}:{p.Id}:{p.UserId}",
                    IsCheckedIn = (p.PaymentStatus == PaymentStatus.CHECKED_IN),
                    TeamMembers = p.Team?.Members?.Where(m => !m.IsDeleted).Select(m => new TeamMemberResponse
                    {
                        AccountId = m.AccountId,
                        FullName = m.Account?.FullName ?? "",
                        Phone = m.Account?.Phone,
                        AvatarUrl = m.Account?.AvatarUrl,
                        JoinedAt = m.JoinedAt
                    }).ToList() ?? new List<TeamMemberResponse>()
                }).ToList();

                return new ApiResponse<object?> { StatusCode = 200, Message = "Success", Data = response };
            }
            catch (Exception ex)
            {
                return new ApiResponse<object?> { StatusCode = 500, Message = ex.Message };
            }
        }

        public async Task<ApiResponse<object?>> RegisterTournamentAsync(Guid userId, Guid tournamentId, Guid? teamId)
        {
            var tour = await _tourRepo.GetByIdAsync(tournamentId);
            if (tour == null || tour.IsDeleted)
                return new ApiResponse<object?> { StatusCode = 404, Message = "Giß║úi ─æß║Ñu kh├┤ng tß╗ôn tß║íi." };

            // 1. Chß║╖n ─æ─âng k├╜ nhß║ºm v├áo Giß║úi Mß║╣
            if (!tour.ParentTournamentId.HasValue)
            {
                var hasChildren = await _context.Tournaments.AnyAsync(t => t.ParentTournamentId == tournamentId && !t.IsDeleted);
                if (hasChildren)
                {
                    return new ApiResponse<object?>
                    {
                        StatusCode = 400,
                        Message = "─É├óy l├á giß║úi ─æß║Ñu tß╗òng. Vui l├▓ng chß╗ìn mß╗Öt bß║úng ─æß║Ñu con cß╗Ñ thß╗â (─É╞ín nam, ─É├┤i nam nß╗», B├│ng ─æ├í,...) ─æß╗â ─æ─âng k├╜!"
                    };
                }
            }

            // 2. Kiß╗âm tra trß║íng th├íi giß║úi ─æß║Ñu
            if (tour.Status != TournamentStatus.OPEN)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Giß║úi ─æß║Ñu kh├┤ng ß╗ƒ trß║íng th├íi mß╗ƒ ─æ─âng k├╜ (─æ├ú chß╗æt danh s├ích hoß║╖c ─æ├ú diß╗àn ra)." };

            // 3. Kiß╗âm tra thß╗â thß╗⌐c thi ─æß║Ñu (─Éß║Ñu ─æ╞ín / ─Éß║Ñu ─æß╗Öi cß╗æ ─æß╗ïnh / ─É├┤i ngß║½u nhi├¬n)
            if (tour.CategoryType == TournamentCategoryType.SINGLES)
            {
                if (teamId.HasValue)
                {
                    return new ApiResponse<object?>
                    {
                        StatusCode = 400,
                        Message = "Bß║úng ─æß║Ñu ─æ╞ín (SINGLES) chß╗ë d├ánh cho c├í nh├ón ─æ─âng k├╜ tham gia. Vui l├▓ng kh├┤ng chß╗ìn ─Éß╗Öi!"
                    };
                }

                // Kiß╗âm tra c├í nh├ón ─æ─âng k├╜ tr├╣ng
                var alreadyJoined = await _context.TournamentParticipants
                    .AnyAsync(p => p.TournamentId == tournamentId && p.UserId == userId && !p.IsDeleted);
                if (alreadyJoined)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Bß║ín ─æ├ú ─æ─âng k├╜ tham gia bß║úng ─æß║Ñu n├áy rß╗ôi!" };
            }
            else if (tour.CategoryType == TournamentCategoryType.PREMADE_TEAMS)
            {
                if (!teamId.HasValue)
                {
                    return new ApiResponse<object?>
                    {
                        StatusCode = 400,
                        Message = "Bß║úng ─æß║Ñu n├áy l├á thß╗â thß╗⌐c ─æß║Ñu ─æß╗Öi / ─æ├┤i cß╗æ ─æß╗ïnh (PREMADE_TEAMS). Vui l├▓ng chß╗ìn hoß║╖c tß║ío ─Éß╗Öi (teamId) ─æß╗â ─æß║íi diß╗çn tham gia!"
                    };
                }

                // Kiß╗âm tra Team c├│ tß╗ôn tß║íi kh├┤ng
                var team = await _context.Teams
                    .Include(t => t.Members)
                    .FirstOrDefaultAsync(t => t.Id == teamId.Value && !t.IsDeleted);

                if (team == null)
                    return new ApiResponse<object?> { StatusCode = 404, Message = "─Éß╗Öi ─æ╞░ß╗úc chß╗ìn kh├┤ng tß╗ôn tß║íi." };

                if (team.IsLocked)
                    return new ApiResponse<object?> { StatusCode = 403, Message = "Đội của bạn đang bị Quản trị viên khóa, không thể đăng ký giải đấu." + (string.IsNullOrEmpty(team.LockedReason) ? "" : $" Lý do: {team.LockedReason}") };

                // Kiß╗âm tra ng╞░ß╗¥i ─æ─âng k├╜ c├│ thuß╗Öc ─æß╗Öi n├áy kh├┤ng
                var isTeamMember = team.CreatedById == userId || team.Members.Any(m => m.AccountId == userId && !m.IsDeleted);
                if (!isTeamMember)
                {
                    return new ApiResponse<object?>
                    {
                        StatusCode = 403,
                        Message = "Bß║ín kh├┤ng phß║úi l├á ─æß╗Öi tr╞░ß╗ƒng hoß║╖c th├ánh vi├¬n cß╗ºa ─æß╗Öi n├áy, kh├┤ng thß╗â ─æß║íi diß╗çn ─æß╗Öi ─æ─âng k├╜!"
                    };
                }

                // Kiß╗âm tra ─æß╗Öi n├áy ─æ├ú ─æ─âng k├╜ bß║úng n├áy ch╞░a
                var teamAlreadyJoined = await _context.TournamentParticipants
                    .AnyAsync(p => p.TournamentId == tournamentId && p.TeamId == teamId.Value && !p.IsDeleted);
                if (teamAlreadyJoined)
                    return new ApiResponse<object?> { StatusCode = 400, Message = $"─Éß╗Öi '{team.Name}' ─æ├ú ─æ─âng k├╜ tham gia bß║úng ─æß║Ñu n├áy rß╗ôi!" };
            }
            else if (tour.CategoryType == TournamentCategoryType.RANDOM_DOUBLES)
            {
                if (teamId.HasValue)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Bß║úng ─æß║Ñu gh├⌐p ─æ├┤i ngß║½u nhi├¬n bß║»t buß╗Öc phß║úi ─æ─âng k├╜ c├í nh├ón! (BTC sß║╜ chia cß║╖p sau khi chß╗æt danh s├ích)." };

                var alreadyJoined = await _context.TournamentParticipants
                    .AnyAsync(p => p.TournamentId == tournamentId && p.UserId == userId && !p.IsDeleted);
                if (alreadyJoined)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Bß║ín ─æ├ú ─æ─âng k├╜ tham gia bß║úng ─æß║Ñu n├áy rß╗ôi!" };
            }

            // 4. Kiß╗âm tra giß╗¢i hß║ín sß╗æ l╞░ß╗úng (MaxParticipants) - Chß╗æng overbooking
            if (tour.MaxParticipants > 0)
            {
                int currentCount;
                if (tour.CategoryType == TournamentCategoryType.PREMADE_TEAMS)
                {
                    // Vß╗¢i thß╗â thß╗⌐c ─æß║Ñu ─æß╗Öi/─æ├┤i, sß╗æ l╞░ß╗úng t├¡nh theo sß╗æ ─Éß╗Öi tham gia
                    currentCount = await _context.TournamentParticipants
                        .Where(p => p.TournamentId == tournamentId && !p.IsDeleted)
                        .Select(p => p.TeamId ?? p.Id)
                        .Distinct()
                        .CountAsync();
                }
                else
                {
                    currentCount = await _context.TournamentParticipants
                        .CountAsync(p => p.TournamentId == tournamentId && !p.IsDeleted);
                }

                if (currentCount >= tour.MaxParticipants)
                {
                    var label = (tour.CategoryType == TournamentCategoryType.PREMADE_TEAMS) ? "─æß╗Öi" : "ng╞░ß╗¥i";
                    return new ApiResponse<object?> { StatusCode = 400, Message = $"Bß║úng ─æß║Ñu ─æ├ú ─æß╗º sß╗æ l╞░ß╗úng {label} ─æ─âng k├╜ tß╗æi ─æa!" };
                }
            }

            // 5. Kiß╗âm tra sß╗æ d╞░ v├¡
            var wallet = await _walletRepo.GetOrCreateWalletAsync(userId);
            if (tour.EntryFee > 0 && wallet.Balance < tour.EntryFee)
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 400,
                    Message = $"Sß╗æ d╞░ v├¡ kh├┤ng ─æß╗º. Cß║ºn {tour.EntryFee:N0} VN─É nh╞░ng sß╗æ d╞░ hiß╗çn tß║íi l├á {wallet.Balance:N0} VN─É."
                };
            }

            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                // Trß╗½ Balance v├á ─æ├│ng b─âng v├áo FrozenBalance
                if (tour.EntryFee > 0)
                {
                    wallet.Balance -= tour.EntryFee;
                    wallet.FrozenBalance += tour.EntryFee;
                    _context.Wallets.Update(wallet);

                    _context.Transactions.Add(new Transaction
                    {
                        Id = Guid.NewGuid(),
                        WalletId = wallet.Id,
                        Type = TransactionType.FREEZE,
                        Amount = tour.EntryFee,
                        ReferenceId = tournamentId,
                        Status = "SUCCESS",
                        CreatedAt = DateTimeOffset.UtcNow
                    });
                }

                Guid callerParticipantId = Guid.Empty;

                if (tour.CategoryType == TournamentCategoryType.PREMADE_TEAMS && teamId.HasValue)
                {
                    var team = await _context.Teams
                        .Include(t => t.Members)
                        .FirstOrDefaultAsync(t => t.Id == teamId.Value && !t.IsDeleted);

                    var memberIds = team?.Members.Where(m => !m.IsDeleted).Select(m => m.AccountId).ToList() ?? new List<Guid>();
                    if (team != null && !memberIds.Contains(team.CreatedById))
                        memberIds.Insert(0, team.CreatedById);
                    if (!memberIds.Contains(userId))
                        memberIds.Add(userId);
                    memberIds = memberIds.Distinct().ToList();

                    foreach (var memberId in memberIds)
                    {
                        var pId = Guid.NewGuid();
                        if (memberId == userId) callerParticipantId = pId;

                        var mQr = $"TOURNAMENT:{tournamentId}:{pId}:{memberId}";
                        _context.TournamentParticipants.Add(new TournamentParticipant
                        {
                            Id = pId,
                            TournamentId = tournamentId,
                            UserId = memberId,
                            TeamId = teamId.Value,
                            PaymentStatus = PaymentStatus.PAID,
                            QrCode = mQr,
                            IsCheckedIn = false,
                            IsDeleted = false
                        });
                    }

                    if (callerParticipantId == Guid.Empty)
                        callerParticipantId = Guid.NewGuid();
                }
                else
                {
                    callerParticipantId = Guid.NewGuid();
                    var soloQr = $"TOURNAMENT:{tour.Id}:{callerParticipantId}:{userId}";
                    var participant = new TournamentParticipant
                    {
                        Id = callerParticipantId,
                        TournamentId = tournamentId,
                        UserId = userId,
                        TeamId = null,
                        PaymentStatus = PaymentStatus.PAID,
                        QrCode = soloQr,
                        IsCheckedIn = false,
                        IsDeleted = false
                    };
                    _context.TournamentParticipants.Add(participant);
                }

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                var registerInfo = await _context.Tournaments.AsNoTracking().Where(t => t.Id == tour.Id)
                    .Select(t => new { t.Facility.OwnerId, ParentName = t.ParentTournament != null ? t.ParentTournament.Name : null })
                    .FirstOrDefaultAsync();
                var tourDisplayName = registerInfo?.ParentName != null ? $"{registerInfo.ParentName} - {tour.Name}" : tour.Name;
                await NotifyTournamentAsync(new[] { userId }, "Đăng ký giải đấu thành công",
                    $"Bạn đã đăng ký {tourDisplayName}." + (tour.EntryFee > 0 ? $" Lệ phí {tour.EntryFee:N0}đ đang được tạm giữ trong ví." : ""), tour.Id);
                if (registerInfo != null && registerInfo.OwnerId != userId)
                {
                    var registrantName = await _context.Accounts.Where(a => a.Id == userId).Select(a => a.FullName).FirstOrDefaultAsync();
                    await NotifyTournamentAsync(new[] { registerInfo.OwnerId }, "Có đăng ký giải đấu mới",
                        $"{registrantName} vừa đăng ký {tourDisplayName}" + (teamId.HasValue ? " theo đội." : "."), tour.Id);
                }

                var qrCode = $"TOURNAMENT:{tour.Id}:{callerParticipantId}:{userId}";

                return new ApiResponse<object?>
                {
                    StatusCode = 200,
                    Message = "─É─âng k├╜ tham gia giß║úi ─æß║Ñu th├ánh c├┤ng.",
                    Data = new
                    {
                        participantId = callerParticipantId,
                        tournamentId = tour.Id,
                        tournamentName = tour.Name,
                        entryFee = tour.EntryFee,
                        qrCode,
                        paymentStatus = PaymentStatus.PAID.ToString()
                    }
                };
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                return new ApiResponse<object?> { StatusCode = 500, Message = ex.Message };
            }
        }

        public async Task<ApiResponse<object?>> GetQrTicketAsync(Guid userId, Guid tournamentId)
        {
            try
            {
                var participant = await _context.TournamentParticipants
                    .Include(p => p.User)
                    .Include(p => p.Team)
                    .Include(p => p.Tournament).ThenInclude(t => t.Facility)
                    .FirstOrDefaultAsync(p => p.TournamentId == tournamentId && (p.UserId == userId || (p.Team != null && p.Team.CreatedById == userId)) && !p.IsDeleted);

                if (participant == null)
                    return new ApiResponse<object?> { StatusCode = 404, Message = "Bß║ín ch╞░a ─æ─âng k├╜ tham gia giß║úi ─æß║Ñu n├áy hoß║╖c v├⌐ ─æ├ú bß╗ï hß╗ºy." };

                var qrCode = $"TOURNAMENT:{participant.TournamentId}:{participant.Id}:{userId}";

                var ticket = new TournamentQrTicketResponse
                {
                    TournamentId = participant.TournamentId,
                    TournamentName = participant.Tournament.Name,
                    CategoryType = participant.Tournament.CategoryType.ToString(),
                    FacilityId = participant.Tournament.FacilityId,
                    FacilityName = participant.Tournament.Facility?.Name ?? "",
                    FacilityAddress = participant.Tournament.Facility?.Address,
                    ParticipantId = participant.Id,
                    UserId = userId,
                    FullName = participant.User?.FullName ?? "",
                    TeamName = participant.Team?.Name,
                    QrCode = qrCode,
                    PaymentStatus = participant.PaymentStatus.ToString(),
                    TournamentStatus = participant.Tournament.Status.ToString()
                };

                return new ApiResponse<object?> { StatusCode = 200, Message = "Lß║Ñy m├ú QR v├⌐ tham dß╗▒ th├ánh c├┤ng.", Data = ticket };
            }
            catch (Exception ex)
            {
                return new ApiResponse<object?> { StatusCode = 500, Message = ex.Message };
            }
        }

        public async Task<ApiResponse<object?>> CancelRegistrationAsync(Guid userId, Guid tournamentId)
        {
            var participant = await _context.TournamentParticipants
                .Include(p => p.Tournament)
                .Include(p => p.Team)
                .FirstOrDefaultAsync(p => p.TournamentId == tournamentId && (p.UserId == userId || (p.Team != null && p.Team.CreatedById == userId)) && !p.IsDeleted);

            if (participant == null)
                return new ApiResponse<object?> { StatusCode = 404, Message = "Kh├┤ng t├¼m thß║Ñy th├┤ng tin ─æ─âng k├╜ giß║úi ─æß║Ñu cß╗ºa bß║ín." };

            var tour = participant.Tournament;
            if (tour.Status != TournamentStatus.OPEN)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Kh├┤ng thß╗â hß╗ºy ─æ─âng k├╜ v├¼ giß║úi ─æß║Ñu ─æ├ú chß╗æt s╞í ─æß╗ô nh├ính hoß║╖c ─æang diß╗àn ra." };

            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                // Ho├án tiß╗ün tß╗½ FrozenBalance vß╗ü lß║íi Balance cho ng╞░ß╗¥i ─æ├ú thanh to├ín
                if (participant.PaymentStatus == PaymentStatus.PAID && tour.EntryFee > 0 && participant.UserId.HasValue)
                {
                    var payerId = participant.UserId.Value;
                    var wallet = await _walletRepo.GetOrCreateWalletAsync(payerId);
                    wallet.Balance += tour.EntryFee;
                    wallet.FrozenBalance = Math.Max(0, wallet.FrozenBalance - tour.EntryFee);
                    _context.Wallets.Update(wallet);

                    _context.Transactions.Add(new Transaction
                    {
                        Id = Guid.NewGuid(),
                        WalletId = wallet.Id,
                        Type = TransactionType.REFUND,
                        Amount = tour.EntryFee,
                        ReferenceId = tournamentId,
                        Status = "SUCCESS",
                        CreatedAt = DateTimeOffset.UtcNow
                    });
                }

                // Nß║┐u l├á ─æß║Ñu ─æß╗Öi, hß╗ºy tß║Ñt cß║ú th├ánh vi├¬n cß╗ºa ─æß╗Öi trong bß║úng ─æß║Ñu n├áy
                if (participant.TeamId.HasValue)
                {
                    var teamParticipants = await _context.TournamentParticipants
                        .Where(p => p.TournamentId == tournamentId && p.TeamId == participant.TeamId.Value && !p.IsDeleted)
                        .ToListAsync();
                    foreach (var tp in teamParticipants)
                    {
                        tp.IsDeleted = true;
                        tp.PaymentStatus = PaymentStatus.REFUNDED;
                    }
                    _context.TournamentParticipants.UpdateRange(teamParticipants);
                }
                else
                {
                    participant.IsDeleted = true;
                    participant.PaymentStatus = PaymentStatus.REFUNDED;
                    _context.TournamentParticipants.Update(participant);
                }

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return new ApiResponse<object?> { StatusCode = 200, Message = "Hß╗ºy ─æ─âng k├╜ v├á ho├án lß╗ç ph├¡ th├ánh c├┤ng." };
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                return new ApiResponse<object?> { StatusCode = 500, Message = ex.Message };
            }
        }

        public async Task<ApiResponse<object?>> GetMyRegistrationsAsync(Guid userId)
        {
            try
            {
                var myTeamIds = await _context.TeamMembers
                    .Where(tm => tm.AccountId == userId && !tm.IsDeleted)
                    .Select(tm => tm.TeamId)
                    .ToListAsync();

                var registrations = await _context.TournamentParticipants
                    .Include(p => p.Tournament).ThenInclude(t => t.Facility)
                    .Include(p => p.Tournament).ThenInclude(t => t.ParentTournament)
                    .Include(p => p.Team)
                    .Where(p => (p.UserId == userId || (p.TeamId.HasValue && myTeamIds.Contains(p.TeamId.Value))) && !p.IsDeleted)
                    .OrderByDescending(p => p.Id)
                    .ToListAsync();

                var result = registrations.Select(p => new MyTournamentRegistrationResponse
                {
                    ParticipantId = p.Id,
                    TournamentId = p.TournamentId,
                    TournamentName = p.Tournament.Name,
                    ParentTournamentId = p.Tournament.ParentTournamentId,
                    ParentTournamentName = p.Tournament.ParentTournament?.Name,
                    CategoryType = p.Tournament.CategoryType.ToString(),
                    FacilityId = p.Tournament.FacilityId,
                    FacilityName = p.Tournament.Facility?.Name ?? "",
                    EntryFee = p.Tournament.EntryFee,
                    PaymentStatus = p.PaymentStatus.ToString(),
                    TournamentStatus = p.Tournament.Status.ToString(),
                    QrCode = $"TOURNAMENT:{p.TournamentId}:{p.Id}:{userId}",
                    TeamId = p.TeamId,
                    TeamName = p.Team?.Name
                }).ToList();

                return new ApiResponse<object?> { StatusCode = 200, Message = "Success", Data = result };
            }
            catch (Exception ex)
            {
                return new ApiResponse<object?> { StatusCode = 500, Message = ex.Message };
            }
        }

        #endregion

        #region Match & Bracket

        public async Task<ApiResponse<object?>> GetBracketAsync(Guid tournamentId)
        {
            var bracket = await _bracketRepo.GetFullBracketAsync(tournamentId);
            var result = bracket.Select(m => new
            {
                m.Id,
                m.MatchIndex,
                m.RoundName,
                m.Status,
                m.CourtSlotId,
                P1 = m.Participant1?.Team?.Name ?? m.Participant1?.User?.FullName ?? "TBD",
                P2 = m.Participant2?.Team?.Name ?? m.Participant2?.User?.FullName ?? "TBD",
                Winner = m.Winner?.Team?.Name ?? m.Winner?.User?.FullName,
                Scores = m.Scores.OrderBy(s => s.SetNumber).Select(s => new { s.SetNumber, s.ScoreP1, s.ScoreP2 })
            });
            return new ApiResponse<object?> { StatusCode = 200, Message = "Success", Data = result };
        }

        public async Task<ApiResponse<object?>> GetMatchDetailAsync(Guid matchId)
        {
            try
            {
                var match = await _context.BracketMatches
                    .Include(m => m.Tournament)
                    .Include(m => m.Participant1!).ThenInclude(p => p.User!)
                    .Include(m => m.Participant1!).ThenInclude(p => p.Team!)
                    .Include(m => m.Participant2!).ThenInclude(p => p.User!)
                    .Include(m => m.Participant2!).ThenInclude(p => p.Team!)
                    .Include(m => m.Winner!).ThenInclude(p => p.User!)
                    .Include(m => m.Winner!).ThenInclude(p => p.Team!)
                    .Include(m => m.Scores)
                    .FirstOrDefaultAsync(m => m.Id == matchId && !m.IsDeleted);

                if (match == null)
                    return new ApiResponse<object?> { StatusCode = 404, Message = "Trß║¡n ─æß║Ñu kh├┤ng tß╗ôn tß║íi." };

                var category = await _context.SportCategories.FirstOrDefaultAsync(c => c.Id == match.Tournament.CategoryId);

                var p1Name = mParticipantDisplayName(match.Participant1);
                var p2Name = mParticipantDisplayName(match.Participant2);
                var winnerName = mParticipantDisplayName(match.Winner);

                var detail = new MatchDetailResponse
                {
                    Id = match.Id,
                    TournamentId = match.TournamentId,
                    TournamentName = match.Tournament.Name,
                    SportName = category?.Name,
                    MatchIndex = match.MatchIndex,
                    RoundName = match.RoundName,
                    Status = match.Status,
                    CourtSlotId = match.CourtSlotId,
                    Participant1Id = match.Participant1Id,
                    Participant1Name = p1Name,
                    Participant1Avatar = match.Participant1?.User?.AvatarUrl,
                    Participant1Phone = match.Participant1?.User?.Phone,
                    Participant2Id = match.Participant2Id,
                    Participant2Name = p2Name,
                    Participant2Avatar = match.Participant2?.User?.AvatarUrl,
                    Participant2Phone = match.Participant2?.User?.Phone,
                    WinnerId = match.WinnerId,
                    WinnerName = winnerName,
                    Scores = match.Scores.OrderBy(s => s.SetNumber).Select(s => new MatchSetScoreResponse
                    {
                        SetNumber = s.SetNumber,
                        ScoreP1 = s.ScoreP1,
                        ScoreP2 = s.ScoreP2
                    }).ToList()
                };

                return new ApiResponse<object?> { StatusCode = 200, Message = "Success", Data = detail };
            }
            catch (Exception ex)
            {
                return new ApiResponse<object?> { StatusCode = 500, Message = ex.Message };
            }
        }

        private static string? mParticipantDisplayName(TournamentParticipant? p)
        {
            if (p == null) return null;
            if (p.Team != null) return p.Team.Name;
            return p.User?.FullName;
        }

        public async Task<ApiResponse<object?>> UpdateScoreAndAdvanceAsync(Guid ownerId, Guid matchId, UpdateMatchScoreRequest request, bool isAdmin = false)
        {
            var match = await _context.BracketMatches
                .Include(m => m.Tournament).ThenInclude(t => t.Facility)
                .Include(m => m.Participant1!).ThenInclude(p => p.User!)
                .Include(m => m.Participant1!).ThenInclude(p => p.Team!)
                .Include(m => m.Participant2!).ThenInclude(p => p.User!)
                .Include(m => m.Participant2!).ThenInclude(p => p.Team!)
                .FirstOrDefaultAsync(m => m.Id == matchId && !m.IsDeleted);

            if (match == null)
                return new ApiResponse<object?> { StatusCode = 404, Message = "Trß║¡n ─æß║Ñu kh├┤ng tß╗ôn tß║íi." };

            // Ph├ón quyß╗ün: Chß╗ë CourtOwner sß╗ƒ hß╗»u c╞í sß╗ƒ thß╗â thao n├áy mß╗¢i ─æ╞░ß╗úc cß║¡p nhß║¡t ─æiß╗âm
            if (match.Tournament.Facility.OwnerId != ownerId && !isAdmin)
                return new ApiResponse<object?> { StatusCode = 403, Message = "Bß║ín kh├┤ng c├│ quyß╗ün cß║¡p nhß║¡t ─æiß╗âm cho trß║¡n ─æß║Ñu cß╗ºa giß║úi c╞í sß╗ƒ n├áy." };

            // Kiß╗âm tra hai ─æß║Ñu thß╗º ─æ├ú sß║╡n s├áng thi ─æß║Ñu ch╞░a
            if (!match.Participant1Id.HasValue || !match.Participant2Id.HasValue)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Trß║¡n ─æß║Ñu ch╞░a sß║╡n s├áng ─æß╗â nhß║¡p ─æiß╗âm v├¼ ch╞░a x├íc ─æß╗ïnh ─æß╗º 2 ─æß║Ñu thß╗º tß╗½ v├▓ng tr╞░ß╗¢c." };

            // Kiß╗âm tra trß║íng th├íi trß║¡n ─æß║Ñu
            if (match.Status == "FINISHED")
            {
                if (match.MatchIndex > 1)
                {
                    int nextMatchIndex = match.MatchIndex / 2;
                    var nextMatch = await _bracketRepo.GetMatchByIndexAsync(match.TournamentId, nextMatchIndex);
                    if (nextMatch != null && nextMatch.Status == "FINISHED")
                    {
                        return new ApiResponse<object?> { StatusCode = 400, Message = "Kh├┤ng thß╗â chß╗ënh sß╗¡a ─æiß╗âm v├¼ v├▓ng ─æß║Ñu tiß║┐p theo ─æ├ú diß╗àn ra v├á kß║┐t th├║c." };
                    }
                }
                else
                {
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Trß║¡n Chung kß║┐t ─æ├ú kß║┐t th├║c v├á giß║úi ─æß║Ñu ─æ├ú trao th╞░ß╗ƒng ho├án tß║Ñt." };
                }
            }

            // Chuß║⌐n h├│a danh s├ích ─æiß╗âm c├íc hiß╗çp (Hß╗ù trß╗ú cß║ú format sets[] lß║½n scoreP1/scoreP2)
            var sets = request.Sets?.Where(s => s != null).ToList() ?? new List<MatchSetScoreDto>();
            if (!sets.Any())
            {
                if (request.ScoreP1.HasValue && request.ScoreP2.HasValue)
                {
                    sets.Add(new MatchSetScoreDto
                    {
                        SetNumber = 1,
                        ScoreP1 = request.ScoreP1.Value,
                        ScoreP2 = request.ScoreP2.Value
                    });
                }
                else
                {
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Vui l├▓ng nhß║¡p ─æiß╗âm sß╗æ c├íc hiß╗çp ─æß║Ñu (Sets hoß║╖c ScoreP1, ScoreP2)." };
                }
            }

            // Lß║Ñy th├┤ng tin m├┤n thß╗â thao ─æß╗â ├íp dß╗Ñng luß║¡t t├¡nh ─æiß╗âm
            var category = await _context.SportCategories.FirstOrDefaultAsync(c => c.Id == match.Tournament.CategoryId);
            string? sportName = category?.Name;

            // Validate ─æiß╗âm sß╗æ tß╗½ng hiß╗çp theo luß║¡t cß╗ºa tß╗½ng m├┤n thß╗â thao
            for (int i = 0; i < sets.Count; i++)
            {
                var s = sets[i];
                s.SetNumber = i + 1; // ─Éß║úm bß║úo sß╗æ thß╗⌐ tß╗▒ hiß╗çp 1, 2, 3...
                var validationError = ValidateScoreForSport(sportName, s.ScoreP1, s.ScoreP2, s.SetNumber);
                if (validationError != null)
                {
                    return new ApiResponse<object?> { StatusCode = 400, Message = validationError };
                }
            }

            // T├¡nh sß╗æ hiß╗çp thß║»ng cß╗ºa mß╗ùi b├¬n
            int setsWonP1 = sets.Count(s => s.ScoreP1 > s.ScoreP2);
            int setsWonP2 = sets.Count(s => s.ScoreP2 > s.ScoreP1);

            if (setsWonP1 == setsWonP2)
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 400,
                    Message = $"Tß╗òng sß╗æ hiß╗çp thß║»ng cß╗ºa hai ─æß║Ñu thß╗º ─æang h├▓a ({setsWonP1} - {setsWonP2}). Trong giß║úi ─æß║Ñu loß║íi trß╗▒c tiß║┐p (Knockout), kß║┐t quß║ú trß║¡n ─æß║Ñu kh├┤ng thß╗â h├▓a."
                };
            }

            // Tß╗▒ ─æß╗Öng suy ra b├¬n chiß║┐n thß║»ng thß╗▒c tß║┐
            Guid actualWinnerId = (setsWonP1 > setsWonP2) ? match.Participant1Id.Value : match.Participant2Id.Value;

            // Nß║┐u ng╞░ß╗¥i d├╣ng c├│ gß╗¡i WinnerId l├¬n, kiß╗âm tra xem c├│ khß╗¢p vß╗¢i kß║┐t quß║ú ─æiß╗âm sß╗æ kh├┤ng
            if (request.WinnerId.HasValue && request.WinnerId.Value != actualWinnerId)
            {
                var p1Name = mParticipantDisplayName(match.Participant1) ?? "─Éß║Ñu thß╗º 1";
                var p2Name = mParticipantDisplayName(match.Participant2) ?? "─Éß║Ñu thß╗º 2";
                var expectedWinner = (actualWinnerId == match.Participant1Id.Value) ? p1Name : p2Name;
                return new ApiResponse<object?>
                {
                    StatusCode = 400,
                    Message = $"─Éß║Ñu thß╗º thß║»ng ─æ╞░ß╗úc chß╗ë ─æß╗ïnh kh├┤ng hß╗úp lß╗ç. Theo ─æiß╗âm c├íc hiß╗çp ({setsWonP1} - {setsWonP2}), b├¬n chiß║┐n thß║»ng phß║úi l├á '{expectedWinner}'."
                };
            }

            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                match.WinnerId = actualWinnerId;
                match.Status = "FINISHED";

                // X├│a chi tiß║┐t ─æiß╗âm c┼⌐ nß║┐u ─æ├ú tß╗½ng nhß║¡p
                var existingScores = await _context.MatchScoreDetails.Where(s => s.BracketMatchId == matchId).ToListAsync();
                if (existingScores.Any())
                {
                    _context.MatchScoreDetails.RemoveRange(existingScores);
                }

                // L╞░u chi tiß║┐t ─æiß╗âm tß╗½ng hiß╗çp
                foreach (var s in sets)
                {
                    _context.MatchScoreDetails.Add(new MatchScoreDetail
                    {
                        Id = Guid.NewGuid(),
                        BracketMatchId = matchId,
                        SetNumber = s.SetNumber,
                        ScoreP1 = s.ScoreP1,
                        ScoreP2 = s.ScoreP2
                    });
                }

                // Tiß║┐n ─æß╗Öi thß║»ng l├¬n v├▓ng tiß║┐p theo trong c├óy nhß╗ï ph├ón (Binary Tree Bracket)
                if (match.MatchIndex > 1)
                {
                    int nextMatchIndex = match.MatchIndex / 2; // Floor division
                    var nextMatch = await _bracketRepo.GetMatchByIndexAsync(match.TournamentId, nextMatchIndex);
                    if (nextMatch != null)
                    {
                        if (match.MatchIndex % 2 == 0) nextMatch.Participant1Id = actualWinnerId;
                        else nextMatch.Participant2Id = actualWinnerId;

                        if (nextMatch.Participant1Id.HasValue && nextMatch.Participant2Id.HasValue)
                        {
                            nextMatch.Status = "SCHEDULED";
                        }
                        _context.BracketMatches.Update(nextMatch);
                    }
                }
                else
                {
                    // MatchIndex == 1 (Trß║¡n Chung kß║┐t - Final) -> Tß╗▒ ─æß╗Öng trao th╞░ß╗ƒng v├á ─æ├│ng giß║úi!
                    var prizes = await _context.TournamentPrizes
                        .Where(p => p.TournamentId == match.TournamentId && !p.IsDeleted)
                        .ToListAsync();

                    // Trao giß║úi Nhß║Ñt (1st)
                    var firstPrize = prizes.FirstOrDefault(p => p.Position == "1st" || p.Position == "1" || p.Position.ToLower().Contains("nhß║Ñt"));
                    if (firstPrize != null && firstPrize.RewardAmount > 0)
                    {
                        var winner = await _context.TournamentParticipants.FirstOrDefaultAsync(p => p.Id == actualWinnerId && !p.IsDeleted);
                        if (winner != null)
                        {
                            await DistributePrizePayoutAsync(match.TournamentId, winner, firstPrize.RewardAmount, "PRIZE_1ST");
                        }
                    }

                    // Trao giß║úi Nh├¼ (2nd) - D├ánh cho ─æß║Ñu thß╗º vß╗ü nh├¼ trß║¡n Chung kß║┐t
                    var secondPrize = prizes.FirstOrDefault(p => p.Position == "2nd" || p.Position == "2" || p.Position.ToLower().Contains("nh├¼"));
                    if (secondPrize != null && secondPrize.RewardAmount > 0)
                    {
                        Guid runnerUpId = (actualWinnerId == match.Participant1Id) ? match.Participant2Id!.Value : match.Participant1Id!.Value;
                        var runnerUp = await _context.TournamentParticipants.FirstOrDefaultAsync(p => p.Id == runnerUpId && !p.IsDeleted);
                        if (runnerUp != null)
                        {
                            await DistributePrizePayoutAsync(match.TournamentId, runnerUp, secondPrize.RewardAmount, "PRIZE_2ND");
                        }
                    }

                    // ─É├│ng giß║úi ─æß║Ñu: Chuyß╗ân Tournament.Status = FINISHED
                    var tour = await _context.Tournaments.FirstOrDefaultAsync(t => t.Id == match.TournamentId && !t.IsDeleted);
                    if (tour != null)
                    {
                        tour.Status = TournamentStatus.FINISHED;
                        _context.Tournaments.Update(tour);
                    }
                }

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                {
                    var name1 = mParticipantDisplayName(match.Participant1) ?? "Đấu thủ 1";
                    var name2 = mParticipantDisplayName(match.Participant2) ?? "Đấu thủ 2";
                    var winnerName = actualWinnerId == match.Participant1Id ? name1 : name2;
                    var loserId = actualWinnerId == match.Participant1Id ? match.Participant2Id!.Value : match.Participant1Id!.Value;
                    string score = $"{name1} {setsWonP1} - {setsWonP2} {name2}";
                    await NotifyTournamentAsync(await GetParticipantUserIdsAsync(new[] { actualWinnerId }), "Bạn đã thắng trận",
                        $"Kết quả {match.RoundName}: {score}. Chúc mừng {winnerName}!", match.TournamentId);
                    await NotifyTournamentAsync(await GetParticipantUserIdsAsync(new[] { loserId }), "Kết quả trận đấu",
                        $"Kết quả {match.RoundName}: {score}. {winnerName} thắng trận này.", match.TournamentId);

                    if (match.MatchIndex == 1)
                    {
                        // Chung kết xong: báo toàn bộ người tham gia giải
                        var allParticipantIds = await _context.TournamentParticipants.AsNoTracking()
                            .Where(p => p.TournamentId == match.TournamentId && !p.IsDeleted)
                            .Select(p => p.Id)
                            .ToListAsync();
                        await NotifyTournamentAsync(await GetParticipantUserIdsAsync(allParticipantIds), "Giải đấu đã kết thúc",
                            $"Giải đấu đã kết thúc. Nhà vô địch: {winnerName}.", match.TournamentId);
                    }
                }

                var p1Str = mParticipantDisplayName(match.Participant1) ?? "─Éß║Ñu thß╗º 1";
                var p2Str = mParticipantDisplayName(match.Participant2) ?? "─Éß║Ñu thß╗º 2";
                var winnerStr = (actualWinnerId == match.Participant1Id) ? p1Str : p2Str;

                return new ApiResponse<object?>
                {
                    StatusCode = 200,
                    Message = $"Cß║¡p nhß║¡t tß╗ë sß╗æ th├ánh c├┤ng. '{winnerStr}' chiß║┐n thß║»ng vß╗¢i tß╗ë sß╗æ hiß╗çp ({setsWonP1} - {setsWonP2}).",
                    Data = new
                    {
                        matchId = match.Id,
                        roundName = match.RoundName,
                        status = "FINISHED",
                        winnerId = actualWinnerId,
                        winnerName = winnerStr,
                        scoreSummary = $"{p1Str} ({setsWonP1}) - ({setsWonP2}) {p2Str}",
                        sets = sets.Select(s => new { s.SetNumber, s.ScoreP1, s.ScoreP2 }),
                        isTournamentFinished = (match.MatchIndex == 1)
                    }
                };
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                return new ApiResponse<object?> { StatusCode = 500, Message = ex.Message };
            }
        }

        /// <summary>
        /// Ph├ón chia giß║úi ng├ón giß║úi th╞░ß╗ƒng: ─Éß║Ñu ─æ╞ín trao trß╗▒c tiß║┐p cho V─ÉV, ─Éß║Ñu ─æß╗Öi chia ─æß╗üu cho c├íc th├ánh vi├¬n trong ─æß╗Öi
        /// </summary>
        private async Task DistributePrizePayoutAsync(Guid tournamentId, TournamentParticipant participant, decimal totalPrizeAmount, string prizeStatus)
        {
            var existingPayout = await _context.Transactions
                .AnyAsync(t => t.ReferenceId == tournamentId && t.Type == TransactionType.PAYOUT && t.Status == prizeStatus);

            if (existingPayout) return; // Chß╗æng nhß║¡n ─æ├║p tiß╗ün th╞░ß╗ƒng

            if (participant.TeamId.HasValue)
            {
                var members = await _context.TeamMembers
                    .Where(m => m.TeamId == participant.TeamId.Value && !m.IsDeleted)
                    .ToListAsync();

                if (members.Any())
                {
                    decimal share = Math.Round(totalPrizeAmount / members.Count, 2);
                    foreach (var m in members)
                    {
                        var wallet = await _walletRepo.GetOrCreateWalletAsync(m.AccountId);
                        wallet.Balance += share;
                        _context.Wallets.Update(wallet);

                        _context.Transactions.Add(new Transaction
                        {
                            Id = Guid.NewGuid(),
                            WalletId = wallet.Id,
                            Type = TransactionType.PAYOUT,
                            Amount = share,
                            ReferenceId = tournamentId,
                            Status = prizeStatus,
                            CreatedAt = DateTimeOffset.UtcNow
                        });
                    }
                    return;
                }
            }

            if (participant.UserId.HasValue)
            {
                var wallet = await _walletRepo.GetOrCreateWalletAsync(participant.UserId.Value);
                wallet.Balance += totalPrizeAmount;
                _context.Wallets.Update(wallet);

                _context.Transactions.Add(new Transaction
                {
                    Id = Guid.NewGuid(),
                    WalletId = wallet.Id,
                    Type = TransactionType.PAYOUT,
                    Amount = totalPrizeAmount,
                    ReferenceId = tournamentId,
                    Status = prizeStatus,
                    CreatedAt = DateTimeOffset.UtcNow
                });
            }
        }

        public async Task<ApiResponse<object?>> AssignMatchCourtAsync(Guid ownerId, Guid matchId, Guid courtSlotId, bool isAdmin = false)
        {
            var match = await _context.BracketMatches
                .Include(m => m.Tournament).ThenInclude(t => t.Facility)
                .FirstOrDefaultAsync(m => m.Id == matchId && !m.IsDeleted);

            if (match == null)
                return new ApiResponse<object?> { StatusCode = 404, Message = "Trß║¡n ─æß║Ñu kh├┤ng tß╗ôn tß║íi." };

            if (match.Tournament.Facility.OwnerId != ownerId && !isAdmin)
                return new ApiResponse<object?> { StatusCode = 403, Message = "Bß║ín kh├┤ng c├│ quyß╗ün ph├ón s├ón cho trß║¡n ─æß║Ñu cß╗ºa c╞í sß╗ƒ n├áy." };

            var courtSlot = await _context.CourtSlots.Include(s => s.Court).FirstOrDefaultAsync(s => s.Id == courtSlotId && !s.IsDeleted);
            if (courtSlot == null)
                return new ApiResponse<object?> { StatusCode = 404, Message = "Khung giß╗¥ / S├ón ─æß║Ñu kh├┤ng tß╗ôn tß║íi." };

            if (courtSlot.Court.FacilityId != match.Tournament.FacilityId)
                return new ApiResponse<object?> { StatusCode = 400, Message = "S├ón ─æß║Ñu ─æ╞░ß╗úc chß╗ìn kh├┤ng thuß╗Öc c╞í sß╗ƒ tß╗ò chß╗⌐c giß║úi n├áy." };

            match.CourtSlotId = courtSlotId;
            _context.BracketMatches.Update(match);
            await _context.SaveChangesAsync();

            return new ApiResponse<object?>
            {
                StatusCode = 200,
                Message = "Ph├ón s├ón thi ─æß║Ñu cho trß║¡n th├ánh c├┤ng.",
                Data = new
                {
                    matchId = match.Id,
                    courtSlotId = courtSlot.Id,
                    courtName = courtSlot.Court.Name,
                    startTime = courtSlot.StartTime,
                    endTime = courtSlot.EndTime
                }
            };
        }

        /// <summary>
        /// Bß╗Ö thß║⌐m ─æß╗ïnh luß║¡t ─æiß╗âm sß╗æ theo tß╗½ng m├┤n thß╗â thao (Cß║ºu l├┤ng, B├│ng rß╗ò, B├│ng ─æ├í, Pickleball, B├│ng b├án, Tennis, v.v.)
        /// </summary>
        private static string? ValidateScoreForSport(string? sportName, int scoreP1, int scoreP2, int setNumber)
        {
            if (scoreP1 < 0 || scoreP2 < 0)
                return $"Hiß╗çp {setNumber}: ─Éiß╗âm sß╗æ kh├┤ng ─æ╞░ß╗úc l├á sß╗æ ├óm ({scoreP1} - {scoreP2}).";

            if (scoreP1 == scoreP2)
                return $"Hiß╗çp {setNumber}: ─Éiß╗âm sß╗æ hai b├¬n kh├┤ng thß╗â bß║▒ng nhau ({scoreP1} - {scoreP2}). Trong thß╗â thß╗⌐c loß║íi trß╗▒c tiß║┐p, mß╗ùi hiß╗çp bß║»t buß╗Öc phß║úi c├│ b├¬n chiß║┐n thß║»ng.";

            var sport = (sportName ?? "").ToLower().Trim();

            // 1. Cß║ºu l├┤ng (Badminton - Luß║¡t BWF)
            if (sport.Contains("cß║ºu l├┤ng") || sport.Contains("badminton"))
            {
                // Trß║ºn tß╗æi ─æa 30 ─æiß╗âm (Khi 29-29, ai ─æß║ít 30 ─æiß╗âm tr╞░ß╗¢c sß║╜ thß║»ng 30-29)
                if (scoreP1 > 30 || scoreP2 > 30)
                    return $"Hiß╗çp {setNumber}: M├┤n Cß║ºu l├┤ng c├│ ─æiß╗âm sß╗æ tß╗æi ─æa trong 1 hiß╗çp l├á 30 ─æiß╗âm (theo luß║¡t BWF). ─Éiß╗âm nhß║¡p: ({scoreP1} - {scoreP2}).";

                int maxScore = Math.Max(scoreP1, scoreP2);
                int minScore = Math.Min(scoreP1, scoreP2);

                // B├¬n thß║»ng phß║úi ─æß║ít tß╗æi thiß╗âu 21 ─æiß╗âm
                if (maxScore < 21)
                    return $"Hiß╗çp {setNumber}: M├┤n Cß║ºu l├┤ng y├¬u cß║ºu b├¬n thß║»ng hiß╗çp phß║úi ─æß║ít tß╗æi thiß╗âu 21 ─æiß╗âm. ─Éiß╗âm nhß║¡p: ({scoreP1} - {scoreP2}).";

                // Khi ─æiß╗âm b├¬n thß║»ng l├á 21, b├¬n thua tß╗æi ─æa 19 (c├ích biß╗çt >= 2)
                if (maxScore == 21 && minScore > 19)
                    return $"Hiß╗çp {setNumber}: M├┤n Cß║ºu l├┤ng khi tß╗╖ sß╗æ 20-20 phß║úi c├ích biß╗çt tß╗æi thiß╗âu 2 ─æiß╗âm mß╗¢i thß║»ng (VD: 22-20). ─Éiß╗âm ({scoreP1} - {scoreP2}) kh├┤ng hß╗úp lß╗ç.";

                // Khi ─æiß╗âm > 21 v├á < 30, phß║úi c├ích biß╗çt ─æ├║ng 2 ─æiß╗âm
                if (maxScore > 21 && maxScore < 30 && (maxScore - minScore) != 2)
                    return $"Hiß╗çp {setNumber}: M├┤n Cß║ºu l├┤ng trong loß║ít ─æiß╗âm mß╗ƒ rß╗Öng (tß╗½ 20-20 ─æß║┐n 29-29) b├¬n thß║»ng phß║úi c├ích biß╗çt ─æ├║ng 2 ─æiß╗âm (VD: 22-20, 23-21,...). ─Éiß╗âm ({scoreP1} - {scoreP2}) kh├┤ng hß╗úp lß╗ç.";

                // Khi ─æß║ít 30 ─æiß╗âm, tß╗╖ sß╗æ hß╗úp lß╗ç l├á 30-28 hoß║╖c 30-29
                if (maxScore == 30 && minScore < 28)
                    return $"Hiß╗çp {setNumber}: M├┤n Cß║ºu l├┤ng chß╗ë kß║┐t th├║c ß╗ƒ 30 ─æiß╗âm khi c├│ loß║ít Deuce k├⌐o d├ái (tß╗╖ sß╗æ 30-28 hoß║╖c 30-29). ─Éiß╗âm ({scoreP1} - {scoreP2}) kh├┤ng hß╗úp lß╗ç.";
            }
            // 2. B├│ng rß╗ò (Basketball)
            else if (sport.Contains("b├│ng rß╗ò") || sport.Contains("basketball"))
            {
                // B├│ng rß╗ò ─æiß╗âm sß╗æ rß║Ñt cao (VD: 85 - 78, 102 - 95), trß║ºn ─æiß╗âm tß╗æi ─æa 250
                if (scoreP1 > 250 || scoreP2 > 250)
                    return $"Hiß╗çp {setNumber}: M├┤n B├│ng rß╗ò ─æiß╗âm sß╗æ tß╗æi ─æa kh├┤ng ─æ╞░ß╗úc v╞░ß╗út qu├í 250 ─æiß╗âm. ─Éiß╗âm nhß║¡p: ({scoreP1} - {scoreP2}).";
            }
            // 3. B├│ng ─æ├í / Futsal (Football / Soccer)
            else if (sport.Contains("b├│ng ─æ├í") || sport.Contains("football") || sport.Contains("futsal") || sport.Contains("soccer"))
            {
                // ─Éiß╗âm sß╗æ t├¡nh theo sß╗æ b├án thß║»ng (th╞░ß╗¥ng <= 30 b├án thß║»ng)
                if (scoreP1 > 30 || scoreP2 > 30)
                    return $"Hiß╗çp {setNumber}: M├┤n B├│ng ─æ├í sß╗æ b├án thß║»ng tß╗æi ─æa kh├┤ng ─æ╞░ß╗úc v╞░ß╗út qu├í 30. ─Éiß╗âm nhß║¡p: ({scoreP1} - {scoreP2}).";
            }
            // 4. Pickleball
            else if (sport.Contains("pickleball"))
            {
                if (scoreP1 > 30 || scoreP2 > 30)
                    return $"Hiß╗çp {setNumber}: M├┤n Pickleball ─æiß╗âm sß╗æ tß╗æi ─æa trong 1 hiß╗çp kh├┤ng ─æ╞░ß╗úc v╞░ß╗út qu├í 30 ─æiß╗âm. ─Éiß╗âm nhß║¡p: ({scoreP1} - {scoreP2}).";

                int maxScore = Math.Max(scoreP1, scoreP2);
                int minScore = Math.Min(scoreP1, scoreP2);

                if (maxScore < 11)
                    return $"Hiß╗çp {setNumber}: M├┤n Pickleball y├¬u cß║ºu b├¬n thß║»ng phß║úi ─æß║ít tß╗æi thiß╗âu 11 ─æiß╗âm. ─Éiß╗âm nhß║¡p: ({scoreP1} - {scoreP2}).";

                if (maxScore - minScore < 2 && maxScore < 30)
                    return $"Hiß╗çp {setNumber}: M├┤n Pickleball y├¬u cß║ºu b├¬n thß║»ng phß║úi c├ích biß╗çt tß╗æi thiß╗âu 2 ─æiß╗âm. ─Éiß╗âm ({scoreP1} - {scoreP2}) kh├┤ng hß╗úp lß╗ç.";
            }
            // 5. B├│ng b├án (Table Tennis)
            else if (sport.Contains("b├│ng b├án") || sport.Contains("table tennis") || sport.Contains("ping pong"))
            {
                if (scoreP1 > 30 || scoreP2 > 30)
                    return $"Hiß╗çp {setNumber}: M├┤n B├│ng b├án ─æiß╗âm sß╗æ tß╗æi ─æa trong 1 hiß╗çp kh├┤ng ─æ╞░ß╗úc v╞░ß╗út qu├í 30 ─æiß╗âm. ─Éiß╗âm nhß║¡p: ({scoreP1} - {scoreP2}).";

                int maxScore = Math.Max(scoreP1, scoreP2);
                int minScore = Math.Min(scoreP1, scoreP2);

                if (maxScore < 11)
                    return $"Hiß╗çp {setNumber}: M├┤n B├│ng b├án y├¬u cß║ºu b├¬n thß║»ng phß║úi ─æß║ít tß╗æi thiß╗âu 11 ─æiß╗âm. ─Éiß╗âm nhß║¡p: ({scoreP1} - {scoreP2}).";

                if (maxScore - minScore < 2 && maxScore < 30)
                    return $"Hiß╗çp {setNumber}: M├┤n B├│ng b├án y├¬u cß║ºu b├¬n thß║»ng phß║úi c├ích biß╗çt tß╗æi thiß╗âu 2 ─æiß╗âm. ─Éiß╗âm ({scoreP1} - {scoreP2}) kh├┤ng hß╗úp lß╗ç.";
            }
            // 6. Tennis (Quß║ºn vß╗út)
            else if (sport.Contains("tennis") || sport.Contains("quß║ºn vß╗út"))
            {
                if (scoreP1 > 30 || scoreP2 > 30)
                    return $"Hiß╗çp {setNumber}: M├┤n Tennis ─æiß╗âm sß╗æ kh├┤ng ─æ╞░ß╗úc v╞░ß╗út qu├í 30. ─Éiß╗âm nhß║¡p: ({scoreP1} - {scoreP2}).";
            }
            // 7. M├┤n kh├íc (General cap)
            else
            {
                if (scoreP1 > 99 || scoreP2 > 99)
                    return $"Hiß╗çp {setNumber}: ─Éiß╗âm sß╗æ kh├┤ng ─æ╞░ß╗úc v╞░ß╗út qu├í 99. ─Éiß╗âm nhß║¡p: ({scoreP1} - {scoreP2}).";
            }

            return null; // Hß╗úp lß╗ç
        }

        #endregion
    }
}
