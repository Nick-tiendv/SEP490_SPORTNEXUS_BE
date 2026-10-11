using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using System.Security.Claims;
using System.IdentityModel.Tokens.Jwt;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Extensions.Configuration;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    public class AuthService : IAuthService
    {
        private readonly ApplicationDbContext _context;
        private readonly IConfiguration _configuration;

        public AuthService(ApplicationDbContext context, IConfiguration configuration)
        {
            _context = context;
            _configuration = configuration;
        }
        public async Task<ApiResponse<object?>> RegisterAsync(RegisterRequest request)
        {
            // 1. Validate Username (Instagram-like: letters, numbers, '.', '_', no spaces, 3-30 chars)
            if (string.IsNullOrWhiteSpace(request.Username) || !Regex.IsMatch(request.Username, @"^[a-zA-Z0-9._]{3,30}$"))
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 400,
                    Message = "Tên đăng nhập không hợp lệ. Phải viết liền không dấu, từ 3-30 ký tự, chỉ chứa chữ cái, số, dấu chấm (.) hoặc gạch dưới (_).",
                    Data = null
                };
            }

            // 2. Validate Phone (Vietnam phone number: 03x, 05x, 07x, 08x, 09x or +84 / 84)
            if (string.IsNullOrWhiteSpace(request.Phone) || !Regex.IsMatch(request.Phone.Trim(), @"^(0|\+84|84)(3|5|7|8|9)[0-9]{8}$"))
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 400,
                    Message = "Số điện thoại không đúng định dạng Việt Nam (ví dụ: 0912345678 hoặc +84912345678).",
                    Data = null
                };
            }

            // 3. Validate Email (must have @ and valid domain extension like .com)
            if (string.IsNullOrWhiteSpace(request.Email) || !Regex.IsMatch(request.Email.Trim(), @"^[a-zA-Z0-9._%+-]+@[a-zA-Z0-9.-]+\.[a-zA-Z]{2,}$"))
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 400,
                    Message = "Email không đúng định dạng (phải chứa ký tự '@' và tên miền hợp lệ như .com).",
                    Data = null
                };
            }

            // 4. Validate FullName and Password
            if (string.IsNullOrWhiteSpace(request.FullName))
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 400,
                    Message = "Họ và tên không được để trống.",
                    Data = null
                };
            }

            if (string.IsNullOrWhiteSpace(request.Password) || request.Password.Length < 6)
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 400,
                    Message = "Mật khẩu phải có ít nhất 6 ký tự.",
                    Data = null
                };
            }

            // 5. Check Duplicates (Username, Phone, Email)
            if (await _context.Accounts.AnyAsync(a => a.Username == request.Username))
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 400,
                    Message = "Tên đăng nhập đã tồn tại.",
                    Data = null
                };
            }

            if (await _context.Accounts.AnyAsync(a => a.Phone == request.Phone.Trim()))
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 400,
                    Message = "Số điện thoại này đã được sử dụng.",
                    Data = null
                };
            }

            if (await _context.Accounts.AnyAsync(a => a.Email.ToLower() == request.Email.Trim().ToLower()))
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 400,
                    Message = "Email này đã được sử dụng.",
                    Data = null
                };
            }
            Guid targetRoleId = RoleIds.Player;
            if (!string.IsNullOrWhiteSpace(request.Role))
            {
                var roleNormalized = request.Role.Trim().ToLowerInvariant();
                if (roleNormalized == "courtowner" || roleNormalized == "owner")
                {
                    targetRoleId = RoleIds.Owner;
                }
            }

            var assignedRole = await _context.Roles
                .FirstOrDefaultAsync(r => r.Id == targetRoleId);
            if (assignedRole == null)
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 500,
                    Message = "Target role is not configured",
                    Data = null
                };
            }
            _context.Accounts.Add(new Account
            {
                Id = Guid.NewGuid(),
                Username = request.Username,
                PasswordHash = HashPassword(request.Password),
                FullName = request.FullName,
                Phone = request.Phone,
                Email = request.Email,
                RoleId = assignedRole.Id,
                WalletBalance = 0
            });
            await _context.SaveChangesAsync();
            return new ApiResponse<object?>
            {
                StatusCode = 200,
                Message = "Registration successful",
                Data = null
            };
        }

        public async Task<ApiResponse<object?>> RegisterAdminAsync(RegisterRequest request)
        {
            var exist = await _context.Accounts.FirstOrDefaultAsync(x => x.Username == request.Username || x.Email == request.Email);
            if (exist != null) return new ApiResponse<object?> { StatusCode = 400, Message = "Username or Email already exists", Data = null };

            var adminRole = await _context.Roles.FirstOrDefaultAsync(r => r.Id == RoleIds.Admin || r.Name == "Admin");
            if (adminRole == null) return new ApiResponse<object?> { StatusCode = 500, Message = "Admin role is not configured", Data = null };

            var acc = new Account {
                Id = Guid.NewGuid(),
                Username = request.Username,
                PasswordHash = HashPassword(request.Password),
                FullName = request.FullName,
                Phone = request.Phone,
                Email = request.Email,
                RoleId = adminRole.Id,
            };
            _context.Accounts.Add(acc);
            await _context.SaveChangesAsync();

            return new ApiResponse<object?> { StatusCode = 200, Message = "Admin created successful", Data = null };
        }

        public async Task<ApiResponse<LoginResponse?>> LoginAsync(LoginRequest request)
        {
            var account = await _context.Accounts
                .Include(a => a.Role)
                .FirstOrDefaultAsync(a => a.Username == request.Username);
            if (account == null || account.PasswordHash != HashPassword(request.Password))
            {
                return new ApiResponse<LoginResponse?>
                {
                    StatusCode = 401,
                    Message = "Invalid username or password",
                    Data = null
                };
            }
            var token = GenerateJwtToken(account);
            return new ApiResponse<LoginResponse?>
            {
                StatusCode = 200,
                Message = "Login successful",
                Data = new LoginResponse 
                { 
                    Token = token, 
                    UserId = account.Id, 
                    FullName = account.FullName, 
                    Role = account.Role?.Name ?? "Player" 
                }
            };
        }

        private string GenerateJwtToken(Account account)
        {
            var jwtKey = _configuration["Jwt:Key"] ?? "SportNexus_Super_Secret_Key_SEP490_FPTU_2026_Secure_JWT_Key_!@#$%";
            var jwtIssuer = _configuration["Jwt:Issuer"] ?? "SportNexusAPI";
            var jwtAudience = _configuration["Jwt:Audience"] ?? "SportNexusClients";
            var expireDays = 7;
            if (int.TryParse(_configuration["Jwt:ExpireDays"], out int days))
            {
                expireDays = days;
            }

            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey));
            var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

            var roleName = account.Role?.Name ?? "Player";
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, account.Id.ToString()),
                new Claim(ClaimTypes.Name, account.Username),
                new Claim(ClaimTypes.Role, roleName),
                new Claim(ClaimTypes.Email, account.Email ?? ""),
                new Claim("fullName", account.FullName ?? "")
            };

            var token = new JwtSecurityToken(
                issuer: jwtIssuer,
                audience: jwtAudience,
                claims: claims,
                expires: DateTime.UtcNow.AddDays(expireDays),
                signingCredentials: creds
            );

            return new JwtSecurityTokenHandler().WriteToken(token);
        }
        private string HashPassword(string password)
        {
            using var sha256 = SHA256.Create();
            var hashedBytes = sha256.ComputeHash(Encoding.UTF8.GetBytes(password));
            return BitConverter.ToString(hashedBytes).Replace("-", "").ToLowerInvariant();
        }
    }
}
