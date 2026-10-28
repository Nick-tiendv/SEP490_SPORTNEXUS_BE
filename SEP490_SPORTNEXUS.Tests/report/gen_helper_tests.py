# -*- coding: utf-8 -*-
"""Sinh ut/ServiceTests/HelperTests.cs: mỗi dòng T(...) = 1 test case (UTCID) có UT metadata.
python gen_helper_tests.py <out.cs>"""
import collections
import sys

rows = []


def T(cls, fn, typ, pre, inp, ret, body, db=False):
    rows.append((cls, fn, typ, pre, inp, ret, body, db))


def q(s):
    return s.replace('\\', '\\\\').replace('"', '\\"')


# ---------- AccountRules
A = 'AccountRules'
for inp, exp in [("0912345678", "0912345678"), ("+84912345678", "0912345678"), ("84912345678", "0912345678"), ("0912 345-678", "0912345678")]:
    T(A, 'NormalizePhone', 'N', '', f'phone = "{inp}"', f'"{exp}"', f'Assert.Equal("{exp}", AccountRules.NormalizePhone("{inp}"));')
T(A, 'NormalizePhone', 'A', '', 'phone = "   "', '""', 'Assert.Equal("", AccountRules.NormalizePhone("   "));')
T(A, 'NormalizePhone', 'A', '', 'phone = null', '""', 'Assert.Equal("", AccountRules.NormalizePhone(null));')
T(A, 'NormalizeEmail', 'N', '', 'email = " Player01@Gmail.COM "', '"player01@gmail.com"', 'Assert.Equal("player01@gmail.com", AccountRules.NormalizeEmail(" Player01@Gmail.COM "));')
T(A, 'NormalizeEmail', 'A', '', 'email = null', '""', 'Assert.Equal("", AccountRules.NormalizeEmail(null));')
for typ, inp, exp in [('N', 'player.an_01', True), ('A', 'player an', False), ('A', 'ngườichơi', False), ('B', 'abc', True), ('B', 'ab', False)]:
    T(A, 'IsValidUsername', typ, '', f'username = "{inp}"', str(exp).lower(), f'Assert.{exp}(AccountRules.IsValidUsername("{inp}"));')
T(A, 'IsValidUsername', 'B', '', 'username 31 ký tự', 'false', "Assert.False(AccountRules.IsValidUsername(new string('a', 31)));")
for typ, inp, exp in [('N', '0912345678', True), ('A', '0112345678', False), ('A', '09abc45678', False), ('B', '091234567', False), ('B', '09123456789', False)]:
    T(A, 'IsValidPhone', typ, '', f'cleanPhone = "{inp}"', str(exp).lower(), f'Assert.{exp}(AccountRules.IsValidPhone("{inp}"));')
for typ, inp, exp in [('N', 'player01@gmail.com', True), ('A', 'player01.gmail.com', False), ('A', 'player01@gmail', False), ('A', '', False)]:
    T(A, 'IsValidEmail', typ, '', f'email = "{inp}"', str(exp).lower(), f'Assert.{exp}(AccountRules.IsValidEmail("{inp}"));')
T(A, 'ValidateFullName', 'N', '', 'fullName = "Nguyễn Văn A"', 'null (hợp lệ)', 'Assert.Null(AccountRules.ValidateFullName("Nguyễn Văn A"));')
T(A, 'ValidateFullName', 'A', '', 'fullName = "  "', 'Thông báo lỗi', 'Assert.NotNull(AccountRules.ValidateFullName("  "));')
T(A, 'ValidateFullName', 'B', '', 'fullName 100 ký tự', 'null (hợp lệ)', "Assert.Null(AccountRules.ValidateFullName(new string('a', 100)));")
T(A, 'ValidateFullName', 'B', '', 'fullName 101 ký tự', 'Thông báo lỗi', "Assert.NotNull(AccountRules.ValidateFullName(new string('a', 101)));")
T(A, 'ValidatePassword', 'N', '', 'password = "Test@123"', 'null (hợp lệ)', 'Assert.Null(AccountRules.ValidatePassword("Test@123"));')
T(A, 'ValidatePassword', 'A', '', 'password = ""', 'Thông báo lỗi', 'Assert.NotNull(AccountRules.ValidatePassword(""));')
T(A, 'ValidatePassword', 'B', '', 'password 6 ký tự "123456"', 'null (hợp lệ)', 'Assert.Null(AccountRules.ValidatePassword("123456"));')
T(A, 'ValidatePassword', 'B', '', 'password 5 ký tự "12345"', 'Thông báo lỗi', 'Assert.NotNull(AccountRules.ValidatePassword("12345"));')
T(A, 'ValidateNewAccount', 'N', '', 'username, phone, email, họ tên, mật khẩu hợp lệ', 'null (hợp lệ)', 'Assert.Null(AccountRules.ValidateNewAccount("player01", "0912345678", "p@gmail.com", "Nguyễn A", "Test@123"));')
T(A, 'ValidateNewAccount', 'A', '', 'username = "a b"', 'InvalidUsername', 'Assert.Equal(AccountRules.InvalidUsername, AccountRules.ValidateNewAccount("a b", "0912345678", "p@gmail.com", "A", "Test@123"));')
T(A, 'ValidateNewAccount', 'A', '', 'phone = "123"', 'InvalidPhone', 'Assert.Equal(AccountRules.InvalidPhone, AccountRules.ValidateNewAccount("player01", "123", "p@gmail.com", "A", "Test@123"));')
T(A, 'ValidateNewAccount', 'A', '', 'email = "p@"', 'InvalidEmail', 'Assert.Equal(AccountRules.InvalidEmail, AccountRules.ValidateNewAccount("player01", "0912345678", "p@", "A", "Test@123"));')
T(A, 'ValidateNewAccount', 'B', '', 'mật khẩu 5 ký tự', 'Lỗi mật khẩu', 'Assert.NotNull(AccountRules.ValidateNewAccount("player01", "0912345678", "p@gmail.com", "A", "12345"));')
T(A, 'ValidateAvatarUrl', 'N', '', 'url = https://res.cloudinary.com/a.jpg', 'null (hợp lệ)', 'Assert.Null(AccountRules.ValidateAvatarUrl("https://res.cloudinary.com/a.jpg"));')
T(A, 'ValidateAvatarUrl', 'N', '', 'url = null (bỏ trống)', 'null (hợp lệ)', 'Assert.Null(AccountRules.ValidateAvatarUrl(null));')
T(A, 'ValidateAvatarUrl', 'A', '', 'url = ftp://host/a.jpg', 'Thông báo lỗi', 'Assert.NotNull(AccountRules.ValidateAvatarUrl("ftp://host/a.jpg"));')
T(A, 'ValidateAvatarUrl', 'B', '', 'url dài hơn 1000 ký tự', 'Thông báo lỗi', "Assert.NotNull(AccountRules.ValidateAvatarUrl(\"https://a.com/\" + new string('x', 1000)));")
T(A, 'MarkDeleted', 'N', 'Tài khoản đang hoạt động, có GoogleId, FacebookId', 'account, now', 'IsDeleted = true, IsActive = false, TokenRevokedAt = now, GoogleId / FacebookId = null',
  'var a = new Account { GoogleId = "g", FacebookId = "f", IsActive = true }; var now = DateTimeOffset.UtcNow; AccountRules.MarkDeleted(a, now); Assert.True(a.IsDeleted); Assert.False(a.IsActive); Assert.Equal(now, a.TokenRevokedAt); Assert.Null(a.GoogleId); Assert.Null(a.FacebookId);')
T(A, 'FindDuplicateAsync', 'N', 'Không có tài khoản trùng', 'username, phone, email mới', 'null',
  'await using var db = Db(); Assert.Null(await AccountRules.FindDuplicateAsync(db, Uniq("u"), "0399999992", Uniq("e") + "@x.vn"));', True)
T(A, 'FindDuplicateAsync', 'A', 'Đã có tài khoản U', 'username của U', '"Tên đăng nhập đã tồn tại."',
  'var u = await User(); await using var db = Db(); Assert.Equal("Tên đăng nhập đã tồn tại.", await AccountRules.FindDuplicateAsync(db, u.Username, null, null));', True)
T(A, 'FindDuplicateAsync', 'A', 'Đã có tài khoản U', 'SĐT của U', '"Số điện thoại này đã được sử dụng."',
  'var u = await User(); await using var db = Db(); Assert.Equal("Số điện thoại này đã được sử dụng.", await AccountRules.FindDuplicateAsync(db, null, u.Phone, null));', True)
T(A, 'FindDuplicateAsync', 'A', 'Đã có tài khoản U', 'email của U viết HOA', '"Email này đã được sử dụng."',
  'var u = await User(); await using var db = Db(); Assert.Equal("Email này đã được sử dụng.", await AccountRules.FindDuplicateAsync(db, null, null, u.Email.ToUpperInvariant()));', True)
T(A, 'FindDuplicateAsync', 'B', 'Tài khoản U đang sửa thông tin', 'SĐT và email của U, exceptId = U', 'null (bỏ qua chính U)',
  'var u = await User(); await using var db = Db(); Assert.Null(await AccountRules.FindDuplicateAsync(db, null, u.Phone, u.Email, u.Id));', True)
T(A, 'FindDuplicateAsync', 'B', 'Tài khoản U đã xóa mềm', 'SĐT của U', 'null (SĐT được nhả ra)',
  'var u = await User(); await using (var d = Db()) { var a = await d.Accounts.FindAsync(u.Id); AccountRules.MarkDeleted(a!, DateTimeOffset.UtcNow); await d.SaveChangesAsync(); } await using var db = Db(); Assert.Null(await AccountRules.FindDuplicateAsync(db, null, u.Phone, null));', True)

# ---------- FairPlayRules
F = 'FairPlayRules'
for typ, avg, exp in [('N', 1.0, -5), ('N', 2.0, -2), ('N', 3.0, 0), ('N', 4.2, 3), ('N', 5.0, 5), ('B', 1.5, -2), ('B', 2.5, 0), ('B', 4.0, 0), ('B', 4.5, 5), ('A', 0, -5)]:
    T(F, 'RatingDelta', typ, '', f'average = {avg}', str(exp), f'Assert.Equal({exp}m, FairPlayRules.RatingDelta({avg}));')
T(F, 'ApplyAsync', 'N', 'Người chơi điểm 80', 'delta = -10, source = CANCEL', '-10; điểm 70, ghi 1 dòng lịch sử',
  'var u = await User(fairPlay: 80); await using var db = Db(); Assert.Equal(-10m, await FairPlayRules.ApplyAsync(db, u.Id, -10, FairPlayRules.SourceCancel, "Hủy muộn")); await db.SaveChangesAsync(); Assert.Equal(70m, (await db.Accounts.FindAsync(u.Id))!.FairPlayScore); Assert.Equal(1, await db.FairPlayAdjustments.CountAsync(x => x.UserId == u.Id));', True)
T(F, 'ApplyAsync', 'B', 'Người chơi điểm 98', 'delta = +5', '+2 (chặn ở trần 100)',
  'var u = await User(fairPlay: 98); await using var db = Db(); Assert.Equal(2m, await FairPlayRules.ApplyAsync(db, u.Id, 5, FairPlayRules.SourceRecovery, "x"));', True)
T(F, 'ApplyAsync', 'B', 'Người chơi điểm 3', 'delta = -10', '-3 (không âm)',
  'var u = await User(fairPlay: 3); await using var db = Db(); Assert.Equal(-3m, await FairPlayRules.ApplyAsync(db, u.Id, -10, FairPlayRules.SourceCancel, "x"));', True)
T(F, 'ApplyAsync', 'B', 'Người chơi điểm 45, maxScore = 40', 'delta = +1 (tự hồi)', '0 (đang trên trần, giữ nguyên)',
  'var u = await User(fairPlay: 45); await using var db = Db(); Assert.Equal(0m, await FairPlayRules.ApplyAsync(db, u.Id, 1, FairPlayRules.SourceRecovery, "x", maxScore: 40));', True)
T(F, 'ApplyAsync', 'A', '', 'delta = 0', '0, không ghi lịch sử',
  'var u = await User(); await using var db = Db(); Assert.Equal(0m, await FairPlayRules.ApplyAsync(db, u.Id, 0, FairPlayRules.SourceCancel, "x"));', True)
T(F, 'ApplyAsync', 'A', '', 'userId không tồn tại', '0',
  'await using var db = Db(); Assert.Equal(0m, await FairPlayRules.ApplyAsync(db, Guid.NewGuid(), -5, FairPlayRules.SourceCancel, "x"));', True)
T(F, 'GetMinClaimScoreAsync', 'N', 'Cấu hình mặc định', '', '30',
  'await using var db = Db(); Assert.Equal(30m, await FairPlayRules.GetMinClaimScoreAsync(db));', True)
T(F, 'GetClaimBlockReasonAsync', 'N', 'Người chơi điểm 100, không bị cấm', 'userId', 'null (được phép)',
  'var u = await User(); await using var db = Db(); Assert.Null(await FairPlayRules.GetClaimBlockReasonAsync(db, u.Id));', True)
T(F, 'GetClaimBlockReasonAsync', 'A', 'Người chơi điểm 20 (< 30)', 'userId', '"Điểm Fair Play của bạn (20) thấp hơn mức tối thiểu 30 ..."',
  'var u = await User(fairPlay: 20); await using var db = Db(); Assert.Contains("thấp hơn mức tối thiểu", await FairPlayRules.GetClaimBlockReasonAsync(db, u.Id));', True)
T(F, 'GetClaimBlockReasonAsync', 'A', 'Người chơi bị cấm vô thời hạn', 'userId', '"Bạn đang bị cấm tham gia ghép kèo. Lý do: ..."',
  'var u = await User(); await using (var d = Db()) { var a = await d.Accounts.FindAsync(u.Id); a!.IsClaimBanned = true; a.ClaimBanReason = "Bùng kèo"; await d.SaveChangesAsync(); } await using var db = Db(); Assert.Contains("Bùng kèo", await FairPlayRules.GetClaimBlockReasonAsync(db, u.Id));', True)
T(F, 'GetClaimBlockReasonAsync', 'B', 'Người chơi bị cấm đến hôm qua (đã hết hạn)', 'userId', 'null (được phép)',
  'var u = await User(); await using (var d = Db()) { var a = await d.Accounts.FindAsync(u.Id); a!.IsClaimBanned = true; a.ClaimBanReason = "x"; a.ClaimBannedUntil = DateTimeOffset.UtcNow.AddDays(-1); await d.SaveChangesAsync(); } await using var db = Db(); Assert.Null(await FairPlayRules.GetClaimBlockReasonAsync(db, u.Id));', True)
T(F, 'GetClaimBlockReasonAsync', 'A', '', 'userId không tồn tại', '"Không tìm thấy tài khoản."',
  'await using var db = Db(); Assert.Equal("Không tìm thấy tài khoản.", await FairPlayRules.GetClaimBlockReasonAsync(db, Guid.NewGuid()));', True)

# ---------- LfgRules
L = 'LfgRules'
S = 'var start = new DateTimeOffset(2026, 11, 10, 18, 0, 0, TimeSpan.Zero); '
T(L, 'IsLocked', 'N', 'Giờ chơi 18:00 10/11', 'now = 72 giờ trước', 'false', S + 'Assert.False(LfgRules.IsLocked(start, start.AddHours(-72)));')
T(L, 'IsLocked', 'N', 'Giờ chơi 18:00 10/11', 'now = 10 giờ trước', 'true', S + 'Assert.True(LfgRules.IsLocked(start, start.AddHours(-10)));')
T(L, 'IsLocked', 'B', 'Giờ chơi 18:00 10/11', 'now = đúng 48 giờ trước', 'true', S + 'Assert.True(LfgRules.IsLocked(start, start.AddHours(-48)));')
T(L, 'IsLocked', 'B', 'Giờ chơi 18:00 10/11', 'now = 48 giờ 1 giây trước', 'false', S + 'Assert.False(LfgRules.IsLocked(start, start.AddHours(-48).AddSeconds(-1)));')
T(L, 'IsLateCancel', 'N', 'Giờ chơi 18:00 10/11', 'now = 30 giờ trước', 'false', S + 'Assert.False(LfgRules.IsLateCancel(start, start.AddHours(-30)));')
T(L, 'IsLateCancel', 'N', 'Giờ chơi 18:00 10/11', 'now = 2 giờ trước', 'true', S + 'Assert.True(LfgRules.IsLateCancel(start, start.AddHours(-2)));')
T(L, 'IsLateCancel', 'B', 'Giờ chơi 18:00 10/11', 'now = đúng 24 giờ trước', 'true', S + 'Assert.True(LfgRules.IsLateCancel(start, start.AddHours(-24)));')
T(L, 'Representative', 'N', '', 'sideSize = null (kèo thường), userId = U', 'U', 'var u = Guid.NewGuid(); Assert.Equal(u, LfgRules.Representative(null, u, Guid.NewGuid()));')
T(L, 'Representative', 'N', '', 'sideSize = 2 (đối kháng), được I mời', 'I (người mời)', 'var i = Guid.NewGuid(); Assert.Equal(i, LfgRules.Representative(2, Guid.NewGuid(), i));')
T(L, 'Representative', 'A', '', 'sideSize = 2, invitedById = null', 'U', 'var u = Guid.NewGuid(); Assert.Equal(u, LfgRules.Representative(2, u, null));')
T(L, 'ValidateReason', 'N', '', 'reason = "Bận việc đột xuất"', 'null (hợp lệ)', 'Assert.Null(LfgRules.ValidateReason("Bận việc đột xuất"));')
T(L, 'ValidateReason', 'A', '', 'reason = " "', 'Thông báo lỗi', 'Assert.NotNull(LfgRules.ValidateReason(" "));')
T(L, 'ValidateReason', 'B', '', 'reason 500 ký tự', 'null (hợp lệ)', "Assert.Null(LfgRules.ValidateReason(new string('a', 500)));")
T(L, 'ValidateReason', 'B', '', 'reason 501 ký tự', 'Thông báo lỗi', "Assert.NotNull(LfgRules.ValidateReason(new string('a', 501)));")

# ---------- PlatformSettings
P = 'PlatformSettings'
T(P, 'GetBookingFeePercentAsync', 'N', 'Chưa có cấu hình trong DB, appsettings không khai báo', '', '5 (mặc định)',
  'await using var db = Db(); Assert.Equal(5m, await PlatformSettings.GetBookingFeePercentAsync(db, Cfg.Of()));', True)
T(P, 'GetBookingFeePercentAsync', 'N', 'Chưa có trong DB, Wallet:BookingFeePercent = 7', '', '7',
  'await using var db = Db(); Assert.Equal(7m, await PlatformSettings.GetBookingFeePercentAsync(db, Cfg.Of(("Wallet:BookingFeePercent", "7"))));', True)
T(P, 'SetAsync', 'N', '', 'key mới, value = "10"', 'Tạo dòng SystemSettings key / value',
  'var a = await User("Admin"); var key = Uniq("UtKey"); await using (var db = Db()) { await PlatformSettings.SetAsync(db, key, "10", a.Id); await db.SaveChangesAsync(); } await using var db2 = Db(); Assert.Equal("10", (await db2.SystemSettings.FirstAsync(s => s.Key == key)).Value);', True)
T(P, 'SetAsync', 'N', 'key đã có giá trị 10', 'value = "12"', 'Cập nhật thành 12 (không tạo dòng mới)',
  'var a = await User("Admin"); var key = Uniq("UtKey"); await using (var db = Db()) { await PlatformSettings.SetAsync(db, key, "10", a.Id); await db.SaveChangesAsync(); } await using (var db = Db()) { await PlatformSettings.SetAsync(db, key, "12", a.Id); await db.SaveChangesAsync(); } await using var db2 = Db(); Assert.Equal("12", (await db2.SystemSettings.SingleAsync(s => s.Key == key)).Value);', True)

# ---------- QrTokens
Q = 'QrTokens'
K = 'const string key = "unit-test-signing-key-0123456789"; var now = new DateTimeOffset(2026, 10, 27, 12, 0, 0, TimeSpan.Zero); var id = Guid.NewGuid(); '
P1 = 'QrTokens.TryParseDynamic(QrTokens.Dynamic(id, "BK-abc", key, now), out var pid, out var w, out var s); '
T(Q, 'New', 'N', '', 'prefix = BookingPrefix (gọi 2 lần)', 'Bắt đầu "BK-", 2 mã khác nhau', 'var a = QrTokens.New(QrTokens.BookingPrefix); var b = QrTokens.New(QrTokens.BookingPrefix); Assert.StartsWith("BK-", a); Assert.NotEqual(a, b);')
T(Q, 'Dynamic', 'N', '', 'participantId, staticCode, signingKey, now', 'Mã bắt đầu DynamicPrefix', K + 'Assert.StartsWith(QrTokens.DynamicPrefix, QrTokens.Dynamic(id, "BK-abc", key, now));')
T(Q, 'Dynamic', 'B', '', 'Cùng tham số, now cách nhau 1 khung', '2 mã khác nhau', K + 'Assert.NotEqual(QrTokens.Dynamic(id, "BK-abc", key, now), QrTokens.Dynamic(id, "BK-abc", key, now.AddSeconds(QrTokens.DynamicWindowSeconds)));')
T(Q, 'TryParseDynamic', 'N', '', 'Mã động vừa sinh', 'true; tách đúng participantId, window, signature', K + 'Assert.True(QrTokens.TryParseDynamic(QrTokens.Dynamic(id, "BK-abc", key, now), out var pid, out var w, out var s)); Assert.Equal(id, pid); Assert.Equal(now.ToUnixTimeSeconds() / QrTokens.DynamicWindowSeconds, w); Assert.False(string.IsNullOrEmpty(s));')
T(Q, 'TryParseDynamic', 'A', '', 'code = "BK-abc" (mã tĩnh)', 'false', 'Assert.False(QrTokens.TryParseDynamic("BK-abc", out _, out _, out _));')
T(Q, 'TryParseDynamic', 'A', '', 'code = "TICKET_xyz_1_sig" (sai Guid)', 'false', 'Assert.False(QrTokens.TryParseDynamic("TICKET_xyz_1_sig", out _, out _, out _));')
T(Q, 'VerifyDynamic', 'N', '', 'Mã vừa sinh, cùng khung giờ', 'true', K + P1 + 'Assert.True(QrTokens.VerifyDynamic(pid, "BK-abc", w, s, key, now));')
T(Q, 'VerifyDynamic', 'B', '', 'Mã của khung liền trước', 'true (chấp nhận trễ 1 khung)', K + P1 + 'Assert.True(QrTokens.VerifyDynamic(pid, "BK-abc", w, s, key, now.AddSeconds(QrTokens.DynamicWindowSeconds)));')
T(Q, 'VerifyDynamic', 'B', '', 'Mã cũ 2 khung', 'false', K + P1 + 'Assert.False(QrTokens.VerifyDynamic(pid, "BK-abc", w, s, key, now.AddSeconds(QrTokens.DynamicWindowSeconds * 2)));')
T(Q, 'VerifyDynamic', 'A', '', 'Khóa ký khác', 'false', K + P1 + 'Assert.False(QrTokens.VerifyDynamic(pid, "BK-abc", w, s, "another-key-9876543210", now));')
T(Q, 'VerifyDynamic', 'A', '', 'Mã tĩnh khác (vé khác)', 'false', K + P1 + 'Assert.False(QrTokens.VerifyDynamic(pid, "BK-other", w, s, key, now));')

# ---------- SlotHoldRules
H = 'SlotHoldRules'
TOUR = ('var o = await Owner(balance: 1_000_000); var f = await Facility(o); var sp = await Sport(); var name = Uniq("Giải "); var ts = Svc<ITournamentService>(); '
        'Is(await ts.CreateTournamentAsync(o.Id, new() { FacilityId = f.Id, CategoryId = sp.Id, Name = name, StartDate = DateTimeOffset.UtcNow.AddDays(7), Children = { new() { Name = "A", CategoryType = TournamentCategoryType.SINGLES, MaxParticipants = 4 } } }), 201); '
        'Guid parent; await using (var d0 = Db()) parent = await d0.Tournaments.Where(t => t.Name == name && t.ParentTournamentId == null).Select(t => t.Id).FirstAsync(); ')
T(H, 'IsTournamentActiveAsync', 'N', 'Giải đang mở đăng ký', 'tournamentId', 'true', TOUR + 'await using var db = Db(); Assert.True(await SlotHoldRules.IsTournamentActiveAsync(db, parent));', True)
T(H, 'IsTournamentActiveAsync', 'A', 'Giải đã hủy', 'tournamentId', 'false', TOUR + 'await ts.CancelTournamentAsync(o.Id, parent, "x"); await using var db = Db(); Assert.False(await SlotHoldRules.IsTournamentActiveAsync(db, parent));', True)
T(H, 'IsTournamentActiveAsync', 'A', '', 'tournamentId không tồn tại', 'false', 'await using var db = Db(); Assert.False(await SlotHoldRules.IsTournamentActiveAsync(db, Guid.NewGuid()));', True)
T(H, 'IsHeldByMatchAsync', 'B', 'Ca trống, không trận nào giữ', 'slotId', 'false', 'var (_, _, c, _) = await Venue(); var sl = await Slot(c, Hour(48)); await using var db = Db(); Assert.False(await SlotHoldRules.IsHeldByMatchAsync(db, sl.Id));', True)
T(H, 'IsSlotHeldAsync', 'N', 'Ca được giữ cho giải đang diễn ra (TournamentId)', 'slotId', 'true', TOUR + 'var c = await Court(f, sp); var sl = await Slot(c, Hour(48)); await using (var d = Db()) { var x = await d.CourtSlots.FindAsync(sl.Id); x!.TournamentId = parent; x.Status = CourtSlotStatus.Reserved; await d.SaveChangesAsync(); } await using var db = Db(); Assert.True(await SlotHoldRules.IsSlotHeldAsync(db, sl.Id));', True)
T(H, 'IsSlotHeldAsync', 'B', 'Ca từng giữ cho giải nay đã hủy', 'slotId', 'false', TOUR + 'var c = await Court(f, sp); var sl = await Slot(c, Hour(48)); await using (var d = Db()) { var x = await d.CourtSlots.FindAsync(sl.Id); x!.TournamentId = parent; await d.SaveChangesAsync(); } await ts.CancelTournamentAsync(o.Id, parent, "x"); await using var db = Db(); Assert.False(await SlotHoldRules.IsSlotHeldAsync(db, sl.Id));', True)

# ---------- SportScoringRules
R = 'SportScoringRules'
B = 'var bad = SportScoringRules.Resolve("BADMINTON", "Cầu lông"); '
T(R, 'NormalizeRule', 'N', '', 'rule = " tennis "', '"TENNIS"', 'Assert.Equal("TENNIS", SportScoringRules.NormalizeRule(" tennis "));')
T(R, 'NormalizeRule', 'A', '', 'rule = "CHESS"', 'null', 'Assert.Null(SportScoringRules.NormalizeRule("CHESS"));')
T(R, 'EffectiveRule', 'N', '', 'rule = null, sportName = "Cầu lông"', '"BADMINTON"', 'Assert.Equal("BADMINTON", SportScoringRules.EffectiveRule(null, "Cầu lông"));')
T(R, 'EffectiveRule', 'N', '', 'rule = "FOOTBALL", sportName = "Cầu lông"', '"FOOTBALL" (ưu tiên rule)', 'Assert.Equal("FOOTBALL", SportScoringRules.EffectiveRule("FOOTBALL", "Cầu lông"));')
T(R, 'Resolve', 'N', '', 'rule = "TENNIS"', 'Profile chế độ SETS', 'Assert.Equal("SETS", SportScoringRules.ModeName(SportScoringRules.Resolve("TENNIS", "Tennis")));')
T(R, 'ModeName', 'N', '', 'Profile bóng đá', '"TOTAL_SCORE"', 'Assert.Equal("TOTAL_SCORE", SportScoringRules.ModeName(SportScoringRules.Resolve("FOOTBALL", "Bóng đá")));')
T(R, 'Evaluate', 'N', 'Cầu lông', '21-15, 21-18', 'Bên 1 thắng', B + 'var r = SportScoringRules.Evaluate(bad, new[] { (21, 15), (21, 18) }, null, null); Assert.Null(r.Error); Assert.Equal(1, r.WinnerSide);')
T(R, 'Evaluate', 'N', 'Cầu lông', '21-15, 17-21, 15-21', 'Bên 2 thắng', B + 'var r = SportScoringRules.Evaluate(bad, new[] { (21, 15), (17, 21), (15, 21) }, null, null); Assert.Null(r.Error); Assert.Equal(2, r.WinnerSide);')
T(R, 'Evaluate', 'A', 'Cầu lông', '21-21', 'Lỗi (ván hòa)', B + 'Assert.NotNull(SportScoringRules.Evaluate(bad, new[] { (21, 21) }, null, null).Error);')
T(R, 'Evaluate', 'A', 'Cầu lông', '20-15, 21-10', 'Lỗi (chưa đủ 21 điểm)', B + 'Assert.NotNull(SportScoringRules.Evaluate(bad, new[] { (20, 15), (21, 10) }, null, null).Error);')
T(R, 'Evaluate', 'B', 'Cầu lông', '22-20, 21-10 (deuce)', 'Hợp lệ', B + 'Assert.Null(SportScoringRules.Evaluate(bad, new[] { (22, 20), (21, 10) }, null, null).Error);')
T(R, 'Evaluate', 'B', 'Cầu lông', '30-29, 21-10 (điểm trần)', 'Hợp lệ', B + 'Assert.Null(SportScoringRules.Evaluate(bad, new[] { (30, 29), (21, 10) }, null, null).Error);')
T(R, 'Evaluate', 'A', 'Cầu lông', '31-29', 'Lỗi (vượt 30 điểm)', B + 'Assert.NotNull(SportScoringRules.Evaluate(bad, new[] { (31, 29), (21, 10) }, null, null).Error);')
T(R, 'Evaluate', 'N', 'Tennis', '7-6, 6-4', 'Hợp lệ', 'Assert.Null(SportScoringRules.Evaluate(SportScoringRules.Resolve("TENNIS", "Tennis"), new[] { (7, 6), (6, 4) }, null, null).Error);')
T(R, 'Evaluate', 'A', 'Tennis', '6-5, 6-4', 'Lỗi (set chưa kết thúc)', 'Assert.NotNull(SportScoringRules.Evaluate(SportScoringRules.Resolve("TENNIS", "Tennis"), new[] { (6, 5), (6, 4) }, null, null).Error);')
T(R, 'Evaluate', 'N', 'Bóng đá', 'Hiệp 1-0, 1-1', 'Bên 1 thắng theo tổng bàn', 'var r = SportScoringRules.Evaluate(SportScoringRules.Resolve("FOOTBALL", "Bóng đá"), new[] { (1, 0), (1, 1) }, null, null); Assert.Null(r.Error); Assert.Equal(1, r.WinnerSide);')
T(R, 'Evaluate', 'B', 'Bóng đá', 'Hòa 1-1, 0-0, luân lưu 4-5', 'Bên 2 thắng', 'var r = SportScoringRules.Evaluate(SportScoringRules.Resolve("FOOTBALL", "Bóng đá"), new[] { (1, 1), (0, 0) }, 4, 5); Assert.Null(r.Error); Assert.Equal(2, r.WinnerSide);')

# ---------- SportTeamFormats
M = 'SportTeamFormats'
T(M, 'AllowedTeamSizes', 'N', '', 'rule = FOOTBALL', '[5, 7, 11]', 'Assert.Equal(new[] { 5, 7, 11 }, SportTeamFormats.AllowedTeamSizes("FOOTBALL", "Bóng đá"));')
T(M, 'AllowedTeamSizes', 'N', '', 'rule = BADMINTON', 'null (không giới hạn thể thức)', 'Assert.Null(SportTeamFormats.AllowedTeamSizes("BADMINTON", "Cầu lông"));')
for typ, n, rule, name, ok in [('N', 7, 'FOOTBALL', 'Bóng đá', True), ('A', 6, 'FOOTBALL', 'Bóng đá', False), ('N', 3, 'BASKETBALL', 'Bóng rổ', True),
                               ('B', 15, 'BADMINTON', 'Cầu lông', True), ('B', 16, 'BADMINTON', 'Cầu lông', False), ('B', 0, 'BADMINTON', 'Cầu lông', False)]:
    T(M, 'Validate', typ, '', f'teamSize = {n}, {name}', 'null (hợp lệ)' if ok else 'Thông báo lỗi', f'Assert.{"Null" if ok else "NotNull"}(SportTeamFormats.Validate({n}, "{rule}", "{name}"));')

# ---------- VietnamTime
V = 'VietnamTime'
T(V, 'ToUtc', 'N', '', 'date = 27/10/2026, 18:00 (giờ VN)', '11:00 27/10/2026 UTC', 'Assert.Equal(new DateTimeOffset(2026, 10, 27, 11, 0, 0, TimeSpan.Zero), VietnamTime.ToUtc(new DateTime(2026, 10, 27), TimeSpan.FromHours(18)));')
T(V, 'ToUtc', 'B', '', 'date = 27/10/2026, 03:00 (lùi sang ngày trước theo UTC)', '20:00 26/10/2026 UTC', 'Assert.Equal(new DateTimeOffset(2026, 10, 26, 20, 0, 0, TimeSpan.Zero), VietnamTime.ToUtc(new DateTime(2026, 10, 27), TimeSpan.FromHours(3)));')
T(V, 'StartOfDayUtc', 'B', '', 'date = 27/10/2026', '17:00 26/10/2026 UTC', 'Assert.Equal(new DateTimeOffset(2026, 10, 26, 17, 0, 0, TimeSpan.Zero), VietnamTime.StartOfDayUtc(new DateTime(2026, 10, 27)));')
T(V, 'ToVietnam', 'N', '', 'DateTimeOffset UTC bất kỳ', 'Offset +07:00', 'Assert.Equal(TimeSpan.FromHours(7), VietnamTime.ToVietnam(DateTimeOffset.UtcNow).Offset);')
T(V, 'Format', 'N', '', '11:30 27/10/2026 UTC', '"18:30 27/10/2026"', 'Assert.Equal("18:30 27/10/2026", VietnamTime.Format(new DateTimeOffset(2026, 10, 27, 11, 30, 0, TimeSpan.Zero)));')
T(V, 'Format', 'N', '', 'format = "dd/MM"', '"27/10"', 'Assert.Equal("27/10", VietnamTime.Format(new DateTimeOffset(2026, 10, 27, 11, 30, 0, TimeSpan.Zero), "dd/MM"));')

# ---------- WalletTransactionDisplay
W = 'WalletTransactionDisplay'
for typ, t, st, amt, exp in [('N', 'DEPOSIT', 'SUCCESS', 100000, 100000), ('A', 'DEPOSIT', 'PENDING_PAYMENT', 100000, 0), ('A', 'DEPOSIT', 'EXPIRED', 100000, 0),
                             ('N', 'REFUND', 'SUCCESS', 50000, 50000), ('N', 'FREEZE', 'SUCCESS', 50000, -50000), ('N', 'PAYOUT', 'SUCCESS', 50000, -50000),
                             ('B', 'PAYOUT', 'PRIZE_PAYOUT', 300000, 300000)]:
    T(W, 'BalanceChange', typ, '', f'type = {t}, status = {st}, amount = {amt:,}'.replace(',', '.'), f'{exp:,}'.replace(',', '.'),
      f'Assert.Equal({exp}m, WalletTransactionDisplay.BalanceChange(TransactionType.{t}, "{st}", {amt}m));')
T(W, 'Describe', 'N', '', 'type = FREEZE, status = LFG_HOLD', '"Tạm giữ tiền tham gia kèo"', 'Assert.Equal("Tạm giữ tiền tham gia kèo", WalletTransactionDisplay.Describe("FREEZE", "LFG_HOLD"));')
T(W, 'Describe', 'N', '', 'type = PAYOUT, status = LFG_JOIN', '"Thanh toán tham gia kèo"', 'Assert.Equal("Thanh toán tham gia kèo", WalletTransactionDisplay.Describe("PAYOUT", "LFG_JOIN"));')
T(W, 'Describe', 'A', '', 'type = "ABC", status = "XYZ" (không có trong bảng)', 'Chuỗi mô tả mặc định (không rỗng)', 'Assert.False(string.IsNullOrEmpty(WalletTransactionDisplay.Describe("ABC", "XYZ")));')

out = ['using Microsoft.EntityFrameworkCore;', 'using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;', 'using SEP490_SPORTNEXUS_BE.Repositories.Enums;',
       'using SEP490_SPORTNEXUS_BE.Services.Helpers;', 'using SEP490_SPORTNEXUS_BE.Services.IServices;', 'using Xunit;', '',
       'namespace SportNexus.ServiceTests;', '', '// Sinh tự động bởi tools/gen_helper_tests.py: mỗi method = 1 test case (UTCID)', '']
by = collections.OrderedDict()
for r in rows:
    by.setdefault(r[0], []).append(r)
for cls, items in by.items():
    need_db = any(r[7] for r in items)
    out.append(f'public class {cls}Tests' + ('(DbFixture fx) : TestBase(fx)' if need_db else ''))
    out.append('{')
    cnt = collections.Counter()
    for (_, fn, typ, pre, inp, ret, body, db) in items:
        cnt[fn] += 1
        sig = f'public async Task {fn}_{cnt[fn]:02d}()' if 'await ' in body else f'public void {fn}_{cnt[fn]:02d}()'
        out.append(f'    [Fact, UT("{fn}", \'{typ}\', "{q(pre)}", "{q(inp)}", "{q(ret)}")]')
        out.append(f'    {sig} {{ {body} }}')
        out.append('')
    out[-1] = '}'
    out.append('')
open(sys.argv[1], 'w', encoding='utf-8').write('\n'.join(out))
print(len(rows), 'cases,', len({(r[0], r[1]) for r in rows}), 'functions')
