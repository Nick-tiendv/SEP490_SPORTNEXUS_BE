using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using Xunit;

namespace SportNexus.ServiceTests;

public partial class AuthServiceTests(DbFixture fx) : TestBase(fx)
{
    IAuthService S => Svc<IAuthService>();

    RegisterRequest Reg(string? phone = null) { var p = phone ?? Phone(); return new() { Username = Uniq("user"), Password = "Abc123!", FullName = "Nguyễn Văn An", Phone = p, Email = Uniq("e") + "@gmail.com", FirebaseIdToken = "phone:" + p }; }

    // ---------------- RegisterAsync
    [Fact, UT("RegisterAsync", 'N', "SĐT đã xác thực Firebase", "Username, password, phone, email hợp lệ|Role = null", "200", "Đăng ký tài khoản thành công")]
    public async Task RegisterAsync_01()
    {
        var r = await S.RegisterAsync(Reg());
        Is(r, 200);
    }

    [Fact, UT("RegisterAsync", 'N', "SĐT đã xác thực Firebase", "Role = \"Owner\"", "200", "Tài khoản được tạo với vai trò Owner")]
    public async Task RegisterAsync_02()
    {
        var req = Reg(); req.Role = "Owner";
        Is(await S.RegisterAsync(req), 200);
        await using var db = Db();
        Assert.Equal(OwnerRole, (await db.Accounts.FirstAsync(a => a.Username == req.Username)).RoleId);
    }

    [Fact, UT("RegisterAsync", 'A', "", "Username có dấu cách", "400", "Tên đăng nhập không hợp lệ")]
    public async Task RegisterAsync_03() { var req = Reg(); req.Username = "user an"; Is(await S.RegisterAsync(req), 400); }

    [Fact, UT("RegisterAsync", 'A', "", "Phone = \"0112345678\" (sai đầu số)", "400", "Số điện thoại không hợp lệ")]
    public async Task RegisterAsync_04() { var req = Reg(); req.Phone = "0112345678"; Is(await S.RegisterAsync(req), 400); }

    [Fact, UT("RegisterAsync", 'A', "", "Email = \"abc.gmail.com\"", "400", "Email không hợp lệ")]
    public async Task RegisterAsync_05() { var req = Reg(); req.Email = "abc.gmail.com"; Is(await S.RegisterAsync(req), 400); }

    [Fact, UT("RegisterAsync", 'B', "", "Password 5 ký tự", "400", "Mật khẩu phải có ít nhất 6 ký tự")]
    public async Task RegisterAsync_06() { var req = Reg(); req.Password = "Ab12!"; Is(await S.RegisterAsync(req), 400); }

    [Fact, UT("RegisterAsync", 'A', "Username đã tồn tại trong hệ thống", "Username trùng", "400", "Tên đăng nhập đã tồn tại.")]
    public async Task RegisterAsync_07()
    {
        var u = await User();
        var req = Reg(); req.Username = u.Username;
        Is(await S.RegisterAsync(req), 400, "Tên đăng nhập đã tồn tại");
    }

    [Fact, UT("RegisterAsync", 'A', "SĐT đã được tài khoản khác dùng", "Phone trùng", "400", "Số điện thoại này đã được sử dụng.")]
    public async Task RegisterAsync_08()
    {
        var u = await User();
        Is(await S.RegisterAsync(Reg(u.Phone)), 400, "Số điện thoại này đã được sử dụng");
    }

    [Fact, UT("RegisterAsync", 'A', "Email đã được tài khoản khác dùng", "Email trùng", "400", "Email này đã được sử dụng.")]
    public async Task RegisterAsync_09()
    {
        var u = await User();
        var req = Reg(); req.Email = u.Email;
        Is(await S.RegisterAsync(req), 400, "Email này đã được sử dụng");
    }

    [Fact, UT("RegisterAsync", 'A', "", "Không có FirebaseIdToken và OtpCode", "400", "Vui lòng xác thực số điện thoại trước khi đăng ký.")]
    public async Task RegisterAsync_10() { var req = Reg(); req.FirebaseIdToken = null; Is(await S.RegisterAsync(req), 400, "xác thực số điện thoại"); }

    [Fact, UT("RegisterAsync", 'A', "", "FirebaseIdToken không hợp lệ", "400", "Mã xác thực số điện thoại không hợp lệ")]
    public async Task RegisterAsync_11() { var req = Reg(); req.FirebaseIdToken = "bad"; Is(await S.RegisterAsync(req), 400); }

    [Fact, UT("RegisterAsync", 'A', "", "FirebaseIdToken của số điện thoại khác", "400", "Số điện thoại không khớp")]
    public async Task RegisterAsync_12() { var req = Reg(); req.FirebaseIdToken = "phone:0987000111"; Is(await S.RegisterAsync(req), 400); }

    [Fact, UT("RegisterAsync", 'A', "", "OtpCode sai (không có OTP hợp lệ)", "400", "Mã OTP xác thực số điện thoại không chính xác hoặc đã hết hạn.")]
    public async Task RegisterAsync_13() { var req = Reg(); req.FirebaseIdToken = null; req.OtpCode = "000000"; Is(await S.RegisterAsync(req), 400, "Mã OTP"); }

    // ---------------- LoginAsync
    [Fact, UT("LoginAsync", 'N', "Tài khoản đang hoạt động", "Username + mật khẩu đúng", "200, trả access token và refresh token", "Đăng nhập thành công.")]
    public async Task LoginAsync_01()
    {
        var u = await User();
        var r = await S.LoginAsync(new() { Username = u.Username, Password = Password });
        Is(r, 200, "Đăng nhập thành công");
        Assert.False(string.IsNullOrEmpty(r.Data!.Token));
    }

    [Fact, UT("LoginAsync", 'N', "Tài khoản đang hoạt động", "Đăng nhập bằng email", "200", "Đăng nhập thành công.")]
    public async Task LoginAsync_02() { var u = await User(); Is(await S.LoginAsync(new() { Username = u.Email, Password = Password }), 200); }

    [Fact, UT("LoginAsync", 'N', "Tài khoản đang hoạt động", "Đăng nhập bằng số điện thoại", "200", "Đăng nhập thành công.")]
    public async Task LoginAsync_03() { var u = await User(); Is(await S.LoginAsync(new() { Username = u.Phone, Password = Password }), 200); }

    [Fact, UT("LoginAsync", 'A', "Tài khoản đang hoạt động", "Sai mật khẩu", "401", "Tên đăng nhập, email, số điện thoại hoặc mật khẩu không chính xác.")]
    public async Task LoginAsync_04() { var u = await User(); Is(await S.LoginAsync(new() { Username = u.Username, Password = "wrong-pass" }), 401); }

    [Fact, UT("LoginAsync", 'A', "", "Username không tồn tại", "401", "Tên đăng nhập, email, số điện thoại hoặc mật khẩu không chính xác.")]
    public async Task LoginAsync_05() => Is(await S.LoginAsync(new() { Username = Uniq("none"), Password = Password }), 401);

    [Fact, UT("LoginAsync", 'A', "Tài khoản bị khóa (IsActive = false)", "Username + mật khẩu đúng", "403", "Tài khoản của bạn đã bị vô hiệu hóa hoặc tạm khóa.")]
    public async Task LoginAsync_06() { var u = await User(active: false); Is(await S.LoginAsync(new() { Username = u.Username, Password = Password }), 403); }

    // ---------------- ChangePasswordAsync
    ChangePasswordRequest Cp(string old, string nw, string? confirm = null) => new() { OldPassword = old, NewPassword = nw, ConfirmPassword = confirm ?? nw };

    [Fact, UT("ChangePasswordAsync", 'N', "Tài khoản có mật khẩu", "Mật khẩu cũ đúng, mới = \"NewPass1\"", "200", "Đổi mật khẩu thành công.")]
    public async Task ChangePasswordAsync_01() { var u = await User(); Is(await S.ChangePasswordAsync(u.Id, Cp(Password, "NewPass1")), 200); }

    [Fact, UT("ChangePasswordAsync", 'B', "", "Mật khẩu mới 5 ký tự", "400", "Mật khẩu mới phải có ít nhất 6 ký tự.")]
    public async Task ChangePasswordAsync_02() { var u = await User(); Is(await S.ChangePasswordAsync(u.Id, Cp(Password, "12345")), 400, "ít nhất 6"); }

    [Fact, UT("ChangePasswordAsync", 'A', "", "ConfirmPassword khác NewPassword", "400", "Xác nhận mật khẩu mới không khớp.")]
    public async Task ChangePasswordAsync_03() { var u = await User(); Is(await S.ChangePasswordAsync(u.Id, Cp(Password, "NewPass1", "NewPass2")), 400, "không khớp"); }

    [Fact, UT("ChangePasswordAsync", 'A', "Tài khoản không tồn tại", "userId ngẫu nhiên", "404", "Không tìm thấy thông tin tài khoản.")]
    public async Task ChangePasswordAsync_04() => Is(await S.ChangePasswordAsync(Guid.NewGuid(), Cp(Password, "NewPass1")), 404);

    [Fact, UT("ChangePasswordAsync", 'A', "Tài khoản đăng nhập Google, chưa có mật khẩu", "", "400", "Tài khoản đăng nhập bằng Google/Facebook chưa có mật khẩu.")]
    public async Task ChangePasswordAsync_05() { var u = await User(password: null); Is(await S.ChangePasswordAsync(u.Id, Cp("x", "NewPass1")), 400, "Google/Facebook"); }

    [Fact, UT("ChangePasswordAsync", 'A', "Tài khoản có mật khẩu", "Mật khẩu cũ sai", "400", "Mật khẩu hiện tại không chính xác.")]
    public async Task ChangePasswordAsync_06() { var u = await User(); Is(await S.ChangePasswordAsync(u.Id, Cp("Wrong123", "NewPass1")), 400, "hiện tại không chính xác"); }

    [Fact, UT("ChangePasswordAsync", 'A', "Tài khoản có mật khẩu", "Mật khẩu mới trùng mật khẩu cũ", "400", "Mật khẩu mới không được trùng với mật khẩu cũ.")]
    public async Task ChangePasswordAsync_07() { var u = await User(); Is(await S.ChangePasswordAsync(u.Id, Cp(Password, Password)), 400, "trùng"); }

    // ---------------- RefreshTokenAsync
    async Task<(Guid id, string refresh)> Login()
    {
        var u = await User();
        var r = await S.LoginAsync(new() { Username = u.Username, Password = Password });
        return (u.Id, r.Data!.RefreshToken!);
    }

    [Fact, UT("RefreshTokenAsync", 'N', "Đã đăng nhập, refresh token còn hạn", "refreshToken hợp lệ", "200, cấp token mới", "Làm mới mã truy cập thành công.")]
    public async Task RefreshTokenAsync_01() { var (_, rt) = await Login(); Is(await S.RefreshTokenAsync(new() { RefreshToken = rt }), 200); }

    [Fact, UT("RefreshTokenAsync", 'A', "Refresh token đã được dùng (đã xoay vòng)", "refreshToken cũ", "401", "Refresh Token không hợp lệ hoặc đã hết hạn.")]
    public async Task RefreshTokenAsync_02()
    {
        var (_, rt) = await Login();
        Is(await S.RefreshTokenAsync(new() { RefreshToken = rt }), 200);
        Is(await S.RefreshTokenAsync(new() { RefreshToken = rt }), 401);
    }

    [Fact, UT("RefreshTokenAsync", 'A', "", "refreshToken không tồn tại", "401", "Refresh Token không hợp lệ hoặc đã hết hạn.")]
    public async Task RefreshTokenAsync_03() => Is(await S.RefreshTokenAsync(new() { RefreshToken = "not-a-token" }), 401);

    [Fact, UT("RefreshTokenAsync", 'A', "Tài khoản bị khóa sau khi đăng nhập", "refreshToken hợp lệ", "403", "Tài khoản của bạn đã bị khóa hoặc ngừng hoạt động.")]
    public async Task RefreshTokenAsync_04()
    {
        var (id, rt) = await Login();
        await using (var db = Db()) { var a = await db.Accounts.FindAsync(id); a!.IsActive = false; await db.SaveChangesAsync(); }
        Is(await S.RefreshTokenAsync(new() { RefreshToken = rt }), 403);
    }

    // ---------------- LogoutAsync
    [Fact, UT("LogoutAsync", 'N', "Đã đăng nhập", "refreshToken của phiên hiện tại", "200; refresh token của phiên bị thu hồi", "Đăng xuất thành công.")]
    public async Task LogoutAsync_01()
    {
        var (id, rt) = await Login();
        Is(await S.LogoutAsync(id, null, rt), 200, "Đăng xuất thành công");
        Is(await S.RefreshTokenAsync(new() { RefreshToken = rt }), 401);
    }

    [Fact, UT("LogoutAsync", 'N', "Đã đăng nhập trên nhiều thiết bị", "allDevices = true", "200; mọi refresh token bị thu hồi", "Đã đăng xuất khỏi tất cả thiết bị.")]
    public async Task LogoutAsync_02()
    {
        var (id, rt) = await Login();
        Is(await S.LogoutAsync(id, null, null, allDevices: true), 200, "tất cả thiết bị");
        Is(await S.RefreshTokenAsync(new() { RefreshToken = rt }), 401);
    }

    [Fact, UT("LogoutAsync", 'A', "Đã đăng nhập", "Không có sessionId và refreshToken", "400", "Không xác định được phiên đăng nhập.")]
    public async Task LogoutAsync_03() { var u = await User(); Is(await S.LogoutAsync(u.Id, null, null), 400); }

    // ---------------- GetProfileAsync / UpdateProfileAsync
    [Fact, UT("GetProfileAsync", 'N', "Tài khoản tồn tại", "userId hợp lệ", "200 + thông tin tài khoản", "Lấy thông tin tài khoản thành công.")]
    public async Task GetProfileAsync_01() { var u = await User(); var r = await S.GetProfileAsync(u.Id); Is(r, 200); Assert.Equal(u.Username, r.Data!.Username); }

    [Fact, UT("GetProfileAsync", 'A', "", "userId không tồn tại", "404", "Không tìm thấy thông tin tài khoản.")]
    public async Task GetProfileAsync_02() => Is(await S.GetProfileAsync(Guid.NewGuid()), 404);

    [Fact, UT("UpdateProfileAsync", 'N', "Tài khoản tồn tại", "FullName = \"Trần Thị B\"", "200, họ tên được cập nhật", "Cập nhật thông tin tài khoản thành công.")]
    public async Task UpdateProfileAsync_01() { var u = await User(); var r = await S.UpdateProfileAsync(u.Id, new() { FullName = "Trần Thị B" }); Is(r, 200); Assert.Equal("Trần Thị B", r.Data!.FullName); }

    [Fact, UT("UpdateProfileAsync", 'N', "Tài khoản tồn tại", "Username = \"@ten.moi_1\", Bio = \"Hi\"", "200; tên đăng nhập và giới thiệu lưu DB; đăng nhập được bằng tên mới", "Cập nhật thông tin tài khoản thành công. Từ nay đăng nhập bằng tên đăng nhập mới: ...")]
    public async Task UpdateProfileAsync_usernameBio()
    {
        var u = await User(); var name = "u" + Guid.NewGuid().ToString("N")[..10];
        var r = await S.UpdateProfileAsync(u.Id, new() { Username = "@" + name, Bio = "  Hi  " }); Is(r, 200, "tên đăng nhập mới");
        var me = (await S.GetProfileAsync(u.Id)).Data!; Assert.Equal(name, me.Username); Assert.Equal("Hi", me.Bio);
        await using (var db = Db())
        {
            var log = await db.AuditLogs.SingleAsync(l => l.UserId == u.Id && l.Action == "UPDATE_PROFILE");
            Assert.Contains(u.Username, log.OldValues); Assert.Contains(name, log.NewValues);
        }
        Is(await S.UpdateProfileAsync(u.Id, new() { Bio = "" }), 200); Assert.Null((await S.GetProfileAsync(u.Id)).Data!.Bio);
    }

    [Fact, UT("UpdateProfileAsync", 'A', "Có tài khoản khác dùng tên X", "Username = X; Username có dấu cách; Bio 501 ký tự", "409 / 400 / 400", "Tên đăng nhập đã tồn tại. / Tên đăng nhập không hợp lệ... / Giới thiệu bản thân tối đa 500 ký tự.")]
    public async Task UpdateProfileAsync_usernameInvalid()
    {
        var u = await User(); var other = await User();
        Is(await S.UpdateProfileAsync(u.Id, new() { Username = other.Username }), 409, "đã tồn tại");
        Is(await S.UpdateProfileAsync(u.Id, new() { Username = "ten co dau cach" }), 400, "không hợp lệ");
        Is(await S.UpdateProfileAsync(u.Id, new() { Bio = new string('a', 501) }), 400, "500 ký tự");
        Assert.Equal(u.Username, (await S.GetProfileAsync(u.Id)).Data!.Username);
    }

    [Fact, UT("GetProfileAsync", 'N', "Người chơi chưa check-in lần nào", "userId", "200; matchesPlayed = 0")]
    public async Task GetProfileAsync_matchesPlayed() { var u = await User(); Assert.Equal(0, (await S.GetProfileAsync(u.Id)).Data!.MatchesPlayed); }

    [Fact, UT("UpdateProfileAsync", 'N', "Tài khoản tồn tại", "AvatarUrl = https://...", "200", "Cập nhật thông tin tài khoản thành công.")]
    public async Task UpdateProfileAsync_02() { var u = await User(); Is(await S.UpdateProfileAsync(u.Id, new() { AvatarUrl = "https://img.vn/a.png" }), 200); }

    [Fact, UT("UpdateProfileAsync", 'A', "Tài khoản tồn tại", "FullName rỗng", "400", "Họ tên không được để trống")]
    public async Task UpdateProfileAsync_03() { var u = await User(); Is(await S.UpdateProfileAsync(u.Id, new() { FullName = "  " }), 400); }

    [Fact, UT("UpdateProfileAsync", 'B', "Tài khoản tồn tại", "FullName 101 ký tự", "400", "Họ tên tối đa 100 ký tự")]
    public async Task UpdateProfileAsync_04() { var u = await User(); Is(await S.UpdateProfileAsync(u.Id, new() { FullName = new string('a', 101) }), 400); }

    [Fact, UT("UpdateProfileAsync", 'A', "Tài khoản tồn tại", "AvatarUrl = \"ftp://x\"", "400", "Link ảnh đại diện không hợp lệ")]
    public async Task UpdateProfileAsync_05() { var u = await User(); Is(await S.UpdateProfileAsync(u.Id, new() { AvatarUrl = "ftp://x" }), 400); }

    [Fact, UT("UpdateProfileAsync", 'A', "", "userId không tồn tại", "404", "Không tìm thấy thông tin tài khoản.")]
    public async Task UpdateProfileAsync_06() => Is(await S.UpdateProfileAsync(Guid.NewGuid(), new() { FullName = "A" }), 404);
}
