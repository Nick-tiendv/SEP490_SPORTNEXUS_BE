using SEP490_SPORTNEXUS_BE.Services.Helpers;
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
        /// <summary>Admin thu hồi xác minh đã duyệt</summary>
        public const string Revoked = "REVOKED";
        private const int MaxSports = 10;
        private const long MaxImageBytes = 5 * 1024 * 1024;
        private const int MaxVerificationFiles = 4;
        private static readonly HashSet<string> AllowedImageTypes = new(StringComparer.OrdinalIgnoreCase) { "image/jpeg", "image/png", "image/webp" };
        private static readonly Regex IdNumberRegex = new(@"^[0-9]{12}$");

        private readonly ApplicationDbContext _context;
        private readonly IFileStorageService _fileStorage;
        private readonly INotificationService _notificationService;
        private readonly ILogger<UserProfileService> _logger;
        private readonly Microsoft.Extensions.Configuration.IConfiguration _configuration;

        public UserProfileService(ApplicationDbContext context, IFileStorageService fileStorage, INotificationService notificationService, ILogger<UserProfileService> logger,
            Microsoft.Extensions.Configuration.IConfiguration configuration)
        {
            _configuration = configuration;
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

        /// <summary>
        /// Thay toàn bộ danh sách môn của người dùng (không SaveChanges). Môn bị Admin xóa (xóa mềm) được ẩn khỏi danh sách
        /// và không bị đụng tới khi thay; khôi phục môn là hiện lại
        /// </summary>
        public async Task ReplaceSportsAsync(Guid userId, List<SportProfileItem> sports)
        {
            var existing = await _context.UserSportProfiles.Where(p => p.UserId == userId && !p.IsDeleted && !p.SportCategory.IsDeleted).ToListAsync();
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
                .Where(p => p.UserId == userId && !p.IsDeleted && !p.SportCategory.IsDeleted)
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
        // KHẢO SÁT NGƯỜI CHƠI (môn, trình độ, nội dung hay chơi, lịch rảnh, sở thích)
        // =========================================================================

        public static readonly string[] Genders = { "MALE", "FEMALE" };
        public static readonly string[] Goals = { "EXCHANGE", "TRAINING", "COMPETITION" };
        public static readonly string[] Frequencies = { "RARELY", "WEEKLY_1_2", "WEEKLY_3_PLUS" };
        private const int MaxAvailabilitySlots = 28;
        private const int MaxFormatsPerSport = 5;

        public async Task<ApiResponse<OnboardingResponse?>> GetOnboardingAsync(Guid userId)
        {
            var account = await _context.Accounts.AsNoTracking().Where(a => a.Id == userId)
                .Select(a => new { a.Gender, a.OnboardingCompletedAt }).FirstOrDefaultAsync();
            if (account == null) return Fail<OnboardingResponse?>(404, "Không tìm thấy tài khoản");

            var sports = await _context.UserSportProfiles.AsNoTracking()
                .Where(p => p.UserId == userId && !p.IsDeleted && !p.SportCategory.IsDeleted)
                .OrderBy(p => p.SportCategory.Name)
                .Select(p => new { p.SportCategoryId, SportName = p.SportCategory.Name, p.SkillLevel, p.PreferredFormats })
                .ToListAsync();
            var slots = await _context.UserAvailabilities.AsNoTracking()
                .Where(a => a.UserId == userId && !a.IsDeleted)
                .OrderBy(a => a.DayOfWeek).ThenBy(a => a.StartTime)
                .ToListAsync();
            var pref = await _context.UserPreferences.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == userId && !p.IsDeleted);

            var data = new OnboardingResponse
            {
                IsCompleted = account.OnboardingCompletedAt != null,
                CompletedAt = account.OnboardingCompletedAt,
                Gender = account.Gender,
                Sports = sports.Select(s => new OnboardingSportResponse
                {
                    SportCategoryId = s.SportCategoryId, SportName = s.SportName, SkillLevel = s.SkillLevel,
                    PreferredFormats = string.IsNullOrEmpty(s.PreferredFormats) ? new() : s.PreferredFormats.Split(',').ToList()
                }).ToList(),
                Availability = slots.Select(a => new AvailabilityItem { DayOfWeek = a.DayOfWeek, StartTime = a.StartTime.ToString("HH:mm"), EndTime = a.EndTime.ToString("HH:mm") }).ToList(),
                Latitude = pref?.Latitude, Longitude = pref?.Longitude, RadiusKm = pref?.RadiusKm,
                MaxPricePerHour = pref?.MaxPricePerHour, Goal = pref?.Goal, Frequency = pref?.Frequency
            };
            return new() { StatusCode = 200, Message = data.IsCompleted ? "Success" : "Bạn chưa hoàn thành khảo sát người chơi", Data = data };
        }

        public async Task<ApiResponse<OnboardingResponse?>> SaveOnboardingAsync(Guid userId, OnboardingRequest request)
        {
            if (request == null) return Fail<OnboardingResponse?>(400, "Dữ liệu khảo sát không hợp lệ");
            var gender = string.IsNullOrWhiteSpace(request.Gender) ? null : request.Gender.Trim().ToUpperInvariant();
            if (gender != null && !Genders.Contains(gender)) return Fail<OnboardingResponse?>(400, $"Giới tính chỉ nhận: {string.Join(", ", Genders)}");

            var sports = request.Sports ?? new();
            if (sports.Count == 0) return Fail<OnboardingResponse?>(400, "Vui lòng chọn ít nhất 1 môn hay chơi");
            var sportError = await ValidateSportsAsync(sports.Select(s => new SportProfileItem { SportCategoryId = s.SportCategoryId, SkillLevel = s.SkillLevel }).ToList());
            if (sportError != null) return Fail<OnboardingResponse?>(400, sportError);
            var formats = new Dictionary<Guid, string?>();
            foreach (var s in sports)
            {
                var list = (s.PreferredFormats ?? new()).Select(f => (f ?? "").Trim().ToUpperInvariant()).Where(f => f.Length > 0).Distinct().ToList();
                if (list.Count > MaxFormatsPerSport) return Fail<OnboardingResponse?>(400, $"Mỗi môn chọn tối đa {MaxFormatsPerSport} nội dung hay chơi");
                if (list.Any(f => f is not ("SINGLES" or "DOUBLES") && !(int.TryParse(f, out var n) && n >= 1 && n <= Helpers.SportTeamFormats.MaxTeamSize)))
                    return Fail<OnboardingResponse?>(400, $"Nội dung hay chơi chỉ nhận SINGLES, DOUBLES hoặc số người mỗi đội (1 - {Helpers.SportTeamFormats.MaxTeamSize})");
                formats[s.SportCategoryId] = list.Count == 0 ? null : string.Join(",", list);
            }

            var availability = request.Availability ?? new();
            if (availability.Count == 0) return Fail<OnboardingResponse?>(400, "Vui lòng chọn ít nhất 1 khung giờ rảnh");
            if (availability.Count > MaxAvailabilitySlots) return Fail<OnboardingResponse?>(400, $"Chỉ chọn tối đa {MaxAvailabilitySlots} khung giờ rảnh");
            var slots = new List<(int Day, TimeOnly Start, TimeOnly End)>();
            foreach (var a in availability)
            {
                if (a.DayOfWeek < 0 || a.DayOfWeek > 6) return Fail<OnboardingResponse?>(400, "Thứ trong tuần chỉ nhận 0 (Chủ nhật) đến 6 (Thứ bảy)");
                if (!TimeOnly.TryParseExact(a.StartTime ?? "", "HH:mm", out var start) || !TimeOnly.TryParseExact(a.EndTime ?? "", "HH:mm", out var end))
                    return Fail<OnboardingResponse?>(400, "Giờ rảnh phải theo định dạng HH:mm");
                if (end <= start) return Fail<OnboardingResponse?>(400, "Giờ kết thúc phải sau giờ bắt đầu");
                if (slots.Any(x => x.Day == a.DayOfWeek && start < x.End && x.Start < end)) return Fail<OnboardingResponse?>(400, "Các khung giờ rảnh trong cùng 1 ngày không được trùng nhau");
                slots.Add((a.DayOfWeek, start, end));
            }

            if (request.Latitude.HasValue != request.Longitude.HasValue) return Fail<OnboardingResponse?>(400, "Vị trí phải có cả vĩ độ và kinh độ");
            if (request.Latitude is < -90 or > 90 || request.Longitude is < -180 or > 180) return Fail<OnboardingResponse?>(400, "Vị trí không hợp lệ");
            if (request.RadiusKm is < 1 or > 50) return Fail<OnboardingResponse?>(400, "Bán kính di chuyển phải từ 1 đến 50 km");
            if (request.MaxPricePerHour is <= 0 or > 10_000_000) return Fail<OnboardingResponse?>(400, "Mức giá mỗi giờ phải lớn hơn 0 và không quá 10.000.000 Điểm");
            var goal = string.IsNullOrWhiteSpace(request.Goal) ? null : request.Goal.Trim().ToUpperInvariant();
            if (goal != null && !Goals.Contains(goal)) return Fail<OnboardingResponse?>(400, $"Mục tiêu chỉ nhận: {string.Join(", ", Goals)}");
            var frequency = string.IsNullOrWhiteSpace(request.Frequency) ? null : request.Frequency.Trim().ToUpperInvariant();
            if (frequency != null && !Frequencies.Contains(frequency)) return Fail<OnboardingResponse?>(400, $"Tần suất chơi chỉ nhận: {string.Join(", ", Frequencies)}");

            var account = await _context.Accounts.FirstOrDefaultAsync(a => a.Id == userId);
            if (account == null) return Fail<OnboardingResponse?>(404, "Không tìm thấy tài khoản");

            await ReplaceSportsAsync(userId, sports.Select(s => new SportProfileItem { SportCategoryId = s.SportCategoryId, SkillLevel = s.SkillLevel }).ToList());
            foreach (var profile in _context.UserSportProfiles.Local.Where(p => p.UserId == userId && _context.Entry(p).State != EntityState.Deleted))
                profile.PreferredFormats = formats.GetValueOrDefault(profile.SportCategoryId);

            _context.UserAvailabilities.RemoveRange(await _context.UserAvailabilities.Where(a => a.UserId == userId).ToListAsync());
            _context.UserAvailabilities.AddRange(slots.Select(x => new UserAvailability { Id = Guid.NewGuid(), UserId = userId, DayOfWeek = x.Day, StartTime = x.Start, EndTime = x.End }));

            var pref = await _context.UserPreferences.FirstOrDefaultAsync(p => p.UserId == userId);
            if (pref == null)
            {
                pref = new UserPreference { Id = Guid.NewGuid(), UserId = userId };
                _context.UserPreferences.Add(pref);
            }
            pref.Latitude = request.Latitude;
            pref.Longitude = request.Longitude;
            pref.RadiusKm = request.RadiusKm;
            pref.MaxPricePerHour = request.MaxPricePerHour;
            pref.Goal = goal;
            pref.Frequency = frequency;
            pref.UpdatedAt = DateTimeOffset.UtcNow;

            account.Gender = gender;
            account.OnboardingCompletedAt ??= DateTimeOffset.UtcNow;
            await _context.SaveChangesAsync();

            var res = await GetOnboardingAsync(userId);
            res.Message = "Đã lưu khảo sát người chơi";
            return res;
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

        public Task<ApiResponse<UploadImageResponse?>> UploadVerificationImageAsync(Guid userId, Stream stream, string fileName, string? contentType, long length) =>
            UploadVerificationImagesAsync(userId, new List<UploadFileRequest> { new(stream, fileName, contentType, length) });

        /// <summary>Tải nhiều ảnh hồ sơ (CCCD 2 mặt, chân dung, giấy phép) trong 1 lần; kiểm tra hết các ảnh rồi mới tải</summary>
        public async Task<ApiResponse<UploadImageResponse?>> UploadVerificationImagesAsync(Guid userId, List<UploadFileRequest> files)
        {
            if (files == null || files.Count == 0) return Fail<UploadImageResponse?>(400, "Vui lòng chọn ảnh");
            if (files.Count > MaxVerificationFiles) return Fail<UploadImageResponse?>(400, $"Mỗi lần tải tối đa {MaxVerificationFiles} ảnh");
            foreach (var f in files)
            {
                var label = files.Count > 1 ? $"Ảnh \"{f.FileName}\"" : "Ảnh";
                if (f.Length <= 0) return Fail<UploadImageResponse?>(400, files.Count > 1 ? $"{label} bị rỗng" : "Vui lòng chọn ảnh");
                if (f.Length > MaxImageBytes) return Fail<UploadImageResponse?>(400, $"{label} không được vượt quá 5MB");
                if (!AllowedImageTypes.Contains(f.ContentType ?? "")) return Fail<UploadImageResponse?>(400, "Chỉ hỗ trợ ảnh JPG, PNG hoặc WEBP");
            }
            try
            {
                // Giấy tờ eKYC: ảnh riêng tư, không có link công khai
                var urls = new List<string>();
                foreach (var f in files)
                    urls.Add(await _fileStorage.UploadPrivateImageAsync(f.Stream, f.FileName, $"sportnexus/kyc/{userId}"));
                return new() { StatusCode = 201, Message = "Tải ảnh lên thành công", Data = new UploadImageResponse { Url = urls[0], Urls = files.Count > 1 ? urls : null } };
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
            if (request.DateOfBirth == default || age < 18 || age > 100) return Fail<OwnerVerificationResponse?>(400, "Bạn phải từ 18 tuổi trở lên để xác minh danh tính");
            if (request.Address != null && request.Address.Length > 300) return Fail<OwnerVerificationResponse?>(400, "Địa chỉ tối đa 300 ký tự");
            foreach (var (url, label) in new[] { (request.IdFrontImageUrl, "ảnh mặt trước CCCD"), (request.IdBackImageUrl, "ảnh mặt sau CCCD"), (request.SelfieImageUrl, "ảnh chân dung cầm CCCD") })
                if (!IsImageRef(url)) return Fail<OwnerVerificationResponse?>(400, $"Vui lòng tải lên {label}");
            if (!string.IsNullOrWhiteSpace(request.BusinessLicenseUrl) && !IsImageRef(request.BusinessLicenseUrl))
                return Fail<OwnerVerificationResponse?>(400, "Link giấy phép kinh doanh không hợp lệ");

            var status = await GetVerificationStatusAsync(userId);
            if (status == Pending) return Fail<OwnerVerificationResponse?>(400, "Hồ sơ của bạn đang chờ Quản trị viên duyệt");
            if (status == Approved) return Fail<OwnerVerificationResponse?>(400, "Tài khoản đã được xác minh");
            var idHash = PiiProtector.Hash(idNumber, _configuration);
            if (await _context.OwnerVerifications.AnyAsync(v => (v.IdNumberHash == idHash || v.IdNumber == idNumber) && v.UserId != userId && v.Status == Approved && !v.IsDeleted))
                return Fail<OwnerVerificationResponse?>(409, "Số CCCD này đã được dùng để xác minh tài khoản khác");

            var v = new OwnerVerification
            {
                Id = Guid.NewGuid(), UserId = userId, FullName = fullName.ToUpperInvariant(), IdNumber = PiiProtector.Encrypt(idNumber, _configuration), IdNumberHash = idHash, DateOfBirth = DateTime.SpecifyKind(request.DateOfBirth.Date, DateTimeKind.Utc),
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
            // Hồ sơ của tài khoản đã xóa không còn nằm trong hàng chờ
            var query = _context.OwnerVerifications.AsNoTracking().Where(v => !v.IsDeleted && !v.User.IsDeleted);
            if (!string.IsNullOrWhiteSpace(status))
            {
                var s = status.Trim().ToUpperInvariant();
                if (s is not (Pending or Approved or Rejected or Revoked)) return Fail<PagedResponse<OwnerVerificationResponse>?>(400, "status chỉ nhận: PENDING, APPROVED, REJECTED, REVOKED");
                query = query.Where(v => v.Status == s);
            }
            if (!string.IsNullOrWhiteSpace(keyword))
            {
                var pattern = $"%{keyword.Trim()}%";
                var phone = AccountRules.NormalizePhone(keyword);
                query = query.Where(v => EF.Functions.ILike(v.FullName, pattern) || EF.Functions.ILike(v.User.FullName, pattern)
                    || EF.Functions.ILike(v.User.Email, pattern) || v.User.Phone.Contains(phone));
            }
            int total = await query.CountAsync();
            var rows = await query.OrderBy(v => v.Status == Pending ? 0 : 1).ThenByDescending(v => v.CreatedAt)
                .Skip((page - 1) * pageSize).Take(pageSize)
                .Select(v => new { V = v, v.User.FullName, v.User.Email, v.User.Phone, v.User.IsActive })
                .ToListAsync();
            var items = rows.Select(r => { var m = Map(r.V, r.FullName, maskId: true); m.AccountEmail = r.Email; m.AccountPhone = r.Phone; m.AccountIsActive = r.IsActive; return m; }).ToList();
            return new()
            {
                StatusCode = 200, Message = total == 0 ? "Không có hồ sơ nào" : "Success",
                Data = new PagedResponse<OwnerVerificationResponse> { Page = page, PageSize = pageSize, TotalItems = total, Items = items }
            };
        }

        /// <summary>Chi tiết hồ sơ (đủ số CCCD, link ảnh có chữ ký); mỗi lần Admin mở được ghi AuditLogs</summary>
        public async Task<ApiResponse<OwnerVerificationResponse?>> GetVerificationDetailAsync(Guid id, Guid? viewerId = null)
        {
            var row = await _context.OwnerVerifications.AsNoTracking().Where(v => v.Id == id && !v.IsDeleted)
                .Select(v => new { V = v, v.User.FullName, v.User.Email, v.User.Phone, v.User.IsActive }).FirstOrDefaultAsync();
            if (row == null) return Fail<OwnerVerificationResponse?>(404, "Không tìm thấy hồ sơ xác minh");
            var m = Map(row.V, row.FullName, maskId: false);
            m.AccountIsActive = row.IsActive;
            if (viewerId.HasValue)
            {
                _context.AuditLogs.Add(new Repositories.Entities.System.AuditLog
                {
                    Id = Guid.NewGuid(), UserId = viewerId, Action = "VIEW_KYC", TableName = "OwnerVerifications",
                    NewValues = System.Text.Json.JsonSerializer.Serialize(new { VerificationId = id, row.V.UserId })
                });
                await _context.SaveChangesAsync();
            }
            m.AccountEmail = row.Email;
            m.AccountPhone = row.Phone;
            return new() { StatusCode = 200, Message = "Success", Data = m };
        }

        public async Task<ApiResponse<OwnerVerificationResponse?>> ReviewVerificationAsync(Guid adminId, Guid id, bool approve, string? reason)
        {
            reason = reason?.Trim();
            if (!approve && (string.IsNullOrWhiteSpace(reason) || reason.Length > 500)) return Fail<OwnerVerificationResponse?>(400, "Vui lòng nhập lý do từ chối (tối đa 500 ký tự)");

            var v = await _context.OwnerVerifications.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);
            if (v == null) return Fail<OwnerVerificationResponse?>(404, "Không tìm thấy hồ sơ xác minh");
            if (v.Status != Pending) return Fail<OwnerVerificationResponse?>(400, ReviewedMessage);
            if (await _context.Accounts.AnyAsync(a => a.Id == v.UserId && a.IsDeleted))
                return Fail<OwnerVerificationResponse?>(400, "Tài khoản đã bị xóa, không thể duyệt hồ sơ");
            var plainId = PiiProtector.Decrypt(v.IdNumber, _configuration);
            var vHash = v.IdNumberHash ?? PiiProtector.Hash(plainId, _configuration);
            if (approve && await _context.OwnerVerifications.AnyAsync(x => (x.IdNumberHash == vHash || x.IdNumber == plainId) && x.UserId != v.UserId && x.Status == Approved && !x.IsDeleted))
                return Fail<OwnerVerificationResponse?>(409, "Số CCCD này đã được dùng để xác minh tài khoản khác");

            v.Status = approve ? Approved : Rejected;
            v.RejectReason = approve ? null : reason;
            v.ReviewedById = adminId;
            v.ReviewedAt = DateTimeOffset.UtcNow;
            // Cập nhật có điều kiện: 2 Admin bấm cùng lúc thì chỉ người đầu tiên thành công
            if (!await UpdateReviewAsync(v, Pending))
                return Fail<OwnerVerificationResponse?>(400, ReviewedMessage);

            try
            {
                // Duyệt eKYC chỉ đổi trạng thái hồ sơ, không đổi role: người chơi được duyệt chỉ mở quyền tổ chức giải tại cơ sở khác
                bool isOwner = await _context.Accounts.AnyAsync(a => a.Id == v.UserId && a.RoleId == RoleIds.Owner);
                await _notificationService.SendAndLogNotificationAsync(v.UserId,
                    approve ? (isOwner ? "Tài khoản chủ sân đã được xác minh" : "Tài khoản đã được xác minh danh tính") : "Hồ sơ xác minh chưa được duyệt",
                    approve ? (isOwner ? "Hồ sơ eKYC của bạn đã được duyệt. Bạn có thể tạo cơ sở thể thao ngay bây giờ."
                                       : "Hồ sơ eKYC của bạn đã được duyệt. Bạn có thể gửi yêu cầu tổ chức giải đấu tại các cơ sở.")
                            : $"Hồ sơ eKYC chưa được duyệt. Lý do: {reason}. Bạn hãy gửi lại hồ sơ.",
                    NotificationTypes.System);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Notify KYC review failed for user {UserId}", v.UserId);
            }
            return new() { StatusCode = 200, Message = approve ? "Đã duyệt hồ sơ" : "Đã từ chối hồ sơ", Data = Map(v, null, maskId: false) };
        }

        private const string ReviewedMessage = "Hồ sơ đã được xử lý trước đó";

        /// <summary>Ghi kết quả duyệt / thu hồi nếu hồ sơ vẫn ở trạng thái expectedStatus; false = đã bị người khác xử lý</summary>
        private async Task<bool> UpdateReviewAsync(OwnerVerification v, string expectedStatus) =>
            await _context.OwnerVerifications.Where(x => x.Id == v.Id && x.Status == expectedStatus)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, v.Status).SetProperty(x => x.RejectReason, v.RejectReason)
                    .SetProperty(x => x.ReviewedById, v.ReviewedById).SetProperty(x => x.ReviewedAt, v.ReviewedAt)) == 1;

        /// <summary>
        /// Thu hồi xác minh đã duyệt (phát hiện gian lận...): hồ sơ chuyển REVOKED kèm lý do. Hết quyền như chưa xác minh
        /// (chủ sân không tạo cơ sở mới, người chơi không rút tiền / tổ chức giải ngoài); cơ sở đang có Admin khóa riêng nếu cần.
        /// Người dùng gửi lại hồ sơ mới được
        /// </summary>
        public async Task<ApiResponse<OwnerVerificationResponse?>> RevokeVerificationAsync(Guid adminId, Guid id, string? reason)
        {
            reason = reason?.Trim();
            if (string.IsNullOrWhiteSpace(reason) || reason.Length > 500) return Fail<OwnerVerificationResponse?>(400, "Vui lòng nhập lý do thu hồi (tối đa 500 ký tự)");

            var v = await _context.OwnerVerifications.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);
            if (v == null) return Fail<OwnerVerificationResponse?>(404, "Không tìm thấy hồ sơ xác minh");
            if (v.Status != Approved) return Fail<OwnerVerificationResponse?>(400, "Chỉ thu hồi được hồ sơ đã duyệt");

            v.Status = Revoked;
            v.RejectReason = reason;
            v.ReviewedById = adminId;
            v.ReviewedAt = DateTimeOffset.UtcNow;
            if (!await UpdateReviewAsync(v, Approved)) return Fail<OwnerVerificationResponse?>(400, ReviewedMessage);

            try
            {
                await _notificationService.SendAndLogNotificationAsync(v.UserId, "Xác minh danh tính đã bị thu hồi",
                    $"Quản trị viên đã thu hồi xác minh danh tính (eKYC) của bạn. Lý do: {reason}. Bạn hãy gửi lại hồ sơ.",
                    NotificationTypes.System);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Notify KYC revoke failed for user {UserId}", v.UserId);
            }
            return new() { StatusCode = 200, Message = "Đã thu hồi xác minh", Data = Map(v, null, maskId: false) };
        }

        private OwnerVerificationResponse Map(OwnerVerification v, string? accountName, bool maskId)
        {
            var idNumber = PiiProtector.Decrypt(v.IdNumber, _configuration);
            string? Url(string? stored) => maskId || stored == null ? null : _fileStorage.ResolveUrl(stored);
            return new()
            {
                Id = v.Id, UserId = v.UserId, AccountName = accountName, FullName = v.FullName,
                // Danh sách chỉ hiện 4 số cuối CCCD; chi tiết mới hiện đủ
                IdNumber = maskId ? new string('*', Math.Max(0, idNumber.Length - 4)) + idNumber[^4..] : idNumber,
                DateOfBirth = v.DateOfBirth, Address = v.Address,
                IdFrontImageUrl = Url(v.IdFrontImageUrl), IdBackImageUrl = Url(v.IdBackImageUrl),
                SelfieImageUrl = Url(v.SelfieImageUrl), BusinessLicenseUrl = Url(v.BusinessLicenseUrl),
                Status = v.Status, RejectReason = v.RejectReason, ReviewedAt = v.ReviewedAt, CreatedAt = v.CreatedAt
            };
        }

        /// <summary>Ảnh giấy tờ: mã ảnh riêng tư "auth:..." (upload qua API) hoặc link http(s)</summary>
        private static bool IsImageRef(string? url) =>
            (url?.Trim().StartsWith("auth:", StringComparison.Ordinal) == true && url.Length <= 1000) || IsHttpUrl(url);

        private static bool IsHttpUrl(string? url) =>
            !string.IsNullOrWhiteSpace(url) && url.Length <= 1000 && Uri.TryCreate(url.Trim(), UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp);

        private static ApiResponse<T> Fail<T>(int statusCode, string message) => new() { StatusCode = statusCode, Message = message, Data = default };
    }
}
