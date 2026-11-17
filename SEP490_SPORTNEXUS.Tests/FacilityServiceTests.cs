using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.MasterData;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using Xunit;

namespace SportNexus.ServiceTests;

public class FacilityServiceTests(DbFixture fx) : TestBase(fx)
{
    IFacilityService S => Svc<IFacilityService>();

    CreateFacilityRequest New(string? name = null) => new()
    {
        Name = name ?? Uniq("Sân Mới "),
        StreetAddress = "12 Trần Duy Hưng",
        ProvinceCode = "01",          // Hà Nội
        WardCode = "00004",           // Phường Ba Đình (hoặc mã ward bạn đã seed)
        Latitude = 21.01,
        Longitude = 105.80,
        Phone = "0901234567",
        OpenTime = TimeSpan.FromHours(6),
        CloseTime = TimeSpan.FromHours(22),
    };

    // ---------------- SearchFacilitiesAsync
    [Fact, UT("SearchFacilitiesAsync", 'N', "Có cơ sở công khai gần (21.03, 105.85)", "lat/lng + radius 5km", "200 + cơ sở trong bán kính")]
    public async Task SearchFacilitiesAsync_01() { var (_, f, _, _) = await Venue(); var r = await S.SearchFacilitiesAsync(21.03, 105.85, 5, null, null, null); Is(r, 200); Assert.Contains(r.Data!, x => x.Id == f.Id); }

    [Fact, UT("SearchFacilitiesAsync", 'N', "Có cơ sở có sân môn X", "categoryId = X", "200 + chỉ cơ sở có môn X")]
    public async Task SearchFacilitiesAsync_02() { var (_, f, _, s) = await Venue(); var r = await S.SearchFacilitiesAsync(null, null, null, s.Id, null, null); Is(r, 200); Assert.Single(r.Data!); }

    [Fact, UT("SearchFacilitiesAsync", 'B', "Cơ sở ở xa > 50km", "lat/lng TP.HCM + radius 1km", "200 + không có cơ sở Hà Nội")]
    public async Task SearchFacilitiesAsync_03() { var (_, f, _, _) = await Venue(); var r = await S.SearchFacilitiesAsync(10.77, 106.70, 1, null, null, null); Is(r, 200); Assert.DoesNotContain(r.Data!, x => x.Id == f.Id); }

    [Fact, UT("SearchFacilitiesAsync", 'N', "Cơ sở chờ duyệt (chưa công khai)", "Không lọc", "200, không chứa cơ sở chưa duyệt")]
    public async Task SearchFacilitiesAsync_04() { var o = await Owner(); var f = await Facility(o, approved: false); var r = await S.SearchFacilitiesAsync(null, null, null, null, null, null); Assert.DoesNotContain(r.Data!, x => x.Id == f.Id); }

    // ---------------- SearchFacilitiesAdvancedAsync
    [Fact, UT("SearchFacilitiesAdvancedAsync", 'N', "Có cơ sở công khai, sân giá 100.000đ", "categoryId, minPrice 50.000, maxPrice 150.000", "200 + cơ sở phù hợp", "Success")]
    public async Task SearchFacilitiesAdvancedAsync_01() { var (_, f, _, s) = await Venue(); var r = await S.SearchFacilitiesAdvancedAsync(new() { CategoryId = s.Id, MinPrice = 50_000, MaxPrice = 150_000 }); Is(r, 200); Assert.Contains(r.Data!.Items, x => x.Id == f.Id); }

    [Fact, UT("SearchFacilitiesAdvancedAsync", 'N', "Có cơ sở công khai", "lat/lng + radiusKm 5, sortBy = distance", "200, có khoảng cách", "Success")]
    public async Task SearchFacilitiesAdvancedAsync_02() { var (_, f, _, s) = await Venue(); var r = await S.SearchFacilitiesAdvancedAsync(new() { CategoryId = s.Id, Lat = 21.03, Lng = 105.85, RadiusKm = 5, SortBy = "distance" }); Is(r, 200); Assert.Contains(r.Data!.Items, x => x.Id == f.Id); }

    [Fact, UT("SearchFacilitiesAdvancedAsync", 'N', "Sân có ca trống ngày mai 18:00-19:00 (giờ VN)", "Date = ngày mai, FromTime 18:00, ToTime 19:00", "200 + cơ sở có ca trống trong khung giờ", "Success")]
    public async Task SearchFacilitiesAdvancedAsync_03()
    {
        var (_, f, c, s) = await Venue();
        var vnTomorrow = DateTime.SpecifyKind(DateTime.UtcNow.AddHours(7).Date.AddDays(1), DateTimeKind.Unspecified);
        await Slot(c, new DateTimeOffset(vnTomorrow.AddHours(18), TimeSpan.FromHours(7)));
        var r = await S.SearchFacilitiesAdvancedAsync(new() { CategoryId = s.Id, Date = vnTomorrow, FromTime = "18:00", ToTime = "19:00" });
        Is(r, 200); Assert.Contains(r.Data!.Items, x => x.Id == f.Id);
    }

    [Fact, UT("SearchFacilitiesAdvancedAsync", 'B', "Không có cơ sở nào thỏa", "categoryId không tồn tại", "200 + rỗng", "Không tìm thấy sân phù hợp")]
    public async Task SearchFacilitiesAdvancedAsync_04() { var r = await S.SearchFacilitiesAdvancedAsync(new() { CategoryId = Guid.NewGuid() }); Is(r, 200, "Không tìm thấy"); Assert.Empty(r.Data!.Items); }

    [Fact, UT("SearchFacilitiesAdvancedAsync", 'A', "", "Chỉ truyền lat, thiếu lng", "400", "Vui lòng truyền đủ cả lat và lng")]
    public async Task SearchFacilitiesAdvancedAsync_05() => Is(await S.SearchFacilitiesAdvancedAsync(new() { Lat = 21 }), 400, "lat và lng");

    [Fact, UT("SearchFacilitiesAdvancedAsync", 'B', "", "lat = 91", "400", "lat phải nằm trong khoảng -90 đến 90")]
    public async Task SearchFacilitiesAdvancedAsync_06() => Is(await S.SearchFacilitiesAdvancedAsync(new() { Lat = 91, Lng = 100 }), 400);

    [Fact, UT("SearchFacilitiesAdvancedAsync", 'B', "", "radiusKm = 101", "400", "Bán kính phải lớn hơn 0 và không quá 100 km")]
    public async Task SearchFacilitiesAdvancedAsync_07() => Is(await S.SearchFacilitiesAdvancedAsync(new() { Lat = 21, Lng = 105, RadiusKm = 101 }), 400, "Bán kính");

    [Fact, UT("SearchFacilitiesAdvancedAsync", 'A', "", "radiusKm = 5 nhưng không có lat/lng", "400", "Lọc theo bán kính cần truyền vị trí lat/lng")]
    public async Task SearchFacilitiesAdvancedAsync_08() => Is(await S.SearchFacilitiesAdvancedAsync(new() { RadiusKm = 5 }), 400);

    [Fact, UT("SearchFacilitiesAdvancedAsync", 'A', "", "minPrice = 200.000 > maxPrice = 100.000", "400", "minPrice không được lớn hơn maxPrice")]
    public async Task SearchFacilitiesAdvancedAsync_09() => Is(await S.SearchFacilitiesAdvancedAsync(new() { MinPrice = 200_000, MaxPrice = 100_000 }), 400, "minPrice");

    [Fact, UT("SearchFacilitiesAdvancedAsync", 'A', "", "minPrice = -1", "400", "Giá không được âm")]
    public async Task SearchFacilitiesAdvancedAsync_10() => Is(await S.SearchFacilitiesAdvancedAsync(new() { MinPrice = -1 }), 400, "âm");

    [Fact, UT("SearchFacilitiesAdvancedAsync", 'B', "", "minRating = 6", "400", "minRating phải từ 1 đến 5")]
    public async Task SearchFacilitiesAdvancedAsync_11() => Is(await S.SearchFacilitiesAdvancedAsync(new() { MinRating = 6 }), 400, "minRating");

    [Fact, UT("SearchFacilitiesAdvancedAsync", 'A', "", "sortBy = \"cheap\"", "400", "sortBy chỉ nhận: distance, price_asc, price_desc, rating, newest")]
    public async Task SearchFacilitiesAdvancedAsync_12() => Is(await S.SearchFacilitiesAdvancedAsync(new() { SortBy = "cheap" }), 400, "sortBy");

    [Fact, UT("SearchFacilitiesAdvancedAsync", 'A', "", "sortBy = distance, không có lat/lng", "400", "Sắp xếp theo khoảng cách cần truyền vị trí lat/lng")]
    public async Task SearchFacilitiesAdvancedAsync_13() => Is(await S.SearchFacilitiesAdvancedAsync(new() { SortBy = "distance" }), 400, "khoảng cách");

    [Fact, UT("SearchFacilitiesAdvancedAsync", 'A', "", "FromTime = \"25:00\"", "400", "fromTime phải có dạng HH:mm, từ 00:00 đến 23:59")]
    public async Task SearchFacilitiesAdvancedAsync_14() => Is(await S.SearchFacilitiesAdvancedAsync(new() { FromTime = "25:00" }), 400, "fromTime");

    [Fact, UT("SearchFacilitiesAdvancedAsync", 'A', "", "Date = hôm qua", "400", "Ngày tìm sân không được ở quá khứ")]
    public async Task SearchFacilitiesAdvancedAsync_15() => Is(await S.SearchFacilitiesAdvancedAsync(new() { Date = DateTime.UtcNow.AddHours(7).Date.AddDays(-1) }), 400, "quá khứ");

    [Fact, UT("SearchFacilitiesAdvancedAsync", 'A', "", "FromTime 20:00 >= ToTime 18:00", "400", "fromTime phải nhỏ hơn toTime")]
    public async Task SearchFacilitiesAdvancedAsync_16() => Is(await S.SearchFacilitiesAdvancedAsync(new() { FromTime = "20:00", ToTime = "18:00" }), 400, "nhỏ hơn toTime");

    // ---------------- GetLocationsAsync
    [Fact, UT("GetLocationsAsync", 'N', "Có cơ sở công khai ở Hà Nội / Cầu Giấy", "", "200 + danh sách tỉnh / quận có cơ sở")]
    public async Task GetLocationsAsync_01() { await Venue(); var r = await S.GetLocationsAsync(); Is(r, 200); Assert.Contains(r.Data!, x => x.ProvinceCode == "01" && x.Wards.Any(w => w.WardCode == "00004")); }

    // ---------------- GetFacilityReviewsAsync
    async Task<Facility> Reviewed(params int[] stars)
    {
        var (_, f, _, _) = await Venue();
        foreach (var s in stars) { var u = await User(); await Add(new FacilityReview { Id = Guid.NewGuid(), FacilityId = f.Id, UserId = u.Id, Rating = s, Comment = "ok" }); }
        return f;
    }

    [Fact, UT("GetFacilityReviewsAsync", 'N', "Cơ sở có 3 đánh giá (5, 4, 5 sao)", "page 1", "200 + 3 đánh giá, điểm trung bình", "Success")]
    public async Task GetFacilityReviewsAsync_01() { var f = await Reviewed(5, 4, 5); var r = await S.GetFacilityReviewsAsync(f.Id, null, 1, 10); Is(r, 200); Assert.Equal(3, r.Data!.TotalItems); }

    [Fact, UT("GetFacilityReviewsAsync", 'N', "Cơ sở có đánh giá 5 và 4 sao", "rating = 5", "200 + chỉ đánh giá 5 sao", "Success")]
    public async Task GetFacilityReviewsAsync_02() { var f = await Reviewed(5, 4); var r = await S.GetFacilityReviewsAsync(f.Id, 5, 1, 10); Is(r, 200); Assert.Equal(1, r.Data!.TotalItems); }

    [Fact, UT("GetFacilityReviewsAsync", 'B', "Cơ sở có đánh giá", "rating = 0", "400", "Số sao lọc phải từ 1 đến 5")]
    public async Task GetFacilityReviewsAsync_03() { var f = await Reviewed(5); Is(await S.GetFacilityReviewsAsync(f.Id, 0, 1, 10), 400); }

    [Fact, UT("GetFacilityReviewsAsync", 'A', "", "facilityId không tồn tại", "404", "Không tìm thấy cơ sở thể thao")]
    public async Task GetFacilityReviewsAsync_04() => Is(await S.GetFacilityReviewsAsync(Guid.NewGuid(), null, 1, 10), 404);

    [Fact, UT("GetFacilityReviewsAsync", 'B', "Cơ sở chưa có đánh giá", "page 1", "200 + rỗng", "Sân này chưa có đánh giá nào")]
    public async Task GetFacilityReviewsAsync_05() { var f = await Reviewed(); Is(await S.GetFacilityReviewsAsync(f.Id, null, 1, 10), 200, "chưa có đánh giá"); }

    // ---------------- GetFacilityDetailsAsync
    [Fact, UT("GetFacilityDetailsAsync", 'N', "Cơ sở công khai", "id, khách xem", "200 + chi tiết, sân con")]
    public async Task GetFacilityDetailsAsync_01() { var (_, f, _, _) = await Venue(); var r = await S.GetFacilityDetailsAsync(f.Id); Is(r, 200); Assert.Equal(f.Name, r.Data!.Name); }

    [Fact, UT("GetFacilityDetailsAsync", 'A', "Cơ sở chờ duyệt", "id, người xem không phải chủ sân", "404", "Không tìm thấy cơ sở thể thao")]
    public async Task GetFacilityDetailsAsync_02() { var o = await Owner(); var f = await Facility(o, approved: false); Is(await S.GetFacilityDetailsAsync(f.Id, Guid.NewGuid()), 404); }

    [Fact, UT("GetFacilityDetailsAsync", 'N', "Cơ sở chờ duyệt", "id, người xem là chủ sân", "200 (chủ sân vẫn xem được)")]
    public async Task GetFacilityDetailsAsync_03() { var o = await Owner(); var f = await Facility(o, approved: false); Is(await S.GetFacilityDetailsAsync(f.Id, o.Id), 200); }

    [Fact, UT("GetFacilityDetailsAsync", 'N', "Cơ sở bị khóa", "id, isAdmin = true", "200 (Admin xem được)")]
    public async Task GetFacilityDetailsAsync_04() { var o = await Owner(); var f = await Facility(o, locked: true); Is(await S.GetFacilityDetailsAsync(f.Id, null, true), 200); }

    [Fact, UT("GetFacilityDetailsAsync", 'A', "", "id không tồn tại", "404", "Không tìm thấy cơ sở thể thao")]
    public async Task GetFacilityDetailsAsync_05() => Is(await S.GetFacilityDetailsAsync(Guid.NewGuid()), 404);

    // ---------------- CreateFacilityAsync
    [Fact, UT("CreateFacilityAsync", 'N', "Chủ sân đã được duyệt eKYC", "Tên, địa chỉ, tọa độ, giờ mở cửa hợp lệ", "201; cơ sở PENDING", "Tạo cơ sở thành công, cơ sở đang chờ Quản trị viên duyệt")]
    public async Task CreateFacilityAsync_01() { var o = await Owner(); var r = await S.CreateFacilityAsync(o.Id, New()); Is(r, 201); Assert.Equal("PENDING", r.Data!.ApprovalStatus); }

    [Fact, UT("CreateFacilityAsync", 'N', "Chủ sân đã được duyệt eKYC, có tiện ích Wifi", "AmenityIds = [Wifi], 2 ảnh", "201", "Tạo cơ sở thành công, cơ sở đang chờ Quản trị viên duyệt")]
    public async Task CreateFacilityAsync_02()
    {
        var o = await Owner(); var a = await Add(new Amenity { Id = Guid.NewGuid(), Name = Uniq("Wifi ") });
        var req = New(); req.AmenityIds = new() { a.Id }; req.ImageUrls = new() { "https://img/1.jpg", "https://img/2.jpg" };
        Is(await S.CreateFacilityAsync(o.Id, req), 201);
    }

    [Fact, UT("CreateFacilityAsync", 'A', "Chủ sân chưa nộp eKYC", "Dữ liệu hợp lệ", "403", "Vui lòng gửi hồ sơ xác minh danh tính (eKYC) và chờ Quản trị viên duyệt trước khi tạo cơ sở")]
    public async Task CreateFacilityAsync_03() { var o = await Owner(verified: false); Is(await S.CreateFacilityAsync(o.Id, New()), 403, "eKYC"); }

    [Fact, UT("CreateFacilityAsync", 'A', "Hồ sơ eKYC đang chờ duyệt", "Dữ liệu hợp lệ", "403", "Hồ sơ xác minh của bạn đang chờ duyệt, chưa thể tạo cơ sở")]
    public async Task CreateFacilityAsync_04() { var o = await Owner(verified: false); await Verify(o, "PENDING"); Is(await S.CreateFacilityAsync(o.Id, New()), 403, "đang chờ duyệt"); }

    [Fact, UT("CreateFacilityAsync", 'B', "Chủ sân đã xác minh", "Tên 1 ký tự", "400", "Tên cơ sở phải từ 2 đến 200 ký tự")]
    public async Task CreateFacilityAsync_05() { var o = await Owner(); Is(await S.CreateFacilityAsync(o.Id, New("A")), 400, "2 đến 200"); }

    [Fact, UT("CreateFacilityAsync", 'A', "Chủ sân đã xác minh", "StreetAddress rỗng", "400", "Vui lòng nhập số nhà, tên đường")]
    public async Task CreateFacilityAsync_06() { var o = await Owner(); var r = New(); r.StreetAddress = ""; Is(await S.CreateFacilityAsync(o.Id, r), 400, "số nhà"); }

    [Fact, UT("CreateFacilityAsync", 'A', "Chủ sân đã xác minh", "Giờ mở 22:00 >= giờ đóng 06:00", "400", "Giờ mở cửa phải trước giờ đóng cửa")]
    public async Task CreateFacilityAsync_07() { var o = await Owner(); var r = New(); r.OpenTime = TimeSpan.FromHours(22); r.CloseTime = TimeSpan.FromHours(6); Is(await S.CreateFacilityAsync(o.Id, r), 400, "Giờ mở cửa"); }

    [Fact, UT("CreateFacilityAsync", 'B', "Chủ sân đã xác minh", "latitude = 95", "400", "latitude phải nằm trong khoảng -90 đến 90")]
    public async Task CreateFacilityAsync_08() { var o = await Owner(); var r = New(); r.Latitude = 95; Is(await S.CreateFacilityAsync(o.Id, r), 400, "latitude"); }

    [Fact, UT("CreateFacilityAsync", 'A', "Chủ sân đã xác minh", "Phone = \"abc\"", "400", "Số điện thoại không hợp lệ")]
    public async Task CreateFacilityAsync_09() { var o = await Owner(); var r = New(); r.Phone = "abc"; Is(await S.CreateFacilityAsync(o.Id, r), 400, "điện thoại"); }

    [Fact, UT("CreateFacilityAsync", 'A', "Chủ sân đã có cơ sở tên X", "Name = X", "409", "Bạn đã có cơ sở tên \"X\"")]
    public async Task CreateFacilityAsync_10() { var o = await Owner(); var f = await Facility(o); Is(await S.CreateFacilityAsync(o.Id, New(f.Name)), 409); }

    [Fact, UT("CreateFacilityAsync", 'A', "Chủ sân đã xác minh", "AmenityIds chứa id không tồn tại", "400", "Có tiện ích không tồn tại hoặc đã bị xóa")]
    public async Task CreateFacilityAsync_11() { var o = await Owner(); var r = New(); r.AmenityIds = new() { Guid.NewGuid() }; Is(await S.CreateFacilityAsync(o.Id, r), 400, "tiện ích"); }

    [Fact, UT("CreateFacilityAsync", 'B', "Chủ sân đã xác minh", "11 link ảnh", "400", "Mỗi cơ sở tối đa 10 ảnh")]
    public async Task CreateFacilityAsync_12() { var o = await Owner(); var r = New(); r.ImageUrls = Enumerable.Range(0, 11).Select(i => $"https://img/{i}.jpg").ToList(); Is(await S.CreateFacilityAsync(o.Id, r), 400, "10 ảnh"); }

    [Fact, UT("CreateFacilityAsync", 'A', "", "request = null", "400", "Dữ liệu cơ sở không hợp lệ")]
    public async Task CreateFacilityAsync_13() { var o = await Owner(); Is(await S.CreateFacilityAsync(o.Id, null!), 400); }

    [Fact, UT("CreateFacilityAsync", 'B', "Chủ sân đã xác minh", "Mô tả 2001 ký tự", "400", "Mô tả không được vượt quá 2000 ký tự")]
    public async Task CreateFacilityAsync_14() { var o = await Owner(); var r = New(); r.Description = new string('m', 2001); Is(await S.CreateFacilityAsync(o.Id, r), 400, "2000"); }

    // ---------------- UpdateFacilityAsync
    [Fact, UT("UpdateFacilityAsync", 'N', "Chủ sân sở hữu cơ sở", "Đổi tên, mô tả, giờ mở cửa", "200", "Cập nhật cơ sở thành công")]
    public async Task UpdateFacilityAsync_01() { var o = await Owner(); var f = await Facility(o); Is(await S.UpdateFacilityAsync(f.Id, o.Id, new() { Name = Uniq("Tên mới "), Description = "Mô tả", OpenTime = TimeSpan.FromHours(7), CloseTime = TimeSpan.FromHours(21) }), 200, "Cập nhật cơ sở thành công"); }

    [Fact, UT("UpdateFacilityAsync", 'N', "Cơ sở bị Admin từ chối", "Chủ sân sửa thông tin", "200; cơ sở chuyển về PENDING để duyệt lại", "Cập nhật cơ sở thành công, cơ sở đã được gửi lại để Quản trị viên duyệt")]
    public async Task UpdateFacilityAsync_02()
    {
        var o = await Owner(); var f = await Facility(o, approved: false);
        await using (var db = Db()) { var e = await db.Facilities.FindAsync(f.Id); e!.ApprovalStatus = FacilityApprovalStatuses.Rejected; await db.SaveChangesAsync(); }
        Is(await S.UpdateFacilityAsync(f.Id, o.Id, new() { Description = "Đã bổ sung giấy tờ" }), 200, "gửi lại");
    }

    [Fact, UT("UpdateFacilityAsync", 'A', "Cơ sở của chủ sân khác", "ownerId khác", "403", "Bạn không có quyền chỉnh sửa cơ sở này")]
    public async Task UpdateFacilityAsync_03() { var o = await Owner(); var f = await Facility(o); var other = await Owner(); Is(await S.UpdateFacilityAsync(f.Id, other.Id, new() { Description = "x" }), 403); }

    [Fact, UT("UpdateFacilityAsync", 'N', "Cơ sở của chủ sân khác", "isAdmin = true", "200 (Admin được sửa)", "Cập nhật cơ sở thành công")]
    public async Task UpdateFacilityAsync_04() { var o = await Owner(); var f = await Facility(o); var admin = await User("Admin"); Is(await S.UpdateFacilityAsync(f.Id, admin.Id, new() { Description = "x" }, isAdmin: true), 200); }

    [Fact, UT("UpdateFacilityAsync", 'A', "", "facilityId không tồn tại", "404", "Không tìm thấy cơ sở thể thao")]
    public async Task UpdateFacilityAsync_05() { var o = await Owner(); Is(await S.UpdateFacilityAsync(Guid.NewGuid(), o.Id, new() { Description = "x" }), 404); }

    [Fact, UT("UpdateFacilityAsync", 'A', "Chủ sân sở hữu cơ sở", "Status = \"OPEN\"", "400", "Trạng thái cơ sở chỉ nhận: ...")]
    public async Task UpdateFacilityAsync_06() { var o = await Owner(); var f = await Facility(o); Is(await S.UpdateFacilityAsync(f.Id, o.Id, new() { Status = "OPEN" }), 400, "Trạng thái"); }

    [Fact, UT("UpdateFacilityAsync", 'A', "Chủ sân có 2 cơ sở A, B", "Đổi tên B thành tên A", "409", "Chủ sân đã có cơ sở khác tên \"A\"")]
    public async Task UpdateFacilityAsync_07() { var o = await Owner(); var a = await Facility(o); var b = await Facility(o); Is(await S.UpdateFacilityAsync(b.Id, o.Id, new() { Name = a.Name }), 409); }

    [Fact, UT("UpdateFacilityAsync", 'A', "Chủ sân sở hữu cơ sở", "Chỉ truyền OpenTime, thiếu CloseTime", "400", "Vui lòng truyền đủ cả giờ mở cửa và giờ đóng cửa")]
    public async Task UpdateFacilityAsync_08() { var o = await Owner(); var f = await Facility(o); Is(await S.UpdateFacilityAsync(f.Id, o.Id, new() { OpenTime = TimeSpan.FromHours(6) }), 400, "giờ mở cửa và giờ đóng cửa"); }

    [Fact, UT("UpdateFacilityAsync", 'N', "Cơ sở ở Hà Nội (01)", "Chỉ đổi WardCode = 00008 (cùng tỉnh)", "200 + phường mới")]
    public async Task UpdateFacilityAsync_11() { var o = await Owner(); var f = await Facility(o); var r = await S.UpdateFacilityAsync(f.Id, o.Id, new() { WardCode = "00008" }); Is(r, 200); Assert.Equal("00008", r.Data!.WardCode); Assert.NotNull(r.Data.WardName); }

    [Fact, UT("UpdateFacilityAsync", 'A', "Cơ sở ở Hà Nội (01)", "Chỉ đổi WardCode = 26734 (thuộc TP.HCM)", "400", "Mã phường/xã không thuộc tỉnh/thành phố")]
    public async Task UpdateFacilityAsync_12() { var o = await Owner(); var f = await Facility(o); Is(await S.UpdateFacilityAsync(f.Id, o.Id, new() { WardCode = "26734" }), 400, "không thuộc"); }

    [Fact, UT("UpdateFacilityAsync", 'A', "", "request = null", "400", "Dữ liệu cập nhật không hợp lệ")]
    public async Task UpdateFacilityAsync_09() { var o = await Owner(); var f = await Facility(o); Is(await S.UpdateFacilityAsync(f.Id, o.Id, null!), 400); }

    // ---------------- GetMyFacilitiesAsync
    [Fact, UT("GetMyFacilitiesAsync", 'N', "Chủ sân có 2 cơ sở", "ownerId", "200 + 2 cơ sở", "Success")]
    public async Task GetMyFacilitiesAsync_01() { var o = await Owner(); await Facility(o); await Facility(o, approved: false); var r = await S.GetMyFacilitiesAsync(o.Id); Is(r, 200); Assert.Equal(2, r.Data!.Count()); }

    [Fact, UT("GetMyFacilitiesAsync", 'B', "Chủ sân chưa có cơ sở", "ownerId", "200 + rỗng", "Bạn chưa có cơ sở nào")]
    public async Task GetMyFacilitiesAsync_02() { var o = await Owner(); Is(await S.GetMyFacilitiesAsync(o.Id), 200, "chưa có cơ sở"); }

    // ---------------- GetFacilityBookingsAsync
    async Task<(Account owner, Facility f)> WithBooking()
    {
        var (o, f, c, _) = await Venue();
        var p = await User(balance: 500_000);
        var slot = await Slot(c, Hour(30));
        Is(await Svc<IBookingService>().CreateBookingAsync(p.Id, new() { CourtSlotId = slot.Id }), 201);
        return (o, f);
    }

    [Fact, UT("GetFacilityBookingsAsync", 'N', "Cơ sở có 1 đơn đã thanh toán", "Không lọc", "200 + 1 đơn", "Success")]
    public async Task GetFacilityBookingsAsync_01() { var (o, f) = await WithBooking(); var r = await S.GetFacilityBookingsAsync(f.Id, o.Id, null, null); Is(r, 200); Assert.Single(r.Data!); }

    [Fact, UT("GetFacilityBookingsAsync", 'N', "Cơ sở có 1 đơn PAID", "status = PAID", "200 + 1 đơn", "Success")]
    public async Task GetFacilityBookingsAsync_02() { var (o, f) = await WithBooking(); Assert.Single((await S.GetFacilityBookingsAsync(f.Id, o.Id, null, "PAID")).Data!); }

    [Fact, UT("GetFacilityBookingsAsync", 'A', "Cơ sở có đơn", "status = \"DONE\"", "400", "Trạng thái đơn chỉ nhận: ...")]
    public async Task GetFacilityBookingsAsync_03() { var (o, f) = await WithBooking(); Is(await S.GetFacilityBookingsAsync(f.Id, o.Id, null, "DONE"), 400); }

    [Fact, UT("GetFacilityBookingsAsync", 'A', "Cơ sở của chủ sân khác", "ownerId khác", "403", "Bạn không có quyền quản lý cơ sở này")]
    public async Task GetFacilityBookingsAsync_04() { var (_, f) = await WithBooking(); var other = await Owner(); Is(await S.GetFacilityBookingsAsync(f.Id, other.Id, null, null), 403); }

    [Fact, UT("GetFacilityBookingsAsync", 'A', "", "facilityId không tồn tại", "404", "Không tìm thấy cơ sở thể thao")]
    public async Task GetFacilityBookingsAsync_05() { var o = await Owner(); Is(await S.GetFacilityBookingsAsync(Guid.NewGuid(), o.Id, null, null), 404); }

    [Fact, UT("GetFacilityBookingsAsync", 'B', "Cơ sở chưa có đơn", "date = hôm nay", "200 + rỗng", "Chưa có lượt đặt sân nào")]
    public async Task GetFacilityBookingsAsync_06() { var (o, f, _, _) = await Venue(); Is(await S.GetFacilityBookingsAsync(f.Id, o.Id, DateTime.Today, null), 200, "Chưa có lượt"); }

    // ---------------- CloseFacilityAsync
    [Fact, UT("CloseFacilityAsync", 'N', "Cơ sở không có đơn sắp tới, không có giải đấu", "facilityId", "200; cơ sở chuyển INACTIVE", "Đã đóng cơ sở")]
    public async Task CloseFacilityAsync_01() { var (o, f, _, _) = await Venue(); Is(await S.CloseFacilityAsync(f.Id, o.Id), 200); }

    [Fact, UT("CloseFacilityAsync", 'A', "Cơ sở có 1 đơn sắp tới", "facilityId", "400", "Cơ sở đang có 1 đơn đặt sắp tới.")]
    public async Task CloseFacilityAsync_02() { var (o, f) = await WithBooking(); Is(await S.CloseFacilityAsync(f.Id, o.Id), 400, "đơn đặt sắp tới"); }

    [Fact, UT("CloseFacilityAsync", 'A', "Cơ sở của chủ sân khác", "ownerId khác", "403", "Bạn không có quyền quản lý cơ sở này")]
    public async Task CloseFacilityAsync_03() { var (_, f, _, _) = await Venue(); var other = await Owner(); Is(await S.CloseFacilityAsync(f.Id, other.Id), 403); }

    [Fact, UT("CloseFacilityAsync", 'A', "", "facilityId không tồn tại", "404", "Không tìm thấy cơ sở thể thao")]
    public async Task CloseFacilityAsync_04() { var o = await Owner(); Is(await S.CloseFacilityAsync(Guid.NewGuid(), o.Id), 404); }

    // ---------------- UploadImagesAsync / DeleteImageAsync / SetThumbnailAsync
    static UploadFileRequest File(long len = 1024, string type = "image/jpeg") => new(new MemoryStream(new byte[Math.Max(1, Math.Min(len, 10))]), "a.jpg", type, len);

    [Fact, UT("UploadImagesAsync", 'N', "Cơ sở chưa có ảnh", "2 ảnh JPEG", "201 + 2 ảnh, ảnh đầu là thumbnail", "Đã tải lên 2 ảnh")]
    public async Task UploadImagesAsync_01() { var (o, f, _, _) = await Venue(); var r = await S.UploadImagesAsync(f.Id, o.Id, new() { File(), File() }); Is(r, 201, "2 ảnh"); Assert.Contains(r.Data!, i => i.IsThumbnail); }

    [Fact, UT("UploadImagesAsync", 'A', "", "Danh sách rỗng", "400", "Vui lòng chọn ít nhất 1 ảnh")]
    public async Task UploadImagesAsync_02() { var (o, f, _, _) = await Venue(); Is(await S.UploadImagesAsync(f.Id, o.Id, new()), 400); }

    [Fact, UT("UploadImagesAsync", 'B', "", "Ảnh 5MB + 1 byte", "400", "Ảnh \"a.jpg\" vượt quá 5MB")]
    public async Task UploadImagesAsync_03() { var (o, f, _, _) = await Venue(); Is(await S.UploadImagesAsync(f.Id, o.Id, new() { File(5 * 1024 * 1024 + 1) }), 400, "5MB"); }

    [Fact, UT("UploadImagesAsync", 'A', "", "contentType = text/plain", "400", "Chỉ hỗ trợ ảnh định dạng JPG, PNG hoặc WEBP")]
    public async Task UploadImagesAsync_04() { var (o, f, _, _) = await Venue(); Is(await S.UploadImagesAsync(f.Id, o.Id, new() { File(type: "text/plain") }), 400); }

    [Fact, UT("UploadImagesAsync", 'B', "Cơ sở đã có 10 ảnh", "Thêm 1 ảnh", "400", "Mỗi cơ sở tối đa 10 ảnh (hiện có 10 ảnh)")]
    public async Task UploadImagesAsync_05()
    {
        var (o, f, _, _) = await Venue();
        Is(await S.UploadImagesAsync(f.Id, o.Id, Enumerable.Range(0, 10).Select(_ => File()).ToList()), 201);
        Is(await S.UploadImagesAsync(f.Id, o.Id, new() { File() }), 400, "tối đa 10");
    }

    [Fact, UT("UploadImagesAsync", 'A', "Cơ sở của chủ sân khác", "1 ảnh", "403", "Bạn không có quyền quản lý cơ sở này")]
    public async Task UploadImagesAsync_06() { var (_, f, _, _) = await Venue(); var other = await Owner(); Is(await S.UploadImagesAsync(f.Id, other.Id, new() { File() }), 403); }

    [Fact, UT("UploadImagesAsync", 'A', "Dịch vụ lưu ảnh lỗi", "1 ảnh", "500", "Tải ảnh lên thất bại, vui lòng thử lại sau")]
    public async Task UploadImagesAsync_07() { var (o, f, _, _) = await Venue(); Fakes.Storage.Fail = true; try { Is(await S.UploadImagesAsync(f.Id, o.Id, new() { File() }), 500); } finally { Fakes.Storage.Fail = false; } }

    [Fact, UT("DeleteImageAsync", 'N', "Cơ sở có 2 ảnh, ảnh đầu là thumbnail", "Xóa ảnh thumbnail", "200; ảnh còn lại thành thumbnail")]
    public async Task DeleteImageAsync_01()
    {
        var (o, f, _, _) = await Venue();
        var imgs = (await S.UploadImagesAsync(f.Id, o.Id, new() { File(), File() })).Data!;
        var r = await S.DeleteImageAsync(f.Id, o.Id, imgs.First(i => i.IsThumbnail).Id);
        Is(r, 200); Assert.Single(r.Data!); Assert.True(r.Data![0].IsThumbnail);
    }

    [Fact, UT("DeleteImageAsync", 'A', "Cơ sở có ảnh", "imageId không thuộc cơ sở", "404", "Không tìm thấy ảnh của cơ sở")]
    public async Task DeleteImageAsync_02() { var (o, f, _, _) = await Venue(); Is(await S.DeleteImageAsync(f.Id, o.Id, Guid.NewGuid()), 404); }

    [Fact, UT("DeleteImageAsync", 'A', "Cơ sở của chủ sân khác", "imageId", "403", "Bạn không có quyền quản lý cơ sở này")]
    public async Task DeleteImageAsync_03() { var (o, f, _, _) = await Venue(); var img = (await S.UploadImagesAsync(f.Id, o.Id, new() { File() })).Data![0]; var other = await Owner(); Is(await S.DeleteImageAsync(f.Id, other.Id, img.Id), 403); }

    [Fact, UT("SetThumbnailAsync", 'N', "Cơ sở có 2 ảnh", "imageId ảnh thứ 2", "200; ảnh thứ 2 là thumbnail duy nhất")]
    public async Task SetThumbnailAsync_01()
    {
        var (o, f, _, _) = await Venue();
        var imgs = (await S.UploadImagesAsync(f.Id, o.Id, new() { File(), File() })).Data!;
        var second = imgs.First(i => !i.IsThumbnail);
        var r = await S.SetThumbnailAsync(f.Id, o.Id, second.Id);
        Is(r, 200); Assert.Single(r.Data!, i => i.IsThumbnail); Assert.True(r.Data!.First(i => i.Id == second.Id).IsThumbnail);
    }

    [Fact, UT("SetThumbnailAsync", 'A', "Cơ sở có ảnh", "imageId không tồn tại", "404", "Không tìm thấy ảnh của cơ sở")]
    public async Task SetThumbnailAsync_02() { var (o, f, _, _) = await Venue(); Is(await S.SetThumbnailAsync(f.Id, o.Id, Guid.NewGuid()), 404); }

    [Fact, UT("SetThumbnailAsync", 'A', "", "facilityId không tồn tại", "404", "Không tìm thấy cơ sở thể thao")]
    public async Task SetThumbnailAsync_03() { var o = await Owner(); Is(await S.SetThumbnailAsync(Guid.NewGuid(), o.Id, Guid.NewGuid()), 404); }

    // ---------------- UpdateAmenitiesAsync
    [Fact, UT("UpdateAmenitiesAsync", 'N', "Có 2 tiện ích", "AmenityIds = [Wifi, Bãi xe]", "200 + 2 tiện ích của cơ sở")]
    public async Task UpdateAmenitiesAsync_01()
    {
        var (o, f, _, _) = await Venue();
        var a = await Add(new Amenity { Id = Guid.NewGuid(), Name = Uniq("Wifi ") }); var b = await Add(new Amenity { Id = Guid.NewGuid(), Name = Uniq("Xe ") });
        var r = await S.UpdateAmenitiesAsync(f.Id, o.Id, new() { AmenityIds = new() { a.Id, b.Id } });
        Is(r, 200); Assert.Equal(2, r.Data!.Count);
    }

    [Fact, UT("UpdateAmenitiesAsync", 'B', "Cơ sở đang có tiện ích", "AmenityIds rỗng", "200; xóa hết tiện ích")]
    public async Task UpdateAmenitiesAsync_02() { var (o, f, _, _) = await Venue(); var r = await S.UpdateAmenitiesAsync(f.Id, o.Id, new() { AmenityIds = new() }); Is(r, 200); Assert.Empty(r.Data!); }

    [Fact, UT("UpdateAmenitiesAsync", 'A', "", "AmenityIds chứa id không tồn tại", "400", "Có tiện ích không tồn tại hoặc đã bị xóa")]
    public async Task UpdateAmenitiesAsync_03() { var (o, f, _, _) = await Venue(); Is(await S.UpdateAmenitiesAsync(f.Id, o.Id, new() { AmenityIds = new() { Guid.NewGuid() } }), 400); }

    [Fact, UT("UpdateAmenitiesAsync", 'A', "Cơ sở của chủ sân khác", "AmenityIds rỗng", "403", "Bạn không có quyền quản lý cơ sở này")]
    public async Task UpdateAmenitiesAsync_04() { var (_, f, _, _) = await Venue(); var other = await Owner(); Is(await S.UpdateAmenitiesAsync(f.Id, other.Id, new()), 403); }
}

public class ShopServiceTests(DbFixture fx) : TestBase(fx)
{
    IShopService S => Svc<IShopService>();

    async Task<(Account owner, Guid facility, Guid product)> Stocked(int stock = 5)
    {
        var o = await Owner(); var f = await Facility(o);
        var r = await S.CreateProductAsync(o.Id, f.Id, new() { Name = "Nước suối", Price = 10_000, Stock = stock });
        Is(r, 201);
        await using var db = Db(); return (o, f.Id, await db.Products.Where(p => p.FacilityId == f.Id).Select(p => p.Id).FirstAsync());
    }

    async Task<int> StockOf(Guid product) { await using var db = Db(); return (await db.Products.FindAsync(product))!.Stock; }

    [Fact, UT("CreateProductAsync", 'A', "Chủ sân khác", "Thêm sản phẩm vào cơ sở không phải của mình", "403")]
    public async Task CreateProductAsync_notOwner() { var (_, f, _) = await Stocked(); Is(await S.CreateProductAsync((await Owner()).Id, f, new() { Name = "X", Price = 1000, Stock = 1 }), 403); }

    [Fact, UT("CreateProductAsync", 'B', "", "Price = 0", "400", "Giá phải lớn hơn 0 ...")]
    public async Task CreateProductAsync_badPrice() { var o = await Owner(); var f = await Facility(o); Is(await S.CreateProductAsync(o.Id, f.Id, new() { Name = "X", Price = 0, Stock = 1 }), 400, "Giá"); }

    [Fact, UT("CreateOrderAsync", 'N', "Sản phẩm 10.000đ, tồn 5", "Đặt 2", "201; tổng 20.000đ, tồn còn 3, ví không đổi")]
    public async Task CreateOrderAsync_01()
    {
        var (_, _, p) = await Stocked(); var u = await User(balance: 100_000);
        Is(await S.CreateOrderAsync(u.Id, new() { ProductId = p, Quantity = 2 }), 201, "20,000");
        Assert.Equal(3, await StockOf(p)); Assert.Equal(new[] { 100_000m, 0m }, await WalletOf(u.Id));
    }

    [Fact, UT("CreateOrderAsync", 'B', "Tồn 1", "Đặt 2", "400", "Sản phẩm không đủ số lượng.")]
    public async Task CreateOrderAsync_noStock() { var (_, _, p) = await Stocked(1); Is(await S.CreateOrderAsync((await User()).Id, new() { ProductId = p, Quantity = 2 }), 400, "không đủ"); }

    [Fact, UT("CancelMyOrderAsync", 'N', "Đơn 2 sản phẩm đang chờ", "Người đặt hủy", "200; tồn kho trả lại 5")]
    public async Task CancelMyOrderAsync_01()
    {
        var (_, _, p) = await Stocked(); var u = await User();
        Is(await S.CreateOrderAsync(u.Id, new() { ProductId = p, Quantity = 2 }), 201);
        Guid id; await using (var db = Db()) id = await db.ProductOrders.Where(o => o.UserId == u.Id).Select(o => o.Id).FirstAsync();
        Is(await S.CancelMyOrderAsync(u.Id, id), 200); Assert.Equal(5, await StockOf(p));
    }

    [Fact, UT("UpdateOrderStatusAsync", 'N', "Đơn đang chờ", "READY rồi PICKED_UP", "200; đơn PICKED_UP")]
    public async Task UpdateOrderStatusAsync_01()
    {
        var (o, _, p) = await Stocked(); var u = await User(); await S.CreateOrderAsync(u.Id, new() { ProductId = p, Quantity = 1 });
        Guid id; await using (var db = Db()) id = await db.ProductOrders.Where(x => x.UserId == u.Id).Select(x => x.Id).FirstAsync();
        Is(await S.UpdateOrderStatusAsync(o.Id, id, new() { Status = "READY" }), 200);
        Is(await S.UpdateOrderStatusAsync(o.Id, id, new() { Status = "PICKED_UP" }), 200);
        Is(await S.UpdateOrderStatusAsync(o.Id, id, new() { Status = "CANCELLED" }), 400, "Không chuyển được");
    }
}
