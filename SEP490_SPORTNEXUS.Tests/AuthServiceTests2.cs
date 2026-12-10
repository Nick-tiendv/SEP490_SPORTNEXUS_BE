using System.Net;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Bookings;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using Xunit;

namespace SportNexus.ServiceTests;

public partial class AuthServiceTests
{
    static ClaimsPrincipal As(string role) => new(new ClaimsIdentity(new[] { new Claim(ClaimTypes.Role, role), new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()) }, "test"));

    // ---------------- CheckPhoneAsync
    [Fact, UT("CheckPhoneAsync", 'N', "SĐT chưa đăng ký", "Phone hợp lệ", "200", "Số điện thoại có thể dùng để đăng ký.")]
    public async Task CheckPhoneAsync_01() { var r = await S.CheckPhoneAsync(Phone()); Is(r, 200); Assert.False(r.Data!.Exists); }

    [Fact, UT("CheckPhoneAsync", 'N', "SĐT đã có tài khoản", "Phone dạng +84", "200 (exists = true)", "Số điện thoại này đã được sử dụng.")]
    public async Task CheckPhoneAsync_02() { var u = await User(); var r = await S.CheckPhoneAsync("+84" + u.Phone[1..]); Is(r, 200, "đã được sử dụng"); Assert.True(r.Data!.Exists); }

    [Fact, UT("CheckPhoneAsync", 'B', "Tài khoản có SĐT đã bị xóa mềm", "Phone của tài khoản đã xóa", "200 (exists = false)", "Số điện thoại có thể dùng để đăng ký.")]
    public async Task CheckPhoneAsync_03()
    {
        var u = await User();
        await using (var db = Db()) { var a = await db.Accounts.FirstAsync(x => x.Id == u.Id); a.IsDeleted = true; await db.SaveChangesAsync(); }
        Assert.False((await S.CheckPhoneAsync(u.Phone)).Data!.Exists);
    }

    [Fact, UT("CheckPhoneAsync", 'A', "", "Phone = \"12345\"", "400", "Số điện thoại không đúng định dạng Việt Nam")]
    public async Task CheckPhoneAsync_04() => Is(await S.CheckPhoneAsync("12345"), 400, "định dạng");

    // ---------------- RegisterAdminAsync
    [Fact, UT("RegisterAdminAsync", 'N', "Người gọi là Admin", "Thông tin tài khoản hợp lệ", "200", "Tạo tài khoản Quản trị viên (Admin) thành công.")]
    public async Task RegisterAdminAsync_01()
    {
        var req = Reg();
        Is(await S.RegisterAdminAsync(req, As("Admin")), 200);
        await using var db = Db();
        Assert.Equal(AdminRole, (await db.Accounts.FirstAsync(a => a.Username == req.Username)).RoleId);
    }

    [Fact, UT("RegisterAdminAsync", 'A', "Người gọi là Player", "Thông tin tài khoản hợp lệ", "403", "Bạn không có quyền tạo tài khoản Quản trị viên.")]
    public async Task RegisterAdminAsync_02() => Is(await S.RegisterAdminAsync(Reg(), As("Player")), 403);

    [Fact, UT("RegisterAdminAsync", 'A', "Người gọi chưa đăng nhập", "currentUser = null", "403", "Bạn không có quyền tạo tài khoản Quản trị viên.")]
    public async Task RegisterAdminAsync_03() => Is(await S.RegisterAdminAsync(Reg(), null!), 403);

    [Fact, UT("RegisterAdminAsync", 'A', "Người gọi là Admin", "Email sai định dạng", "400", "Email không hợp lệ")]
    public async Task RegisterAdminAsync_04() { var req = Reg(); req.Email = "x"; Is(await S.RegisterAdminAsync(req, As("Admin")), 400); }

    [Fact, UT("RegisterAdminAsync", 'A', "Người gọi là Admin|Username đã tồn tại", "Username trùng", "400", "Tên đăng nhập đã tồn tại.")]
    public async Task RegisterAdminAsync_05() { var u = await User(); var req = Reg(); req.Username = u.Username; Is(await S.RegisterAdminAsync(req, As("Admin")), 400); }

    // ---------------- SendOtpAsync
    [Fact, UT("SendOtpAsync", 'N', "SĐT chưa đăng ký", "Phone hợp lệ, Type = REGISTER", "200", "Mã OTP đã được gửi đến số điện thoại. Mã có hiệu lực trong 5 phút.")]
    public async Task SendOtpAsync_01() => Is(await S.SendOtpAsync(new() { Phone = Phone(), Type = "REGISTER" }), 200, "5 phút");

    [Fact, UT("SendOtpAsync", 'A', "", "Phone = \"12345\"", "400", "Số điện thoại không đúng định dạng Việt Nam.")]
    public async Task SendOtpAsync_02() => Is(await S.SendOtpAsync(new() { Phone = "12345", Type = "REGISTER" }), 400, "định dạng");

    [Fact, UT("SendOtpAsync", 'A', "", "Type = \"LOGIN\" (không hỗ trợ)", "400", "type chỉ nhận: REGISTER, FORGOT_PASSWORD.")]
    public async Task SendOtpAsync_03() => Is(await S.SendOtpAsync(new() { Phone = Phone(), Type = "LOGIN" }), 400);

    [Fact, UT("SendOtpAsync", 'A', "SĐT đã có tài khoản", "Type = REGISTER", "400", "Số điện thoại này đã được sử dụng bởi một tài khoản khác.")]
    public async Task SendOtpAsync_04() { var u = await User(); Is(await S.SendOtpAsync(new() { Phone = u.Phone, Type = "REGISTER" }), 400, "đã được sử dụng"); }

    [Fact, UT("SendOtpAsync", 'B', "Vừa gửi OTP cho SĐT này < 60 giây", "Gửi lại cùng SĐT", "429", "Vui lòng chờ ít nhất 60 giây trước khi yêu cầu mã OTP mới.")]
    public async Task SendOtpAsync_05()
    {
        var p = Phone();
        Is(await S.SendOtpAsync(new() { Phone = p, Type = "REGISTER" }), 200);
        Is(await S.SendOtpAsync(new() { Phone = p, Type = "REGISTER" }), 429);
    }

    [Fact, UT("SendOtpAsync", 'N', "SĐT không có tài khoản", "Type = FORGOT_PASSWORD", "200 (không tiết lộ tài khoản có tồn tại hay không)", "Nếu thông tin khớp với một tài khoản, mã OTP đặt lại mật khẩu đã được gửi")]
    public async Task SendOtpAsync_06() => Is(await S.SendOtpAsync(new() { Phone = Phone(), Type = "FORGOT_PASSWORD" }), 200, "Nếu thông tin khớp");

    // ---------------- Xác thực SĐT bằng mã gửi qua email
    async Task<string> PhoneEmailOtp(string phone, string email)
    {
        await using var db = Db();
        return (await db.OtpVerifications.Where(o => o.PhoneNumber == phone && o.Email == email && o.Type == "REGISTER" && !o.IsUsed).OrderByDescending(o => o.CreatedAt).FirstAsync()).OtpCode;
    }

    [Fact, UT("SendOtpAsync", 'N', "SĐT chưa đăng ký, dịch vụ email sẵn sàng", "Phone hợp lệ, Type = REGISTER, Email hợp lệ", "200, mã được gửi qua email", "Mã xác thực số điện thoại đã được gửi đến email. Mã có hiệu lực trong 5 phút.")]
    public async Task SendOtpAsync_email_01()
    {
        var p = Phone(); var email = Uniq("e") + "@gmail.com";
        Is(await S.SendOtpAsync(new() { Phone = p, Type = "REGISTER", Email = email }), 200, "5 phút");
        var code = await PhoneEmailOtp(p, email);
        Assert.Contains(Fakes.Email.Sent, m => m.To == email && m.Body.Contains(code));
    }

    [Fact, UT("SendOtpAsync", 'A', "", "Type = FORGOT_PASSWORD, có Email", "400", "Gửi mã qua email chỉ dùng để xác thực số điện thoại (type REGISTER).")]
    public async Task SendOtpAsync_email_02() => Is(await S.SendOtpAsync(new() { Phone = Phone(), Type = "FORGOT_PASSWORD", Email = Uniq("e") + "@gmail.com" }), 400, "type REGISTER");

    [Fact, UT("SendOtpAsync", 'A', "", "Email = \"abc.gmail.com\"", "400", "Email không hợp lệ")]
    public async Task SendOtpAsync_email_03() => Is(await S.SendOtpAsync(new() { Phone = Phone(), Type = "REGISTER", Email = "abc.gmail.com" }), 400);

    [Fact, UT("RegisterAsync", 'N', "Đã gửi mã xác thực SĐT qua email", "OtpCode đúng, Email = email nhận mã", "200, IsPhoneVerified = true", "Đăng ký tài khoản thành công. Số điện thoại đã được xác thực.")]
    public async Task RegisterAsync_emailOtp_01()
    {
        var req = Reg(); req.FirebaseIdToken = null;
        Is(await S.SendOtpAsync(new() { Phone = req.Phone, Type = "REGISTER", Email = req.Email }), 200);
        req.OtpCode = await PhoneEmailOtp(req.Phone, req.Email);
        Is(await S.RegisterAsync(req), 200, "đã được xác thực");
        await using var db = Db(); Assert.True((await db.Accounts.FirstAsync(a => a.Username == req.Username)).IsPhoneVerified);
    }

    [Fact, UT("RegisterAsync", 'A', "Đã gửi mã xác thực SĐT tới email khác", "OtpCode đúng nhưng Email đăng ký khác email nhận mã", "400", "Mã OTP xác thực số điện thoại không chính xác hoặc đã hết hạn.")]
    public async Task RegisterAsync_emailOtp_02()
    {
        var req = Reg(); req.FirebaseIdToken = null; var other = Uniq("o") + "@gmail.com";
        Is(await S.SendOtpAsync(new() { Phone = req.Phone, Type = "REGISTER", Email = other }), 200);
        req.OtpCode = await PhoneEmailOtp(req.Phone, other);
        Is(await S.RegisterAsync(req), 400, "Mã OTP");
    }

    [Fact, UT("AddPhoneAsync", 'N', "Đã gửi mã xác thực SĐT mới tới email của tài khoản", "Phone mới + OtpCode đúng", "200; SĐT đổi sang số mới, đã xác thực", "Đã đổi sang số điện thoại mới.")]
    public async Task AddPhoneAsync_emailOtp_01()
    {
        var u = await User(); var p = Phone();
        Is(await S.SendOtpAsync(new() { Phone = p, Type = "REGISTER", Email = u.Email }), 200);
        Is(await S.AddPhoneAsync(u.Id, new() { Phone = p, OtpCode = await PhoneEmailOtp(p, u.Email) }), 200, "Đã đổi");
        await using var db = Db(); var a = (await db.Accounts.FindAsync(u.Id))!; Assert.Equal(p, a.Phone); Assert.True(a.IsPhoneVerified);
    }

    [Fact, UT("AddPhoneAsync", 'A', "Mã xác thực SĐT được gửi tới email không phải của tài khoản", "Phone mới + OtpCode đúng", "400; SĐT giữ nguyên", "Mã OTP không chính xác hoặc đã hết hạn.")]
    public async Task AddPhoneAsync_emailOtp_02()
    {
        var u = await User(); var p = Phone(); var other = Uniq("o") + "@gmail.com";
        Is(await S.SendOtpAsync(new() { Phone = p, Type = "REGISTER", Email = other }), 200);
        Is(await S.AddPhoneAsync(u.Id, new() { Phone = p, OtpCode = await PhoneEmailOtp(p, other) }), 400, "Mã OTP");
        await using var db = Db(); Assert.Equal(u.Phone, (await db.Accounts.FindAsync(u.Id))!.Phone);
    }

    // ---------------- VerifyOtpAsync
    [Fact, UT("VerifyOtpAsync", 'N', "", "FirebaseIdToken hợp lệ cho SĐT", "200", "Xác thực mã OTP thành công.")]
    public async Task VerifyOtpAsync_01() { var p = Phone(); Is(await S.VerifyOtpAsync(new() { Phone = p, FirebaseIdToken = "phone:" + p }), 200); }

    [Fact, UT("VerifyOtpAsync", 'N', "Đã gửi OTP REGISTER cho SĐT", "OtpCode đúng", "200", "Xác thực mã OTP thành công.")]
    public async Task VerifyOtpAsync_02()
    {
        var p = Phone();
        await Add(new OtpVerification { Id = Guid.NewGuid(), PhoneNumber = p, OtpCode = "123456", Type = "REGISTER", ExpiredAt = Now.AddMinutes(5) });
        Is(await S.VerifyOtpAsync(new() { Phone = p, OtpCode = "123456" }), 200);
    }

    [Fact, UT("VerifyOtpAsync", 'A', "Đã gửi OTP REGISTER cho SĐT", "OtpCode sai", "400", "Mã OTP không chính xác hoặc đã hết hạn.")]
    public async Task VerifyOtpAsync_03()
    {
        var p = Phone();
        await Add(new OtpVerification { Id = Guid.NewGuid(), PhoneNumber = p, OtpCode = "123456", Type = "REGISTER", ExpiredAt = Now.AddMinutes(5) });
        Is(await S.VerifyOtpAsync(new() { Phone = p, OtpCode = "999999" }), 400);
    }

    [Fact, UT("VerifyOtpAsync", 'B', "OTP đã hết hạn 1 phút", "OtpCode đúng", "400", "Mã OTP không chính xác hoặc đã hết hạn.")]
    public async Task VerifyOtpAsync_04()
    {
        var p = Phone();
        await Add(new OtpVerification { Id = Guid.NewGuid(), PhoneNumber = p, OtpCode = "123456", Type = "REGISTER", ExpiredAt = Now.AddMinutes(-1) });
        Is(await S.VerifyOtpAsync(new() { Phone = p, OtpCode = "123456" }), 400);
    }

    [Fact, UT("VerifyOtpAsync", 'A', "", "FirebaseIdToken không hợp lệ", "400", "Mã xác thực số điện thoại không hợp lệ")]
    public async Task VerifyOtpAsync_05() => Is(await S.VerifyOtpAsync(new() { Phone = Phone(), FirebaseIdToken = "bad" }), 400);

    [Fact, UT("VerifyOtpAsync", 'A', "", "Type = \"ABC\"", "400", "type chỉ nhận: REGISTER, FORGOT_PASSWORD.")]
    public async Task VerifyOtpAsync_06() => Is(await S.VerifyOtpAsync(new() { Phone = Phone(), OtpCode = "1", Type = "ABC" }), 400, "type chỉ nhận");

    // ---------------- ForgotPasswordAsync / ResetPasswordAsync
    [Fact, UT("ForgotPasswordAsync", 'N', "Tài khoản tồn tại", "Identifier = số điện thoại", "200", "Nếu thông tin khớp với một tài khoản, mã OTP đặt lại mật khẩu đã được gửi")]
    public async Task ForgotPasswordAsync_01() { var u = await User(); Is(await S.ForgotPasswordAsync(new() { Identifier = u.Phone }), 200, "Nếu thông tin khớp"); }

    [Fact, UT("ForgotPasswordAsync", 'N', "Tài khoản tồn tại", "Identifier = email", "200", "Nếu thông tin khớp với một tài khoản, mã OTP đặt lại mật khẩu đã được gửi")]
    public async Task ForgotPasswordAsync_02() { var u = await User(); Is(await S.ForgotPasswordAsync(new() { Identifier = u.Email }), 200); }

    [Fact, UT("ForgotPasswordAsync", 'A', "", "Identifier không khớp tài khoản nào", "200 (thông báo chung, không tiết lộ)", "Nếu thông tin khớp với một tài khoản, mã OTP đặt lại mật khẩu đã được gửi")]
    public async Task ForgotPasswordAsync_03() => Is(await S.ForgotPasswordAsync(new() { Identifier = Uniq("nobody") + "@x.vn" }), 200);

    ResetPasswordRequest Rp(string phone, string? token, string pw = "NewPass9", string? confirm = null) => new() { Phone = phone, FirebaseIdToken = token, NewPassword = pw, ConfirmPassword = confirm ?? pw };

    [Fact, UT("ResetPasswordAsync", 'N', "Tài khoản tồn tại", "Firebase token đúng SĐT, mật khẩu mới hợp lệ", "200; mọi phiên cũ bị đăng xuất", "Đặt lại mật khẩu thành công. Tất cả các phiên đăng nhập cũ đã được đăng xuất.")]
    public async Task ResetPasswordAsync_01()
    {
        var u = await User();
        Is(await S.ResetPasswordAsync(Rp(u.Phone, "phone:" + u.Phone)), 200);
        Is(await S.LoginAsync(new() { Username = u.Username, Password = "NewPass9" }), 200);
    }

    [Fact, UT("ResetPasswordAsync", 'B', "Tài khoản tồn tại", "Mật khẩu mới 5 ký tự", "400", "Mật khẩu mới phải có ít nhất 6 ký tự.")]
    public async Task ResetPasswordAsync_02() { var u = await User(); Is(await S.ResetPasswordAsync(Rp(u.Phone, "phone:" + u.Phone, "12345")), 400); }

    [Fact, UT("ResetPasswordAsync", 'A', "Tài khoản tồn tại", "ConfirmPassword không khớp", "400", "Xác nhận mật khẩu mới không trùng khớp.")]
    public async Task ResetPasswordAsync_03() { var u = await User(); Is(await S.ResetPasswordAsync(Rp(u.Phone, "phone:" + u.Phone, "NewPass9", "Other999")), 400); }

    [Fact, UT("ResetPasswordAsync", 'A', "Tài khoản tồn tại", "Firebase token không hợp lệ", "400", "Mã xác thực số điện thoại không hợp lệ")]
    public async Task ResetPasswordAsync_04() { var u = await User(); Is(await S.ResetPasswordAsync(Rp(u.Phone, "bad")), 400); }

    [Fact, UT("ResetPasswordAsync", 'A', "Không có OTP đặt lại mật khẩu", "OtpCode sai, không có Firebase token", "400", "Mã OTP không chính xác hoặc đã hết hạn.")]
    public async Task ResetPasswordAsync_05() { var u = await User(); var r = Rp(u.Phone, null); r.OtpCode = "000000"; Is(await S.ResetPasswordAsync(r), 400, "Mã OTP"); }

    [Fact, UT("ResetPasswordAsync", 'A', "SĐT không thuộc tài khoản nào", "Firebase token đúng SĐT", "400", "Mã OTP không chính xác hoặc đã hết hạn.")]
    public async Task ResetPasswordAsync_06() { var p = Phone(); Is(await S.ResetPasswordAsync(Rp(p, "phone:" + p)), 400); }

    async Task<string> ForgotEmailOtp(string email)
    {
        await using var db = Db();
        return (await db.OtpVerifications.Where(o => o.Email == email && o.Type == "FORGOT_PASSWORD" && !o.IsUsed).OrderByDescending(o => o.CreatedAt).FirstAsync()).OtpCode;
    }

    [Fact, UT("ResetPasswordAsync", 'N', "Đã gửi OTP quên mật khẩu qua email", "Identifier = email, OtpCode đúng (lấy từ email)", "200", "Đặt lại mật khẩu thành công.")]
    public async Task ResetPasswordAsync_07()
    {
        var u = await User();
        Is(await S.ForgotPasswordAsync(new() { Identifier = u.Email }), 200, "Nếu thông tin khớp");
        var code = await ForgotEmailOtp(u.Email);
        Assert.Contains(Fakes.Email.Sent, m => m.To == u.Email && m.Body.Contains(code));
        Is(await S.VerifyOtpAsync(new() { Phone = u.Email, OtpCode = code, Type = "FORGOT_PASSWORD" }), 200);
        var r = Rp(u.Email, null); r.OtpCode = code;
        Is(await S.ResetPasswordAsync(r), 200);
        Is(await S.LoginAsync(new() { Username = u.Username, Password = "NewPass9" }), 200);
    }

    [Fact, UT("ResetPasswordAsync", 'B', "Đã gửi OTP quên mật khẩu qua email", "Nhập sai 5 lần rồi nhập mã đúng", "400 (mã đã bị hủy)", "Mã OTP không chính xác hoặc đã hết hạn.")]
    public async Task ResetPasswordAsync_08()
    {
        var u = await User();
        await S.ForgotPasswordAsync(new() { Identifier = u.Phone });
        var code = await ForgotEmailOtp(u.Email);
        for (var i = 0; i < 5; i++) Is(await S.VerifyOtpAsync(new() { Phone = u.Phone, OtpCode = "000000", Type = "FORGOT_PASSWORD" }), 400);
        var r = Rp(u.Phone, null); r.OtpCode = code;
        Is(await S.ResetPasswordAsync(r), 400, "Mã OTP");
    }

    // ---------------- UploadAvatarAsync
    static MemoryStream Img(int n = 1024) => new(new byte[n]);

    [Fact, UT("UploadAvatarAsync", 'N', "Tài khoản tồn tại", "Ảnh PNG 1KB", "200, AvatarUrl mới", "Cập nhật ảnh đại diện thành công.")]
    public async Task UploadAvatarAsync_01()
    {
        var u = await User(); var r = await S.UploadAvatarAsync(u.Id, Img(), "a.png", "image/png", 1024); Is(r, 200); Assert.StartsWith("https://", r.Data!.AvatarUrl);
        await using var db = Db(); var log = await db.AuditLogs.SingleAsync(l => l.UserId == u.Id && l.Action == "UPDATE_AVATAR");
        Assert.Contains(r.Data.AvatarUrl!, log.NewValues);
    }

    [Fact, UT("UploadAvatarAsync", 'B', "Tài khoản tồn tại", "length = 0", "400", "Vui lòng chọn ảnh để tải lên.")]
    public async Task UploadAvatarAsync_02() { var u = await User(); Is(await S.UploadAvatarAsync(u.Id, Img(0), "a.png", "image/png", 0), 400); }

    [Fact, UT("UploadAvatarAsync", 'B', "Tài khoản tồn tại", "length = 5MB + 1 byte", "400", "Ảnh không được vượt quá 5MB")]
    public async Task UploadAvatarAsync_03() { var u = await User(); Is(await S.UploadAvatarAsync(u.Id, Img(), "a.png", "image/png", 5 * 1024 * 1024 + 1), 400); }

    [Fact, UT("UploadAvatarAsync", 'A', "Tài khoản tồn tại", "contentType = application/pdf", "400", "Chỉ hỗ trợ ảnh định dạng JPG, PNG hoặc WEBP.")]
    public async Task UploadAvatarAsync_04() { var u = await User(); Is(await S.UploadAvatarAsync(u.Id, Img(), "a.pdf", "application/pdf", 1024), 400, "JPG, PNG"); }

    [Fact, UT("UploadAvatarAsync", 'A', "", "userId không tồn tại", "404", "Không tìm thấy thông tin tài khoản.")]
    public async Task UploadAvatarAsync_05() => Is(await S.UploadAvatarAsync(Guid.NewGuid(), Img(), "a.png", "image/png", 1024), 404);

    // ---------------- DeleteMyAccountAsync
    [Fact, UT("DeleteMyAccountAsync", 'N', "Player không có lịch đặt sân, ví = 0", "Mật khẩu đúng", "200; tài khoản bị xóa mềm", "Tài khoản của bạn đã được xóa thành công.")]
    public async Task DeleteMyAccountAsync_01()
    {
        var u = await User();
        Is(await S.DeleteMyAccountAsync(u.Id, new() { Password = Password }), 200);
        Is(await S.LoginAsync(new() { Username = u.Username, Password = Password }), 401);
    }

    [Fact, UT("DeleteMyAccountAsync", 'A', "Player", "Mật khẩu sai", "400", "Mật khẩu xác nhận không chính xác.")]
    public async Task DeleteMyAccountAsync_02() { var u = await User(); Is(await S.DeleteMyAccountAsync(u.Id, new() { Password = "wrong" }), 400); }

    [Fact, UT("DeleteMyAccountAsync", 'A', "Tài khoản Admin", "Mật khẩu đúng", "400", "Tài khoản Quản trị viên không thể tự xóa.")]
    public async Task DeleteMyAccountAsync_03() { var u = await User("Admin"); Is(await S.DeleteMyAccountAsync(u.Id, new() { Password = Password }), 400, "Quản trị viên"); }

    [Fact, UT("DeleteMyAccountAsync", 'A', "Ví còn số dư 50.000đ", "Mật khẩu đúng", "400", "Ví của bạn vẫn còn số dư.")]
    public async Task DeleteMyAccountAsync_04() { var u = await User(balance: 50_000); Is(await S.DeleteMyAccountAsync(u.Id, new() { Password = Password }), 400, "số dư"); }

    [Fact, UT("DeleteMyAccountAsync", 'A', "Owner đang sở hữu cơ sở", "Mật khẩu đúng", "400", "Bạn đang sở hữu cơ sở thể thao.")]
    public async Task DeleteMyAccountAsync_05() { var o = await Owner(); await Facility(o); Is(await S.DeleteMyAccountAsync(o.Id, new() { Password = Password }), 400, "sở hữu cơ sở"); }

    [Fact, UT("DeleteMyAccountAsync", 'A', "Player còn đơn đặt sân chưa diễn ra", "Mật khẩu đúng", "400", "Bạn còn lịch đặt sân chưa diễn ra.")]
    public async Task DeleteMyAccountAsync_06()
    {
        var u = await User();
        var (_, _, court, _) = await Venue();
        var slot = await Slot(court, Hour(30), status: CourtSlotStatus.Booked);
        await Add(new Booking { Id = Guid.NewGuid(), CourtSlotId = slot.Id, HostId = u.Id, TotalAmount = 100_000, Status = BookingStatus.PAID });
        Is(await S.DeleteMyAccountAsync(u.Id, new() { Password = Password }), 400, "lịch đặt sân");
    }

    [Fact, UT("DeleteMyAccountAsync", 'A', "", "userId không tồn tại", "404", "Không tìm thấy thông tin tài khoản.")]
    public async Task DeleteMyAccountAsync_07() => Is(await S.DeleteMyAccountAsync(Guid.NewGuid(), new() { Password = Password }), 404);

    // ---------------- LoginWithGoogleAsync
    void Google(object? info, HttpStatusCode code = HttpStatusCode.OK) =>
        Fakes.Http.Handler = req => info == null ? new HttpResponseMessage(code) : FakeHttpFactory.Json(info);
    static object GInfo(string sub, string email, string aud = "ut-google-client", long? exp = null) => new
    {
        aud, iss = "accounts.google.com", sub, email, email_verified = "true", name = "Google User",
        exp = (exp ?? DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds()).ToString(),
    };

    [Fact, UT("LoginWithGoogleAsync", 'N', "Chưa có tài khoản liên kết", "idToken hợp lệ, ConfirmCreate = false", "200, NeedsConfirmation = true", "Chưa có tài khoản liên kết. Vui lòng xác nhận để tạo tài khoản mới.")]
    public async Task LoginWithGoogleAsync_01()
    {
        Google(GInfo(Uniq("g"), Uniq("g") + "@gmail.com"));
        var r = await S.LoginWithGoogleAsync(new() { Token = "tok" });
        Is(r, 200); Assert.True(r.Data!.NeedsConfirmation);
    }

    [Fact, UT("LoginWithGoogleAsync", 'N', "Chưa có tài khoản liên kết", "idToken hợp lệ, ConfirmCreate = true", "200, tạo tài khoản mới và cấp token", "Đăng nhập thành công")]
    public async Task LoginWithGoogleAsync_02()
    {
        Google(GInfo(Uniq("g"), Uniq("g") + "@gmail.com"));
        var r = await S.LoginWithGoogleAsync(new() { Token = "tok", ConfirmCreate = true });
        Is(r, 200); Assert.False(string.IsNullOrEmpty(r.Data!.Token));
    }

    [Fact, UT("LoginWithGoogleAsync", 'A', "", "Token rỗng", "400", "Thiếu idToken của Google.")]
    public async Task LoginWithGoogleAsync_03() => Is(await S.LoginWithGoogleAsync(new() { Token = "" }), 400);

    [Fact, UT("LoginWithGoogleAsync", 'A', "", "Google trả lỗi 400 (token sai)", "401", "Token Google không hợp lệ hoặc đã hết hạn.")]
    public async Task LoginWithGoogleAsync_04() { Google(null, HttpStatusCode.BadRequest); Is(await S.LoginWithGoogleAsync(new() { Token = "tok" }), 401); }

    [Fact, UT("LoginWithGoogleAsync", 'A', "", "Token của ứng dụng khác (aud sai)", "401", "Token Google không dành cho ứng dụng này.")]
    public async Task LoginWithGoogleAsync_05() { Google(GInfo("s1", "a@gmail.com", aud: "other-app")); Is(await S.LoginWithGoogleAsync(new() { Token = "tok" }), 401, "không dành cho"); }

    [Fact, UT("LoginWithGoogleAsync", 'B', "", "Token hết hạn 1 giây trước", "401", "Token Google đã hết hạn.")]
    public async Task LoginWithGoogleAsync_06() { Google(GInfo("s1", "a@gmail.com", exp: DateTimeOffset.UtcNow.AddSeconds(-1).ToUnixTimeSeconds())); Is(await S.LoginWithGoogleAsync(new() { Token = "tok" }), 401, "hết hạn"); }

    [Fact, UT("LoginWithGoogleAsync", 'A', "Tài khoản liên kết bị khóa", "idToken hợp lệ", "403", "Tài khoản của bạn đã bị vô hiệu hóa hoặc tạm khóa.")]
    public async Task LoginWithGoogleAsync_07()
    {
        var u = await User(active: false);
        await using (var db = Db()) { var a = await db.Accounts.FindAsync(u.Id); a!.GoogleId = "gid-" + u.Id; await db.SaveChangesAsync(); }
        Google(GInfo("gid-" + u.Id, u.Email));
        Is(await S.LoginWithGoogleAsync(new() { Token = "tok" }), 403);
    }

    [Fact, UT("LoginWithGoogleAsync", 'A', "Không kết nối được tới Google", "idToken bất kỳ", "502", "Không kết nối được tới Google, vui lòng thử lại.")]
    public async Task LoginWithGoogleAsync_08() { Fakes.Http.Handler = _ => throw new HttpRequestException("down"); Is(await S.LoginWithGoogleAsync(new() { Token = "tok" }), 502); }

    // ---------------- LoginWithFacebookAsync
    void Facebook(bool valid, string appId = "ut-fb-app", string? meId = "fb1", string? userId = "fb1") =>
        Fakes.Http.Handler = req => req.RequestUri!.AbsolutePath.Contains("debug_token")
            ? FakeHttpFactory.Json(new { data = new { is_valid = valid, app_id = appId, user_id = userId } })
            : FakeHttpFactory.Json(new { id = meId, name = "FB User", email = Uniq("fb") + "@fb.vn" });

    [Fact, UT("LoginWithFacebookAsync", 'N', "Chưa có tài khoản liên kết", "accessToken hợp lệ, ConfirmCreate = true", "200, tạo tài khoản và cấp token", "Đăng nhập thành công")]
    public async Task LoginWithFacebookAsync_01() { var id = Uniq("fb"); Facebook(true, meId: id, userId: id); var r = await S.LoginWithFacebookAsync(new() { Token = "t", ConfirmCreate = true }); Is(r, 200); Assert.NotNull(r.Data!.Token); }

    [Fact, UT("LoginWithFacebookAsync", 'A', "", "Token rỗng", "400", "Thiếu accessToken của Facebook.")]
    public async Task LoginWithFacebookAsync_02() => Is(await S.LoginWithFacebookAsync(new() { Token = " " }), 400);

    [Fact, UT("LoginWithFacebookAsync", 'A', "", "debug_token trả is_valid = false", "401", "Token Facebook không dành cho ứng dụng này.")]
    public async Task LoginWithFacebookAsync_03() { Facebook(false); Is(await S.LoginWithFacebookAsync(new() { Token = "t" }), 401); }

    [Fact, UT("LoginWithFacebookAsync", 'A', "", "Token cấp cho ứng dụng khác", "401", "Token Facebook không dành cho ứng dụng này.")]
    public async Task LoginWithFacebookAsync_04() { Facebook(true, appId: "other"); Is(await S.LoginWithFacebookAsync(new() { Token = "t" }), 401, "không dành cho"); }

    [Fact, UT("LoginWithFacebookAsync", 'A', "", "user_id trong token khác id của /me", "401", "Token Facebook không hợp lệ.")]
    public async Task LoginWithFacebookAsync_05() { Facebook(true, meId: "a", userId: "b"); Is(await S.LoginWithFacebookAsync(new() { Token = "t" }), 401); }

    [Fact, UT("LoginWithFacebookAsync", 'A', "Không kết nối được tới Facebook", "accessToken bất kỳ", "502", "Không kết nối được tới Facebook, vui lòng thử lại.")]
    public async Task LoginWithFacebookAsync_06() { Fakes.Http.Handler = _ => throw new HttpRequestException("down"); Is(await S.LoginWithFacebookAsync(new() { Token = "t" }), 502); }

    // ---------------- AddPhoneAsync
    async Task<Guid> SocialUser()
    {
        var u = await User(password: null);
        await using var db = Db();
        var a = await db.Accounts.FindAsync(u.Id); a!.Phone = ""; a.IsPhoneVerified = false; await db.SaveChangesAsync();
        return u.Id;
    }

    [Fact, UT("AddPhoneAsync", 'N', "Tài khoản Google chưa có SĐT", "Phone hợp lệ + Firebase token đúng", "200", "Đã cập nhật và xác thực số điện thoại.")]
    public async Task AddPhoneAsync_01() { var id = await SocialUser(); var p = Phone(); Is(await S.AddPhoneAsync(id, new() { Phone = p, FirebaseIdToken = "phone:" + p }), 200); }

    [Fact, UT("AddPhoneAsync", 'A', "Tài khoản Google chưa có SĐT", "Phone = \"0123\"", "400", "Số điện thoại không đúng định dạng Việt Nam.")]
    public async Task AddPhoneAsync_02() { var id = await SocialUser(); Is(await S.AddPhoneAsync(id, new() { Phone = "0123", FirebaseIdToken = "x" }), 400, "định dạng"); }

    [Fact, UT("AddPhoneAsync", 'A', "Tài khoản Google chưa có SĐT", "Không có OTP và Firebase token", "400", "Vui lòng nhập mã OTP hoặc xác thực số điện thoại qua Firebase.")]
    public async Task AddPhoneAsync_03() { var id = await SocialUser(); Is(await S.AddPhoneAsync(id, new() { Phone = Phone() }), 400, "Firebase"); }

    [Fact, UT("AddPhoneAsync", 'N', "Tài khoản đã có SĐT đã xác thực", "Phone mới + token Firebase của số mới", "200; SĐT đổi sang số mới", "Đã đổi sang số điện thoại mới.")]
    public async Task AddPhoneAsync_04()
    {
        var u = await User(); var p = Phone(); Is(await S.AddPhoneAsync(u.Id, new() { Phone = p, FirebaseIdToken = "phone:" + p }), 200, "Đã đổi");
        await using var db = Db(); Assert.Equal(p, (await db.Accounts.FindAsync(u.Id))!.Phone);
        var log = await db.AuditLogs.SingleAsync(l => l.UserId == u.Id && l.Action == "CHANGE_PHONE");
        Assert.Contains(u.Phone, log.OldValues); Assert.Contains(p, log.NewValues);
    }

    [Fact, UT("AddPhoneAsync", 'A', "Tài khoản đã có SĐT đã xác thực", "Phone = số hiện tại", "400", "Đây đã là số điện thoại hiện tại của bạn.")]
    public async Task AddPhoneAsync_same() { var u = await User(); Is(await S.AddPhoneAsync(u.Id, new() { Phone = u.Phone, FirebaseIdToken = "phone:" + u.Phone }), 400, "hiện tại"); }

    [Fact, UT("AddPhoneAsync", 'A', "Tài khoản đã có SĐT đã xác thực", "Phone mới nhưng token Firebase của số khác", "400; SĐT giữ nguyên", "Số điện thoại xác thực không khớp...")]
    public async Task AddPhoneAsync_changeWrongToken()
    {
        var u = await User(); var p = Phone(); var r = await S.AddPhoneAsync(u.Id, new() { Phone = p, FirebaseIdToken = "phone:" + Phone() }); Is(r, 400);
        await using var db = Db(); Assert.Equal(u.Phone, (await db.Accounts.FindAsync(u.Id))!.Phone);
    }

    [Fact, UT("AddPhoneAsync", 'A', "SĐT đã thuộc tài khoản khác", "Phone trùng", "400", "Số điện thoại này đã được sử dụng.")]
    public async Task AddPhoneAsync_05() { var id = await SocialUser(); var other = await User(); Is(await S.AddPhoneAsync(id, new() { Phone = other.Phone, FirebaseIdToken = "phone:" + other.Phone }), 400, "đã được sử dụng"); }

    [Fact, UT("AddPhoneAsync", 'A', "Tài khoản Google chưa có SĐT", "Firebase token của SĐT khác", "400", "Số điện thoại không khớp")]
    public async Task AddPhoneAsync_06() { var id = await SocialUser(); Is(await S.AddPhoneAsync(id, new() { Phone = Phone(), FirebaseIdToken = "phone:0987654321" }), 400); }

    [Fact, UT("AddPhoneAsync", 'A', "", "userId không tồn tại", "404", "Không tìm thấy thông tin tài khoản.")]
    public async Task AddPhoneAsync_07() { var p = Phone(); Is(await S.AddPhoneAsync(Guid.NewGuid(), new() { Phone = p, FirebaseIdToken = "phone:" + p }), 404); }

    // ---------------- SetPasswordAsync
    [Fact, UT("SetPasswordAsync", 'N', "Tài khoản Google chưa có mật khẩu", "NewPassword = ConfirmPassword = \"Abc12345\"", "200", "Đặt mật khẩu thành công.")]
    public async Task SetPasswordAsync_01() { var u = await User(password: null); Is(await S.SetPasswordAsync(u.Id, new() { NewPassword = "Abc12345", ConfirmPassword = "Abc12345" }), 200); }

    [Fact, UT("SetPasswordAsync", 'B', "Tài khoản Google chưa có mật khẩu", "NewPassword 5 ký tự", "400", "Mật khẩu mới phải có ít nhất 6 ký tự.")]
    public async Task SetPasswordAsync_02() { var u = await User(password: null); Is(await S.SetPasswordAsync(u.Id, new() { NewPassword = "12345", ConfirmPassword = "12345" }), 400); }

    [Fact, UT("SetPasswordAsync", 'A', "Tài khoản Google chưa có mật khẩu", "ConfirmPassword khác", "400", "Xác nhận mật khẩu mới không khớp.")]
    public async Task SetPasswordAsync_03() { var u = await User(password: null); Is(await S.SetPasswordAsync(u.Id, new() { NewPassword = "Abc12345", ConfirmPassword = "Abc12346" }), 400); }

    [Fact, UT("SetPasswordAsync", 'A', "Tài khoản đã có mật khẩu", "Mật khẩu mới hợp lệ", "400", "Tài khoản đã có mật khẩu, vui lòng dùng chức năng đổi mật khẩu.")]
    public async Task SetPasswordAsync_04() { var u = await User(); Is(await S.SetPasswordAsync(u.Id, new() { NewPassword = "Abc12345", ConfirmPassword = "Abc12345" }), 400, "đã có mật khẩu"); }

    [Fact, UT("SetPasswordAsync", 'A', "", "userId không tồn tại", "404", "Không tìm thấy thông tin tài khoản.")]
    public async Task SetPasswordAsync_05() => Is(await S.SetPasswordAsync(Guid.NewGuid(), new() { NewPassword = "Abc12345", ConfirmPassword = "Abc12345" }), 404);

    // ---------------- SendEmailOtpAsync / VerifyEmailAsync
    [Fact, UT("SendEmailOtpAsync", 'N', "Email chưa xác thực, dịch vụ email sẵn sàng", "userId hợp lệ", "200, email OTP được gửi", "Mã xác thực đã được gửi đến email. Mã có hiệu lực trong 10 phút.")]
    public async Task SendEmailOtpAsync_01() { var u = await User(); Is(await S.SendEmailOtpAsync(u.Id), 200, "10 phút"); Assert.Contains(Fakes.Email.Sent, m => m.To == u.Email); }

    [Fact, UT("SendEmailOtpAsync", 'A', "Email đã xác thực", "userId hợp lệ", "400", "Email của tài khoản đã được xác thực.")]
    public async Task SendEmailOtpAsync_02()
    {
        var u = await User();
        await using (var db = Db()) { var a = await db.Accounts.FindAsync(u.Id); a!.IsEmailVerified = true; await db.SaveChangesAsync(); }
        Is(await S.SendEmailOtpAsync(u.Id), 400, "đã được xác thực");
    }

    [Fact, UT("SendEmailOtpAsync", 'B', "Vừa gửi email OTP < 60 giây", "Gửi lại", "429", "Vui lòng chờ ít nhất 60 giây trước khi yêu cầu mã OTP mới.")]
    public async Task SendEmailOtpAsync_03() { var u = await User(); Is(await S.SendEmailOtpAsync(u.Id), 200); Is(await S.SendEmailOtpAsync(u.Id), 429); }

    [Fact, UT("SendEmailOtpAsync", 'A', "", "userId không tồn tại", "404", "Không tìm thấy thông tin tài khoản.")]
    public async Task SendEmailOtpAsync_04() => Is(await S.SendEmailOtpAsync(Guid.NewGuid()), 404);

    [Fact, UT("SendEmailOtpAsync", 'A', "Tài khoản social chưa có email thật (@social.sportnexus.local)", "userId hợp lệ", "400", "Tài khoản chưa có email hợp lệ để xác thực.")]
    public async Task SendEmailOtpAsync_05()
    {
        var u = await User();
        await using (var db = Db()) { var a = await db.Accounts.FindAsync(u.Id); a!.Email = Uniq() + "@social.sportnexus.local"; await db.SaveChangesAsync(); }
        Is(await S.SendEmailOtpAsync(u.Id), 400, "email hợp lệ");
    }

    [Fact, UT("VerifyEmailAsync", 'N', "Đã gửi email OTP", "OtpCode đúng", "200, IsEmailVerified = true", "Xác thực email thành công.")]
    public async Task VerifyEmailAsync_01()
    {
        var u = await User();
        await Add(new OtpVerification { Id = Guid.NewGuid(), PhoneNumber = "", Email = u.Email, OtpCode = "654321", Type = "EMAIL_VERIFY", ExpiredAt = Now.AddMinutes(10) });
        Is(await S.VerifyEmailAsync(u.Id, new() { OtpCode = "654321" }), 200);
    }

    [Fact, UT("VerifyEmailAsync", 'A', "Đã gửi email OTP", "OtpCode sai", "400", "Mã OTP không chính xác hoặc đã hết hạn.")]
    public async Task VerifyEmailAsync_02()
    {
        var u = await User();
        await Add(new OtpVerification { Id = Guid.NewGuid(), PhoneNumber = "", Email = u.Email, OtpCode = "654321", Type = "EMAIL_VERIFY", ExpiredAt = Now.AddMinutes(10) });
        Is(await S.VerifyEmailAsync(u.Id, new() { OtpCode = "111111" }), 400);
    }

    [Fact, UT("VerifyEmailAsync", 'A', "", "OtpCode rỗng", "400", "Vui lòng nhập mã OTP.")]
    public async Task VerifyEmailAsync_03() { var u = await User(); Is(await S.VerifyEmailAsync(u.Id, new() { OtpCode = "" }), 400, "Vui lòng nhập"); }

    [Fact, UT("VerifyEmailAsync", 'A', "", "userId không tồn tại", "404", "Không tìm thấy thông tin tài khoản.")]
    public async Task VerifyEmailAsync_04() => Is(await S.VerifyEmailAsync(Guid.NewGuid(), new() { OtpCode = "1" }), 404);

    [Fact, UT("VerifyEmailAsync", 'B', "Email OTP đã hết hạn", "OtpCode đúng", "400", "Mã OTP không chính xác hoặc đã hết hạn.")]
    public async Task VerifyEmailAsync_05()
    {
        var u = await User();
        await Add(new OtpVerification { Id = Guid.NewGuid(), PhoneNumber = "", Email = u.Email, OtpCode = "654321", Type = "EMAIL_VERIFY", ExpiredAt = Now.AddSeconds(-1) });
        Is(await S.VerifyEmailAsync(u.Id, new() { OtpCode = "654321" }), 400);
    }
}
