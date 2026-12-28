using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Bookings;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.MasterData;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using Xunit;

namespace SportNexus.ServiceTests;

public class MasterDataServiceTests(DbFixture fx) : TestBase(fx)
{
    IMasterDataService S => Svc<IMasterDataService>();

    [Fact, UT("GetAllSportCategoriesAsync", 'N', "Có môn thể thao đang dùng", "", "200 + danh sách môn (có môn vừa tạo)", "Success")]
    public async Task GetAllSportCategoriesAsync_01() { var s = await Sport(); var r = await S.GetAllSportCategoriesAsync(); Is(r, 200); Assert.Contains(r.Data!, x => x.Id == s.Id); }

    [Fact, UT("GetAllSportCategoriesAsync", 'N', "Có môn thể thao đã bị xóa", "", "200, không chứa môn đã xóa", "Success")]
    public async Task GetAllSportCategoriesAsync_02()
    {
        var s = await Sport();
        await using (var db = Db()) { var e = await db.SportCategories.FindAsync(s.Id); e!.IsDeleted = true; await db.SaveChangesAsync(); }
        Assert.DoesNotContain((await S.GetAllSportCategoriesAsync()).Data!, x => x.Id == s.Id);
    }

    [Fact, UT("GetAllAmenitiesAsync", 'N', "Có tiện ích đang dùng", "", "200 + danh sách tiện ích", "Success")]
    public async Task GetAllAmenitiesAsync_01() { var a = await Add(new Amenity { Id = Guid.NewGuid(), Name = Uniq("Wifi ") }); var r = await S.GetAllAmenitiesAsync(); Is(r, 200); Assert.Contains(r.Data!, x => x.Id == a.Id); }

    [Fact, UT("GetAllAmenitiesAsync", 'N', "Có tiện ích đã bị xóa", "", "200, không chứa tiện ích đã xóa", "Success")]
    public async Task GetAllAmenitiesAsync_02() { var a = await Add(new Amenity { Id = Guid.NewGuid(), Name = Uniq("Old "), IsDeleted = true }); Assert.DoesNotContain((await S.GetAllAmenitiesAsync()).Data!, x => x.Id == a.Id); }
}

public class AdminMasterDataServiceTests(DbFixture fx) : TestBase(fx)
{
    IAdminMasterDataService S => Svc<IAdminMasterDataService>();
    static SportCategoryRequest Sp(string? name = null) => new() { Name = name ?? "Môn " + Guid.NewGuid().ToString("N")[..6], DefaultSlotMinutes = 60, MinTeamSize = 1, MaxTeamSize = 2, ScoringRule = "GENERIC_SETS" };

    [Fact, UT("MergeCourtSlotsToSportLengthAsync", 'N', "Môn ca 120 phút, sân có 5 ca 60 phút sắp tới: 8-9, 9-10 trống, 10-11 đã đặt, 11-12, 12-13 trống", "Chạy gộp", "200; gộp thành 8-10 và 11-13 (giá = tổng), ca 10-11 giữ nguyên; chạy lại không gộp thêm")]
    public async Task MergeCourtSlotsToSportLengthAsync_01()
    {
        var o = await Owner(); var f = await Facility(o); var sport = await Sport(slotMinutes: 120); var c = await Court(f, sport, 50_000);
        var day = SEP490_SPORTNEXUS_BE.Services.Helpers.VietnamTime.StartOfDayUtc(SEP490_SPORTNEXUS_BE.Services.Helpers.VietnamTime.Today.AddDays(3)).AddHours(8);
        var s8 = await Slot(c, day, 60, 50_000); var s9 = await Slot(c, day.AddHours(1), 60, 50_000);
        var s10 = await Slot(c, day.AddHours(2), 60, 50_000, CourtSlotStatus.Booked);
        var s11 = await Slot(c, day.AddHours(3), 60, 60_000); var s12 = await Slot(c, day.AddHours(4), 60, 60_000);
        Is(await S.MergeCourtSlotsToSportLengthAsync(), 200);
        await using (var db = Db())
        {
            var a = await db.CourtSlots.FindAsync(s8.Id); Assert.Equal(day.AddHours(2), a!.EndTime); Assert.Equal(100_000m, a.Price);
            Assert.True((await db.CourtSlots.FindAsync(s9.Id))!.IsDeleted);
            Assert.Equal(day.AddHours(3), (await db.CourtSlots.FindAsync(s10.Id))!.EndTime);
            var b = await db.CourtSlots.FindAsync(s11.Id); Assert.Equal(day.AddHours(5), b!.EndTime); Assert.Equal(120_000m, b.Price);
            Assert.True((await db.CourtSlots.FindAsync(s12.Id))!.IsDeleted);
        }
        Is(await S.MergeCourtSlotsToSportLengthAsync(), 200);
        await using (var db = Db()) Assert.Equal(day.AddHours(2), (await db.CourtSlots.FindAsync(s8.Id))!.EndTime);
    }

    [Fact, UT("GetSportsAsync", 'N', "Có môn đang dùng và môn đã xóa", "includeDeleted = false", "200, chỉ môn đang dùng")]
    public async Task GetSportsAsync_01() { var a = await Sport(); var r = await S.GetSportsAsync(false); Is(r, 200); Assert.Contains(r.Data!, x => x.Id == a.Id); }

    [Fact, UT("GetSportsAsync", 'N', "Có môn đã xóa", "includeDeleted = true", "200, có cả môn đã xóa")]
    public async Task GetSportsAsync_02() { var a = await Sport(); Is(await S.DeleteSportAsync(a.Id), 200); Assert.Contains((await S.GetSportsAsync(true)).Data!, x => x.Id == a.Id); Assert.DoesNotContain((await S.GetSportsAsync(false)).Data!, x => x.Id == a.Id); }

    [Fact, UT("CreateSportAsync", 'N', "Tên môn chưa tồn tại", "Name, ca 60 phút, đội 1-2 người", "201", "Đã thêm môn thể thao")]
    public async Task CreateSportAsync_01() => Is(await S.CreateSportAsync(Sp()), 201);

    [Fact, UT("CreateSportAsync", 'N', "Tên môn chưa tồn tại", "ScoringRule = \"BADMINTON\"", "201", "Đã thêm môn thể thao")]
    public async Task CreateSportAsync_02() { var r = Sp(); r.ScoringRule = "BADMINTON"; Is(await S.CreateSportAsync(r), 201); }

    [Fact, UT("CreateSportAsync", 'A', "", "Name rỗng", "400", "Vui lòng nhập tên môn thể thao")]
    public async Task CreateSportAsync_03() => Is(await S.CreateSportAsync(Sp(" ")), 400);

    [Fact, UT("CreateSportAsync", 'A', "Đã có môn cùng tên", "Name trùng (khác hoa thường)", "409", "Môn \"...\" đã tồn tại")]
    public async Task CreateSportAsync_04() { var s = await Sport(); Is(await S.CreateSportAsync(Sp(s.Name.ToUpper())), 409); }

    [Fact, UT("CreateSportAsync", 'A', "", "ScoringRule = \"CHESS\"", "400", "Luật tính điểm chỉ nhận: ...")]
    public async Task CreateSportAsync_05() { var r = Sp(); r.ScoringRule = "CHESS"; Is(await S.CreateSportAsync(r), 400, "Luật tính điểm"); }

    [Fact, UT("CreateSportAsync", 'B', "", "DefaultSlotMinutes = 29", "400", "Thời lượng ca mặc định phải là bội số 30 phút, từ 30 đến 120 phút")]
    public async Task CreateSportAsync_06() { var r = Sp(); r.DefaultSlotMinutes = 29; Is(await S.CreateSportAsync(r), 400, "từ 30 đến 120"); }

    [Fact, UT("CreateSportAsync", 'B', "", "DefaultSlotMinutes = 150", "400", "Thời lượng ca mặc định phải là bội số 30 phút, từ 30 đến 120 phút")]
    public async Task CreateSportAsync_07() { var r = Sp(); r.DefaultSlotMinutes = 150; Is(await S.CreateSportAsync(r), 400); }

    [Fact, UT("CreateSportAsync", 'B', "", "MaxTeamSize = 51", "400", "Số người tối đa mỗi đội phải từ 1 đến 50")]
    public async Task CreateSportAsync_08() { var r = Sp(); r.MaxTeamSize = 51; Is(await S.CreateSportAsync(r), 400, "tối đa"); }

    [Fact, UT("CreateSportAsync", 'A', "", "MinTeamSize = 5 > MaxTeamSize = 2", "400", "Số người tối thiểu không được lớn hơn số người tối đa mỗi đội")]
    public async Task CreateSportAsync_09() { var r = Sp(); r.MinTeamSize = 5; Is(await S.CreateSportAsync(r), 400, "không được lớn hơn"); }

    [Fact, UT("CreateSportAsync", 'B', "", "MinTeamSize = -1 / 0", "400 / 201 (0 = không giới hạn)", "Số người tối thiểu mỗi đội phải từ 1 đến 50")]
    public async Task CreateSportAsync_10() { var r = Sp(); r.MinTeamSize = -1; Is(await S.CreateSportAsync(r), 400, "tối thiểu"); r.MinTeamSize = 0; var ok = await S.CreateSportAsync(r); Is(ok, 201); Assert.Null(ok.Data!.MinTeamSize); }

    [Fact, UT("UpdateSportAsync", 'N', "Môn tồn tại", "Đổi tên + ca 90 phút", "200", "Đã cập nhật môn thể thao")]
    public async Task UpdateSportAsync_01() { var s = await Sport(); var r = Sp(); r.DefaultSlotMinutes = 90; Is(await S.UpdateSportAsync(s.Id, r), 200); }

    [Fact, UT("UpdateSportAsync", 'A', "", "id không tồn tại", "404", "Không tìm thấy môn thể thao")]
    public async Task UpdateSportAsync_02() => Is(await S.UpdateSportAsync(Guid.NewGuid(), Sp()), 404);

    [Fact, UT("UpdateSportAsync", 'A', "Có môn khác cùng tên", "Name trùng môn khác", "409", "Môn \"...\" đã tồn tại")]
    public async Task UpdateSportAsync_03() { var a = await Sport(); var b = await Sport(); Is(await S.UpdateSportAsync(b.Id, Sp(a.Name)), 409); }

    [Fact, UT("UpdateSportAsync", 'A', "Môn tồn tại", "Name rỗng", "400", "Vui lòng nhập tên môn thể thao")]
    public async Task UpdateSportAsync_04() { var s = await Sport(); Is(await S.UpdateSportAsync(s.Id, Sp("")), 400); }

    [Fact, UT("UpdateSportAsync", 'B', "Môn tồn tại", "DefaultSlotMinutes = 120", "200 (biên trên hợp lệ)", "Đã cập nhật môn thể thao")]
    public async Task UpdateSportAsync_05() { var s = await Sport(); var r = Sp(); r.DefaultSlotMinutes = 120; Is(await S.UpdateSportAsync(s.Id, r), 200); }

    [Fact, UT("DeleteSportAsync", 'N', "Môn không có sân con hay giải đấu dùng", "id", "200", "Đã xóa môn thể thao")]
    public async Task DeleteSportAsync_01() { var s = await Sport(); Is(await S.DeleteSportAsync(s.Id), 200); }

    [Fact, UT("DeleteSportAsync", 'A', "Có sân con đang dùng môn này", "id", "400", "Đang có 1 sân con dùng môn này, không thể xóa")]
    public async Task DeleteSportAsync_02() { var (_, _, _, s) = await Venue(); Is(await S.DeleteSportAsync(s.Id), 400, "sân con"); }

    [Fact, UT("DeleteSportAsync", 'A', "", "id không tồn tại", "404", "Không tìm thấy môn thể thao")]
    public async Task DeleteSportAsync_03() => Is(await S.DeleteSportAsync(Guid.NewGuid()), 404);

    [Fact, UT("RestoreSportAsync", 'N', "Môn đã bị xóa, không trùng tên", "id", "200", "Đã khôi phục môn thể thao")]
    public async Task RestoreSportAsync_01() { var s = await Sport(); await S.DeleteSportAsync(s.Id); Is(await S.RestoreSportAsync(s.Id), 200); }

    [Fact, UT("RestoreSportAsync", 'A', "Môn chưa bị xóa", "id", "404", "Không tìm thấy môn thể thao đã xóa")]
    public async Task RestoreSportAsync_02() { var s = await Sport(); Is(await S.RestoreSportAsync(s.Id), 404); }

    [Fact, UT("RestoreSportAsync", 'A', "Môn đã xóa, đã có môn mới cùng tên", "id", "409", "Đã có môn khác tên \"...\", hãy đổi tên môn đó trước")]
    public async Task RestoreSportAsync_03() { var s = await Sport(); await S.DeleteSportAsync(s.Id); Is(await S.CreateSportAsync(Sp(s.Name)), 201); Is(await S.RestoreSportAsync(s.Id), 409); }

    [Fact, UT("GetAmenitiesAsync", 'N', "Có tiện ích", "includeDeleted = false", "200 + danh sách tiện ích")]
    public async Task GetAmenitiesAsync_01() { var a = await S.CreateAmenityAsync(new() { Name = Uniq("Wifi ") }); Assert.Contains((await S.GetAmenitiesAsync(false)).Data!, x => x.Id == a.Data!.Id); }

    [Fact, UT("GetAmenitiesAsync", 'N', "Có tiện ích đã xóa", "includeDeleted = true", "200, có cả tiện ích đã xóa")]
    public async Task GetAmenitiesAsync_02() { var a = await S.CreateAmenityAsync(new() { Name = Uniq("Old ") }); await S.DeleteAmenityAsync(a.Data!.Id); Assert.Contains((await S.GetAmenitiesAsync(true)).Data!, x => x.Id == a.Data.Id); }

    [Fact, UT("CreateAmenityAsync", 'N', "Tên chưa tồn tại", "Name = \"Bãi giữ xe\", IconCode = \"parking\"", "201", "Đã thêm tiện ích")]
    public async Task CreateAmenityAsync_01() => Is(await S.CreateAmenityAsync(new() { Name = Uniq("Bãi giữ xe "), IconCode = "parking" }), 201);

    [Fact, UT("CreateAmenityAsync", 'A', "", "Name rỗng", "400", "Vui lòng nhập tên tiện ích")]
    public async Task CreateAmenityAsync_02() => Is(await S.CreateAmenityAsync(new() { Name = "" }), 400);

    [Fact, UT("CreateAmenityAsync", 'A', "Đã có tiện ích cùng tên", "Name trùng", "409", "Tiện ích \"...\" đã tồn tại")]
    public async Task CreateAmenityAsync_03() { var n = Uniq("Wifi "); await S.CreateAmenityAsync(new() { Name = n }); Is(await S.CreateAmenityAsync(new() { Name = n }), 409); }

    [Fact, UT("UpdateAmenityAsync", 'N', "Tiện ích tồn tại", "Tên mới", "200", "Đã cập nhật tiện ích")]
    public async Task UpdateAmenityAsync_01() { var a = await S.CreateAmenityAsync(new() { Name = Uniq("A ") }); Is(await S.UpdateAmenityAsync(a.Data!.Id, new() { Name = Uniq("B ") }), 200); }

    [Fact, UT("UpdateAmenityAsync", 'A', "", "id không tồn tại", "404", "Không tìm thấy tiện ích")]
    public async Task UpdateAmenityAsync_02() => Is(await S.UpdateAmenityAsync(Guid.NewGuid(), new() { Name = "X" }), 404);

    [Fact, UT("UpdateAmenityAsync", 'A', "Có tiện ích khác cùng tên", "Name trùng", "409", "Tiện ích \"...\" đã tồn tại")]
    public async Task UpdateAmenityAsync_03() { var n = Uniq("A "); await S.CreateAmenityAsync(new() { Name = n }); var b = await S.CreateAmenityAsync(new() { Name = Uniq("B ") }); Is(await S.UpdateAmenityAsync(b.Data!.Id, new() { Name = n }), 409); }

    [Fact, UT("UpdateAmenityAsync", 'A', "Tiện ích tồn tại", "Name rỗng", "400", "Vui lòng nhập tên tiện ích")]
    public async Task UpdateAmenityAsync_04() { var a = await S.CreateAmenityAsync(new() { Name = Uniq("A ") }); Is(await S.UpdateAmenityAsync(a.Data!.Id, new() { Name = " " }), 400); }

    [Fact, UT("DeleteAmenityAsync", 'N', "Tiện ích tồn tại", "id", "200", "Đã xóa tiện ích")]
    public async Task DeleteAmenityAsync_01() { var a = await S.CreateAmenityAsync(new() { Name = Uniq("A ") }); Is(await S.DeleteAmenityAsync(a.Data!.Id), 200); }

    [Fact, UT("DeleteAmenityAsync", 'A', "", "id không tồn tại", "404", "Không tìm thấy tiện ích")]
    public async Task DeleteAmenityAsync_02() => Is(await S.DeleteAmenityAsync(Guid.NewGuid()), 404);

    [Fact, UT("RestoreAmenityAsync", 'N', "Tiện ích đã xóa", "id", "200", "Đã khôi phục tiện ích")]
    public async Task RestoreAmenityAsync_01() { var a = await S.CreateAmenityAsync(new() { Name = Uniq("A ") }); await S.DeleteAmenityAsync(a.Data!.Id); Is(await S.RestoreAmenityAsync(a.Data.Id), 200); }

    [Fact, UT("RestoreAmenityAsync", 'A', "Tiện ích chưa bị xóa", "id", "404", "Không tìm thấy tiện ích đã xóa")]
    public async Task RestoreAmenityAsync_02() { var a = await S.CreateAmenityAsync(new() { Name = Uniq("A ") }); Is(await S.RestoreAmenityAsync(a.Data!.Id), 404); }

    [Fact, UT("RestoreAmenityAsync", 'A', "Đã có tiện ích mới cùng tên", "id tiện ích đã xóa", "409", "Đã có tiện ích khác tên \"...\"")]
    public async Task RestoreAmenityAsync_03() { var n = Uniq("A "); var a = await S.CreateAmenityAsync(new() { Name = n }); await S.DeleteAmenityAsync(a.Data!.Id); await S.CreateAmenityAsync(new() { Name = n }); Is(await S.RestoreAmenityAsync(a.Data.Id), 409); }
}

public class AdminFacilityServiceTests(DbFixture fx) : TestBase(fx)
{
    IAdminFacilityService S => Svc<IAdminFacilityService>();

    [Fact, UT("GetFacilitiesAsync", 'N', "Có cơ sở của chủ sân X", "OwnerId = X", "200 + danh sách cơ sở của X", "Success")]
    public async Task GetFacilitiesAsync_01() { var o = await Owner(); var f = await Facility(o); var r = await S.GetFacilitiesAsync(new() { OwnerId = o.Id }); Is(r, 200); Assert.Single(r.Data!.Items); }

    [Fact, UT("GetFacilitiesAsync", 'N', "Có cơ sở chờ duyệt", "ApprovalStatus = PENDING", "200 + chỉ cơ sở PENDING", "Success")]
    public async Task GetFacilitiesAsync_02() { var o = await Owner(); await Facility(o, approved: false); var r = await S.GetFacilitiesAsync(new() { ApprovalStatus = "PENDING", OwnerId = o.Id }); Is(r, 200); Assert.All(r.Data!.Items, x => Assert.Equal("PENDING", x.ApprovalStatus)); }

    [Fact, UT("GetFacilitiesAsync", 'N', "Có cơ sở tên chứa từ khóa", "Keyword = tên cơ sở, SortBy = name", "200 + cơ sở phù hợp", "Success")]
    public async Task GetFacilitiesAsync_03() { var o = await Owner(); var f = await Facility(o); var r = await S.GetFacilitiesAsync(new() { Keyword = f.Name, SortBy = "name" }); Is(r, 200); Assert.Contains(r.Data!.Items, x => x.Id == f.Id); }

    [Fact, UT("GetFacilitiesAsync", 'A', "", "Status = \"OPEN\"", "400", "status chỉ nhận: ...")]
    public async Task GetFacilitiesAsync_04() => Is(await S.GetFacilitiesAsync(new() { Status = "OPEN" }), 400, "status");

    [Fact, UT("GetFacilitiesAsync", 'A', "", "ApprovalStatus = \"OK\"", "400", "approvalStatus chỉ nhận: ...")]
    public async Task GetFacilitiesAsync_05() => Is(await S.GetFacilitiesAsync(new() { ApprovalStatus = "OK" }), 400, "approvalStatus");

    [Fact, UT("GetFacilitiesAsync", 'A', "", "SortBy = \"price\"", "400", "sortBy chỉ nhận: newest, oldest, name, rating, bookings")]
    public async Task GetFacilitiesAsync_06() => Is(await S.GetFacilitiesAsync(new() { SortBy = "price" }), 400, "sortBy");

    [Fact, UT("GetFacilitiesAsync", 'B', "Chủ sân không có cơ sở nào", "OwnerId = chủ sân đó", "200, danh sách rỗng", "Không có cơ sở nào phù hợp")]
    public async Task GetFacilitiesAsync_07() { var o = await Owner(); var r = await S.GetFacilitiesAsync(new() { OwnerId = o.Id }); Is(r, 200, "Không có cơ sở"); Assert.Empty(r.Data!.Items); }

    [Fact, UT("GetFacilityDetailAsync", 'N', "Cơ sở tồn tại", "facilityId", "200 + chi tiết (chủ sân, sân con, thống kê)")]
    public async Task GetFacilityDetailAsync_01() { var (_, f, _, _) = await Venue(); Is(await S.GetFacilityDetailAsync(f.Id), 200); }

    [Fact, UT("GetFacilityDetailAsync", 'A', "", "facilityId không tồn tại", "404", "Không tìm thấy cơ sở thể thao")]
    public async Task GetFacilityDetailAsync_02() => Is(await S.GetFacilityDetailAsync(Guid.NewGuid()), 404);

    [Fact, UT("GetStatisticsAsync", 'N', "Có cơ sở chờ duyệt và cơ sở bị khóa", "", "200 + số lượng theo trạng thái")]
    public async Task GetStatisticsAsync_01() { var o = await Owner(); await Facility(o, approved: false); await Facility(o, locked: true); var r = await S.GetStatisticsAsync(); Is(r, 200); Assert.True(r.Data!.PendingApproval >= 1); }

    [Fact, UT("ApproveAsync", 'N', "Cơ sở PENDING", "facilityId", "200; cơ sở thành APPROVED, gửi thông báo chủ sân", "Đã duyệt cơ sở")]
    public async Task ApproveAsync_01() { var a = await User("Admin"); var o = await Owner(); var f = await Facility(o, approved: false); Is(await S.ApproveAsync(a.Id, f.Id), 200); }

    [Fact, UT("ApproveAsync", 'A', "Cơ sở đã APPROVED", "facilityId", "400", "Cơ sở đã được duyệt trước đó")]
    public async Task ApproveAsync_02() { var a = await User("Admin"); var (_, f, _, _) = await Venue(); Is(await S.ApproveAsync(a.Id, f.Id), 400, "đã được duyệt"); }

    [Fact, UT("ApproveAsync", 'A', "", "facilityId không tồn tại", "404", "Không tìm thấy cơ sở thể thao")]
    public async Task ApproveAsync_03() { var a = await User("Admin"); Is(await S.ApproveAsync(a.Id, Guid.NewGuid()), 404); }

    [Fact, UT("ApproveAsync", 'A', "Cơ sở đã bị từ chối, chủ sân chưa sửa", "facilityId", "400 (chờ chủ sân sửa, cơ sở tự về PENDING)", "Cơ sở đã bị từ chối, chờ chủ sân chỉnh sửa và gửi duyệt lại")]
    public async Task ApproveAsync_04() { var a = await User("Admin"); var o = await Owner(); var f = await Facility(o, approved: false); Is(await S.RejectAsync(a.Id, f.Id, new() { Reason = "Thiếu ảnh" }), 200); Is(await S.ApproveAsync(a.Id, f.Id), 400, "đã bị từ chối"); }

    [Fact, UT("RejectAsync", 'N', "Cơ sở PENDING", "Reason = \"Thiếu giấy phép\"", "200; cơ sở thành REJECTED", "Đã từ chối cơ sở")]
    public async Task RejectAsync_01() { var a = await User("Admin"); var o = await Owner(); var f = await Facility(o, approved: false); Is(await S.RejectAsync(a.Id, f.Id, new() { Reason = "Thiếu giấy phép" }), 200); }

    [Fact, UT("RejectAsync", 'A', "Cơ sở PENDING", "Reason rỗng", "400", "Vui lòng nhập lý do từ chối")]
    public async Task RejectAsync_02() { var a = await User("Admin"); var o = await Owner(); var f = await Facility(o, approved: false); Is(await S.RejectAsync(a.Id, f.Id, new() { Reason = "" }), 400); }

    [Fact, UT("RejectAsync", 'A', "Cơ sở đã APPROVED", "Reason hợp lệ", "400", "Cơ sở đã được duyệt, không thể từ chối")]
    public async Task RejectAsync_03() { var a = await User("Admin"); var (_, f, _, _) = await Venue(); Is(await S.RejectAsync(a.Id, f.Id, new() { Reason = "x" }), 400); }

    [Fact, UT("RejectAsync", 'A', "", "facilityId không tồn tại", "404", "Không tìm thấy cơ sở thể thao")]
    public async Task RejectAsync_04() { var a = await User("Admin"); Is(await S.RejectAsync(a.Id, Guid.NewGuid(), new() { Reason = "x" }), 404); }

    [Fact, UT("LockAsync", 'N', "Cơ sở đang mở, không có đơn sắp tới", "Reason = \"Vi phạm\"", "200; cơ sở bị khóa", "Đã khóa cơ sở")]
    public async Task LockAsync_01() { var a = await User("Admin"); var (_, f, _, _) = await Venue(); Is(await S.LockAsync(a.Id, f.Id, new() { Reason = "Vi phạm" }), 200, "khóa"); }

    [Fact, UT("LockAsync", 'N', "Cơ sở có 1 đơn sắp tới đã thanh toán", "CancelUpcomingBookings = true", "200; đơn bị hủy và hoàn tiền", "Đã khóa cơ sở, hủy và hoàn tiền 1 đơn sắp tới")]
    public async Task LockAsync_02()
    {
        var a = await User("Admin"); var (_, f, c, _) = await Venue();
        var p = await User(balance: 200_000);
        var slot = await Slot(c, Hour(48));
        Is(await Svc<IBookingService>().CreateBookingAsync(p.Id, new() { CourtSlotId = slot.Id }), 201);
        Is(await S.LockAsync(a.Id, f.Id, new() { Reason = "Vi phạm", CancelUpcomingBookings = true }), 200, "hủy và hoàn tiền 1");
        Assert.Equal(200_000, (await WalletOf(p.Id))[0]);
    }

    [Fact, UT("LockAsync", 'N', "Cơ sở có 1 đơn sắp tới", "CancelUpcomingBookings = false", "200; đơn giữ nguyên", "Còn 1 đơn sắp tới vẫn giữ nguyên")]
    public async Task LockAsync_03()
    {
        var a = await User("Admin"); var (_, f, c, _) = await Venue();
        var p = await User(balance: 200_000);
        var slot = await Slot(c, Hour(48));
        Is(await Svc<IBookingService>().CreateBookingAsync(p.Id, new() { CourtSlotId = slot.Id }), 201);
        Is(await S.LockAsync(a.Id, f.Id, new() { Reason = "Vi phạm" }), 200, "giữ nguyên");
    }

    [Fact, UT("LockAsync", 'A', "Cơ sở đang mở", "Reason rỗng", "400", "Vui lòng nhập lý do khóa cơ sở")]
    public async Task LockAsync_04() { var a = await User("Admin"); var (_, f, _, _) = await Venue(); Is(await S.LockAsync(a.Id, f.Id, new() { Reason = " " }), 400); }

    [Fact, UT("LockAsync", 'A', "Cơ sở đang bị khóa", "Reason hợp lệ", "400", "Cơ sở đang bị khóa")]
    public async Task LockAsync_05() { var a = await User("Admin"); var o = await Owner(); var f = await Facility(o, locked: true); Is(await S.LockAsync(a.Id, f.Id, new() { Reason = "x" }), 400, "đang bị khóa"); }

    [Fact, UT("LockAsync", 'A', "", "facilityId không tồn tại", "404", "Không tìm thấy cơ sở thể thao")]
    public async Task LockAsync_06() { var a = await User("Admin"); Is(await S.LockAsync(a.Id, Guid.NewGuid(), new() { Reason = "x" }), 404); }

    [Fact, UT("UnlockAsync", 'N', "Cơ sở đang bị khóa", "facilityId", "200; cơ sở mở lại", "Đã mở khóa cơ sở")]
    public async Task UnlockAsync_01() { var a = await User("Admin"); var o = await Owner(); var f = await Facility(o, locked: true); Is(await S.UnlockAsync(a.Id, f.Id), 200); }

    [Fact, UT("UnlockAsync", 'A', "Cơ sở không bị khóa", "facilityId", "400", "Cơ sở không bị khóa")]
    public async Task UnlockAsync_02() { var a = await User("Admin"); var (_, f, _, _) = await Venue(); Is(await S.UnlockAsync(a.Id, f.Id), 400, "không bị khóa"); }

    [Fact, UT("UnlockAsync", 'A', "", "facilityId không tồn tại", "404", "Không tìm thấy cơ sở thể thao")]
    public async Task UnlockAsync_03() { var a = await User("Admin"); Is(await S.UnlockAsync(a.Id, Guid.NewGuid()), 404); }
}
