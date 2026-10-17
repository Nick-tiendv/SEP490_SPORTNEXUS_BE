using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Services.IServices;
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
                    Message = "Account not found",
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
            if (await _context.Accounts.AnyAsync(x => x.Username == request.Username))
            {
                return new ApiResponse<AccountReponse?>
                {
                    StatusCode = 400,
                    Message = "Username already exists",
                    Data = null
                };
            }

            var role = await _context.Roles.FindAsync(request.RoleId);
            if (role == null)
            {
                return new ApiResponse<AccountReponse?>
                {
                    StatusCode = 400,
                    Message = "Invalid role",
                    Data = null
                };
            }

            var account = new Account
            {
                Id = Guid.NewGuid(),
                Username = request.Username,
                PasswordHash = HashPassword(request.Password ?? Guid.NewGuid().ToString()),
                FullName = request.FullName,
                RoleId = request.RoleId,
                WalletBalance = 0, // Số dư chỉ thay đổi qua ví (nạp tiền / điều chỉnh có ghi lý do)
                Phone = request.Phone,
                Email = request.Email,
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
                Message = "Created",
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
                    Message = "Account not found",
                    Data = null
                };
            }

            if (!string.IsNullOrWhiteSpace(request.Username) && request.Username != account.Username)
            {
                if (await _context.Accounts.AnyAsync(x => x.Username == request.Username && x.Id != id))
                {
                    return new ApiResponse<AccountReponse?>
                    {
                        StatusCode = 400,
                        Message = "Username already in use",
                        Data = null
                    };
                }
                account.Username = request.Username;
            }

            if (!string.IsNullOrWhiteSpace(request.Password))
            {
                account.PasswordHash = HashPassword(request.Password);
            }

            if (!string.IsNullOrWhiteSpace(request.FullName))
            {
                account.FullName = request.FullName;
            }

            if (request.RoleId.HasValue)
            {
                var role = await _context.Roles.FindAsync(request.RoleId.Value);
                if (role == null)
                {
                    return new ApiResponse<AccountReponse?>
                    {
                        StatusCode = 400,
                        Message = "Invalid role",
                        Data = null
                    };
                }
                account.RoleId = request.RoleId.Value;
            }

            if (!string.IsNullOrWhiteSpace(request.Phone)) account.Phone = request.Phone;
            if (!string.IsNullOrWhiteSpace(request.Email)) account.Email = request.Email;
            if (request.AvatarUrl != null) account.AvatarUrl = request.AvatarUrl;
            if (request.FairPlayScore.HasValue) account.FairPlayScore = request.FairPlayScore.Value;
            if (request.IsActive.HasValue) account.IsActive = request.IsActive.Value;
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
                Message = "Updated",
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
                    Message = "Account not found",
                    Data = null
                };
            }

            _context.Accounts.Remove(account);
            await _context.SaveChangesAsync();

            return new ApiResponse<object?>
            {
                StatusCode = 200,
                Message = "Deleted",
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
                    Message = "Account not found",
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
    }
}
