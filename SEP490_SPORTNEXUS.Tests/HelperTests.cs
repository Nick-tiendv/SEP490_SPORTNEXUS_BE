using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using Xunit;

namespace SportNexus.ServiceTests;

// Sinh tự động bởi tools/gen_helper_tests.py: mỗi method = 1 test case (UTCID)

public class AccountRulesTests(DbFixture fx) : TestBase(fx)
{
    [Fact, UT("NormalizePhone", 'N', "", "phone = \"0912345678\"", "\"0912345678\"")]
    public void NormalizePhone_01() { Assert.Equal("0912345678", AccountRules.NormalizePhone("0912345678")); }

    [Fact, UT("NormalizePhone", 'N', "", "phone = \"+84912345678\"", "\"0912345678\"")]
    public void NormalizePhone_02() { Assert.Equal("0912345678", AccountRules.NormalizePhone("+84912345678")); }

    [Fact, UT("NormalizePhone", 'N', "", "phone = \"84912345678\"", "\"0912345678\"")]
    public void NormalizePhone_03() { Assert.Equal("0912345678", AccountRules.NormalizePhone("84912345678")); }

    [Fact, UT("NormalizePhone", 'N', "", "phone = \"0912 345-678\"", "\"0912345678\"")]
    public void NormalizePhone_04() { Assert.Equal("0912345678", AccountRules.NormalizePhone("0912 345-678")); }

    [Fact, UT("NormalizePhone", 'A', "", "phone = \"   \"", "\"\"")]
    public void NormalizePhone_05() { Assert.Equal("", AccountRules.NormalizePhone("   ")); }

    [Fact, UT("NormalizePhone", 'A', "", "phone = null", "\"\"")]
    public void NormalizePhone_06() { Assert.Equal("", AccountRules.NormalizePhone(null)); }

    [Fact, UT("NormalizeEmail", 'N', "", "email = \" Player01@Gmail.COM \"", "\"player01@gmail.com\"")]
    public void NormalizeEmail_01() { Assert.Equal("player01@gmail.com", AccountRules.NormalizeEmail(" Player01@Gmail.COM ")); }

    [Fact, UT("NormalizeEmail", 'A', "", "email = null", "\"\"")]
    public void NormalizeEmail_02() { Assert.Equal("", AccountRules.NormalizeEmail(null)); }

    [Fact, UT("IsValidUsername", 'N', "", "username = \"player.an_01\"", "true")]
    public void IsValidUsername_01() { Assert.True(AccountRules.IsValidUsername("player.an_01")); }

    [Fact, UT("IsValidUsername", 'A', "", "username = \"player an\"", "false")]
    public void IsValidUsername_02() { Assert.False(AccountRules.IsValidUsername("player an")); }

    [Fact, UT("IsValidUsername", 'A', "", "username = \"ngườichơi\"", "false")]
    public void IsValidUsername_03() { Assert.False(AccountRules.IsValidUsername("ngườichơi")); }

    [Fact, UT("IsValidUsername", 'B', "", "username = \"abc\"", "true")]
    public void IsValidUsername_04() { Assert.True(AccountRules.IsValidUsername("abc")); }

    [Fact, UT("IsValidUsername", 'B', "", "username = \"ab\"", "false")]
    public void IsValidUsername_05() { Assert.False(AccountRules.IsValidUsername("ab")); }

    [Fact, UT("IsValidUsername", 'B', "", "username 31 ký tự", "false")]
    public void IsValidUsername_06() { Assert.False(AccountRules.IsValidUsername(new string('a', 31))); }

    [Fact, UT("IsValidPhone", 'N', "", "cleanPhone = \"0912345678\"", "true")]
    public void IsValidPhone_01() { Assert.True(AccountRules.IsValidPhone("0912345678")); }

    [Fact, UT("IsValidPhone", 'A', "", "cleanPhone = \"0112345678\"", "false")]
    public void IsValidPhone_02() { Assert.False(AccountRules.IsValidPhone("0112345678")); }

    [Fact, UT("IsValidPhone", 'A', "", "cleanPhone = \"09abc45678\"", "false")]
    public void IsValidPhone_03() { Assert.False(AccountRules.IsValidPhone("09abc45678")); }

    [Fact, UT("IsValidPhone", 'B', "", "cleanPhone = \"091234567\"", "false")]
    public void IsValidPhone_04() { Assert.False(AccountRules.IsValidPhone("091234567")); }

    [Fact, UT("IsValidPhone", 'B', "", "cleanPhone = \"09123456789\"", "false")]
    public void IsValidPhone_05() { Assert.False(AccountRules.IsValidPhone("09123456789")); }

    [Fact, UT("IsValidEmail", 'N', "", "email = \"player01@gmail.com\"", "true")]
    public void IsValidEmail_01() { Assert.True(AccountRules.IsValidEmail("player01@gmail.com")); }

    [Fact, UT("IsValidEmail", 'A', "", "email = \"player01.gmail.com\"", "false")]
    public void IsValidEmail_02() { Assert.False(AccountRules.IsValidEmail("player01.gmail.com")); }

    [Fact, UT("IsValidEmail", 'A', "", "email = \"player01@gmail\"", "false")]
    public void IsValidEmail_03() { Assert.False(AccountRules.IsValidEmail("player01@gmail")); }

    [Fact, UT("IsValidEmail", 'A', "", "email = \"\"", "false")]
    public void IsValidEmail_04() { Assert.False(AccountRules.IsValidEmail("")); }

    [Fact, UT("ValidateFullName", 'N', "", "fullName = \"Nguyễn Văn A\"", "null (hợp lệ)")]
    public void ValidateFullName_01() { Assert.Null(AccountRules.ValidateFullName("Nguyễn Văn A")); }

    [Fact, UT("ValidateFullName", 'A', "", "fullName = \"  \"", "Thông báo lỗi")]
    public void ValidateFullName_02() { Assert.NotNull(AccountRules.ValidateFullName("  ")); }

    [Fact, UT("ValidateFullName", 'B', "", "fullName 100 ký tự", "null (hợp lệ)")]
    public void ValidateFullName_03() { Assert.Null(AccountRules.ValidateFullName(new string('a', 100))); }

    [Fact, UT("ValidateFullName", 'B', "", "fullName 101 ký tự", "Thông báo lỗi")]
    public void ValidateFullName_04() { Assert.NotNull(AccountRules.ValidateFullName(new string('a', 101))); }

    [Fact, UT("ValidatePassword", 'N', "", "password = \"Test@123\"", "null (hợp lệ)")]
    public void ValidatePassword_01() { Assert.Null(AccountRules.ValidatePassword("Test@123")); }

    [Fact, UT("ValidatePassword", 'A', "", "password = \"\"", "Thông báo lỗi")]
    public void ValidatePassword_02() { Assert.NotNull(AccountRules.ValidatePassword("")); }

    [Fact, UT("ValidatePassword", 'B', "", "password 6 ký tự \"123456\"", "null (hợp lệ)")]
    public void ValidatePassword_03() { Assert.Null(AccountRules.ValidatePassword("123456")); }

    [Fact, UT("ValidatePassword", 'B', "", "password 5 ký tự \"12345\"", "Thông báo lỗi")]
    public void ValidatePassword_04() { Assert.NotNull(AccountRules.ValidatePassword("12345")); }

    [Fact, UT("ValidateNewAccount", 'N', "", "username, phone, email, họ tên, mật khẩu hợp lệ", "null (hợp lệ)")]
    public void ValidateNewAccount_01() { Assert.Null(AccountRules.ValidateNewAccount("player01", "0912345678", "p@gmail.com", "Nguyễn A", "Test@123")); }

    [Fact, UT("ValidateNewAccount", 'A', "", "username = \"a b\"", "InvalidUsername")]
    public void ValidateNewAccount_02() { Assert.Equal(AccountRules.InvalidUsername, AccountRules.ValidateNewAccount("a b", "0912345678", "p@gmail.com", "A", "Test@123")); }

    [Fact, UT("ValidateNewAccount", 'A', "", "phone = \"123\"", "InvalidPhone")]
    public void ValidateNewAccount_03() { Assert.Equal(AccountRules.InvalidPhone, AccountRules.ValidateNewAccount("player01", "123", "p@gmail.com", "A", "Test@123")); }

    [Fact, UT("ValidateNewAccount", 'A', "", "email = \"p@\"", "InvalidEmail")]
    public void ValidateNewAccount_04() { Assert.Equal(AccountRules.InvalidEmail, AccountRules.ValidateNewAccount("player01", "0912345678", "p@", "A", "Test@123")); }

    [Fact, UT("ValidateNewAccount", 'B', "", "mật khẩu 5 ký tự", "Lỗi mật khẩu")]
    public void ValidateNewAccount_05() { Assert.NotNull(AccountRules.ValidateNewAccount("player01", "0912345678", "p@gmail.com", "A", "12345")); }

    [Fact, UT("ValidateAvatarUrl", 'N', "", "url = https://res.cloudinary.com/a.jpg", "null (hợp lệ)")]
    public void ValidateAvatarUrl_01() { Assert.Null(AccountRules.ValidateAvatarUrl("https://res.cloudinary.com/a.jpg")); }

    [Fact, UT("ValidateAvatarUrl", 'N', "", "url = null (bỏ trống)", "null (hợp lệ)")]
    public void ValidateAvatarUrl_02() { Assert.Null(AccountRules.ValidateAvatarUrl(null)); }

    [Fact, UT("ValidateAvatarUrl", 'A', "", "url = ftp://host/a.jpg", "Thông báo lỗi")]
    public void ValidateAvatarUrl_03() { Assert.NotNull(AccountRules.ValidateAvatarUrl("ftp://host/a.jpg")); }

    [Fact, UT("ValidateAvatarUrl", 'B', "", "url dài hơn 1000 ký tự", "Thông báo lỗi")]
    public void ValidateAvatarUrl_04() { Assert.NotNull(AccountRules.ValidateAvatarUrl("https://a.com/" + new string('x', 1000))); }

    [Fact, UT("MarkDeleted", 'N', "Tài khoản đang hoạt động, có GoogleId, FacebookId", "account, now", "IsDeleted = true, IsActive = false, TokenRevokedAt = now, GoogleId / FacebookId = null")]
    public void MarkDeleted_01() { var a = new Account { GoogleId = "g", FacebookId = "f", IsActive = true }; var now = DateTimeOffset.UtcNow; AccountRules.MarkDeleted(a, now); Assert.True(a.IsDeleted); Assert.False(a.IsActive); Assert.Equal(now, a.TokenRevokedAt); Assert.Null(a.GoogleId); Assert.Null(a.FacebookId); }

    [Fact, UT("FindDuplicateAsync", 'N', "Không có tài khoản trùng", "username, phone, email mới", "null")]
    public async Task FindDuplicateAsync_01() { await using var db = Db(); Assert.Null(await AccountRules.FindDuplicateAsync(db, Uniq("u"), "0399999992", Uniq("e") + "@x.vn")); }

    [Fact, UT("FindDuplicateAsync", 'A', "Đã có tài khoản U", "username của U", "\"Tên đăng nhập đã tồn tại.\"")]
    public async Task FindDuplicateAsync_02() { var u = await User(); await using var db = Db(); Assert.Equal("Tên đăng nhập đã tồn tại.", await AccountRules.FindDuplicateAsync(db, u.Username, null, null)); }

    [Fact, UT("FindDuplicateAsync", 'A', "Đã có tài khoản U", "SĐT của U", "\"Số điện thoại này đã được sử dụng.\"")]
    public async Task FindDuplicateAsync_03() { var u = await User(); await using var db = Db(); Assert.Equal("Số điện thoại này đã được sử dụng.", await AccountRules.FindDuplicateAsync(db, null, u.Phone, null)); }

    [Fact, UT("FindDuplicateAsync", 'A', "Đã có tài khoản U", "email của U viết HOA", "\"Email này đã được sử dụng.\"")]
    public async Task FindDuplicateAsync_04() { var u = await User(); await using var db = Db(); Assert.Equal("Email này đã được sử dụng.", await AccountRules.FindDuplicateAsync(db, null, null, u.Email.ToUpperInvariant())); }

    [Fact, UT("FindDuplicateAsync", 'B', "Tài khoản U đang sửa thông tin", "SĐT và email của U, exceptId = U", "null (bỏ qua chính U)")]
    public async Task FindDuplicateAsync_05() { var u = await User(); await using var db = Db(); Assert.Null(await AccountRules.FindDuplicateAsync(db, null, u.Phone, u.Email, u.Id)); }

    [Fact, UT("FindDuplicateAsync", 'B', "Tài khoản U đã xóa mềm", "SĐT của U", "null (SĐT được nhả ra)")]
    public async Task FindDuplicateAsync_06() { var u = await User(); await using (var d = Db()) { var a = await d.Accounts.FindAsync(u.Id); AccountRules.MarkDeleted(a!, DateTimeOffset.UtcNow); await d.SaveChangesAsync(); } await using var db = Db(); Assert.Null(await AccountRules.FindDuplicateAsync(db, null, u.Phone, null)); }
}

public class FairPlayRulesTests(DbFixture fx) : TestBase(fx)
{
    [Fact, UT("RatingDelta", 'N', "", "average = 1.0", "-5")]
    public void RatingDelta_01() { Assert.Equal(-5m, FairPlayRules.RatingDelta(1.0)); }

    [Fact, UT("RatingDelta", 'N', "", "average = 2.0", "-2")]
    public void RatingDelta_02() { Assert.Equal(-2m, FairPlayRules.RatingDelta(2.0)); }

    [Fact, UT("RatingDelta", 'N', "", "average = 3.0", "0")]
    public void RatingDelta_03() { Assert.Equal(0m, FairPlayRules.RatingDelta(3.0)); }

    [Fact, UT("RatingDelta", 'N', "", "average = 4.2", "3")]
    public void RatingDelta_04() { Assert.Equal(3m, FairPlayRules.RatingDelta(4.2)); }

    [Fact, UT("RatingDelta", 'N', "", "average = 5.0", "5")]
    public void RatingDelta_05() { Assert.Equal(5m, FairPlayRules.RatingDelta(5.0)); }

    [Fact, UT("RatingDelta", 'B', "", "average = 1.5", "-2")]
    public void RatingDelta_06() { Assert.Equal(-2m, FairPlayRules.RatingDelta(1.5)); }

    [Fact, UT("RatingDelta", 'B', "", "average = 2.5", "0")]
    public void RatingDelta_07() { Assert.Equal(0m, FairPlayRules.RatingDelta(2.5)); }

    [Fact, UT("RatingDelta", 'B', "", "average = 4.0", "0")]
    public void RatingDelta_08() { Assert.Equal(0m, FairPlayRules.RatingDelta(4.0)); }

    [Fact, UT("RatingDelta", 'B', "", "average = 4.5", "5")]
    public void RatingDelta_09() { Assert.Equal(5m, FairPlayRules.RatingDelta(4.5)); }

    [Fact, UT("RatingDelta", 'A', "", "average = 0", "-5")]
    public void RatingDelta_10() { Assert.Equal(-5m, FairPlayRules.RatingDelta(0)); }

    [Fact, UT("ApplyAsync", 'N', "Người chơi điểm 80", "delta = -10, source = CANCEL", "-10; điểm 70, ghi 1 dòng lịch sử")]
    public async Task ApplyAsync_01() { var u = await User(fairPlay: 80); await using var db = Db(); Assert.Equal(-10m, await FairPlayRules.ApplyAsync(db, u.Id, -10, FairPlayRules.SourceCancel, "Hủy muộn")); await db.SaveChangesAsync(); Assert.Equal(70m, (await db.Accounts.FindAsync(u.Id))!.FairPlayScore); Assert.Equal(1, await db.FairPlayAdjustments.CountAsync(x => x.UserId == u.Id)); }

    [Fact, UT("ApplyAsync", 'B', "Người chơi điểm 98", "delta = +5", "+2 (chặn ở trần 100)")]
    public async Task ApplyAsync_02() { var u = await User(fairPlay: 98); await using var db = Db(); Assert.Equal(2m, await FairPlayRules.ApplyAsync(db, u.Id, 5, FairPlayRules.SourceRecovery, "x")); }

    [Fact, UT("ApplyAsync", 'B', "Người chơi điểm 3", "delta = -10", "-3 (không âm)")]
    public async Task ApplyAsync_03() { var u = await User(fairPlay: 3); await using var db = Db(); Assert.Equal(-3m, await FairPlayRules.ApplyAsync(db, u.Id, -10, FairPlayRules.SourceCancel, "x")); }

    [Fact, UT("ApplyAsync", 'B', "Người chơi điểm 45, maxScore = 40", "delta = +1 (tự hồi)", "0 (đang trên trần, giữ nguyên)")]
    public async Task ApplyAsync_04() { var u = await User(fairPlay: 45); await using var db = Db(); Assert.Equal(0m, await FairPlayRules.ApplyAsync(db, u.Id, 1, FairPlayRules.SourceRecovery, "x", maxScore: 40)); }

    [Fact, UT("ApplyAsync", 'A', "", "delta = 0", "0, không ghi lịch sử")]
    public async Task ApplyAsync_05() { var u = await User(); await using var db = Db(); Assert.Equal(0m, await FairPlayRules.ApplyAsync(db, u.Id, 0, FairPlayRules.SourceCancel, "x")); }

    [Fact, UT("ApplyAsync", 'A', "", "userId không tồn tại", "0")]
    public async Task ApplyAsync_06() { await using var db = Db(); Assert.Equal(0m, await FairPlayRules.ApplyAsync(db, Guid.NewGuid(), -5, FairPlayRules.SourceCancel, "x")); }

    [Fact, UT("GetMinClaimScoreAsync", 'N', "Cấu hình mặc định", "", "30")]
    public async Task GetMinClaimScoreAsync_01() { await using var db = Db(); Assert.Equal(30m, await FairPlayRules.GetMinClaimScoreAsync(db)); }

    [Fact, UT("GetClaimBlockReasonAsync", 'N', "Người chơi điểm 100, không bị cấm", "userId", "null (được phép)")]
    public async Task GetClaimBlockReasonAsync_01() { var u = await User(); await using var db = Db(); Assert.Null(await FairPlayRules.GetClaimBlockReasonAsync(db, u.Id)); }

    [Fact, UT("GetClaimBlockReasonAsync", 'A', "Người chơi điểm 20 (< 30)", "userId", "\"Điểm Fair Play của bạn (20) thấp hơn mức tối thiểu 30 ...\"")]
    public async Task GetClaimBlockReasonAsync_02() { var u = await User(fairPlay: 20); await using var db = Db(); Assert.Contains("thấp hơn mức tối thiểu", await FairPlayRules.GetClaimBlockReasonAsync(db, u.Id)); }

    [Fact, UT("GetClaimBlockReasonAsync", 'A', "Người chơi bị cấm vô thời hạn", "userId", "\"Bạn đang bị cấm tham gia ghép kèo. Lý do: ...\"")]
    public async Task GetClaimBlockReasonAsync_03() { var u = await User(); await using (var d = Db()) { var a = await d.Accounts.FindAsync(u.Id); a!.IsClaimBanned = true; a.ClaimBanReason = "Bùng kèo"; await d.SaveChangesAsync(); } await using var db = Db(); Assert.Contains("Bùng kèo", await FairPlayRules.GetClaimBlockReasonAsync(db, u.Id)); }

    [Fact, UT("GetClaimBlockReasonAsync", 'B', "Người chơi bị cấm đến hôm qua (đã hết hạn)", "userId", "null (được phép)")]
    public async Task GetClaimBlockReasonAsync_04() { var u = await User(); await using (var d = Db()) { var a = await d.Accounts.FindAsync(u.Id); a!.IsClaimBanned = true; a.ClaimBanReason = "x"; a.ClaimBannedUntil = DateTimeOffset.UtcNow.AddDays(-1); await d.SaveChangesAsync(); } await using var db = Db(); Assert.Null(await FairPlayRules.GetClaimBlockReasonAsync(db, u.Id)); }

    [Fact, UT("GetClaimBlockReasonAsync", 'A', "", "userId không tồn tại", "\"Không tìm thấy tài khoản.\"")]
    public async Task GetClaimBlockReasonAsync_05() { await using var db = Db(); Assert.Equal("Không tìm thấy tài khoản.", await FairPlayRules.GetClaimBlockReasonAsync(db, Guid.NewGuid())); }
}

public class LfgRulesTests
{
    [Fact, UT("IsLocked", 'N', "Giờ chơi 18:00 10/11", "now = 72 giờ trước", "false")]
    public void IsLocked_01() { var start = new DateTimeOffset(2026, 11, 10, 18, 0, 0, TimeSpan.Zero); Assert.False(LfgRules.IsLocked(start, start.AddHours(-72))); }

    [Fact, UT("IsLocked", 'N', "Giờ chơi 18:00 10/11", "now = 10 giờ trước", "true")]
    public void IsLocked_02() { var start = new DateTimeOffset(2026, 11, 10, 18, 0, 0, TimeSpan.Zero); Assert.True(LfgRules.IsLocked(start, start.AddHours(-10))); }

    [Fact, UT("IsLocked", 'B', "Giờ chơi 18:00 10/11", "now = đúng 48 giờ trước", "true")]
    public void IsLocked_03() { var start = new DateTimeOffset(2026, 11, 10, 18, 0, 0, TimeSpan.Zero); Assert.True(LfgRules.IsLocked(start, start.AddHours(-48))); }

    [Fact, UT("IsLocked", 'B', "Giờ chơi 18:00 10/11", "now = 48 giờ 1 giây trước", "false")]
    public void IsLocked_04() { var start = new DateTimeOffset(2026, 11, 10, 18, 0, 0, TimeSpan.Zero); Assert.False(LfgRules.IsLocked(start, start.AddHours(-48).AddSeconds(-1))); }

    [Fact, UT("IsLateCancel", 'N', "Giờ chơi 18:00 10/11", "now = 30 giờ trước", "false")]
    public void IsLateCancel_01() { var start = new DateTimeOffset(2026, 11, 10, 18, 0, 0, TimeSpan.Zero); Assert.False(LfgRules.IsLateCancel(start, start.AddHours(-30))); }

    [Fact, UT("IsLateCancel", 'N', "Giờ chơi 18:00 10/11", "now = 2 giờ trước", "true")]
    public void IsLateCancel_02() { var start = new DateTimeOffset(2026, 11, 10, 18, 0, 0, TimeSpan.Zero); Assert.True(LfgRules.IsLateCancel(start, start.AddHours(-2))); }

    [Fact, UT("IsLateCancel", 'B', "Giờ chơi 18:00 10/11", "now = đúng 24 giờ trước", "true")]
    public void IsLateCancel_03() { var start = new DateTimeOffset(2026, 11, 10, 18, 0, 0, TimeSpan.Zero); Assert.True(LfgRules.IsLateCancel(start, start.AddHours(-24))); }

    [Fact, UT("Representative", 'N', "", "sideSize = null (kèo thường), userId = U", "U")]
    public void Representative_01() { var u = Guid.NewGuid(); Assert.Equal(u, LfgRules.Representative(null, u, Guid.NewGuid())); }

    [Fact, UT("Representative", 'N', "", "sideSize = 2 (đối kháng), được I mời", "I (người mời)")]
    public void Representative_02() { var i = Guid.NewGuid(); Assert.Equal(i, LfgRules.Representative(2, Guid.NewGuid(), i)); }

    [Fact, UT("Representative", 'A', "", "sideSize = 2, invitedById = null", "U")]
    public void Representative_03() { var u = Guid.NewGuid(); Assert.Equal(u, LfgRules.Representative(2, u, null)); }

    [Fact, UT("ValidateReason", 'N', "", "reason = \"Bận việc đột xuất\"", "null (hợp lệ)")]
    public void ValidateReason_01() { Assert.Null(LfgRules.ValidateReason("Bận việc đột xuất")); }

    [Fact, UT("ValidateReason", 'A', "", "reason = \" \"", "Thông báo lỗi")]
    public void ValidateReason_02() { Assert.NotNull(LfgRules.ValidateReason(" ")); }

    [Fact, UT("ValidateReason", 'B', "", "reason 500 ký tự", "null (hợp lệ)")]
    public void ValidateReason_03() { Assert.Null(LfgRules.ValidateReason(new string('a', 500))); }

    [Fact, UT("ValidateReason", 'B', "", "reason 501 ký tự", "Thông báo lỗi")]
    public void ValidateReason_04() { Assert.NotNull(LfgRules.ValidateReason(new string('a', 501))); }
}

public class PlatformSettingsTests(DbFixture fx) : TestBase(fx)
{
    [Fact, UT("GetBookingFeePercentAsync", 'N', "Chưa có cấu hình trong DB, appsettings không khai báo", "", "5 (mặc định)")]
    public async Task GetBookingFeePercentAsync_01() { await using var db = Db(); Assert.Equal(5m, await PlatformSettings.GetBookingFeePercentAsync(db, Cfg.Of())); }

    [Fact, UT("GetBookingFeePercentAsync", 'N', "Chưa có trong DB, Wallet:BookingFeePercent = 7", "", "7")]
    public async Task GetBookingFeePercentAsync_02() { await using var db = Db(); Assert.Equal(7m, await PlatformSettings.GetBookingFeePercentAsync(db, Cfg.Of(("Wallet:BookingFeePercent", "7")))); }

    [Fact, UT("SetAsync", 'N', "", "key mới, value = \"10\"", "Tạo dòng SystemSettings key / value")]
    public async Task SetAsync_01() { var a = await User("Admin"); var key = Uniq("UtKey"); await using (var db = Db()) { await PlatformSettings.SetAsync(db, key, "10", a.Id); await db.SaveChangesAsync(); } await using var db2 = Db(); Assert.Equal("10", (await db2.SystemSettings.FirstAsync(s => s.Key == key)).Value); }

    [Fact, UT("SetAsync", 'N', "key đã có giá trị 10", "value = \"12\"", "Cập nhật thành 12 (không tạo dòng mới)")]
    public async Task SetAsync_02() { var a = await User("Admin"); var key = Uniq("UtKey"); await using (var db = Db()) { await PlatformSettings.SetAsync(db, key, "10", a.Id); await db.SaveChangesAsync(); } await using (var db = Db()) { await PlatformSettings.SetAsync(db, key, "12", a.Id); await db.SaveChangesAsync(); } await using var db2 = Db(); Assert.Equal("12", (await db2.SystemSettings.SingleAsync(s => s.Key == key)).Value); }
}

public class QrTokensTests
{
    [Fact, UT("New", 'N', "", "prefix = BookingPrefix (gọi 2 lần)", "Bắt đầu \"BK-\", 2 mã khác nhau")]
    public void New_01() { var a = QrTokens.New(QrTokens.BookingPrefix); var b = QrTokens.New(QrTokens.BookingPrefix); Assert.StartsWith("BK-", a); Assert.NotEqual(a, b); }

    [Fact, UT("Dynamic", 'N', "", "participantId, staticCode, signingKey, now", "Mã bắt đầu DynamicPrefix")]
    public void Dynamic_01() { const string key = "unit-test-signing-key-0123456789"; var now = new DateTimeOffset(2026, 10, 27, 12, 0, 0, TimeSpan.Zero); var id = Guid.NewGuid(); Assert.StartsWith(QrTokens.DynamicPrefix, QrTokens.Dynamic(id, "BK-abc", key, now)); }

    [Fact, UT("Dynamic", 'B', "", "Cùng tham số, now cách nhau 1 khung", "2 mã khác nhau")]
    public void Dynamic_02() { const string key = "unit-test-signing-key-0123456789"; var now = new DateTimeOffset(2026, 10, 27, 12, 0, 0, TimeSpan.Zero); var id = Guid.NewGuid(); Assert.NotEqual(QrTokens.Dynamic(id, "BK-abc", key, now), QrTokens.Dynamic(id, "BK-abc", key, now.AddSeconds(QrTokens.DynamicWindowSeconds))); }

    [Fact, UT("TryParseDynamic", 'N', "", "Mã động vừa sinh", "true; tách đúng participantId, window, signature")]
    public void TryParseDynamic_01() { const string key = "unit-test-signing-key-0123456789"; var now = new DateTimeOffset(2026, 10, 27, 12, 0, 0, TimeSpan.Zero); var id = Guid.NewGuid(); Assert.True(QrTokens.TryParseDynamic(QrTokens.Dynamic(id, "BK-abc", key, now), out var pid, out var w, out var s)); Assert.Equal(id, pid); Assert.Equal(now.ToUnixTimeSeconds() / QrTokens.DynamicWindowSeconds, w); Assert.False(string.IsNullOrEmpty(s)); }

    [Fact, UT("TryParseDynamic", 'A', "", "code = \"BK-abc\" (mã tĩnh)", "false")]
    public void TryParseDynamic_02() { Assert.False(QrTokens.TryParseDynamic("BK-abc", out _, out _, out _)); }

    [Fact, UT("TryParseDynamic", 'A', "", "code = \"TICKET_xyz_1_sig\" (sai Guid)", "false")]
    public void TryParseDynamic_03() { Assert.False(QrTokens.TryParseDynamic("TICKET_xyz_1_sig", out _, out _, out _)); }

    [Fact, UT("VerifyDynamic", 'N', "", "Mã vừa sinh, cùng khung giờ", "true")]
    public void VerifyDynamic_01() { const string key = "unit-test-signing-key-0123456789"; var now = new DateTimeOffset(2026, 10, 27, 12, 0, 0, TimeSpan.Zero); var id = Guid.NewGuid(); QrTokens.TryParseDynamic(QrTokens.Dynamic(id, "BK-abc", key, now), out var pid, out var w, out var s); Assert.True(QrTokens.VerifyDynamic(pid, "BK-abc", w, s, key, now)); }

    [Fact, UT("VerifyDynamic", 'B', "", "Mã của khung liền trước", "true (chấp nhận trễ 1 khung)")]
    public void VerifyDynamic_02() { const string key = "unit-test-signing-key-0123456789"; var now = new DateTimeOffset(2026, 10, 27, 12, 0, 0, TimeSpan.Zero); var id = Guid.NewGuid(); QrTokens.TryParseDynamic(QrTokens.Dynamic(id, "BK-abc", key, now), out var pid, out var w, out var s); Assert.True(QrTokens.VerifyDynamic(pid, "BK-abc", w, s, key, now.AddSeconds(QrTokens.DynamicWindowSeconds))); }

    [Fact, UT("VerifyDynamic", 'B', "", "Mã cũ 2 khung", "false")]
    public void VerifyDynamic_03() { const string key = "unit-test-signing-key-0123456789"; var now = new DateTimeOffset(2026, 10, 27, 12, 0, 0, TimeSpan.Zero); var id = Guid.NewGuid(); QrTokens.TryParseDynamic(QrTokens.Dynamic(id, "BK-abc", key, now), out var pid, out var w, out var s); Assert.False(QrTokens.VerifyDynamic(pid, "BK-abc", w, s, key, now.AddSeconds(QrTokens.DynamicWindowSeconds * 2))); }

    [Fact, UT("VerifyDynamic", 'A', "", "Khóa ký khác", "false")]
    public void VerifyDynamic_04() { const string key = "unit-test-signing-key-0123456789"; var now = new DateTimeOffset(2026, 10, 27, 12, 0, 0, TimeSpan.Zero); var id = Guid.NewGuid(); QrTokens.TryParseDynamic(QrTokens.Dynamic(id, "BK-abc", key, now), out var pid, out var w, out var s); Assert.False(QrTokens.VerifyDynamic(pid, "BK-abc", w, s, "another-key-9876543210", now)); }

    [Fact, UT("VerifyDynamic", 'A', "", "Mã tĩnh khác (vé khác)", "false")]
    public void VerifyDynamic_05() { const string key = "unit-test-signing-key-0123456789"; var now = new DateTimeOffset(2026, 10, 27, 12, 0, 0, TimeSpan.Zero); var id = Guid.NewGuid(); QrTokens.TryParseDynamic(QrTokens.Dynamic(id, "BK-abc", key, now), out var pid, out var w, out var s); Assert.False(QrTokens.VerifyDynamic(pid, "BK-other", w, s, key, now)); }
}

public class SlotHoldRulesTests(DbFixture fx) : TestBase(fx)
{
    [Fact, UT("IsTournamentActiveAsync", 'N', "Giải đang mở đăng ký", "tournamentId", "true")]
    public async Task IsTournamentActiveAsync_01() { var o = await Owner(balance: 1_000_000); var f = await Facility(o); var sp = await Sport(); var name = Uniq("Giải "); var ts = Svc<ITournamentService>(); Is(await ts.CreateTournamentAsync(o.Id, new() { FacilityId = f.Id, CategoryId = sp.Id, Name = name, StartDate = DateTimeOffset.UtcNow.AddDays(7), Children = { new() { Name = "A", CategoryType = TournamentCategoryType.SINGLES, MaxParticipants = 4 } } }), 201); Guid parent; await using (var d0 = Db()) parent = await d0.Tournaments.Where(t => t.Name == name && t.ParentTournamentId == null).Select(t => t.Id).FirstAsync(); await using var db = Db(); Assert.True(await SlotHoldRules.IsTournamentActiveAsync(db, parent)); }

    [Fact, UT("IsTournamentActiveAsync", 'A', "Giải đã hủy", "tournamentId", "false")]
    public async Task IsTournamentActiveAsync_02() { var o = await Owner(balance: 1_000_000); var f = await Facility(o); var sp = await Sport(); var name = Uniq("Giải "); var ts = Svc<ITournamentService>(); Is(await ts.CreateTournamentAsync(o.Id, new() { FacilityId = f.Id, CategoryId = sp.Id, Name = name, StartDate = DateTimeOffset.UtcNow.AddDays(7), Children = { new() { Name = "A", CategoryType = TournamentCategoryType.SINGLES, MaxParticipants = 4 } } }), 201); Guid parent; await using (var d0 = Db()) parent = await d0.Tournaments.Where(t => t.Name == name && t.ParentTournamentId == null).Select(t => t.Id).FirstAsync(); await ts.CancelTournamentAsync(o.Id, parent, "x"); await using var db = Db(); Assert.False(await SlotHoldRules.IsTournamentActiveAsync(db, parent)); }

    [Fact, UT("IsTournamentActiveAsync", 'A', "", "tournamentId không tồn tại", "false")]
    public async Task IsTournamentActiveAsync_03() { await using var db = Db(); Assert.False(await SlotHoldRules.IsTournamentActiveAsync(db, Guid.NewGuid())); }

    [Fact, UT("IsHeldByMatchAsync", 'B', "Ca trống, không trận nào giữ", "slotId", "false")]
    public async Task IsHeldByMatchAsync_01() { var (_, _, c, _) = await Venue(); var sl = await Slot(c, Hour(48)); await using var db = Db(); Assert.False(await SlotHoldRules.IsHeldByMatchAsync(db, sl.Id)); }

    [Fact, UT("IsSlotHeldAsync", 'N', "Ca được giữ cho giải đang diễn ra (TournamentId)", "slotId", "true")]
    public async Task IsSlotHeldAsync_01() { var o = await Owner(balance: 1_000_000); var f = await Facility(o); var sp = await Sport(); var name = Uniq("Giải "); var ts = Svc<ITournamentService>(); Is(await ts.CreateTournamentAsync(o.Id, new() { FacilityId = f.Id, CategoryId = sp.Id, Name = name, StartDate = DateTimeOffset.UtcNow.AddDays(7), Children = { new() { Name = "A", CategoryType = TournamentCategoryType.SINGLES, MaxParticipants = 4 } } }), 201); Guid parent; await using (var d0 = Db()) parent = await d0.Tournaments.Where(t => t.Name == name && t.ParentTournamentId == null).Select(t => t.Id).FirstAsync(); var c = await Court(f, sp); var sl = await Slot(c, Hour(48)); await using (var d = Db()) { var x = await d.CourtSlots.FindAsync(sl.Id); x!.TournamentId = parent; x.Status = CourtSlotStatus.Reserved; await d.SaveChangesAsync(); } await using var db = Db(); Assert.True(await SlotHoldRules.IsSlotHeldAsync(db, sl.Id)); }

    [Fact, UT("IsSlotHeldAsync", 'B', "Ca từng giữ cho giải nay đã hủy", "slotId", "false")]
    public async Task IsSlotHeldAsync_02() { var o = await Owner(balance: 1_000_000); var f = await Facility(o); var sp = await Sport(); var name = Uniq("Giải "); var ts = Svc<ITournamentService>(); Is(await ts.CreateTournamentAsync(o.Id, new() { FacilityId = f.Id, CategoryId = sp.Id, Name = name, StartDate = DateTimeOffset.UtcNow.AddDays(7), Children = { new() { Name = "A", CategoryType = TournamentCategoryType.SINGLES, MaxParticipants = 4 } } }), 201); Guid parent; await using (var d0 = Db()) parent = await d0.Tournaments.Where(t => t.Name == name && t.ParentTournamentId == null).Select(t => t.Id).FirstAsync(); var c = await Court(f, sp); var sl = await Slot(c, Hour(48)); await using (var d = Db()) { var x = await d.CourtSlots.FindAsync(sl.Id); x!.TournamentId = parent; await d.SaveChangesAsync(); } await ts.CancelTournamentAsync(o.Id, parent, "x"); await using var db = Db(); Assert.False(await SlotHoldRules.IsSlotHeldAsync(db, sl.Id)); }
}

public class SportScoringRulesTests
{
    [Fact, UT("NormalizeRule", 'N', "", "rule = \" tennis \"", "\"TENNIS\"")]
    public void NormalizeRule_01() { Assert.Equal("TENNIS", SportScoringRules.NormalizeRule(" tennis ")); }

    [Fact, UT("NormalizeRule", 'A', "", "rule = \"CHESS\"", "null")]
    public void NormalizeRule_02() { Assert.Null(SportScoringRules.NormalizeRule("CHESS")); }

    [Fact, UT("EffectiveRule", 'N', "", "rule = null, sportName = \"Cầu lông\"", "\"BADMINTON\"")]
    public void EffectiveRule_01() { Assert.Equal("BADMINTON", SportScoringRules.EffectiveRule(null, "Cầu lông")); }

    [Fact, UT("EffectiveRule", 'N', "", "rule = \"FOOTBALL\", sportName = \"Cầu lông\"", "\"FOOTBALL\" (ưu tiên rule)")]
    public void EffectiveRule_02() { Assert.Equal("FOOTBALL", SportScoringRules.EffectiveRule("FOOTBALL", "Cầu lông")); }

    [Fact, UT("Resolve", 'N', "", "rule = \"TENNIS\"", "Profile chế độ SETS")]
    public void Resolve_01() { Assert.Equal("SETS", SportScoringRules.ModeName(SportScoringRules.Resolve("TENNIS", "Tennis"))); }

    [Fact, UT("ModeName", 'N', "", "Profile bóng đá", "\"TOTAL_SCORE\"")]
    public void ModeName_01() { Assert.Equal("TOTAL_SCORE", SportScoringRules.ModeName(SportScoringRules.Resolve("FOOTBALL", "Bóng đá"))); }

    [Fact, UT("Evaluate", 'N', "Cầu lông", "21-15, 21-18", "Bên 1 thắng")]
    public void Evaluate_01() { var bad = SportScoringRules.Resolve("BADMINTON", "Cầu lông"); var r = SportScoringRules.Evaluate(bad, new[] { (21, 15), (21, 18) }, null, null); Assert.Null(r.Error); Assert.Equal(1, r.WinnerSide); }

    [Fact, UT("Evaluate", 'N', "Cầu lông", "21-15, 17-21, 15-21", "Bên 2 thắng")]
    public void Evaluate_02() { var bad = SportScoringRules.Resolve("BADMINTON", "Cầu lông"); var r = SportScoringRules.Evaluate(bad, new[] { (21, 15), (17, 21), (15, 21) }, null, null); Assert.Null(r.Error); Assert.Equal(2, r.WinnerSide); }

    [Fact, UT("Evaluate", 'A', "Cầu lông", "21-21", "Lỗi (ván hòa)")]
    public void Evaluate_03() { var bad = SportScoringRules.Resolve("BADMINTON", "Cầu lông"); Assert.NotNull(SportScoringRules.Evaluate(bad, new[] { (21, 21) }, null, null).Error); }

    [Fact, UT("Evaluate", 'A', "Cầu lông", "20-15, 21-10", "Lỗi (chưa đủ 21 điểm)")]
    public void Evaluate_04() { var bad = SportScoringRules.Resolve("BADMINTON", "Cầu lông"); Assert.NotNull(SportScoringRules.Evaluate(bad, new[] { (20, 15), (21, 10) }, null, null).Error); }

    [Fact, UT("Evaluate", 'B', "Cầu lông", "22-20, 21-10 (deuce)", "Hợp lệ")]
    public void Evaluate_05() { var bad = SportScoringRules.Resolve("BADMINTON", "Cầu lông"); Assert.Null(SportScoringRules.Evaluate(bad, new[] { (22, 20), (21, 10) }, null, null).Error); }

    [Fact, UT("Evaluate", 'B', "Cầu lông", "30-29, 21-10 (điểm trần)", "Hợp lệ")]
    public void Evaluate_06() { var bad = SportScoringRules.Resolve("BADMINTON", "Cầu lông"); Assert.Null(SportScoringRules.Evaluate(bad, new[] { (30, 29), (21, 10) }, null, null).Error); }

    [Fact, UT("Evaluate", 'A', "Cầu lông", "31-29", "Lỗi (vượt 30 điểm)")]
    public void Evaluate_07() { var bad = SportScoringRules.Resolve("BADMINTON", "Cầu lông"); Assert.NotNull(SportScoringRules.Evaluate(bad, new[] { (31, 29), (21, 10) }, null, null).Error); }

    [Fact, UT("Evaluate", 'N', "Tennis", "7-6, 6-4", "Hợp lệ")]
    public void Evaluate_08() { Assert.Null(SportScoringRules.Evaluate(SportScoringRules.Resolve("TENNIS", "Tennis"), new[] { (7, 6), (6, 4) }, null, null).Error); }

    [Fact, UT("Evaluate", 'A', "Tennis", "6-5, 6-4", "Lỗi (set chưa kết thúc)")]
    public void Evaluate_09() { Assert.NotNull(SportScoringRules.Evaluate(SportScoringRules.Resolve("TENNIS", "Tennis"), new[] { (6, 5), (6, 4) }, null, null).Error); }

    [Fact, UT("Evaluate", 'N', "Bóng đá", "Hiệp 1-0, 1-1", "Bên 1 thắng theo tổng bàn")]
    public void Evaluate_10() { var r = SportScoringRules.Evaluate(SportScoringRules.Resolve("FOOTBALL", "Bóng đá"), new[] { (1, 0), (1, 1) }, null, null); Assert.Null(r.Error); Assert.Equal(1, r.WinnerSide); }

    [Fact, UT("Evaluate", 'B', "Bóng đá", "Hòa 1-1, 0-0, luân lưu 4-5", "Bên 2 thắng")]
    public void Evaluate_11() { var r = SportScoringRules.Evaluate(SportScoringRules.Resolve("FOOTBALL", "Bóng đá"), new[] { (1, 1), (0, 0) }, 4, 5); Assert.Null(r.Error); Assert.Equal(2, r.WinnerSide); }
}

public class SportTeamFormatsTests
{
    [Fact, UT("AllowedTeamSizes", 'N', "", "rule = FOOTBALL", "[5, 7, 11]")]
    public void AllowedTeamSizes_01() { Assert.Equal(new[] { 5, 7, 11 }, SportTeamFormats.AllowedTeamSizes("FOOTBALL", "Bóng đá")); }

    [Fact, UT("AllowedTeamSizes", 'N', "", "rule = BADMINTON", "[1, 2] (đơn / đôi)")]
    public void AllowedTeamSizes_02() { Assert.Equal(new[] { 1, 2 }, SportTeamFormats.AllowedTeamSizes("BADMINTON", "Cầu lông")); }

    [Fact, UT("Validate", 'N', "", "teamSize = 7, Bóng đá", "null (hợp lệ)")]
    public void Validate_01() { Assert.Null(SportTeamFormats.Validate(7, "FOOTBALL", "Bóng đá")); }

    [Fact, UT("Validate", 'A', "", "teamSize = 6, Bóng đá", "Thông báo lỗi")]
    public void Validate_02() { Assert.NotNull(SportTeamFormats.Validate(6, "FOOTBALL", "Bóng đá")); }

    [Fact, UT("Validate", 'N', "", "teamSize = 3, Bóng rổ", "null (hợp lệ)")]
    public void Validate_03() { Assert.Null(SportTeamFormats.Validate(3, "BASKETBALL", "Bóng rổ")); }

    [Fact, UT("Validate", 'N', "", "teamSize = 2, Cầu lông", "null (hợp lệ)")]
    public void Validate_04() { Assert.Null(SportTeamFormats.Validate(2, "BADMINTON", "Cầu lông")); }

    [Fact, UT("Validate", 'A', "", "teamSize = 3, Cầu lông", "Thông báo lỗi")]
    public void Validate_05() { Assert.NotNull(SportTeamFormats.Validate(3, "BADMINTON", "Cầu lông")); }

    [Fact, UT("Validate", 'A', "", "teamSize = 7, Bóng rổ", "Thông báo lỗi (bỏ 7x7)")]
    public void Validate_06() { Assert.NotNull(SportTeamFormats.Validate(7, "BASKETBALL", "Bóng rổ")); }

    [Fact, UT("Validate", 'B', "", "teamSize = 16, môn không có thể thức", "Thông báo lỗi")]
    public void Validate_07() { Assert.NotNull(SportTeamFormats.Validate(16, null, "Môn khác")); }
}

public class VietnamTimeTests
{
    [Fact, UT("ToUtc", 'N', "", "date = 27/10/2026, 18:00 (giờ VN)", "11:00 27/10/2026 UTC")]
    public void ToUtc_01() { Assert.Equal(new DateTimeOffset(2026, 10, 27, 11, 0, 0, TimeSpan.Zero), VietnamTime.ToUtc(new DateTime(2026, 10, 27), TimeSpan.FromHours(18))); }

    [Fact, UT("ToUtc", 'B', "", "date = 27/10/2026, 03:00 (lùi sang ngày trước theo UTC)", "20:00 26/10/2026 UTC")]
    public void ToUtc_02() { Assert.Equal(new DateTimeOffset(2026, 10, 26, 20, 0, 0, TimeSpan.Zero), VietnamTime.ToUtc(new DateTime(2026, 10, 27), TimeSpan.FromHours(3))); }

    [Fact, UT("StartOfDayUtc", 'B', "", "date = 27/10/2026", "17:00 26/10/2026 UTC")]
    public void StartOfDayUtc_01() { Assert.Equal(new DateTimeOffset(2026, 10, 26, 17, 0, 0, TimeSpan.Zero), VietnamTime.StartOfDayUtc(new DateTime(2026, 10, 27))); }

    [Fact, UT("ToVietnam", 'N', "", "DateTimeOffset UTC bất kỳ", "Offset +07:00")]
    public void ToVietnam_01() { Assert.Equal(TimeSpan.FromHours(7), VietnamTime.ToVietnam(DateTimeOffset.UtcNow).Offset); }

    [Fact, UT("Format", 'N', "", "11:30 27/10/2026 UTC", "\"18:30 27/10/2026\"")]
    public void Format_01() { Assert.Equal("18:30 27/10/2026", VietnamTime.Format(new DateTimeOffset(2026, 10, 27, 11, 30, 0, TimeSpan.Zero))); }

    [Fact, UT("Format", 'N', "", "format = \"dd/MM\"", "\"27/10\"")]
    public void Format_02() { Assert.Equal("27/10", VietnamTime.Format(new DateTimeOffset(2026, 10, 27, 11, 30, 0, TimeSpan.Zero), "dd/MM")); }
}

public class WalletTransactionDisplayTests
{
    [Fact, UT("BalanceChange", 'N', "", "type = DEPOSIT. status = SUCCESS. amount = 100.000", "100.000")]
    public void BalanceChange_01() { Assert.Equal(100000m, WalletTransactionDisplay.BalanceChange(TransactionType.DEPOSIT, "SUCCESS", 100000m)); }

    [Fact, UT("BalanceChange", 'A', "", "type = DEPOSIT. status = PENDING_PAYMENT. amount = 100.000", "0")]
    public void BalanceChange_02() { Assert.Equal(0m, WalletTransactionDisplay.BalanceChange(TransactionType.DEPOSIT, "PENDING_PAYMENT", 100000m)); }

    [Fact, UT("BalanceChange", 'A', "", "type = DEPOSIT. status = EXPIRED. amount = 100.000", "0")]
    public void BalanceChange_03() { Assert.Equal(0m, WalletTransactionDisplay.BalanceChange(TransactionType.DEPOSIT, "EXPIRED", 100000m)); }

    [Fact, UT("BalanceChange", 'N', "", "type = REFUND. status = SUCCESS. amount = 50.000", "50.000")]
    public void BalanceChange_04() { Assert.Equal(50000m, WalletTransactionDisplay.BalanceChange(TransactionType.REFUND, "SUCCESS", 50000m)); }

    [Fact, UT("BalanceChange", 'N', "", "type = FREEZE. status = SUCCESS. amount = 50.000", "-50.000")]
    public void BalanceChange_05() { Assert.Equal(-50000m, WalletTransactionDisplay.BalanceChange(TransactionType.FREEZE, "SUCCESS", 50000m)); }

    [Fact, UT("BalanceChange", 'N', "", "type = PAYOUT. status = SUCCESS. amount = 50.000", "-50.000")]
    public void BalanceChange_06() { Assert.Equal(-50000m, WalletTransactionDisplay.BalanceChange(TransactionType.PAYOUT, "SUCCESS", 50000m)); }

    [Fact, UT("BalanceChange", 'B', "", "type = PAYOUT. status = PRIZE_PAYOUT. amount = 300.000", "300.000")]
    public void BalanceChange_07() { Assert.Equal(300000m, WalletTransactionDisplay.BalanceChange(TransactionType.PAYOUT, "PRIZE_PAYOUT", 300000m)); }

    [Fact, UT("Describe", 'N', "", "type = FREEZE, status = LFG_HOLD", "\"Tạm giữ tiền tham gia kèo\"")]
    public void Describe_01() { Assert.Equal("Tạm giữ tiền tham gia kèo", WalletTransactionDisplay.Describe("FREEZE", "LFG_HOLD")); }

    [Fact, UT("Describe", 'N', "", "type = PAYOUT, status = LFG_JOIN", "\"Thanh toán tham gia kèo\"")]
    public void Describe_02() { Assert.Equal("Thanh toán tham gia kèo", WalletTransactionDisplay.Describe("PAYOUT", "LFG_JOIN")); }

    [Fact, UT("Describe", 'A', "", "type = \"ABC\", status = \"XYZ\" (không có trong bảng)", "Chuỗi mô tả mặc định (không rỗng)")]
    public void Describe_03() { Assert.False(string.IsNullOrEmpty(WalletTransactionDisplay.Describe("ABC", "XYZ"))); }
}

public class EloRulesTests
{
    [Fact, UT("StartingRating", 'N', "", "skillLevel = INTERMEDIATE", "1200")]
    public void StartingRating_01() { Assert.Equal(1200, EloRules.StartingRating("intermediate")); }

    [Fact, UT("StartingRating", 'B', "", "skillLevel = null (chưa khai)", "1000")]
    public void StartingRating_02() { Assert.Equal(1000, EloRules.StartingRating(null)); }

    [Fact, UT("Expected", 'N', "", "1300 vs 1200", "≈ 0.64")]
    public void Expected_01() { Assert.Equal(0.64, EloRules.Expected(1300, 1200), 2); }

    [Fact, UT("KFactor", 'N', "", "Chung kết, đã 10 trận", "40")]
    public void KFactor_01() { Assert.Equal(40, EloRules.KFactor(true, 10)); }

    [Fact, UT("KFactor", 'B', "", "Trận thường, 9 trận (Elo tạm tính)", "35 × 1.5 làm tròn = 52")]
    public void KFactor_02() { Assert.Equal(52, EloRules.KFactor(false, 9)); }

    [Fact, UT("Delta", 'N', "", "K = 30, kỳ vọng thắng 0.64", "11")]
    public void Delta_01() { Assert.Equal(11, EloRules.Delta(30, 0.64)); }

    [Fact, UT("Rank", 'B', "", "1099 / 1100 / 1700", "Đồng / Bạc / Kim cương")]
    public void Rank_01() { Assert.Equal("Đồng", EloRules.Rank(1099)); Assert.Equal("Bạc", EloRules.Rank(1100)); Assert.Equal("Kim cương", EloRules.Rank(1700)); }
}

public class LfgMatchScoreTests
{
    static readonly Guid Sport = Guid.NewGuid(), Fac = Guid.NewGuid();
    // Thứ 3 19:00 giờ Việt Nam = 12:00 UTC
    static readonly DateTimeOffset Start = new(2026, 11, 10, 12, 0, 0, TimeSpan.Zero);
    static LfgMatchScore.CardInfo Card(string? tag = "INTERMEDIATE", int? side = 2) => new(Sport, tag, Start, Start.AddHours(1), 21.03, 105.85, side, 100m, Fac);
    static LfgMatchScore.PlayerInfo Player(string skill = "INTERMEDIATE", bool free = true, Guid? sport = null) => new(
        new() { [sport ?? Sport] = (skill, "DOUBLES") },
        free ? new() { (2, new TimeOnly(18, 0), new TimeOnly(22, 0)) } : new(),
        21.03, 105.86, 5, new() { Fac });

    [Fact, UT("Score", 'N', "", "Cùng trình độ, rảnh đúng giờ, cách ~1 km, đúng nội dung đôi, chủ kèo 100 FP, sân từng chơi", "≥ 90 điểm, có lý do khung giờ")]
    public void Score_01() { var (s, r) = LfgMatchScore.Score(Card(), Player()); Assert.True(s >= 90); Assert.Contains(r, x => x.Contains("khung giờ")); }

    [Fact, UT("Score", 'A', "", "Người chơi không chơi môn của kèo", "0, không lý do")]
    public void Score_02() { var (s, r) = LfgMatchScore.Score(Card(), Player(sport: Guid.NewGuid())); Assert.Equal(0, s); Assert.Empty(r); }

    [Fact, UT("Score", 'B', "", "Lệch 2 bậc trình độ, không rảnh giờ đó", "Điểm thấp hơn trường hợp phù hợp và < 50")]
    public void Score_03() { var (s, _) = LfgMatchScore.Score(Card("ADVANCED"), Player("BEGINNER", free: false)); Assert.True(s < 50); }

    [Fact, UT("DistanceKm", 'N', "", "Hai điểm cách nhau 0.01 độ kinh tuyến ở vĩ độ 21", "≈ 1.04 km")]
    public void DistanceKm_01() { Assert.Equal(1.04, LfgMatchScore.DistanceKm(21.03, 105.85, 21.03, 105.86), 1); }
}

public class LfgFreeTimeTests
{
    // 16:00 UTC = 23:00 giờ Việt Nam
    static readonly DateTimeOffset Start = new(2026, 11, 11, 16, 0, 0, TimeSpan.Zero);

    [Fact, UT("FitsFreeTime", 'B', "Rảnh cả ngày thứ 4 (giờ kết thúc lưu trong Postgres là 23:59:59.999999)", "Ca thứ 4 23:00 - 00:00", "true")]
    public void FitsFreeTime_midnight() => Assert.True(LfgMatchScore.FitsFreeTime(Start, Start.AddHours(1), 3, new TimeOnly(0, 0), new TimeOnly(23, 59, 59, 999, 999)));

    [Fact, UT("FitsFreeTime", 'A', "Rảnh thứ 4 tới 22:00", "Ca thứ 4 23:00 - 00:00", "false")]
    public void FitsFreeTime_tooLate() => Assert.False(LfgMatchScore.FitsFreeTime(Start, Start.AddHours(1), 3, new TimeOnly(0, 0), new TimeOnly(22, 0)));

    [Fact, UT("FitsFreeTime", 'N', "Rảnh thứ 4 18:00 - 23:30", "Ca thứ 4 22:00 - 23:00", "true")]
    public void FitsFreeTime_01() => Assert.True(LfgMatchScore.FitsFreeTime(Start.AddHours(-1), Start, 3, new TimeOnly(18, 0), new TimeOnly(23, 30)));
}
