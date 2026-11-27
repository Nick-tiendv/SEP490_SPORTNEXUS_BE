using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Services.Implementations;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using Xunit;
using static SEP490_SPORTNEXUS_BE.Services.RequestModel.AccountRequest;

namespace SportNexus.ServiceTests;

public class UserProfileServiceTests(DbFixture fx) : TestBase(fx)
{
    IUserProfileService S => Svc<IUserProfileService>();
    static SportProfileItem Item(Guid id, string lvl = "BEGINNER") => new() { SportCategoryId = id, SkillLevel = lvl };

    // ---------------- ValidateSportsAsync
    [Fact, UT("ValidateSportsAsync", 'N', "Môn thể thao tồn tại", "1 môn, trình độ BEGINNER", "null (hợp lệ)")]
    public async Task ValidateSportsAsync_01() { var s = await Sport(); Assert.Null(await S.ValidateSportsAsync(new() { Item(s.Id) })); }

    [Fact, UT("ValidateSportsAsync", 'N', "", "Danh sách rỗng / null", "null (không chọn môn nào)")]
    public async Task ValidateSportsAsync_02() { Assert.Null(await S.ValidateSportsAsync(null)); Assert.Null(await S.ValidateSportsAsync(new())); }

    [Fact, UT("ValidateSportsAsync", 'B', "", "11 môn", "Chuỗi lỗi", "Chỉ chọn tối đa 10 môn")]
    public async Task ValidateSportsAsync_03() => Assert.Equal("Chỉ chọn tối đa 10 môn", await S.ValidateSportsAsync(Enumerable.Range(0, 11).Select(_ => Item(Guid.NewGuid())).ToList()));

    [Fact, UT("ValidateSportsAsync", 'A', "Môn thể thao tồn tại", "Cùng 1 môn chọn 2 lần", "Chuỗi lỗi", "Mỗi môn chỉ chọn 1 lần")]
    public async Task ValidateSportsAsync_04() { var s = await Sport(); Assert.Equal("Mỗi môn chỉ chọn 1 lần", await S.ValidateSportsAsync(new() { Item(s.Id), Item(s.Id) })); }

    [Fact, UT("ValidateSportsAsync", 'A', "Môn thể thao tồn tại", "SkillLevel = \"MASTER\"", "Chuỗi lỗi", "Trình độ chỉ nhận: BEGINNER, INTERMEDIATE, ADVANCED, PROFESSIONAL")]
    public async Task ValidateSportsAsync_05() { var s = await Sport(); Assert.StartsWith("Trình độ chỉ nhận", await S.ValidateSportsAsync(new() { Item(s.Id, "MASTER") })); }

    [Fact, UT("ValidateSportsAsync", 'A', "", "SportCategoryId không tồn tại", "Chuỗi lỗi", "Có môn thể thao không tồn tại hoặc đã ngừng sử dụng")]
    public async Task ValidateSportsAsync_06() => Assert.Equal("Có môn thể thao không tồn tại hoặc đã ngừng sử dụng", await S.ValidateSportsAsync(new() { Item(Guid.NewGuid()) }));

    // ---------------- ReplaceSportsAsync / GetSportsListAsync / GetSportsAsync / UpdateSportsAsync
    [Fact, UT("ReplaceSportsAsync", 'N', "Người dùng đang có 2 môn A, B", "Danh sách mới: B (ADVANCED), C", "Còn đúng B (ADVANCED) và C; A bị xóa")]
    public async Task ReplaceSportsAsync_01()
    {
        var u = await User(); var a = await Sport(); var b = await Sport(); var c = await Sport();
        await S.ReplaceSportsAsync(u.Id, new() { Item(a.Id), Item(b.Id) });
        await Svc<SEP490_SPORTNEXUS_BE.Repositories.ApplicationDbContext>().SaveChangesAsync();
        var svc = Fx.Provider.CreateScopeService<IUserProfileService>(out var db);
        await svc.ReplaceSportsAsync(u.Id, new() { Item(b.Id, "ADVANCED"), Item(c.Id) });
        await db.SaveChangesAsync();
        var list = await S.GetSportsListAsync(u.Id);
        Assert.Equal(2, list.Count);
        Assert.Contains(list, x => x.SportCategoryId == b.Id && x.SkillLevel == "ADVANCED");
    }

    [Fact, UT("ReplaceSportsAsync", 'B', "Người dùng đang có 1 môn", "Danh sách rỗng", "Xóa hết môn yêu thích")]
    public async Task ReplaceSportsAsync_02()
    {
        var u = await User(); var a = await Sport();
        Is(await S.UpdateSportsAsync(u.Id, new() { Sports = new() { Item(a.Id) } }), 200);
        var svc = Fx.Provider.CreateScopeService<IUserProfileService>(out var db);
        await svc.ReplaceSportsAsync(u.Id, new());
        await db.SaveChangesAsync();
        Assert.Empty(await S.GetSportsListAsync(u.Id));
    }

    [Fact, UT("GetSportsListAsync", 'N', "Người dùng có 1 môn yêu thích", "userId", "Danh sách 1 phần tử kèm tên môn")]
    public async Task GetSportsListAsync_01() { var u = await User(); var a = await Sport(); Is(await S.UpdateSportsAsync(u.Id, new() { Sports = new() { Item(a.Id) } }), 200); var l = await S.GetSportsListAsync(u.Id); Assert.Single(l); Assert.Equal(a.Name, l[0].SportName); }

    [Fact, UT("GetSportsListAsync", 'B', "Người dùng chưa chọn môn nào", "userId", "Danh sách rỗng")]
    public async Task GetSportsListAsync_02() { var u = await User(); Assert.Empty(await S.GetSportsListAsync(u.Id)); }

    [Fact, UT("GetSportsAsync", 'N', "Người dùng có 1 môn yêu thích", "userId", "200 + danh sách môn")]
    public async Task GetSportsAsync_01() { var u = await User(); var a = await Sport(); await S.UpdateSportsAsync(u.Id, new() { Sports = new() { Item(a.Id) } }); var r = await S.GetSportsAsync(u.Id); Is(r, 200); Assert.Single(r.Data!); }

    [Fact, UT("GetSportsAsync", 'B', "Người dùng chưa chọn môn nào", "userId", "200 + danh sách rỗng")]
    public async Task GetSportsAsync_02() { var u = await User(); var r = await S.GetSportsAsync(u.Id); Is(r, 200); Assert.Empty(r.Data!); }

    [Fact, UT("UpdateSportsAsync", 'N', "Tài khoản tồn tại", "2 môn hợp lệ", "200", "Đã cập nhật môn yêu thích")]
    public async Task UpdateSportsAsync_01() { var u = await User(); var a = await Sport(); var b = await Sport(); var r = await S.UpdateSportsAsync(u.Id, new() { Sports = new() { Item(a.Id), Item(b.Id, "PROFESSIONAL") } }); Is(r, 200); Assert.Equal(2, r.Data!.Count); }

    [Fact, UT("UpdateSportsAsync", 'A', "Tài khoản tồn tại", "Trình độ không hợp lệ", "400", "Trình độ chỉ nhận: ...")]
    public async Task UpdateSportsAsync_02() { var u = await User(); var a = await Sport(); Is(await S.UpdateSportsAsync(u.Id, new() { Sports = new() { Item(a.Id, "x") } }), 400, "Trình độ"); }

    [Fact, UT("UpdateSportsAsync", 'A', "", "userId không tồn tại", "404", "Không tìm thấy tài khoản")]
    public async Task UpdateSportsAsync_03() { var a = await Sport(); Is(await S.UpdateSportsAsync(Guid.NewGuid(), new() { Sports = new() { Item(a.Id) } }), 404); }

    [Fact, UT("UpdateSportsAsync", 'A', "Tài khoản tồn tại", "Môn không tồn tại", "400", "Có môn thể thao không tồn tại hoặc đã ngừng sử dụng")]
    public async Task UpdateSportsAsync_04() { var u = await User(); Is(await S.UpdateSportsAsync(u.Id, new() { Sports = new() { Item(Guid.NewGuid()) } }), 400, "không tồn tại"); }

    // ---------------- GetOnboardingAsync / SaveOnboardingAsync
    static OnboardingRequest Survey(Guid sportId) => new()
    {
        Gender = "female",
        Sports = new() { new() { SportCategoryId = sportId, SkillLevel = "intermediate", PreferredFormats = new() { "doubles", "SINGLES" } } },
        Availability = new() { new() { DayOfWeek = 2, StartTime = "18:00", EndTime = "21:00" }, new() { DayOfWeek = 6, StartTime = "07:00", EndTime = "10:00" } },
        Latitude = 21.03, Longitude = 105.85, RadiusKm = 5, MaxPricePerHour = 150_000, Goal = "exchange", Frequency = "WEEKLY_1_2"
    };

    async Task<Account> NewPlayer() { var u = await User(); await using var db = Db(); (await db.Accounts.FindAsync(u.Id))!.OnboardingCompletedAt = null; await db.SaveChangesAsync(); return u; }

    [Fact, UT("GetOnboardingAsync", 'N', "Người chơi chưa làm khảo sát", "userId", "200; IsCompleted = false", "Bạn chưa hoàn thành khảo sát người chơi")]
    public async Task GetOnboardingAsync_01() { var u = await NewPlayer(); var r = await S.GetOnboardingAsync(u.Id); Is(r, 200, "chưa hoàn thành"); Assert.False(r.Data!.IsCompleted); }

    [Fact, UT("GetOnboardingAsync", 'A', "", "userId không tồn tại", "404", "Không tìm thấy tài khoản")]
    public async Task GetOnboardingAsync_02() => Is(await S.GetOnboardingAsync(Guid.NewGuid()), 404);

    [Fact, UT("SaveOnboardingAsync", 'N', "Người chơi chưa làm khảo sát", "1 môn (2 nội dung), 2 khung giờ rảnh, khu vực, mục tiêu", "200; IsCompleted = true; lưu đúng dữ liệu (chuẩn hóa chữ hoa)", "Đã lưu khảo sát người chơi")]
    public async Task SaveOnboardingAsync_01()
    {
        var u = await NewPlayer(); var s = await Sport();
        var r = await S.SaveOnboardingAsync(u.Id, Survey(s.Id)); Is(r, 200, "Đã lưu");
        var d = r.Data!;
        Assert.True(d.IsCompleted); Assert.Equal("FEMALE", d.Gender); Assert.Equal("EXCHANGE", d.Goal);
        Assert.Equal(new[] { "DOUBLES", "SINGLES" }, d.Sports.Single().PreferredFormats); Assert.Equal("INTERMEDIATE", d.Sports.Single().SkillLevel);
        Assert.Equal(2, d.Availability.Count); Assert.Equal("18:00", d.Availability[0].StartTime);
    }

    [Fact, UT("SaveOnboardingAsync", 'N', "Đã làm khảo sát", "Gửi lại với 1 khung giờ khác", "200; lịch rảnh được thay toàn bộ")]
    public async Task SaveOnboardingAsync_02()
    {
        var u = await NewPlayer(); var s = await Sport(); await S.SaveOnboardingAsync(u.Id, Survey(s.Id));
        var req = Survey(s.Id); req.Availability = new() { new() { DayOfWeek = 0, StartTime = "08:00", EndTime = "09:00" } };
        var r = await S.SaveOnboardingAsync(u.Id, req); Is(r, 200);
        Assert.Equal(0, r.Data!.Availability.Single().DayOfWeek);
    }

    [Fact, UT("SaveOnboardingAsync", 'A', "", "Không chọn môn nào", "400", "Vui lòng chọn ít nhất 1 môn hay chơi")]
    public async Task SaveOnboardingAsync_03() { var u = await NewPlayer(); var s = await Sport(); var req = Survey(s.Id); req.Sports = new(); Is(await S.SaveOnboardingAsync(u.Id, req), 400, "ít nhất 1 môn"); }

    [Fact, UT("SaveOnboardingAsync", 'A', "", "Không có khung giờ rảnh", "400", "Vui lòng chọn ít nhất 1 khung giờ rảnh")]
    public async Task SaveOnboardingAsync_04() { var u = await NewPlayer(); var s = await Sport(); var req = Survey(s.Id); req.Availability = new(); Is(await S.SaveOnboardingAsync(u.Id, req), 400, "khung giờ rảnh"); }

    [Fact, UT("SaveOnboardingAsync", 'A', "", "Khung giờ kết thúc trước giờ bắt đầu (21:00 - 18:00)", "400", "Giờ kết thúc phải sau giờ bắt đầu")]
    public async Task SaveOnboardingAsync_05() { var u = await NewPlayer(); var s = await Sport(); var req = Survey(s.Id); req.Availability[0].StartTime = "21:00"; req.Availability[0].EndTime = "18:00"; Is(await S.SaveOnboardingAsync(u.Id, req), 400, "sau giờ bắt đầu"); }

    [Fact, UT("SaveOnboardingAsync", 'A', "", "2 khung giờ trùng nhau cùng thứ 3 (18:00-21:00 và 20:00-22:00)", "400", "Các khung giờ rảnh trong cùng 1 ngày không được trùng nhau")]
    public async Task SaveOnboardingAsync_06() { var u = await NewPlayer(); var s = await Sport(); var req = Survey(s.Id); req.Availability.Add(new() { DayOfWeek = 2, StartTime = "20:00", EndTime = "22:00" }); Is(await S.SaveOnboardingAsync(u.Id, req), 400, "không được trùng"); }

    [Fact, UT("SaveOnboardingAsync", 'B', "", "DayOfWeek = 7", "400", "Thứ trong tuần chỉ nhận 0 (Chủ nhật) đến 6 (Thứ bảy)")]
    public async Task SaveOnboardingAsync_07() { var u = await NewPlayer(); var s = await Sport(); var req = Survey(s.Id); req.Availability[0].DayOfWeek = 7; Is(await S.SaveOnboardingAsync(u.Id, req), 400, "Thứ trong tuần"); }

    [Fact, UT("SaveOnboardingAsync", 'A', "", "Gender = \"OTHER\"", "400", "Giới tính chỉ nhận: MALE, FEMALE")]
    public async Task SaveOnboardingAsync_08() { var u = await NewPlayer(); var s = await Sport(); var req = Survey(s.Id); req.Gender = "OTHER"; Is(await S.SaveOnboardingAsync(u.Id, req), 400, "Giới tính"); }

    [Fact, UT("SaveOnboardingAsync", 'A', "", "Nội dung hay chơi = \"TRIPLES\"", "400", "Nội dung hay chơi chỉ nhận SINGLES, DOUBLES hoặc số người mỗi đội (1 - 15)")]
    public async Task SaveOnboardingAsync_09() { var u = await NewPlayer(); var s = await Sport(); var req = Survey(s.Id); req.Sports[0].PreferredFormats = new() { "TRIPLES" }; Is(await S.SaveOnboardingAsync(u.Id, req), 400, "Nội dung hay chơi"); }

    [Fact, UT("SaveOnboardingAsync", 'B', "", "RadiusKm = 51", "400", "Bán kính di chuyển phải từ 1 đến 50 km")]
    public async Task SaveOnboardingAsync_10() { var u = await NewPlayer(); var s = await Sport(); var req = Survey(s.Id); req.RadiusKm = 51; Is(await S.SaveOnboardingAsync(u.Id, req), 400, "Bán kính"); }

    [Fact, UT("SaveOnboardingAsync", 'A', "", "Chỉ có vĩ độ, thiếu kinh độ", "400", "Vị trí phải có cả vĩ độ và kinh độ")]
    public async Task SaveOnboardingAsync_11() { var u = await NewPlayer(); var s = await Sport(); var req = Survey(s.Id); req.Longitude = null; Is(await S.SaveOnboardingAsync(u.Id, req), 400, "vĩ độ và kinh độ"); }

    // ---------------- GetVerificationStatusAsync
    [Fact, UT("GetVerificationStatusAsync", 'N', "Chủ sân có hồ sơ đã duyệt", "userId", "\"APPROVED\"")]
    public async Task GetVerificationStatusAsync_01() { var o = await Owner(); Assert.Equal("APPROVED", await S.GetVerificationStatusAsync(o.Id)); }

    [Fact, UT("GetVerificationStatusAsync", 'N', "Chủ sân có hồ sơ đang chờ duyệt", "userId", "\"PENDING\"")]
    public async Task GetVerificationStatusAsync_02() { var o = await Owner(verified: false); await Verify(o, "PENDING"); Assert.Equal("PENDING", await S.GetVerificationStatusAsync(o.Id)); }

    [Fact, UT("GetVerificationStatusAsync", 'B', "Chủ sân chưa nộp hồ sơ", "userId", "null")]
    public async Task GetVerificationStatusAsync_03() { var o = await Owner(verified: false); Assert.Null(await S.GetVerificationStatusAsync(o.Id)); }

    // ---------------- UploadVerificationImageAsync
    [Fact, UT("UploadVerificationImageAsync", 'N', "Chủ sân", "Ảnh JPEG 2KB", "201 + URL ảnh", "Tải ảnh lên thành công")]
    public async Task UploadVerificationImageAsync_01() { var o = await Owner(verified: false); var r = await S.UploadVerificationImageAsync(o.Id, new MemoryStream(new byte[2048]), "id.jpg", "image/jpeg", 2048); Is(r, 201); Assert.NotNull(r.Data!.Url); }

    [Fact, UT("UploadVerificationImageAsync", 'B', "Chủ sân", "length = 0", "400", "Vui lòng chọn ảnh")]
    public async Task UploadVerificationImageAsync_02() { var o = await Owner(verified: false); Is(await S.UploadVerificationImageAsync(o.Id, new MemoryStream(), "id.jpg", "image/jpeg", 0), 400); }

    [Fact, UT("UploadVerificationImageAsync", 'B', "Chủ sân", "length = 5MB + 1", "400", "Ảnh không được vượt quá 5MB")]
    public async Task UploadVerificationImageAsync_03() { var o = await Owner(verified: false); Is(await S.UploadVerificationImageAsync(o.Id, new MemoryStream(new byte[10]), "id.jpg", "image/jpeg", 5 * 1024 * 1024 + 1), 400, "5MB"); }

    [Fact, UT("UploadVerificationImageAsync", 'A', "Chủ sân", "contentType = image/gif", "400", "Chỉ hỗ trợ ảnh JPG, PNG hoặc WEBP")]
    public async Task UploadVerificationImageAsync_04() { var o = await Owner(verified: false); Is(await S.UploadVerificationImageAsync(o.Id, new MemoryStream(new byte[10]), "id.gif", "image/gif", 10), 400); }

    [Fact, UT("UploadVerificationImageAsync", 'A', "Dịch vụ lưu ảnh lỗi", "Ảnh hợp lệ", "500", "Tải ảnh lên thất bại, vui lòng thử lại sau")]
    public async Task UploadVerificationImageAsync_05()
    {
        var o = await Owner(verified: false);
        Fakes.Storage.Fail = true;
        try { Is(await S.UploadVerificationImageAsync(o.Id, new MemoryStream(new byte[10]), "id.jpg", "image/jpeg", 10), 500); }
        finally { Fakes.Storage.Fail = false; }
    }

    // ---------------- UploadVerificationImagesAsync
    static UploadFileRequest Img(string name, long len = 2048, string type = "image/jpeg") => new(new MemoryStream(new byte[Math.Min(len, 2048)]), name, type, len);

    [Fact, UT("UploadVerificationImagesAsync", 'N', "Người chơi", "3 ảnh JPEG (mặt trước, mặt sau, chân dung)", "201; urls đủ 3 link riêng tư theo thứ tự, url = link đầu", "Tải ảnh lên thành công")]
    public async Task UploadVerificationImagesAsync_01()
    {
        var u = await User();
        var r = await S.UploadVerificationImagesAsync(u.Id, new() { Img("front.jpg"), Img("back.jpg"), Img("selfie.jpg") });
        Is(r, 201);
        Assert.Equal(3, r.Data!.Urls!.Count);
        Assert.All(r.Data.Urls, x => Assert.StartsWith("auth:", x));
        Assert.Equal(r.Data.Urls[0], r.Data.Url);
    }

    [Fact, UT("UploadVerificationImagesAsync", 'B', "Người chơi", "5 ảnh", "400", "Mỗi lần tải tối đa 4 ảnh")]
    public async Task UploadVerificationImagesAsync_02()
    {
        var u = await User();
        Is(await S.UploadVerificationImagesAsync(u.Id, Enumerable.Range(1, 5).Select(i => Img($"{i}.jpg")).ToList()), 400, "tối đa 4");
    }

    [Fact, UT("UploadVerificationImagesAsync", 'A', "Người chơi", "2 ảnh, ảnh thứ 2 vượt 5MB", "400, không ảnh nào được tải lên", "Ảnh \"back.jpg\" không được vượt quá 5MB")]
    public async Task UploadVerificationImagesAsync_03()
    {
        var u = await User();
        Fakes.Storage.Fail = true; // nếu service lỡ tải ảnh đầu thì sẽ trả 500 thay vì 400
        try { Is(await S.UploadVerificationImagesAsync(u.Id, new() { Img("front.jpg"), Img("back.jpg", 5 * 1024 * 1024 + 1) }), 400, "back.jpg"); }
        finally { Fakes.Storage.Fail = false; }
    }

    [Fact, UT("UploadVerificationImagesAsync", 'B', "Người chơi", "Danh sách rỗng", "400", "Vui lòng chọn ảnh")]
    public async Task UploadVerificationImagesAsync_04() { var u = await User(); Is(await S.UploadVerificationImagesAsync(u.Id, new()), 400, "chọn ảnh"); }

    // ---------------- SubmitVerificationAsync
    static SubmitOwnerVerificationRequest Kyc(string? id = null) => new()
    {
        FullName = "Nguyễn Văn Chủ", IdNumber = id ?? ("0" + Random.Shared.NextInt64(10_000_000_000, 99_999_999_999)), DateOfBirth = new DateTime(1990, 5, 5),
        IdFrontImageUrl = "https://img/f.jpg", IdBackImageUrl = "https://img/b.jpg", SelfieImageUrl = "https://img/s.jpg",
    };

    [Fact, UT("SubmitVerificationAsync", 'N', "Chủ sân chưa nộp hồ sơ", "Họ tên, CCCD 12 số, ngày sinh đủ 18 tuổi, 3 ảnh", "201, trạng thái PENDING", "Đã gửi hồ sơ xác minh, vui lòng chờ Quản trị viên duyệt")]
    public async Task SubmitVerificationAsync_01() { var o = await Owner(verified: false); var r = await S.SubmitVerificationAsync(o.Id, Kyc()); Is(r, 201); Assert.Equal("PENDING", r.Data!.Status); }

    [Fact, UT("SubmitVerificationAsync", 'N', "Chủ sân upload ảnh CCCD (ảnh riêng tư) rồi nộp hồ sơ", "CCCD 012345678901", "Số CCCD lưu đã mã hóa + hash; Admin xem chi tiết thấy đủ số, link ảnh có chữ ký, mỗi lần xem ghi AuditLogs")]
    public async Task SubmitVerificationAsync_encrypted()
    {
        var o = await Owner(verified: false); var a = await User("Admin");
        var img = (await S.UploadVerificationImageAsync(o.Id, new MemoryStream(new byte[2048]), "id.jpg", "image/jpeg", 2048)).Data!.Url;
        Assert.StartsWith("auth:", img);
        var req = Kyc("012345678901"); req.IdFrontImageUrl = img; req.IdBackImageUrl = img; req.SelfieImageUrl = img;
        var r = await S.SubmitVerificationAsync(o.Id, req); Is(r, 201);
        await using (var db = Db())
        {
            var v = await db.OwnerVerifications.FindAsync(r.Data!.Id);
            Assert.StartsWith("enc:v1:", v!.IdNumber); Assert.NotNull(v.IdNumberHash); Assert.DoesNotContain("012345678901", v.IdNumber);
        }
        var d = await S.GetVerificationDetailAsync(r.Data!.Id, a.Id); Is(d, 200);
        Assert.Equal("012345678901", d.Data!.IdNumber); Assert.Contains("/authenticated/", d.Data.IdFrontImageUrl);
        await using var db2 = Db(); Assert.True(await db2.AuditLogs.AnyAsync(x => x.UserId == a.Id && x.Action == "VIEW_KYC"));
    }

    [Fact, UT("SubmitVerificationAsync", 'A', "CCCD 012345678902 đã được duyệt (lưu mã hóa) cho tài khoản khác", "Nộp hồ sơ cùng số CCCD", "409 (tìm trùng bằng hash)")]
    public async Task SubmitVerificationAsync_duplicateEncrypted()
    {
        var o1 = await Owner(verified: false); var r = await S.SubmitVerificationAsync(o1.Id, Kyc("012345678902")); Is(r, 201);
        Is(await S.ReviewVerificationAsync((await User("Admin")).Id, r.Data!.Id, true, null), 200);
        Is(await S.SubmitVerificationAsync((await Owner(verified: false)).Id, Kyc("012345678902")), 409);
    }

    [Fact, UT("SubmitVerificationAsync", 'N', "Hồ sơ trước bị từ chối", "Nộp lại hồ sơ hợp lệ", "201", "Đã gửi hồ sơ xác minh, vui lòng chờ Quản trị viên duyệt")]
    public async Task SubmitVerificationAsync_02() { var o = await Owner(verified: false); await Verify(o, "REJECTED"); Is(await S.SubmitVerificationAsync(o.Id, Kyc()), 201); }

    [Fact, UT("SubmitVerificationAsync", 'A', "Chủ sân", "IdNumber 11 chữ số", "400", "Số CCCD phải gồm đúng 12 chữ số")]
    public async Task SubmitVerificationAsync_03() { var o = await Owner(verified: false); Is(await S.SubmitVerificationAsync(o.Id, Kyc("01234567890")), 400, "12 chữ số"); }

    [Fact, UT("SubmitVerificationAsync", 'B', "Chủ sân", "Ngày sinh: 17 tuổi", "400", "Chủ sân phải từ 18 tuổi trở lên")]
    public async Task SubmitVerificationAsync_04() { var o = await Owner(verified: false); var k = Kyc(); k.DateOfBirth = DateTime.Today.AddYears(-17); Is(await S.SubmitVerificationAsync(o.Id, k), 400, "18 tuổi"); }

    [Fact, UT("SubmitVerificationAsync", 'A', "Chủ sân", "Họ tên rỗng", "400", "Vui lòng nhập họ tên đúng như trên CCCD (tối đa 100 ký tự)")]
    public async Task SubmitVerificationAsync_05() { var o = await Owner(verified: false); var k = Kyc(); k.FullName = " "; Is(await S.SubmitVerificationAsync(o.Id, k), 400, "họ tên"); }

    [Fact, UT("SubmitVerificationAsync", 'A', "Chủ sân", "Thiếu ảnh chân dung", "400", "Vui lòng tải lên ảnh chân dung cầm CCCD")]
    public async Task SubmitVerificationAsync_06() { var o = await Owner(verified: false); var k = Kyc(); k.SelfieImageUrl = ""; Is(await S.SubmitVerificationAsync(o.Id, k), 400, "chân dung"); }

    [Fact, UT("SubmitVerificationAsync", 'A', "Chủ sân", "BusinessLicenseUrl = \"abc\"", "400", "Link giấy phép kinh doanh không hợp lệ")]
    public async Task SubmitVerificationAsync_07() { var o = await Owner(verified: false); var k = Kyc(); k.BusinessLicenseUrl = "abc"; Is(await S.SubmitVerificationAsync(o.Id, k), 400, "giấy phép"); }

    [Fact, UT("SubmitVerificationAsync", 'A', "Hồ sơ đang chờ duyệt", "Nộp thêm hồ sơ", "400", "Hồ sơ của bạn đang chờ Quản trị viên duyệt")]
    public async Task SubmitVerificationAsync_08() { var o = await Owner(verified: false); await Verify(o, "PENDING"); Is(await S.SubmitVerificationAsync(o.Id, Kyc()), 400, "đang chờ"); }

    [Fact, UT("SubmitVerificationAsync", 'A', "Hồ sơ đã được duyệt", "Nộp thêm hồ sơ", "400", "Tài khoản đã được xác minh")]
    public async Task SubmitVerificationAsync_09() { var o = await Owner(); Is(await S.SubmitVerificationAsync(o.Id, Kyc()), 400, "đã được xác minh"); }

    [Fact, UT("SubmitVerificationAsync", 'A', "Số CCCD đã được duyệt cho tài khoản khác", "IdNumber trùng", "409", "Số CCCD này đã được dùng để xác minh tài khoản khác")]
    public async Task SubmitVerificationAsync_10()
    {
        var other = await Owner(verified: false); var used = await Verify(other, "APPROVED");
        var o = await Owner(verified: false);
        Is(await S.SubmitVerificationAsync(o.Id, Kyc(used.IdNumber)), 409);
    }

    [Fact, UT("SubmitVerificationAsync", 'B', "Chủ sân", "Address 301 ký tự", "400", "Địa chỉ tối đa 300 ký tự")]
    public async Task SubmitVerificationAsync_11() { var o = await Owner(verified: false); var k = Kyc(); k.Address = new string('a', 301); Is(await S.SubmitVerificationAsync(o.Id, k), 400, "300"); }

    // ---------------- GetMyVerificationAsync / GetVerificationsAsync / GetVerificationDetailAsync
    [Fact, UT("GetMyVerificationAsync", 'N', "Chủ sân đã nộp hồ sơ", "userId", "200 + hồ sơ mới nhất")]
    public async Task GetMyVerificationAsync_01() { var o = await Owner(); var r = await S.GetMyVerificationAsync(o.Id); Is(r, 200); Assert.Equal("APPROVED", r.Data!.Status); }

    [Fact, UT("GetMyVerificationAsync", 'B', "Chủ sân chưa nộp hồ sơ", "userId", "200, Data = null")]
    public async Task GetMyVerificationAsync_02() { var o = await Owner(verified: false); var r = await S.GetMyVerificationAsync(o.Id); Is(r, 200); Assert.Null(r.Data); }

    [Fact, UT("GetVerificationsAsync", 'N', "Có hồ sơ PENDING", "status = PENDING, page 1", "200 + danh sách hồ sơ chờ duyệt (số CCCD được che)")]
    public async Task GetVerificationsAsync_01() { var o = await Owner(verified: false); await Verify(o, "PENDING"); var r = await S.GetVerificationsAsync("PENDING", null, 1, 50); Is(r, 200); Assert.Contains(r.Data!.Items, x => x.UserId == o.Id); }

    [Fact, UT("GetVerificationsAsync", 'N', "Có hồ sơ của chủ sân X", "keyword = họ tên chủ sân X", "200 + hồ sơ của X")]
    public async Task GetVerificationsAsync_02() { var o = await Owner(); var r = await S.GetVerificationsAsync(null, o.FullName, 1, 50); Is(r, 200); Assert.Contains(r.Data!.Items, x => x.UserId == o.Id); }

    [Fact, UT("GetVerificationsAsync", 'A', "", "status = \"DONE\"", "400", "status chỉ nhận: PENDING, APPROVED, REJECTED")]
    public async Task GetVerificationsAsync_03() => Is(await S.GetVerificationsAsync("DONE", null, 1, 20), 400);

    [Fact, UT("GetVerificationDetailAsync", 'N', "Hồ sơ tồn tại", "id hồ sơ", "200 + chi tiết hồ sơ")]
    public async Task GetVerificationDetailAsync_01() { var o = await Owner(verified: false); var v = await Verify(o, "PENDING"); Is(await S.GetVerificationDetailAsync(v.Id), 200); }

    [Fact, UT("GetVerificationDetailAsync", 'A', "", "id không tồn tại", "404", "Không tìm thấy hồ sơ xác minh")]
    public async Task GetVerificationDetailAsync_02() => Is(await S.GetVerificationDetailAsync(Guid.NewGuid()), 404);

    // ---------------- ReviewVerificationAsync
    [Fact, UT("ReviewVerificationAsync", 'N', "Hồ sơ PENDING", "approve = true", "200, trạng thái APPROVED, gửi thông báo cho chủ sân", "Đã duyệt hồ sơ")]
    public async Task ReviewVerificationAsync_01() { var a = await User("Admin"); var o = await Owner(verified: false); var v = await Verify(o, "PENDING"); var r = await S.ReviewVerificationAsync(a.Id, v.Id, true, null); Is(r, 200, "Đã duyệt"); Assert.Equal("APPROVED", r.Data!.Status); }

    [Fact, UT("ReviewVerificationAsync", 'N', "Người chơi (role Player) có hồ sơ eKYC PENDING", "Admin approve = true; người chơi thử tạo cơ sở", "200, hồ sơ APPROVED, role vẫn là Player, thông báo không nhắc tạo cơ sở; CreateFacilityAsync trả 403", "Đã duyệt hồ sơ / Chỉ tài khoản chủ sân mới được tạo cơ sở thể thao")]
    public async Task ReviewVerificationAsync_player()
    {
        var a = await User("Admin"); var u = await User(); var v = await Verify(u, "PENDING");
        var r = await S.ReviewVerificationAsync(a.Id, v.Id, true, null); Is(r, 200, "Đã duyệt"); Assert.Equal("APPROVED", r.Data!.Status);
        await using (var db = Db())
        {
            Assert.Equal(RoleIds.Player, (await db.Accounts.FindAsync(u.Id))!.RoleId);
            var n = await db.NotificationLogs.Where(x => x.UserId == u.Id).OrderByDescending(x => x.CreatedAt).FirstAsync();
            Assert.DoesNotContain("tạo cơ sở", n.Body);
        }
        Is(await Svc<IFacilityService>().CreateFacilityAsync(u.Id, new CreateFacilityRequest()), 403, "chủ sân");
    }

    [Fact, UT("ReviewVerificationAsync", 'N', "Hồ sơ PENDING", "approve = false, reason = \"Ảnh mờ\"", "200, trạng thái REJECTED", "Đã từ chối hồ sơ")]
    public async Task ReviewVerificationAsync_02() { var a = await User("Admin"); var o = await Owner(verified: false); var v = await Verify(o, "PENDING"); Is(await S.ReviewVerificationAsync(a.Id, v.Id, false, "Ảnh mờ"), 200, "Đã từ chối"); }

    [Fact, UT("ReviewVerificationAsync", 'A', "Hồ sơ PENDING", "approve = false, reason rỗng", "400", "Vui lòng nhập lý do từ chối (tối đa 500 ký tự)")]
    public async Task ReviewVerificationAsync_03() { var a = await User("Admin"); var o = await Owner(verified: false); var v = await Verify(o, "PENDING"); Is(await S.ReviewVerificationAsync(a.Id, v.Id, false, " "), 400); }

    [Fact, UT("ReviewVerificationAsync", 'B', "Hồ sơ PENDING", "approve = false, reason 501 ký tự", "400", "Vui lòng nhập lý do từ chối (tối đa 500 ký tự)")]
    public async Task ReviewVerificationAsync_04() { var a = await User("Admin"); var o = await Owner(verified: false); var v = await Verify(o, "PENDING"); Is(await S.ReviewVerificationAsync(a.Id, v.Id, false, new string('x', 501)), 400); }

    [Fact, UT("ReviewVerificationAsync", 'A', "Hồ sơ đã APPROVED", "approve = true", "400", "Hồ sơ đã được xử lý trước đó")]
    public async Task ReviewVerificationAsync_05() { var a = await User("Admin"); var o = await Owner(verified: false); var v = await Verify(o, "APPROVED"); Is(await S.ReviewVerificationAsync(a.Id, v.Id, true, null), 400, "đã được xử lý"); }

    [Fact, UT("ReviewVerificationAsync", 'A', "", "id không tồn tại", "404", "Không tìm thấy hồ sơ xác minh")]
    public async Task ReviewVerificationAsync_06() { var a = await User("Admin"); Is(await S.ReviewVerificationAsync(a.Id, Guid.NewGuid(), true, null), 404); }

    [Fact, UT("ReviewVerificationAsync", 'A', "Số CCCD đã được duyệt cho tài khoản khác", "approve = true", "409", "Số CCCD này đã được dùng để xác minh tài khoản khác")]
    public async Task ReviewVerificationAsync_07()
    {
        var a = await User("Admin");
        var o1 = await Owner(verified: false); var v1 = await Verify(o1, "APPROVED");
        var o2 = await Owner(verified: false);
        var v2 = await Add(new OwnerVerification { Id = Guid.NewGuid(), UserId = o2.Id, FullName = "B", IdNumber = v1.IdNumber, DateOfBirth = new DateTime(1990, 1, 1, 0, 0, 0, DateTimeKind.Utc), IdFrontImageUrl = "https://x", IdBackImageUrl = "https://x", SelfieImageUrl = "https://x", Status = "PENDING" });
        Is(await S.ReviewVerificationAsync(a.Id, v2.Id, true, null), 409);
    }
}

public class AccountServiceTests(DbFixture fx) : TestBase(fx)
{
    IAccountService S => Svc<IAccountService>();

    [Fact, UT("GetAllAsync", 'N', "Có tài khoản trong hệ thống", "", "200 + danh sách tài khoản (có tài khoản vừa tạo)", "Success")]
    public async Task GetAllAsync_01() { var u = await User(); var r = await S.GetAllAsync(); Is(r, 200); Assert.Contains(r.Data!, a => a.Id == u.Id); }

    [Fact, UT("GetAllAsync", 'N', "Có tài khoản đã bị xóa", "", "200, không chứa tài khoản đã xóa", "Success")]
    public async Task GetAllAsync_02() { var u = await User(); Is(await S.DeleteAsync(u.Id), 200); Assert.DoesNotContain((await S.GetAllAsync()).Data!, a => a.Id == u.Id); }

    [Fact, UT("GetByIdAsync", 'N', "Tài khoản tồn tại", "id", "200 + thông tin tài khoản", "Success")]
    public async Task GetByIdAsync_01() { var u = await User(); var r = await S.GetByIdAsync(u.Id); Is(r, 200); Assert.Equal(u.Username, r.Data!.Username); }

    [Fact, UT("GetByIdAsync", 'A', "", "id không tồn tại", "404", "Không tìm thấy tài khoản")]
    public async Task GetByIdAsync_02() => Is(await S.GetByIdAsync(Guid.NewGuid()), 404);

    [Fact, UT("GetByPhoneAsync", 'N', "Tài khoản có SĐT X", "phone = X", "200 + 1 tài khoản", "Success")]
    public async Task GetByPhoneAsync_01() { var u = await User(); var r = await S.GetByPhoneAsync(u.Phone); Is(r, 200); Assert.Contains(r.Data!, a => a.Id == u.Id); }

    [Fact, UT("GetByPhoneAsync", 'A', "", "phone rỗng", "400", "Số điện thoại không được để trống")]
    public async Task GetByPhoneAsync_02() => Is(await S.GetByPhoneAsync(" "), 400);

    [Fact, UT("GetByPhoneAsync", 'B', "", "phone không thuộc tài khoản nào", "200 + danh sách rỗng", "Không tìm thấy tài khoản nào")]
    public async Task GetByPhoneAsync_03() { var r = await S.GetByPhoneAsync("0388888888"); Is(r, 200, "Không tìm thấy"); Assert.Empty(r.Data!); }

    [Fact, UT("LookupByPhoneAsync", 'N', "Người dùng khác có SĐT X đang hoạt động", "phone = X", "200 + tên, avatar (không lộ thông tin riêng)", "Success")]
    public async Task LookupByPhoneAsync_01() { var u = await User(); var r = await S.LookupByPhoneAsync(u.Phone); Is(r, 200); Assert.Equal(u.Id, r.Data!.Id); }

    [Fact, UT("LookupByPhoneAsync", 'A', "", "phone rỗng", "400", "Số điện thoại không được để trống")]
    public async Task LookupByPhoneAsync_02() => Is(await S.LookupByPhoneAsync(""), 400);

    [Fact, UT("LookupByPhoneAsync", 'A', "Người tra cứu nhập chính SĐT của mình", "phone = SĐT của requester", "404", "Không tìm thấy người dùng phù hợp với số điện thoại này")]
    public async Task LookupByPhoneAsync_03() { var u = await User(); Is(await S.LookupByPhoneAsync(u.Phone, u.Id), 404); }

    [Fact, UT("LookupByPhoneAsync", 'A', "Tài khoản có SĐT X đã bị khóa", "phone = X", "404", "Không tìm thấy người dùng phù hợp với số điện thoại này")]
    public async Task LookupByPhoneAsync_04() { var u = await User(active: false); Is(await S.LookupByPhoneAsync(u.Phone), 404); }

    [Fact, UT("LookupByPhoneAsync", 'N', "Tài khoản có SĐT 09xxxxxxxx", "phone dạng +84 9xxxxxxxx", "200 (chuẩn hóa đầu số)", "Success")]
    public async Task LookupByPhoneAsync_05() { var u = await User(); Is(await S.LookupByPhoneAsync("+84" + u.Phone[1..]), 200); }

    static CreateAccountRequest New(Guid role) => new() { Username = "acc" + Guid.NewGuid().ToString("N")[..8], FullName = "Tài Khoản Mới", Phone = Phone(), Email = Uniq("n") + "@ut.vn", RoleId = role, Password = "Abc123!" };

    [Fact, UT("CreateAsync", 'N', "Admin tạo tài khoản", "Thông tin hợp lệ, RoleId = Player", "201", "Tạo tài khoản thành công")]
    public async Task CreateAsync_01() => Is(await S.CreateAsync(New(PlayerRole)), 201);

    [Fact, UT("CreateAsync", 'N', "Admin tạo tài khoản", "Không truyền mật khẩu", "201 (hệ thống tự sinh mật khẩu)", "Tạo tài khoản thành công")]
    public async Task CreateAsync_02() { var r = New(OwnerRole); r.Password = null; Is(await S.CreateAsync(r), 201); }

    [Fact, UT("CreateAsync", 'A', "", "request = null", "400", "Dữ liệu tài khoản không hợp lệ")]
    public async Task CreateAsync_03() => Is(await S.CreateAsync(null!), 400);

    [Fact, UT("CreateAsync", 'A', "", "Phone sai định dạng", "400", "Số điện thoại không hợp lệ")]
    public async Task CreateAsync_04() { var r = New(PlayerRole); r.Phone = "123"; Is(await S.CreateAsync(r), 400); }

    [Fact, UT("CreateAsync", 'B', "", "FairPlayScore = 101", "400", "Điểm Fair Play phải từ 0 đến 100")]
    public async Task CreateAsync_05() { var r = New(PlayerRole); r.FairPlayScore = 101; Is(await S.CreateAsync(r), 400, "Fair Play"); }

    [Fact, UT("CreateAsync", 'B', "", "FairPlayScore = -1", "400", "Điểm Fair Play phải từ 0 đến 100")]
    public async Task CreateAsync_06() { var r = New(PlayerRole); r.FairPlayScore = -1; Is(await S.CreateAsync(r), 400, "Fair Play"); }

    [Fact, UT("CreateAsync", 'A', "Username đã tồn tại", "Username trùng", "400", "Tên đăng nhập đã tồn tại.")]
    public async Task CreateAsync_07() { var u = await User(); var r = New(PlayerRole); r.Username = u.Username; Is(await S.CreateAsync(r), 400, "đã tồn tại"); }

    [Fact, UT("CreateAsync", 'A', "", "RoleId không tồn tại", "400", "Vai trò không hợp lệ")]
    public async Task CreateAsync_08() => Is(await S.CreateAsync(New(Guid.NewGuid())), 400, "Vai trò");

    [Fact, UT("CreateAsync", 'A', "", "AvatarUrl = \"abc\"", "400", "Link ảnh đại diện không hợp lệ")]
    public async Task CreateAsync_09() { var r = New(PlayerRole); r.AvatarUrl = "abc"; Is(await S.CreateAsync(r), 400); }

    [Fact, UT("UpdateAsync", 'N', "Người chơi đang hoạt động", "RoleId = Owner", "200; vai trò mới, người dùng phải đăng nhập lại", "Cập nhật tài khoản thành công. Người dùng cần đăng nhập lại để nhận vai trò mới.")]
    public async Task UpdateAsync_01() { var u = await User(); var r = await S.UpdateAsync(u.Id, new() { RoleId = OwnerRole }); Is(r, 200, "đăng nhập lại"); Assert.Equal(OwnerRole, r.Data!.RoleId); }

    [Fact, UT("UpdateAsync", 'N', "Tài khoản đang hoạt động, đã đăng nhập", "IsActive = false", "200; refresh token bị thu hồi", "Cập nhật tài khoản thành công")]
    public async Task UpdateAsync_02() { var u = await User(); Is(await S.UpdateAsync(u.Id, new() { IsActive = false }), 200); Assert.False((await S.GetByIdAsync(u.Id)).Data!.IsActive); }

    [Fact, UT("UpdateAsync", 'A', "Tài khoản tồn tại", "Đổi FullName của người dùng", "403", "Admin không có quyền thay đổi thông tin cá nhân của người dùng")]
    public async Task UpdateAsync_03() { var u = await User(); Is(await S.UpdateAsync(u.Id, new() { FullName = "Tên Khác" }), 403); }

    [Fact, UT("UpdateAsync", 'A', "Tài khoản tồn tại", "Đặt mật khẩu mới", "403", "Admin không có quyền thay đổi thông tin cá nhân của người dùng")]
    public async Task UpdateAsync_04() { var u = await User(); Is(await S.UpdateAsync(u.Id, new() { Password = "NewPass1" }), 403); }

    [Fact, UT("UpdateAsync", 'B', "Tài khoản tồn tại", "FairPlayScore = 100.5", "400", "Không sửa trực tiếp điểm Fair Play. Hãy dùng chức năng Điều chỉnh điểm Fair Play (có lý do và lưu lịch sử).")]
    public async Task UpdateAsync_05() { var u = await User(); Is(await S.UpdateAsync(u.Id, new() { FairPlayScore = 100.5m }), 400); }

    [Fact, UT("UpdateAsync", 'A', "Tài khoản tồn tại", "RoleId không tồn tại", "400", "Vai trò không hợp lệ")]
    public async Task UpdateAsync_06() { var u = await User(); Is(await S.UpdateAsync(u.Id, new() { RoleId = Guid.NewGuid() }), 400, "Vai trò"); }

    [Fact, UT("UpdateAsync", 'A', "", "id không tồn tại", "404", "Không tìm thấy tài khoản")]
    public async Task UpdateAsync_07() => Is(await S.UpdateAsync(Guid.NewGuid(), new() { IsActive = true }), 404);

    [Fact, UT("DeleteAsync", 'N', "Tài khoản ví = 0, không sở hữu cơ sở", "id", "200; tài khoản bị xóa mềm", "Đã xóa tài khoản")]
    public async Task DeleteAsync_01() { var u = await User(); Is(await S.DeleteAsync(u.Id), 200); }

    [Fact, UT("DeleteAsync", 'A', "Tài khoản đã bị xóa", "id", "400", "Tài khoản đã bị xóa trước đó")]
    public async Task DeleteAsync_02() { var u = await User(); await S.DeleteAsync(u.Id); Is(await S.DeleteAsync(u.Id), 400, "đã bị xóa"); }

    [Fact, UT("DeleteAsync", 'A', "Ví còn tiền đang giữ (Frozen = 10.000)", "id", "400", "Ví của tài khoản vẫn còn số dư hoặc tiền đang giữ")]
    public async Task DeleteAsync_03() { var u = await User(frozen: 10_000); Is(await S.DeleteAsync(u.Id), 400, "tiền đang giữ"); }

    [Fact, UT("DeleteAsync", 'A', "Owner đang sở hữu cơ sở", "id", "400", "Tài khoản đang sở hữu cơ sở thể thao")]
    public async Task DeleteAsync_04() { var o = await Owner(); await Facility(o); Is(await S.DeleteAsync(o.Id), 400, "sở hữu cơ sở"); }

    [Fact, UT("DeleteAsync", 'A', "", "id không tồn tại", "404", "Không tìm thấy tài khoản")]
    public async Task DeleteAsync_05() => Is(await S.DeleteAsync(Guid.NewGuid()), 404);

    [Fact, UT("ToggleStatusAsync", 'N', "Tài khoản đang hoạt động", "id", "200, IsActive = false, thu hồi phiên", "Đã khóa tài khoản thành công và thu hồi phiên đăng nhập.")]
    public async Task ToggleStatusAsync_01() { var u = await User(); var r = await S.ToggleStatusAsync(u.Id); Is(r, 200, "Đã khóa"); Assert.False(r.Data!.IsActive); }

    [Fact, UT("ToggleStatusAsync", 'N', "Tài khoản đang bị khóa", "id", "200, IsActive = true", "Đã kích hoạt tài khoản.")]
    public async Task ToggleStatusAsync_02() { var u = await User(active: false); Is(await S.ToggleStatusAsync(u.Id), 200, "kích hoạt"); }

    [Fact, UT("ToggleStatusAsync", 'A', "", "id không tồn tại", "404", "Không tìm thấy tài khoản")]
    public async Task ToggleStatusAsync_03() => Is(await S.ToggleStatusAsync(Guid.NewGuid()), 404);
}

public class DeviceTokenServiceTests(DbFixture fx) : TestBase(fx)
{
    IDeviceTokenService S => Svc<IDeviceTokenService>();

    [Fact, UT("RegisterAsync", 'N', "Người dùng đã đăng nhập", "token mới, platform = ANDROID", "200", "Đã đăng ký nhận thông báo đẩy cho thiết bị")]
    public async Task RegisterAsync_01() { var u = await User(); Is(await S.RegisterAsync(u.Id, new() { Token = Uniq("fcm"), Platform = "ANDROID" }), 200); }

    [Fact, UT("RegisterAsync", 'N', "Token đã đăng ký cho người dùng khác (đổi tài khoản trên cùng máy)", "token cũ", "200; token chuyển sang người dùng hiện tại", "Đã đăng ký nhận thông báo đẩy cho thiết bị")]
    public async Task RegisterAsync_02()
    {
        var a = await User(); var b = await User(); var tok = Uniq("fcm");
        Is(await S.RegisterAsync(a.Id, new() { Token = tok, Platform = "IOS" }), 200);
        Is(await S.RegisterAsync(b.Id, new() { Token = tok, Platform = "IOS" }), 200);
        await using var db = Db();
        Assert.Equal(b.Id, (await db.DeviceTokens.SingleAsync(t => t.Token == tok)).AccountId);
    }

    [Fact, UT("RegisterAsync", 'A', "", "token rỗng", "400", "Token thiết bị không hợp lệ.")]
    public async Task RegisterAsync_03() { var u = await User(); Is(await S.RegisterAsync(u.Id, new() { Token = "" }), 400); }

    [Fact, UT("RegisterAsync", 'B', "", "token 513 ký tự", "400", "Token thiết bị không hợp lệ.")]
    public async Task RegisterAsync_04() { var u = await User(); Is(await S.RegisterAsync(u.Id, new() { Token = new string('t', 513) }), 400); }

    [Fact, UT("RegisterAsync", 'A', "", "platform = \"WINDOWS\"", "400", "platform chỉ nhận: ANDROID, IOS, WEB.")]
    public async Task RegisterAsync_05() { var u = await User(); Is(await S.RegisterAsync(u.Id, new() { Token = "abc", Platform = "WINDOWS" }), 400, "platform"); }

    [Fact, UT("UnregisterAsync", 'N', "Token đã đăng ký", "token", "200; token bị xóa", "Đã hủy nhận thông báo đẩy trên thiết bị")]
    public async Task UnregisterAsync_01() { var u = await User(); var t = Uniq("fcm"); await S.RegisterAsync(u.Id, new() { Token = t, Platform = "WEB" }); Is(await S.UnregisterAsync(u.Id, t), 200); }

    [Fact, UT("UnregisterAsync", 'A', "", "token rỗng", "400", "Vui lòng truyền token thiết bị.")]
    public async Task UnregisterAsync_02() { var u = await User(); Is(await S.UnregisterAsync(u.Id, null), 400); }

    [Fact, UT("UnregisterAsync", 'B', "Token chưa từng đăng ký", "token lạ", "200 (không có gì để xóa)", "Đã hủy nhận thông báo đẩy trên thiết bị")]
    public async Task UnregisterAsync_03() { var u = await User(); Is(await S.UnregisterAsync(u.Id, "unknown"), 200); }

    [Fact, UT("RemoveAllAsync", 'N', "Người dùng có 2 thiết bị đã đăng ký", "userId", "Xóa toàn bộ token của người dùng")]
    public async Task RemoveAllAsync_01()
    {
        var u = await User();
        await S.RegisterAsync(u.Id, new() { Token = Uniq("a"), Platform = "ANDROID" });
        await S.RegisterAsync(u.Id, new() { Token = Uniq("b"), Platform = "IOS" });
        await S.RemoveAllAsync(u.Id);
        await using var db = Db();
        Assert.False(await db.DeviceTokens.AnyAsync(t => t.AccountId == u.Id));
    }

    [Fact, UT("RemoveAllAsync", 'B', "Người dùng chưa có thiết bị nào", "userId", "Không lỗi, không xóa gì")]
    public async Task RemoveAllAsync_02() { var u = await User(); await S.RemoveAllAsync(u.Id); }
}

public static class ScopeExt
{
    public static T CreateScopeService<T>(this IServiceProvider p, out SEP490_SPORTNEXUS_BE.Repositories.ApplicationDbContext db) where T : notnull
    {
        var sp = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.CreateScope(p).ServiceProvider;
        db = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<SEP490_SPORTNEXUS_BE.Repositories.ApplicationDbContext>(sp);
        return Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<T>(sp);
    }
}

public class RecommendationServiceTests(DbFixture fx) : TestBase(fx)
{
    IRecommendationService S => Svc<IRecommendationService>();

    async Task<Account> Player(Guid sport, string level, int? freeDay)
    {
        var u = await User();
        await using var db = Db();
        db.Add(new UserSportProfile { Id = Guid.NewGuid(), UserId = u.Id, SportCategoryId = sport, SkillLevel = level });
        if (freeDay.HasValue) db.Add(new UserAvailability { Id = Guid.NewGuid(), UserId = u.Id, DayOfWeek = freeDay.Value, StartTime = new TimeOnly(0, 0), EndTime = TimeOnly.MaxValue });
        await db.SaveChangesAsync();
        return u;
    }

    static int VnDay(DateTimeOffset t) => (int)SEP490_SPORTNEXUS_BE.Services.Helpers.VietnamTime.ToVietnam(t).DayOfWeek;

    [Fact, UT("GetCourtSuggestionsAsync", 'N', "Ca trống sau 30 giờ đúng môn, người chơi rảnh cả ngày hôm đó", "userId", "200 + cơ sở đó với ca gợi ý")]
    public async Task GetCourtSuggestionsAsync_01()
    {
        var (_, f, c, _) = await Venue(); var sl = await Slot(c, Hour(30));
        var u = await Player(c.CategoryId, "BEGINNER", VnDay(sl.StartTime));
        var r = await S.GetCourtSuggestionsAsync(u.Id); Is(r, 200);
        Assert.Contains(r.Data!, x => x.FacilityId == f.Id && x.CourtSlotId == sl.Id);
    }

    [Fact, UT("GetCourtSuggestionsAsync", 'B', "Ca trống sau 30 giờ nhưng người chơi chỉ rảnh ngày khác", "userId", "200 + không có ca đó")]
    public async Task GetCourtSuggestionsAsync_02()
    {
        var (_, _, c, _) = await Venue(); var sl = await Slot(c, Hour(30));
        var u = await Player(c.CategoryId, "BEGINNER", (VnDay(sl.StartTime) + 3) % 7);
        var r = await S.GetCourtSuggestionsAsync(u.Id); Is(r, 200); Assert.DoesNotContain(r.Data!, x => x.CourtSlotId == sl.Id);
    }

    [Fact, UT("GetTournamentSuggestionsAsync", 'N', "Có giải ao làng và giải bán chuyên (Elo ≥ 1200) cùng môn; người chơi BEGINNER (Elo 1000)", "userId", "200; chỉ gợi ý giải ao làng")]
    public async Task GetTournamentSuggestionsAsync_01()
    {
        var o = await Owner(); var f = await Facility(o); var sp = await Sport();
        async Task<string> Create(string tier)
        {
            var name = Uniq("Giải ");
            await CreateApproved(new() { FacilityId = f.Id, CategoryId = sp.Id, Name = name, StartDate = Now.AddDays(7), Tier = tier, MinRatedMatches = 0,
                CategoryType = SEP490_SPORTNEXUS_BE.Repositories.Enums.TournamentCategoryType.SINGLES, MaxParticipants = 4 }, o.Id);
            return name;
        }
        var amateur = await Create("AMATEUR"); var semi = await Create("SEMI_PRO");
        var u = await Player(sp.Id, "BEGINNER", null);
        var r = await S.GetTournamentSuggestionsAsync(u.Id); Is(r, 200);
        Assert.Contains(r.Data!, t => t.Name == amateur); Assert.DoesNotContain(r.Data!, t => t.Name == semi);
    }
}
