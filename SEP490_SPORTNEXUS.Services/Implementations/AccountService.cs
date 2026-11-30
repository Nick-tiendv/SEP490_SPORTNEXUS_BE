using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using static SEP490_SPORTNEXUS_BE.Services.RequestModel.AccountRequest;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    public class AccountService : IAccountService
    {
        private readonly ApplicationDbContext _context;
        private readonly INotificationService _notificationService;
        private readonly ILogger<AccountService> _logger;

        public AccountService(ApplicationDbContext context, INotificationService notificationService, ILogger<AccountService> logger)
        {
            _context = context;
            _notificationService = notificationService;
            _logger = logger;
        }

        public const string LockAccountAction = "LOCK_ACCOUNT";
        public const string UnlockAccountAction = "UNLOCK_ACCOUNT";
        public const string ChangeRoleAction = "CHANGE_ACCOUNT_ROLE";

        /// <summary>Admin không được khóa / xóa / hạ vai trò tài khoản Quản trị viên (kể cả chính mình)</summary>
        public const string AdminProtectedMessage = "Không thể khóa, xóa hoặc đổi vai trò tài khoản Quản trị viên.";
        public const string PromoteAdminMessage = "Không thể nâng tài khoản lên Quản trị viên. Hãy tạo tài khoản Quản trị viên mới bằng chức năng Tạo Admin.";
        public const string CreateAdminMessage = "Không tạo Quản trị viên tại đây. Hãy dùng chức năng Tạo Admin (POST /api/auth/register-admin).";
        public const string DeletedAccountMessage = "Tài khoản đã bị xóa, không thể thay đổi.";
        public const string FairPlayEditMessage = "Không sửa trực tiếp điểm Fair Play. Hãy dùng chức năng Điều chỉnh điểm Fair Play (có lý do và lưu lịch sử).";
        public const string OwnerHasFacilityRoleMessage = "Tài khoản đang sở hữu cơ sở thể thao, hãy đóng hoặc chuyển cơ sở trước khi đổi vai trò.";
        public const string LockedRoleChangeMessage = "Tài khoản đang bị khóa, hãy mở khóa trước khi đổi vai trò.";
        public const string UpcomingBookingDeleteMessage = "Tài khoản còn lịch đặt sân chưa diễn ra, hãy hủy hoặc chờ hoàn tất trước khi xóa tài khoản.";
        public const string OwnerLockedResultMessage = "Đã khóa chủ sân: các cơ sở ngừng nhận đặt sân mới; đơn đã có vẫn vận hành bình thường (chủ sân vẫn đăng nhập để quét QR, điểm danh).";

        /// <summary>Đọc tài khoản ra response (kèm số dư ví, trạng thái eKYC, số cơ sở, lý do khóa)</summary>
        private IQueryable<AccountReponse> Project(IQueryable<Account> query) =>
            query.Select(a => new AccountReponse
            {
                Id = a.Id,
                Username = a.Username,
                FullName = a.FullName,
                RoleId = a.RoleId,
                RoleName = a.Role.Name,
                WalletBalance = _context.Wallets.Where(w => w.UserId == a.Id).Select(w => w.Balance).FirstOrDefault(),
                Phone = a.Phone,
                Email = a.Email,
                AvatarUrl = a.AvatarUrl,
                FairPlayScore = a.FairPlayScore,
                IsActive = a.IsActive,
                CreateAt = a.CreateAt,
                ModifiedAt = a.ModifiedAt,
                IsDeleted = a.IsDeleted,
                LockReason = a.IsActive ? null : a.LockReason,
                LockedAt = a.IsActive ? null : a.LockedAt,
                VerificationStatus = _context.OwnerVerifications.Where(v => v.UserId == a.Id && !v.IsDeleted)
                    .OrderByDescending(v => v.CreatedAt).Select(v => v.Status).FirstOrDefault(),
                FacilityCount = _context.Facilities.Count(f => f.OwnerId == a.Id && !f.IsDeleted)
            });

        private Task<AccountReponse> ReadAsync(Guid id) => Project(_context.Accounts.AsNoTracking().Where(a => a.Id == id)).FirstAsync();

        private IQueryable<Account> Filter(AccountFilterRequest? filter)
        {
            var query = _context.Accounts.AsNoTracking().Where(a => !a.IsDeleted);
            if (filter == null) return query;
            if (filter.RoleId.HasValue) query = query.Where(a => a.RoleId == filter.RoleId.Value);
            if (filter.IsActive.HasValue) query = query.Where(a => a.IsActive == filter.IsActive.Value);
            if (!string.IsNullOrWhiteSpace(filter.Keyword))
            {
                var keyword = filter.Keyword.Trim();
                var pattern = $"%{keyword}%";
                var phone = AccountRules.NormalizePhone(keyword);
                query = query.Where(a => EF.Functions.ILike(a.Username, pattern) || EF.Functions.ILike(a.FullName, pattern)
                    || EF.Functions.ILike(a.Email, pattern) || a.Phone.Contains(phone));
            }
            return query;
        }

        public async Task<ApiResponse<IEnumerable<AccountReponse>>> GetAllAsync(AccountFilterRequest? filter = null)
        {
            var accounts = await Project(Filter(filter).OrderByDescending(a => a.CreateAt)).ToListAsync();
            return new ApiResponse<IEnumerable<AccountReponse>> { StatusCode = 200, Message = "Success", Data = accounts };
        }

        public async Task<ApiResponse<PagedResponse<AccountReponse>?>> GetPagedAsync(AccountFilterRequest filter)
        {
            int page = filter.Page is > 0 ? filter.Page.Value : 1;
            int pageSize = filter.PageSize < 1 ? 20 : Math.Min(filter.PageSize, 100);
            var query = Filter(filter);
            int total = await query.CountAsync();
            var items = await Project(query.OrderByDescending(a => a.CreateAt).Skip((page - 1) * pageSize).Take(pageSize)).ToListAsync();
            return new()
            {
                StatusCode = 200,
                Message = total == 0 ? "Không có tài khoản nào" : "Success",
                Data = new PagedResponse<AccountReponse> { Page = page, PageSize = pageSize, TotalItems = total, Items = items }
            };
        }

        public async Task<ApiResponse<AccountReponse?>> GetByIdAsync(Guid id)
        {
            var account = await Project(_context.Accounts.AsNoTracking().Where(a => a.Id == id)).FirstOrDefaultAsync();
            if (account == null)
                return new ApiResponse<AccountReponse?> { StatusCode = 404, Message = "Không tìm thấy tài khoản", Data = null };
            return new ApiResponse<AccountReponse?> { StatusCode = 200, Message = "Success", Data = account };
        }

        private static List<string> GeneratePossiblePhoneFormats(string rawPhone)
        {
            var list = new List<string>();
            if (string.IsNullOrWhiteSpace(rawPhone)) return list;

            string trimmed = rawPhone.Trim();
            list.Add(trimmed);

            // Xóa khoảng trắng, dấu gạch nối, dấu chấm, ngoặc đơn
            string clean = Regex.Replace(trimmed, @"[\s\.\-\(\)]", "");
            if (!string.IsNullOrEmpty(clean))
            {
                list.Add(clean);

                if (clean.StartsWith("+84") && clean.Length >= 11)
                {
                    string rest = clean.Substring(3);
                    list.Add("0" + rest);
                    list.Add("84" + rest);
                }
                else if (clean.StartsWith("84") && clean.Length >= 11)
                {
                    string rest = clean.Substring(2);
                    list.Add("0" + rest);
                    list.Add("+84" + rest);
                }
                else if (clean.StartsWith("0") && clean.Length >= 10)
                {
                    string rest = clean.Substring(1);
                    list.Add("+84" + rest);
                    list.Add("84" + rest);
                }
            }

            return list.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        public async Task<ApiResponse<IEnumerable<AccountReponse>>> GetByPhoneAsync(string phone)
        {
            if (string.IsNullOrWhiteSpace(phone))
                return new ApiResponse<IEnumerable<AccountReponse>> { StatusCode = 400, Message = "Số điện thoại không được để trống", Data = null };

            var phoneFormats = GeneratePossiblePhoneFormats(phone);
            var accounts = await Project(_context.Accounts.AsNoTracking().Where(a => phoneFormats.Contains(a.Phone))).ToListAsync();
            return new ApiResponse<IEnumerable<AccountReponse>>
            {
                StatusCode = 200,
                Message = accounts.Count == 0 ? "Không tìm thấy tài khoản nào" : "Success",
                Data = accounts
            };
        }

        public async Task<ApiResponse<AccountLookupResponse?>> LookupByPhoneAsync(string phone, Guid? requesterId = null)
        {
            if (string.IsNullOrWhiteSpace(phone))
            {
                return new ApiResponse<AccountLookupResponse?>
                {
                    StatusCode = 400,
                    Message = "Số điện thoại không được để trống",
                    Data = null
                };
            }

            var phoneFormats = GeneratePossiblePhoneFormats(phone);

            var query = _context.Accounts
                .AsNoTracking()
                .Where(a => phoneFormats.Contains(a.Phone) && a.IsActive);

            if (requesterId.HasValue && requesterId.Value != Guid.Empty)
            {
                query = query.Where(a => a.Id != requesterId.Value);
            }

            var account = await query
                .Select(a => new AccountLookupResponse
                {
                    Id = a.Id,
                    FullName = a.FullName,
                    AvatarUrl = a.AvatarUrl,
                    PhoneMasked = a.Phone.Length > 4
                        ? new string('*', a.Phone.Length - 4) + a.Phone.Substring(a.Phone.Length - 4)
                        : a.Phone
                })
                .FirstOrDefaultAsync();

            if (account == null)
            {
                return new ApiResponse<AccountLookupResponse?>
                {
                    StatusCode = 404,
                    Message = "Không tìm thấy người dùng phù hợp với số điện thoại này",
                    Data = null
                };
            }

            return new ApiResponse<AccountLookupResponse?>
            {
                StatusCode = 200,
                Message = "Success",
                Data = account
            };
        }

        public async Task<ApiResponse<AccountReponse?>> CreateAsync(CreateAccountRequest request)
        {
            if (request == null) return Bad("Dữ liệu tài khoản không hợp lệ");

            // Cùng luật định dạng và kiểm tra trùng như đăng ký; mật khẩu bỏ trống thì hệ thống tự sinh
            var cleanPhone = AccountRules.NormalizePhone(request.Phone);
            var formatError = AccountRules.ValidateNewAccount(request.Username, cleanPhone, request.Email, request.FullName,
                request.Password ?? new string('x', AccountRules.MinPasswordLength));
            if (formatError != null) return Bad(formatError);
            if (request.FairPlayScore < 0 || request.FairPlayScore > FairPlayRules.MaxScore) return Bad("Điểm Fair Play phải từ 0 đến 100");
            var avatarError = AccountRules.ValidateAvatarUrl(request.AvatarUrl);
            if (avatarError != null) return Bad(avatarError);
            // Quản trị viên chỉ tạo qua register-admin
            if (request.RoleId == RoleIds.Admin) return Bad(CreateAdminMessage);

            var duplicateError = await AccountRules.FindDuplicateAsync(_context, request.Username, cleanPhone, request.Email);
            if (duplicateError != null) return Bad(duplicateError);

            var role = await _context.Roles.FindAsync(request.RoleId);
            if (role == null) return Bad("Vai trò không hợp lệ");

            var account = new Account
            {
                Id = Guid.NewGuid(),
                Username = request.Username,
                PasswordHash = HashPassword(request.Password ?? Guid.NewGuid().ToString()),
                FullName = request.FullName.Trim(),
                RoleId = request.RoleId,
                Phone = cleanPhone,
                Email = AccountRules.NormalizeEmail(request.Email),
                AvatarUrl = request.AvatarUrl,
                FairPlayScore = request.FairPlayScore,
                IsActive = request.IsActive,
                LockedAt = request.IsActive ? null : DateTimeOffset.UtcNow
            };

            _context.Accounts.Add(account);
            await _context.SaveChangesAsync();

            return new ApiResponse<AccountReponse?> { StatusCode = 201, Message = "Tạo tài khoản thành công", Data = await ReadAsync(account.Id) };
        }

        public async Task<ApiResponse<AccountReponse?>> UpdateAsync(Guid id, UpdateAccountRequest request, Guid? adminId = null)
        {
            if (request == null) return Bad("Dữ liệu tài khoản không hợp lệ");
            var account = await _context.Accounts.FindAsync(id);
            if (account == null)
                return new ApiResponse<AccountReponse?> { StatusCode = 404, Message = "Không tìm thấy tài khoản", Data = null };
            // Username cannot be changed by anyone, including the account owner and admin.
            if (!string.IsNullOrWhiteSpace(request.Username)
                && request.Username.Trim() != account.Username)
            {
                return new ApiResponse<AccountReponse?>
                {
                    StatusCode = 403,
                    Message = "Không thể thay đổi tên đăng nhập sau khi tạo tài khoản.",
                    Data = null
                };
            }
            if (account.IsDeleted) return Bad(DeletedAccountMessage);

            // Admin không được thay đổi thông tin riêng tư của người dùng (tên đăng nhập, mật khẩu, họ tên, SĐT, email, ảnh đại diện):
            // người dùng tự cập nhật trong hồ sơ của mình. Admin chỉ được đổi vai trò và trạng thái hoạt động
            bool touchesPrivateInfo = !string.IsNullOrEmpty(request.Password)
                || (request.FullName != null && request.FullName.Trim() != account.FullName)
                || (!string.IsNullOrWhiteSpace(request.Phone) && AccountRules.NormalizePhone(request.Phone) != account.Phone)
                || (!string.IsNullOrWhiteSpace(request.Email) && AccountRules.NormalizeEmail(request.Email) != account.Email.ToLower())
                || (request.AvatarUrl != null && (string.IsNullOrWhiteSpace(request.AvatarUrl) ? null : request.AvatarUrl.Trim()) != account.AvatarUrl);
            if (touchesPrivateInfo)
                return new ApiResponse<AccountReponse?> { StatusCode = 403, Message = "Admin không có quyền thay đổi thông tin cá nhân của người dùng (tên đăng nhập, mật khẩu, họ tên, số điện thoại, email, ảnh đại diện).", Data = null };

            // Điểm Fair Play chỉ đổi qua POST /api/v1/admin/fair-play/users/{id}/adjust (gửi lại đúng điểm hiện tại thì bỏ qua)
            if (request.FairPlayScore.HasValue && request.FairPlayScore.Value != account.FairPlayScore) return Bad(FairPlayEditMessage);

            // Tài khoản Quản trị viên: không khóa, không hạ vai trò (kể cả chính mình)
            if (account.RoleId == RoleIds.Admin && (request.IsActive == false || (request.RoleId.HasValue && request.RoleId.Value != RoleIds.Admin)))
                return new ApiResponse<AccountReponse?> { StatusCode = 403, Message = AdminProtectedMessage, Data = null };

            bool roleChanged = request.RoleId.HasValue && request.RoleId.Value != account.RoleId;
            if (roleChanged)
            {
                var newRoleId = request.RoleId!.Value;
                if (newRoleId == RoleIds.Admin) return Bad(PromoteAdminMessage);
                if (await _context.Roles.FindAsync(newRoleId) == null) return Bad("Vai trò không hợp lệ");
                if (!account.IsActive || request.IsActive == false) return Bad(LockedRoleChangeMessage);
                if (account.RoleId == RoleIds.Owner && await _context.Facilities.AnyAsync(f => f.OwnerId == id && !f.IsDeleted))
                    return Bad(OwnerHasFacilityRoleMessage);
            }

            var now = DateTimeOffset.UtcNow;
            if (roleChanged)
            {
                AuditTrail.Add(_context, adminId, ChangeRoleAction, "Accounts",
                    new { AccountId = id, RoleId = account.RoleId }, new { AccountId = id, RoleId = request.RoleId!.Value });
                account.RoleId = request.RoleId!.Value;
                // Token cũ mang vai trò cũ: bắt đăng nhập lại
                await RevokeSessionsAsync(account, now);
            }

            // true = khóa, false = mở khóa, null = không đổi
            bool? locking = request.IsActive.HasValue && request.IsActive.Value != account.IsActive ? !request.IsActive.Value : null;
            if (locking == true) await ApplyLockAsync(account, adminId, null, now);
            else if (locking == false) ApplyUnlock(account, adminId);
            account.ModifiedAt = now;

            await _context.SaveChangesAsync();
            if (locking.HasValue) await NotifyLockAsync(account, locking.Value);
            if (roleChanged)
                await NotifySafeAsync(account.Id, "Vai trò tài khoản đã thay đổi", "Quản trị viên đã đổi vai trò tài khoản của bạn. Vui lòng đăng nhập lại để tiếp tục sử dụng.");

            return new ApiResponse<AccountReponse?>
            {
                StatusCode = 200,
                Message = roleChanged ? "Cập nhật tài khoản thành công. Người dùng cần đăng nhập lại để nhận vai trò mới."
                    : locking == true && account.RoleId == RoleIds.Owner ? OwnerLockedResultMessage
                    : "Cập nhật tài khoản thành công",
                Data = await ReadAsync(id)
            };
        }

        public async Task<ApiResponse<object?>> DeleteAsync(Guid id)
        {
            var account = await _context.Accounts.FindAsync(id);
            if (account == null)
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 404,
                    Message = "Không tìm thấy tài khoản",
                    Data = null
                };
            }

            // Xóa mềm như khi người dùng tự xóa: giữ lịch sử đặt sân / giao dịch, chặn đăng nhập và thu hồi mọi phiên
            if (account.IsDeleted) return Fail(400, "Tài khoản đã bị xóa trước đó");
            if (account.RoleId == RoleIds.Admin) return Fail(403, AdminProtectedMessage);
            var wallet = await _context.Wallets.FirstOrDefaultAsync(w => w.UserId == id);
            if (wallet != null && (wallet.Balance != 0 || wallet.FrozenBalance != 0))
                return Fail(400, "Ví của tài khoản vẫn còn số dư hoặc tiền đang giữ, hãy xử lý ví trước khi xóa tài khoản");
            if (await _context.Facilities.AnyAsync(f => f.OwnerId == id && !f.IsDeleted))
                return Fail(400, "Tài khoản đang sở hữu cơ sở thể thao, hãy đóng hoặc chuyển cơ sở trước khi xóa tài khoản");

            var now = DateTimeOffset.UtcNow;
            // Cùng luật với người dùng tự xóa tài khoản
            if (await _context.Bookings.AnyAsync(b => b.HostId == id && !b.IsDeleted
                    && (b.Status == BookingStatus.PENDING || b.Status == BookingStatus.PAID) && b.CourtSlot.EndTime > now))
                return Fail(400, UpcomingBookingDeleteMessage);

            AccountRules.MarkDeleted(account, now);
            foreach (var t in await _context.RefreshTokens.Where(r => r.AccountId == id && !r.IsRevoked).ToListAsync()) t.IsRevoked = true;
            await _context.SaveChangesAsync();

            return new ApiResponse<object?>
            {
                StatusCode = 200,
                Message = "Đã xóa tài khoản",
                Data = null
            };
        }

        public async Task<ApiResponse<AccountReponse?>> ToggleStatusAsync(Guid id, Guid? adminId = null, string? reason = null)
        {
            var account = await _context.Accounts.FirstOrDefaultAsync(a => a.Id == id);
            if (account == null)
                return new ApiResponse<AccountReponse?> { StatusCode = 404, Message = "Không tìm thấy tài khoản", Data = null };
            if (account.IsDeleted) return Bad(DeletedAccountMessage);

            // Chỉ chặn khóa Quản trị viên; mở lại tài khoản Admin đang bị khóa (dữ liệu cũ) vẫn được
            if (account.RoleId == RoleIds.Admin && account.IsActive)
                return new ApiResponse<AccountReponse?> { StatusCode = 403, Message = AdminProtectedMessage, Data = null };

            reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
            if (reason != null && reason.Length > 500) return Bad("Lý do khóa tối đa 500 ký tự");

            var now = DateTimeOffset.UtcNow;
            bool locking = account.IsActive;
            if (locking) await ApplyLockAsync(account, adminId, reason, now);
            else ApplyUnlock(account, adminId);
            account.ModifiedAt = now;

            await _context.SaveChangesAsync();
            await NotifyLockAsync(account, locking);

            return new ApiResponse<AccountReponse?>
            {
                StatusCode = 200,
                Message = !locking ? "Đã kích hoạt tài khoản."
                    : account.RoleId == RoleIds.Owner ? OwnerLockedResultMessage
                    : "Đã khóa tài khoản thành công và thu hồi phiên đăng nhập.",
                Data = await ReadAsync(id)
            };
        }

        /// <summary>
        /// Khóa tài khoản (chưa SaveChanges). Người chơi: thu hồi mọi phiên. Chủ sân: giữ phiên để vận hành đơn đã có
        /// (quét QR, điểm danh, kết thúc ca); cơ sở ngừng nhận đặt sân mới vì FacilityRules xét Owner.IsActive
        /// </summary>
        private async Task ApplyLockAsync(Account account, Guid? adminId, string? reason, DateTimeOffset now)
        {
            account.IsActive = false;
            account.LockReason = reason;
            account.LockedAt = now;
            if (account.RoleId != RoleIds.Owner) await RevokeSessionsAsync(account, now);
            AuditTrail.Add(_context, adminId, LockAccountAction, "Accounts", null, new { AccountId = account.Id, Reason = reason });
        }

        private void ApplyUnlock(Account account, Guid? adminId)
        {
            account.IsActive = true;
            account.LockReason = null;
            account.LockedAt = null;
            AuditTrail.Add(_context, adminId, UnlockAccountAction, "Accounts", null, new { AccountId = account.Id });
        }

        private async Task RevokeSessionsAsync(Account account, DateTimeOffset now)
        {
            account.TokenRevokedAt = now;
            foreach (var t in await _context.RefreshTokens.Where(r => r.AccountId == account.Id && !r.IsRevoked).ToListAsync()) t.IsRevoked = true;
        }

        private Task NotifyLockAsync(Account account, bool locked)
        {
            if (!locked) return NotifySafeAsync(account.Id, "Tài khoản đã được mở khóa", "Quản trị viên đã mở khóa tài khoản của bạn.");
            var reason = account.LockReason == null ? "" : $" Lý do: {account.LockReason}.";
            return account.RoleId == RoleIds.Owner
                ? NotifySafeAsync(account.Id, "Tài khoản chủ sân bị khóa", AccountRules.OwnerLockedMessage + reason)
                : NotifySafeAsync(account.Id, "Tài khoản bị khóa", "Quản trị viên đã khóa tài khoản của bạn." + reason);
        }

        /// <summary>Lỗi gửi thông báo không làm hỏng thao tác của Admin</summary>
        private async Task NotifySafeAsync(Guid userId, string title, string body)
        {
            try { await _notificationService.SendAndLogNotificationAsync(userId, title, body, NotificationTypes.System); }
            catch (Exception ex) { _logger.LogWarning(ex, "Notify account {UserId} failed", userId); }
        }

        private string HashPassword(string password)
        {
            using var sha256 = SHA256.Create();
            var hashedBytes = sha256.ComputeHash(Encoding.UTF8.GetBytes(password));
            return BitConverter.ToString(hashedBytes).Replace("-", "").ToLowerInvariant();
        }

        private static ApiResponse<AccountReponse?> Bad(string message) => new() { StatusCode = 400, Message = message, Data = null };
        private static ApiResponse<object?> Fail(int statusCode, string message) => new() { StatusCode = statusCode, Message = message, Data = null };
    }
}
