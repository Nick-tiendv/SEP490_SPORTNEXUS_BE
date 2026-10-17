using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Hồ sơ người dùng mở rộng: môn yêu thích + trình độ tự đánh giá (Player), xác minh danh tính eKYC (Owner)
    /// </summary>
    public class UserProfileService : IUserProfileService
    {
        public static readonly string[] SkillLevels = { "BEGINNER", "INTERMEDIATE", "ADVANCED", "PROFESSIONAL" };
        public const string Pending = "PENDING";
        public const string Approved = "APPROVED";
        public const string Rejected = "REJECTED";
        private const int MaxSports = 10;
        private const long MaxImageBytes = 5 * 1024 * 1024;
        private static readonly HashSet<string> AllowedImageTypes = new(StringComparer.OrdinalIgnoreCase) { "image/jpeg", "image/png", "image/webp" };
        private static readonly Regex IdNumberRegex = new(@"^[0-9]{12}$");

        private readonly ApplicationDbContext _context;
        private readonly IFileStorageService _fileStorage;
        private readonly INotificationService _notificationService;
        private readonly ILogger<UserProfileService> _logger;

        public UserProfileService(ApplicationDbContext context, IFileStorageService fileStorage, INotificationService notificationService, ILogger<UserProfileService> logger)
        {
            _context = context;
            _fileStorage = fileStorage;
            _notificationService = notificationService;
            _logger = logger;
        }

        // =========================================================================
        // MÔN YÊU THÍCH + TRÌNH ĐỘ
        // =========================================================================

        /// <summary>Kiểm tra danh sách môn gửi lên; trả về thông báo lỗi hoặc null</summary>
        public async Task<string?> ValidateSportsAsync(List<SportProfileItem>? sports)
        {
            if (sports == null || sports.Count == 0) return null;
            if (sports.Count > MaxSports) return $"Chỉ chọn tối đa {MaxSports} môn";
            if (sports.Select(s => s.SportCategoryId).Distinct().Count() != sports.Count) return "Mỗi môn chỉ chọn 1 lần";
            if (sports.Any(s => !SkillLevels.Contains((s.SkillLevel ?? "").Trim().ToUpperInvariant())))
                return $"Trình độ chỉ nhận: {string.Join(", ", SkillLevels)}";
            var ids = sports.Select(s => s.SportCategoryId).ToList();
            int found = await _context.SportCategories.CountAsync(c => ids.Contains(c.Id) && !c.IsDeleted);
            return found == ids.Count ? null : "Có môn thể thao không tồn tại hoặc đã ngừng sử dụng";
        }

        /// <summary>Thay toàn bộ danh sách môn của người dùng (không SaveChanges)</summary>
        public async Task ReplaceSportsAsync(Guid userId, List<SportProfileItem> sports)
        {
            var existing = await _context.UserSportProfiles.Where(p => p.UserId == userId && !p.IsDeleted).ToListAsync();
            foreach (var old in existing.Where(e => sports.All(s => s.SportCategoryId != e.SportCategoryId)))
                _context.UserSportProfiles.Remove(old);
            foreach (var item in sports)
            {
                var level = item.SkillLevel.Trim().ToUpperInvariant();
                var current = existing.FirstOrDefault(e => e.SportCategoryId == item.SportCategoryId);
                if (current == null)
                    _context.UserSportProfiles.Add(new UserSportProfile { Id = Guid.NewGuid(), UserId = userId, SportCategoryId = item.SportCategoryId, SkillLevel = level });
                else if (current.SkillLevel != level)
                {
                    current.SkillLevel = level;
                    current.UpdatedAt = DateTimeOffset.UtcNow;
                }
            }
        }

        public async Task<List<UserSportResponse>> GetSportsListAsync(Guid userId) =>
            await _context.UserSportProfiles.AsNoTracking()
                .Where(p => p.UserId == userId && !p.IsDeleted)
                .OrderBy(p => p.SportCategory.Name)
                .Select(p => new UserSportResponse { SportCategoryId = p.SportCategoryId, SportName = p.SportCategory.Name, SkillLevel = p.SkillLevel })
                .ToListAsync();

        public async Task<ApiResponse<List<UserSportResponse>?>> GetSportsAsync(Guid userId)
        {
            var data = await GetSportsListAsync(userId);
            return new() { StatusCode = 200, Message = data.Count == 0 ? "Bạn chưa chọn môn yêu thích nào" : "Success", Data = data };
        }

        public async Task<ApiResponse<List<UserSportResponse>?>> UpdateSportsAsync(Guid userId, UpdateUserSportsRequest request)
        {
            var sports = request?.Sports ?? new List<SportProfileItem>();
            var error = await ValidateSportsAsync(sports);
            if (error != null) return Fail<List<UserSportResponse>?>(400, error);
            if (!await _context.Accounts.AnyAsync(a => a.Id == userId)) return Fail<List<UserSportResponse>?>(404, "Không tìm thấy tài khoản");

            await ReplaceSportsAsync(userId, sports);
            await _context.SaveChangesAsync();
            return new() { StatusCode = 200, Message = "Đã cập nhật môn yêu thích", Data = await GetSportsListAsync(userId) };
        }

        // =========================================================================
        // eKYC CHỦ SÂN
        // =========================================================================

        /// <summary>Trạng thái xác minh mới nhất của chủ sân: null (chưa gửi) | PENDING | APPROVED | REJECTED</summary>
        public Task<string?> GetVerificationStatusAsync(Guid userId) =>
            _context.OwnerVerifications.AsNoTracking()
                .Where(v => v.UserId == userId && !v.IsDeleted)
                .OrderByDescending(v => v.CreatedAt)
                .Select(v => v.Status)
                .FirstOrDefaultAsync();

        public async Task<ApiResponse<UploadImageResponse?>> UploadVerificationImageAsync(Guid userId, Stream stream, string fileName, string? contentType, long length)
        {
            if (length <= 0) return Fail<UploadImageResponse?>(400, "Vui lòng chọn ảnh");
            if (length > MaxImageBytes) return Fail<UploadImageResponse?>(400, "Ảnh không được vượt quá 5MB");
            if (!AllowedImageTypes.Contains(contentType ?? "")) return Fail<UploadImageResponse?>(400, "Chỉ hỗ trợ ảnh JPG, PNG hoặc WEBP");
            try
            {
                var url = await _fileStorage.UploadImageAsync(stream, fileName, $"sportnexus/kyc/{userId}", squareCrop: false);
                return new() { StatusCode = 201, Message = "Tải ảnh lên thành công", Data = new UploadImageResponse { Url = url } };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Upload KYC image failed for user {UserId}", userId);
                return Fail<UploadImageResponse?>(500, "Tải ảnh lên thất bại, vui lòng thử lại sau");
            }
        }

        public async Task<ApiResponse<OwnerVerificationResponse?>> SubmitVerificationAsync(Guid userId, SubmitOwnerVerificationRequest request)
        {
            if (request == null) return Fail<OwnerVerificationResponse?>(400, "Dữ liệu không hợp lệ");
            var fullName = request.FullName?.Trim();
            var idNumber = request.IdNumber?.Replace(" ", "").Trim();
            if (string.IsNullOrWhiteSpace(fullName) || fullName.Length > 100) return Fail<OwnerVerificationResponse?>(400, "Vui lòng nhập họ tên đúng như trên CCCD (tối đa 100 ký tự)");
            if (idNumber == null || !IdNumberRegex.IsMatch(idNumber)) return Fail<OwnerVerificationResponse?>(400, "Số CCCD phải gồm đúng 12 chữ số");
            var age = DateTime.Today.Year - request.DateOfBirth.Year - (DateTime.Today.DayOfYear < request.DateOfBirth.DayOfYear ? 1 : 0);
            if (request.DateOfBirth == default || age < 18 || age > 100) return Fail<OwnerVerificationResponse?>(400, "Chủ sân phải từ 18 tuổi trở lên");
            if (request.Address != null && request.Address.Length > 300) return Fail<OwnerVerificationResponse?>(400, "Địa chỉ tối đa 300 ký tự");
            foreach (var (url, label) in new[] { (request.IdFrontImageUrl, "ảnh mặt trước CCCD"), (request.IdBackImageUrl, "ảnh mặt sau CCCD"), (request.SelfieImageUrl, "ảnh chân dung cầm CCCD") })
                if (!IsHttpUrl(url)) return Fail<OwnerVerificationResponse?>(400, $"Vui lòng tải lên {label}");
            if (!string.IsNullOrWhiteSpace(request.BusinessLicenseUrl) && !IsHttpUrl(request.BusinessLicenseUrl))
                return Fail<OwnerVerificationResponse?>(400, "Link giấy phép kinh doanh không hợp lệ");

            var status = await GetVerificationStatusAsync(userId);
            if (status == Pending) return Fail<OwnerVerificationResponse?>(400, "Hồ sơ của bạn đang chờ Quản trị viên duyệt");
            if (status == Approved) return Fail<OwnerVerificationResponse?>(400, "Tài khoản đã được xác minh");
            if (await _context.OwnerVerifications.AnyAsync(v => v.IdNumber == idNumber && v.UserId != userId && v.Status == Approved && !v.IsDeleted))
                return Fail<OwnerVerificationResponse?>(409, "Số CCCD này đã được dùng để xác minh tài khoản khác");

            var v = new OwnerVerification
            {
                Id = Guid.NewGuid(), UserId = userId, FullName = fullName.ToUpperInvariant(), IdNumber = idNumber, DateOfBirth = DateTime.SpecifyKind(request.DateOfBirth.Date, DateTimeKind.Utc),
                Address = string.IsNullOrWhiteSpace(request.Address) ? null : request.Address.Trim(),
                IdFrontImageUrl = request.IdFrontImageUrl!.Trim(), IdBackImageUrl = request.IdBackImageUrl!.Trim(), SelfieImageUrl = request.SelfieImageUrl!.Trim(),
                BusinessLicenseUrl = string.IsNullOrWhiteSpace(request.BusinessLicenseUrl) ? null : request.BusinessLicenseUrl.Trim(),
                Status = Pending
            };
            _context.OwnerVerifications.Add(v);
            await _context.SaveChangesAsync();
            return new() { StatusCode = 201, Message = "Đã gửi hồ sơ xác minh, vui lòng chờ Quản trị viên duyệt", Data = Map(v, null, maskId: false) };
        }

        public async Task<ApiResponse<OwnerVerificationResponse?>> GetMyVerificationAsync(Guid userId)
        {
            var v = await _context.OwnerVerifications.AsNoTracking().Where(x => x.UserId == userId && !x.IsDeleted)
                .OrderByDescending(x => x.CreatedAt).FirstOrDefaultAsync();
            if (v == null) return new() { StatusCode = 200, Message = "Bạn chưa gửi hồ sơ xác minh", Data = null };
            return new() { StatusCode = 200, Message = "Success", Data = Map(v, null, maskId: false) };
        }

        public async Task<ApiResponse<PagedResponse<OwnerVerificationResponse>?>> GetVerificationsAsync(string? status, string? keyword, int page, int pageSize)
        {
            page = page < 1 ? 1 : page;
            pageSize = pageSize < 1 ? 20 : Math.Min(pageSize, 100);
            var query = _context.OwnerVerifications.AsNoTracking().Where(v => !v.IsDeleted);
            if (!string.IsNullOrWhiteSpace(status))
            {
                var s = status.Trim().ToUpperInvariant();
                if (s is not (Pending or Approved or Rejected)) return Fail<PagedResponse<OwnerVerificationResponse>?>(400, "status chỉ nhận: PENDING, APPROVED, REJECTED");
                query = query.Where(v => v.Status == s);
            }
            if (!string.IsNullOrWhiteSpace(keyword))
            {
                var pattern = $"%{keyword.Trim()}%";
                query = query.Where(v => EF.Functions.ILike(v.FullName, pattern) || EF.Functions.ILike(v.User.FullName, pattern)
                    || EF.Functions.ILike(v.User.Email, pattern) || v.User.Phone.Contains(keyword.Trim()));
            }
            int total = await query.CountAsync();
            var rows = await query.OrderBy(v => v.Status == Pending ? 0 : 1).ThenByDescending(v => v.CreatedAt)
                .Skip((page - 1) * pageSize).Take(pageSize)
                .Select(v => new { V = v, v.User.FullName, v.User.Email, v.User.Phone })
                .ToListAsync();
            var items = rows.Select(r => { var m = Map(r.V, r.FullName, maskId: true); m.AccountEmail = r.Email; m.AccountPhone = r.Phone; return m; }).ToList();
            return new()
            {
                StatusCode = 200, Message = total == 0 ? "Không có hồ sơ nào" : "Success",
                Data = new PagedResponse<OwnerVerificationResponse> { Page = page, PageSize = pageSize, TotalItems = total, Items = items }
            };
        }

        public async Task<ApiResponse<OwnerVerificationResponse?>> GetVerificationDetailAsync(Guid id)
        {
            var row = await _context.OwnerVerifications.AsNoTracking().Where(v => v.Id == id && !v.IsDeleted)
                .Select(v => new { V = v, v.User.FullName, v.User.Email, v.User.Phone }).FirstOrDefaultAsync();
            if (row == null) return Fail<OwnerVerificationResponse?>(404, "Không tìm thấy hồ sơ xác minh");
            var m = Map(row.V, row.FullName, maskId: false);
            m.AccountEmail = row.Email;
            m.AccountPhone = row.Phone;
            return new() { StatusCode = 200, Message = "Success", Data = m };
        }

        public async Task<ApiResponse<OwnerVerificationResponse?>> ReviewVerificationAsync(Guid adminId, Guid id, bool approve, string? reason)
        {
            reason = reason?.Trim();
            if (!approve && (string.IsNullOrWhiteSpace(reason) || reason.Length > 500)) return Fail<OwnerVerificationResponse?>(400, "Vui lòng nhập lý do từ chối (tối đa 500 ký tự)");

            var v = await _context.OwnerVerifications.FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);
            if (v == null) return Fail<OwnerVerificationResponse?>(404, "Không tìm thấy hồ sơ xác minh");
            if (v.Status != Pending) return Fail<OwnerVerificationResponse?>(400, "Hồ sơ đã được xử lý trước đó");
            if (approve && await _context.OwnerVerifications.AnyAsync(x => x.IdNumber == v.IdNumber && x.UserId != v.UserId && x.Status == Approved && !x.IsDeleted))
                return Fail<OwnerVerificationResponse?>(409, "Số CCCD này đã được dùng để xác minh tài khoản khác");

            v.Status = approve ? Approved : Rejected;
            v.RejectReason = approve ? null : reason;
            v.ReviewedById = adminId;
            v.ReviewedAt = DateTimeOffset.UtcNow;
            await _context.SaveChangesAsync();

            try
            {
                await _notificationService.SendAndLogNotificationAsync(v.UserId,
                    approve ? "Tài khoản chủ sân đã được xác minh" : "Hồ sơ xác minh chưa được duyệt",
                    approve ? "Hồ sơ eKYC của bạn đã được duyệt. Bạn có thể tạo cơ sở thể thao ngay bây giờ."
                            : $"Hồ sơ eKYC chưa được duyệt. Lý do: {reason}. Bạn hãy gửi lại hồ sơ.",
                    NotificationTypes.System);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Notify KYC review failed for user {UserId}", v.UserId);
            }
            return new() { StatusCode = 200, Message = approve ? "Đã duyệt hồ sơ" : "Đã từ chối hồ sơ", Data = Map(v, null, maskId: false) };
        }

        private static OwnerVerificationResponse Map(OwnerVerification v, string? accountName, bool maskId) => new()
        {
            Id = v.Id, UserId = v.UserId, AccountName = accountName, FullName = v.FullName,
            // Danh sách chỉ hiện 4 số cuối CCCD; chi tiết mới hiện đủ
            IdNumber = maskId ? new string('*', Math.Max(0, v.IdNumber.Length - 4)) + v.IdNumber[^4..] : v.IdNumber,
            DateOfBirth = v.DateOfBirth, Address = v.Address,
            IdFrontImageUrl = maskId ? null : v.IdFrontImageUrl, IdBackImageUrl = maskId ? null : v.IdBackImageUrl,
            SelfieImageUrl = maskId ? null : v.SelfieImageUrl, BusinessLicenseUrl = maskId ? null : v.BusinessLicenseUrl,
            Status = v.Status, RejectReason = v.RejectReason, ReviewedAt = v.ReviewedAt, CreatedAt = v.CreatedAt
        };

        private static bool IsHttpUrl(string? url) =>
            !string.IsNullOrWhiteSpace(url) && url.Length <= 1000 && Uri.TryCreate(url.Trim(), UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp);

        private static ApiResponse<T> Fail<T>(int statusCode, string message) => new() { StatusCode = statusCode, Message = message, Data = default };
    }
}
