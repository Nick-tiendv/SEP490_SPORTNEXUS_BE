using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    public class TeamService : ITeamService
    {
        private readonly ApplicationDbContext _context;

        public TeamService(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<ApiResponse<TeamResponse>> CreateTeamAsync(Guid creatorUserId, CreateTeamRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Name))
                return new ApiResponse<TeamResponse> { StatusCode = 400, Message = "Tên đội không được để trống." };

            var creator = await _context.Accounts.FirstOrDefaultAsync(a => a.Id == creatorUserId && !a.IsDeleted);
            if (creator == null)
                return new ApiResponse<TeamResponse> { StatusCode = 404, Message = "Người dùng không tồn tại." };

            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var team = new Team
                {
                    Id = Guid.NewGuid(),
                    Name = request.Name.Trim(),
                    Description = request.Description,
                    LogoUrl = request.LogoUrl,
                    CreatedById = creatorUserId,
                    CreateAt = DateTimeOffset.UtcNow
                };
                _context.Teams.Add(team);

                // Đội trưởng mặc định là thành viên đầu tiên
                _context.TeamMembers.Add(new TeamMember
                {
                    Id = Guid.NewGuid(),
                    TeamId = team.Id,
                    AccountId = creatorUserId,
                    JoinedAt = DateTimeOffset.UtcNow
                });

                var memberIdsToAdd = new HashSet<Guid>();

                // Thêm qua AccountId
                if (request.MemberAccountIds != null)
                {
                    foreach (var accId in request.MemberAccountIds)
                    {
                        if (accId != creatorUserId) memberIdsToAdd.Add(accId);
                    }
                }

                // Thêm qua số điện thoại
                if (request.MemberPhones != null && request.MemberPhones.Any())
                {
                    var cleanPhones = request.MemberPhones
                        .Where(p => !string.IsNullOrWhiteSpace(p))
                        .Select(p => p.Trim())
                        .ToList();

                    var accountsByPhone = await _context.Accounts
                        .Where(a => cleanPhones.Contains(a.Phone) && !a.IsDeleted)
                        .Select(a => a.Id)
                        .ToListAsync();

                    foreach (var accId in accountsByPhone)
                    {
                        if (accId != creatorUserId) memberIdsToAdd.Add(accId);
                    }
                }

                foreach (var memberId in memberIdsToAdd)
                {
                    var accExists = await _context.Accounts.AnyAsync(a => a.Id == memberId && !a.IsDeleted);
                    if (accExists)
                    {
                        _context.TeamMembers.Add(new TeamMember
                        {
                            Id = Guid.NewGuid(),
                            TeamId = team.Id,
                            AccountId = memberId,
                            JoinedAt = DateTimeOffset.UtcNow
                        });
                    }
                }

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return await GetTeamDetailAsync(team.Id);
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                return new ApiResponse<TeamResponse> { StatusCode = 500, Message = ex.Message };
            }
        }

        public async Task<ApiResponse<IEnumerable<TeamResponse>>> GetMyTeamsAsync(Guid userId)
        {
            try
            {
                var myTeamIds = await _context.TeamMembers
                    .Where(tm => tm.AccountId == userId && !tm.IsDeleted)
                    .Select(tm => tm.TeamId)
                    .Union(_context.Teams.Where(t => t.CreatedById == userId && !t.IsDeleted).Select(t => t.Id))
                    .Distinct()
                    .ToListAsync();

                var teams = await _context.Teams
                    .Include(t => t.CreatedBy)
                    .Include(t => t.Members.Where(m => !m.IsDeleted)).ThenInclude(m => m.Account)
                    .Where(t => myTeamIds.Contains(t.Id) && !t.IsDeleted)
                    .OrderByDescending(t => t.CreateAt)
                    .ToListAsync();

                var result = teams.Select(t => new TeamResponse
                {
                    Id = t.Id,
                    Name = t.Name,
                    Description = t.Description,
                    LogoUrl = t.LogoUrl,
                    CreatedById = t.CreatedById,
                    CreatedByName = t.CreatedBy?.FullName,
                    CreateAt = t.CreateAt,
                    Members = t.Members.Select(m => new TeamMemberResponse
                    {
                        AccountId = m.AccountId,
                        FullName = m.Account?.FullName ?? "",
                        Phone = m.Account?.Phone,
                        AvatarUrl = m.Account?.AvatarUrl,
                        JoinedAt = m.JoinedAt
                    }).ToList()
                });

                return new ApiResponse<IEnumerable<TeamResponse>> { StatusCode = 200, Message = "Success", Data = result };
            }
            catch (Exception ex)
            {
                return new ApiResponse<IEnumerable<TeamResponse>> { StatusCode = 500, Message = ex.Message };
            }
        }

        public async Task<ApiResponse<TeamResponse>> GetTeamDetailAsync(Guid teamId)
        {
            try
            {
                var team = await _context.Teams
                    .Include(t => t.CreatedBy)
                    .Include(t => t.Members.Where(m => !m.IsDeleted)).ThenInclude(m => m.Account)
                    .FirstOrDefaultAsync(t => t.Id == teamId && !t.IsDeleted);

                if (team == null)
                    return new ApiResponse<TeamResponse> { StatusCode = 404, Message = "Đội không tồn tại." };

                var response = new TeamResponse
                {
                    Id = team.Id,
                    Name = team.Name,
                    Description = team.Description,
                    LogoUrl = team.LogoUrl,
                    CreatedById = team.CreatedById,
                    CreatedByName = team.CreatedBy?.FullName,
                    CreateAt = team.CreateAt,
                    Members = team.Members.Select(m => new TeamMemberResponse
                    {
                        AccountId = m.AccountId,
                        FullName = m.Account?.FullName ?? "",
                        Phone = m.Account?.Phone,
                        AvatarUrl = m.Account?.AvatarUrl,
                        JoinedAt = m.JoinedAt
                    }).ToList()
                };

                return new ApiResponse<TeamResponse> { StatusCode = 200, Message = "Success", Data = response };
            }
            catch (Exception ex)
            {
                return new ApiResponse<TeamResponse> { StatusCode = 500, Message = ex.Message };
            }
        }

        public async Task<ApiResponse<IEnumerable<TeamMemberResponse>>> GetTeamMembersAsync(Guid teamId)
        {
            try
            {
                var team = await _context.Teams
                    .Include(t => t.Members.Where(m => !m.IsDeleted)).ThenInclude(m => m.Account)
                    .FirstOrDefaultAsync(t => t.Id == teamId && !t.IsDeleted);

                if (team == null)
                    return new ApiResponse<IEnumerable<TeamMemberResponse>> { StatusCode = 404, Message = "Đội không tồn tại." };

                var members = team.Members.Select(m => new TeamMemberResponse
                {
                    AccountId = m.AccountId,
                    FullName = m.Account?.FullName ?? "",
                    Phone = m.Account?.Phone,
                    AvatarUrl = m.Account?.AvatarUrl,
                    JoinedAt = m.JoinedAt
                }).ToList();

                return new ApiResponse<IEnumerable<TeamMemberResponse>> { StatusCode = 200, Message = "Success", Data = members };
            }
            catch (Exception ex)
            {
                return new ApiResponse<IEnumerable<TeamMemberResponse>> { StatusCode = 500, Message = ex.Message };
            }
        }

        public async Task<ApiResponse<object?>> AddTeamMemberAsync(Guid captainUserId, Guid teamId, AddTeamMemberRequest request)
        {
            var team = await _context.Teams.FirstOrDefaultAsync(t => t.Id == teamId && !t.IsDeleted);
            if (team == null)
                return new ApiResponse<object?> { StatusCode = 404, Message = "Đội không tồn tại." };

            if (team.CreatedById != captainUserId)
                return new ApiResponse<object?> { StatusCode = 403, Message = "Chỉ đội trưởng mới có quyền thêm thành viên vào đội." };

            Guid? targetAccountId = request.AccountId;
            if (!targetAccountId.HasValue && !string.IsNullOrWhiteSpace(request.Phone))
            {
                var acc = await _context.Accounts.FirstOrDefaultAsync(a => a.Phone == request.Phone.Trim() && !a.IsDeleted);
                if (acc == null)
                    return new ApiResponse<object?> { StatusCode = 404, Message = $"Không tìm thấy tài khoản với số điện thoại '{request.Phone}'." };
                targetAccountId = acc.Id;
            }

            if (!targetAccountId.HasValue)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Vui lòng cung cấp AccountId hoặc Phone của thành viên cần thêm." };

            var alreadyMember = await _context.TeamMembers
                .AnyAsync(m => m.TeamId == teamId && m.AccountId == targetAccountId.Value && !m.IsDeleted);

            if (alreadyMember)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Người dùng này đã là thành viên của đội." };

            _context.TeamMembers.Add(new TeamMember
            {
                Id = Guid.NewGuid(),
                TeamId = teamId,
                AccountId = targetAccountId.Value,
                JoinedAt = DateTimeOffset.UtcNow
            });

            await _context.SaveChangesAsync();
            return new ApiResponse<object?> { StatusCode = 200, Message = "Thêm thành viên vào đội thành công." };
        }

        public async Task<ApiResponse<object?>> RemoveTeamMemberAsync(Guid captainUserId, Guid teamId, Guid accountId)
        {
            var team = await _context.Teams.FirstOrDefaultAsync(t => t.Id == teamId && !t.IsDeleted);
            if (team == null)
                return new ApiResponse<object?> { StatusCode = 404, Message = "Đội không tồn tại." };

            // Đội trưởng có thể xóa thành viên, hoặc thành viên tự rời đội
            if (team.CreatedById != captainUserId && captainUserId != accountId)
                return new ApiResponse<object?> { StatusCode = 403, Message = "Bạn không có quyền thực hiện thao tác này." };

            if (accountId == team.CreatedById)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Đội trưởng không thể tự rời khỏi đội. Hãy chuyển giao quyền đội trưởng trước." };

            var member = await _context.TeamMembers.FirstOrDefaultAsync(m => m.TeamId == teamId && m.AccountId == accountId && !m.IsDeleted);
            if (member == null)
                return new ApiResponse<object?> { StatusCode = 404, Message = "Thành viên không tồn tại trong đội này." };

            member.IsDeleted = true;
            _context.TeamMembers.Update(member);
            await _context.SaveChangesAsync();

            return new ApiResponse<object?> { StatusCode = 200, Message = "Xóa thành viên khỏi đội thành công." };
        }
    }
}

