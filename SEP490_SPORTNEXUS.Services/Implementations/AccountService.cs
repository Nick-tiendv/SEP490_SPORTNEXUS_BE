using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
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

        public AccountService(ApplicationDbContext context)
        {
            _context = context;
        }

        private Task<decimal> GetWalletBalanceAsync(Guid userId) =>
            _context.Wallets.Where(w => w.UserId == userId).Select(w => w.Balance).FirstOrDefaultAsync();

        public async Task<ApiResponse<IEnumerable<AccountReponse>>> GetAllAsync()
        {
            var accounts = await _context.Accounts
                .Include(a => a.Role)
                .Select(a => new AccountReponse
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
                    ModifiedAt = a.ModifiedAt
                })
                .ToListAsync();

            return new ApiResponse<IEnumerable<AccountReponse>>
            {
                StatusCode = 200,
                Message = "Success",
                Data = accounts
            };
        }

        public async Task<ApiResponse<AccountReponse?>> GetByIdAsync(Guid id)
        {
            var account = await _context.Accounts
                .AsNoTracking()
                .Where(a => a.Id == id)
                .Select(a => new AccountReponse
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
                    ModifiedAt = a.ModifiedAt
                })
                .FirstOrDefaultAsync();

            if (account == null)
            {
                return new ApiResponse<AccountReponse?>
                {
                    StatusCode = 404,
                    Message = "Không tìm thấy tài khoản",
                    Data = null
                };
            }

            return new ApiResponse<AccountReponse?>
            {
                StatusCode = 200,
                Message = "Success",
                Data = account
            };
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
            {
                return new ApiResponse<IEnumerable<AccountReponse>>
                {
                    StatusCode = 400,
                    Message = "Số điện thoại không được để trống",
                    Data = null
                };
            }

            var phoneFormats = GeneratePossiblePhoneFormats(phone);

            var accounts = await _context.Accounts
                .AsNoTracking()
                .Where(a => phoneFormats.Contains(a.Phone))
                .Select(a => new AccountReponse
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
                    ModifiedAt = a.ModifiedAt
                })
                .ToListAsync();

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
                WalletBalance = 0, // Số dư chỉ thay đổi qua ví (nạp tiền / điều chỉnh có ghi lý do)
                Phone = cleanPhone,
                Email = AccountRules.NormalizeEmail(request.Email),
                AvatarUrl = request.AvatarUrl,
                FairPlayScore = request.FairPlayScore,
                IsActive = request.IsActive
            };

            _context.Accounts.Add(account);
            await _context.SaveChangesAsync();

            var dto = new AccountReponse
            {
                Id = account.Id,
                Username = account.Username,
                FullName = account.FullName,
                RoleId = account.RoleId,
                RoleName = role.Name,
                WalletBalance = await GetWalletBalanceAsync(account.Id),
                Phone = account.Phone,
                Email = account.Email,
                AvatarUrl = account.AvatarUrl,
                FairPlayScore = account.FairPlayScore,
                IsActive = account.IsActive,
                CreateAt = account.CreateAt,
                ModifiedAt = account.ModifiedAt
            };

            return new ApiResponse<AccountReponse?>
            {
                StatusCode = 201,
                Message = "Tạo tài khoản thành công",
                Data = dto
            };
        }

        public async Task<ApiResponse<AccountReponse?>> UpdateAsync(Guid id, UpdateAccountRequest request)
        {
            var account = await _context.Accounts.FindAsync(id);
            if (account == null)
            {
                return new ApiResponse<AccountReponse?>
                {
                    StatusCode = 404,
                    Message = "Không tìm thấy tài khoản",
                    Data = null
                };
            }

            // Chỉ kiểm tra các trường có gửi lên; cùng luật định dạng như đăng ký
            string? newUsername = !string.IsNullOrWhiteSpace(request.Username) && request.Username != account.Username ? request.Username : null;
            string? newPhone = !string.IsNullOrWhiteSpace(request.Phone) ? AccountRules.NormalizePhone(request.Phone) : null;
            if (newPhone == account.Phone) newPhone = null;
            string? newEmail = !string.IsNullOrWhiteSpace(request.Email) ? AccountRules.NormalizeEmail(request.Email) : null;
            if (newEmail != null && newEmail == account.Email.ToLower()) newEmail = null;

            if (newUsername != null && !AccountRules.IsValidUsername(newUsername)) return Bad(AccountRules.InvalidUsername);
            if (newPhone != null && !AccountRules.IsValidPhone(newPhone)) return Bad(AccountRules.InvalidPhone);
            if (newEmail != null && !AccountRules.IsValidEmail(newEmail)) return Bad(AccountRules.InvalidEmail);
            if (request.FullName != null && AccountRules.ValidateFullName(request.FullName) is string nameError) return Bad(nameError);
            if (!string.IsNullOrEmpty(request.Password) && AccountRules.ValidatePassword(request.Password) is string passwordError) return Bad(passwordError);
            if (request.FairPlayScore.HasValue && (request.FairPlayScore < 0 || request.FairPlayScore > FairPlayRules.MaxScore)) return Bad("Điểm Fair Play phải từ 0 đến 100");
            if (AccountRules.ValidateAvatarUrl(request.AvatarUrl) is string avatarError) return Bad(avatarError);

            var duplicateError = await AccountRules.FindDuplicateAsync(_context, newUsername, newPhone, newEmail, id);
            if (duplicateError != null) return Bad(duplicateError);

            if (request.RoleId.HasValue)
            {
                var role = await _context.Roles.FindAsync(request.RoleId.Value);
                if (role == null) return Bad("Vai trò không hợp lệ");
                account.RoleId = request.RoleId.Value;
            }

            if (newUsername != null) account.Username = newUsername;
            if (newPhone != null) { account.Phone = newPhone; account.IsPhoneVerified = false; }
            if (newEmail != null) { account.Email = newEmail; account.IsEmailVerified = false; }
            if (request.FullName != null) account.FullName = request.FullName.Trim();
            if (request.AvatarUrl != null) account.AvatarUrl = string.IsNullOrWhiteSpace(request.AvatarUrl) ? null : request.AvatarUrl.Trim();
            if (request.FairPlayScore.HasValue) account.FairPlayScore = request.FairPlayScore.Value;
            if (request.IsActive.HasValue) account.IsActive = request.IsActive.Value;

            // Đổi mật khẩu hoặc khóa tài khoản: đăng xuất mọi phiên đang dùng
            bool revokeSessions = !string.IsNullOrEmpty(request.Password) || request.IsActive == false;
            if (!string.IsNullOrEmpty(request.Password))
            {
                account.PasswordHash = HashPassword(request.Password);
                account.HasPassword = true;
            }
            if (revokeSessions)
            {
                account.TokenRevokedAt = DateTimeOffset.UtcNow;
                foreach (var t in await _context.RefreshTokens.Where(r => r.AccountId == id && !r.IsRevoked).ToListAsync()) t.IsRevoked = true;
            }
            account.ModifiedAt = DateTimeOffset.UtcNow;

            await _context.SaveChangesAsync();

            var updated = await _context.Accounts
                .Include(a => a.Role)
                .FirstOrDefaultAsync(a => a.Id == id);

            var dto = new AccountReponse
            {
                Id = updated!.Id,
                Username = updated.Username,
                FullName = updated.FullName,
                RoleId = updated.RoleId,
                RoleName = updated.Role.Name,
                WalletBalance = await GetWalletBalanceAsync(updated.Id),
                Phone = updated.Phone,
                Email = updated.Email,
                AvatarUrl = updated.AvatarUrl,
                FairPlayScore = updated.FairPlayScore,
                IsActive = updated.IsActive,
                CreateAt = updated.CreateAt,
                ModifiedAt = updated.ModifiedAt
            };

            return new ApiResponse<AccountReponse?>
            {
                StatusCode = 200,
                Message = "Cập nhật tài khoản thành công",
                Data = dto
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
            var wallet = await _context.Wallets.FirstOrDefaultAsync(w => w.UserId == id);
            if (wallet != null && (wallet.Balance != 0 || wallet.FrozenBalance != 0))
                return Fail(400, "Ví của tài khoản vẫn còn số dư hoặc tiền đang giữ, hãy xử lý ví trước khi xóa tài khoản");
            if (await _context.Facilities.AnyAsync(f => f.OwnerId == id && !f.IsDeleted))
                return Fail(400, "Tài khoản đang sở hữu cơ sở thể thao, hãy đóng hoặc chuyển cơ sở trước khi xóa tài khoản");

            var now = DateTimeOffset.UtcNow;
            account.IsDeleted = true;
            account.IsActive = false;
            account.TokenRevokedAt = now;
            account.ModifiedAt = now;
            foreach (var t in await _context.RefreshTokens.Where(r => r.AccountId == id && !r.IsRevoked).ToListAsync()) t.IsRevoked = true;
            await _context.SaveChangesAsync();

            return new ApiResponse<object?>
            {
                StatusCode = 200,
                Message = "Đã xóa tài khoản",
                Data = null
            };
        }

        public async Task<ApiResponse<AccountReponse?>> ToggleStatusAsync(Guid id)
        {
            var account = await _context.Accounts
                .Include(a => a.Role)
                .FirstOrDefaultAsync(a => a.Id == id);

            if (account == null)
            {
                return new ApiResponse<AccountReponse?>
                {
                    StatusCode = 404,
                    Message = "Không tìm thấy tài khoản",
                    Data = null
                };
            }

            account.IsActive = !account.IsActive;
            account.ModifiedAt = DateTimeOffset.UtcNow;

            if (!account.IsActive)
            {
                // Khi khóa tài khoản, thu hồi mọi token hiện tại
                account.TokenRevokedAt = DateTimeOffset.UtcNow;
                var tokens = await _context.RefreshTokens.Where(r => r.AccountId == account.Id && !r.IsRevoked).ToListAsync();
                foreach (var t in tokens)
                {
                    t.IsRevoked = true;
                }
            }

            await _context.SaveChangesAsync();

            var dto = new AccountReponse
            {
                Id = account.Id,
                Username = account.Username,
                FullName = account.FullName,
                RoleId = account.RoleId,
                RoleName = account.Role.Name,
                WalletBalance = await GetWalletBalanceAsync(account.Id),
                Phone = account.Phone,
                Email = account.Email,
                AvatarUrl = account.AvatarUrl,
                FairPlayScore = account.FairPlayScore,
                IsActive = account.IsActive,
                CreateAt = account.CreateAt,
                ModifiedAt = account.ModifiedAt
            };

            return new ApiResponse<AccountReponse?>
            {
                StatusCode = 200,
                Message = account.IsActive ? "Đã kích hoạt tài khoản." : "Đã khóa tài khoản thành công và thu hồi phiên đăng nhập.",
                Data = dto
            };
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
