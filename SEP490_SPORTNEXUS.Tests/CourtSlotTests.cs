using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using Xunit;

namespace SportNexus.ServiceTests;

public class CourtServiceTests(DbFixture fx) : TestBase(fx)
{
    ICourtService S => Svc<ICourtService>();

    [Fact, UT("GetCourtsByFacilityAsync", 'N', "Cơ sở có 2 sân con", "facilityId", "200 + 2 sân con")]
    public async Task GetCourtsByFacilityAsync_01() { var (_, f, _, s) = await Venue(); await Court(f, s); var r = await S.GetCourtsByFacilityAsync(f.Id); Is(r, 200); Assert.Equal(2, r.Data!.Count()); }

    [Fact, UT("GetCourtsByFacilityAsync", 'A', "", "facilityId không tồn tại", "404", "Không tìm thấy cơ sở thể thao")]
    public async Task GetCourtsByFacilityAsync_02() => Is(await S.GetCourtsByFacilityAsync(Guid.NewGuid()), 404);

    [Fact, UT("GetCourtsByFacilityAsync", 'B', "Cơ sở chưa có sân con", "facilityId", "200 + rỗng")]
    public async Task GetCourtsByFacilityAsync_03() { var o = await Owner(); var f = await Facility(o); var r = await S.GetCourtsByFacilityAsync(f.Id); Is(r, 200); Assert.Empty(r.Data!); }

    [Fact, UT("GetCourtDetailAsync", 'N', "Sân con thuộc cơ sở", "facilityId, courtId", "200 + chi tiết sân con, giá ca sắp tới")]
    public async Task GetCourtDetailAsync_01() { var (_, f, c, _) = await Venue(); await Slot(c, Hour(5)); var r = await S.GetCourtDetailAsync(f.Id, c.Id); Is(r, 200); Assert.Equal(c.Name, r.Data!.Name); }

    [Fact, UT("GetCourtDetailAsync", 'A', "Sân con thuộc cơ sở khác", "facilityId sai", "404", "Không tìm thấy sân con trong cơ sở này")]
    public async Task GetCourtDetailAsync_02() { var (_, _, c, _) = await Venue(); Is(await S.GetCourtDetailAsync(Guid.NewGuid(), c.Id), 404); }

    CreateCourtRequest New(Guid sport, string? name = null) => new() { CategoryId = sport, Name = name ?? Uniq("Sân "), DefaultPrice = 120_000, IsIndoor = true, MaxPlayers = 4 };

    [Fact, UT("CreateCourtAsync", 'N', "Chủ sân sở hữu cơ sở", "Môn hợp lệ, tên, giá 120.000đ", "201", "Tạo sân con thành công")]
    public async Task CreateCourtAsync_01() { var (o, f, _, s) = await Venue(); Is(await S.CreateCourtAsync(f.Id, o.Id, New(s.Id)), 201); }

    [Fact, UT("CreateCourtAsync", 'A', "Cơ sở của chủ sân khác", "ownerId khác", "403", "Bạn không có quyền thêm sân con cho cơ sở này")]
    public async Task CreateCourtAsync_02() { var (_, f, _, s) = await Venue(); var other = await Owner(); Is(await S.CreateCourtAsync(f.Id, other.Id, New(s.Id)), 403); }

    [Fact, UT("CreateCourtAsync", 'A', "", "facilityId không tồn tại", "404", "Không tìm thấy cơ sở thể thao")]
    public async Task CreateCourtAsync_03() { var o = await Owner(); var s = await Sport(); Is(await S.CreateCourtAsync(Guid.NewGuid(), o.Id, New(s.Id)), 404); }

    [Fact, UT("CreateCourtAsync", 'A', "Cơ sở đã có sân tên X", "Name = X", "409", "Cơ sở đã có sân con tên \"X\"")]
    public async Task CreateCourtAsync_04() { var (o, f, c, s) = await Venue(); Is(await S.CreateCourtAsync(f.Id, o.Id, New(s.Id, c.Name)), 409); }

    [Fact, UT("CreateCourtAsync", 'B', "Chủ sân sở hữu cơ sở", "DefaultPrice = 0", "400", "Giá mặc định phải lớn hơn 0")]
    public async Task CreateCourtAsync_05() { var (o, f, _, s) = await Venue(); var r = New(s.Id); r.DefaultPrice = 0; Is(await S.CreateCourtAsync(f.Id, o.Id, r), 400, "lớn hơn 0"); }

    [Fact, UT("CreateCourtAsync", 'B', "Chủ sân sở hữu cơ sở", "DefaultPrice = 100.000.001đ", "400", "Giá mặc định không được vượt quá 100,000,000 Điểm")]
    public async Task CreateCourtAsync_06() { var (o, f, _, s) = await Venue(); var r = New(s.Id); r.DefaultPrice = 100_000_001; Is(await S.CreateCourtAsync(f.Id, o.Id, r), 400, "vượt quá"); }

    [Fact, UT("CreateCourtAsync", 'A', "Chủ sân sở hữu cơ sở", "Name rỗng", "400", "Vui lòng nhập tên sân con")]
    public async Task CreateCourtAsync_07() { var (o, f, _, s) = await Venue(); Is(await S.CreateCourtAsync(f.Id, o.Id, New(s.Id, " ")), 400, "tên sân con"); }

    [Fact, UT("CreateCourtAsync", 'A', "Chủ sân sở hữu cơ sở", "CategoryId không tồn tại", "400", "Môn thể thao không tồn tại")]
    public async Task CreateCourtAsync_08() { var (o, f, _, _) = await Venue(); Is(await S.CreateCourtAsync(f.Id, o.Id, New(Guid.NewGuid())), 400); }

    [Fact, UT("CreateCourtAsync", 'B', "Chủ sân sở hữu cơ sở", "MaxPlayers = 101", "400", "Số người chơi tối đa phải từ 1 đến 100")]
    public async Task CreateCourtAsync_09() { var (o, f, _, s) = await Venue(); var r = New(s.Id); r.MaxPlayers = 101; Is(await S.CreateCourtAsync(f.Id, o.Id, r), 400, "1 đến 100"); }

    [Fact, UT("CreateCourtAsync", 'B', "Chủ sân sở hữu cơ sở", "Name 101 ký tự", "400", "Tên sân con không được vượt quá 100 ký tự")]
    public async Task CreateCourtAsync_10() { var (o, f, _, s) = await Venue(); Is(await S.CreateCourtAsync(f.Id, o.Id, New(s.Id, new string('s', 101))), 400, "100 ký tự"); }

    [Fact, UT("UpdateCourtAsync", 'N', "Chủ sân sở hữu sân con", "Đổi tên, giá 150.000đ", "200", "Cập nhật sân con thành công")]
    public async Task UpdateCourtAsync_01() { var (o, f, c, _) = await Venue(); var r = await S.UpdateCourtAsync(f.Id, c.Id, o.Id, new() { Name = Uniq("Mới "), DefaultPrice = 150_000 }); Is(r, 200); Assert.Equal(150_000, r.Data!.DefaultPrice); }

    [Fact, UT("UpdateCourtAsync", 'A', "Sân con của chủ sân khác", "ownerId khác", "403", "Bạn không có quyền chỉnh sửa sân con này")]
    public async Task UpdateCourtAsync_02() { var (_, f, c, _) = await Venue(); var other = await Owner(); Is(await S.UpdateCourtAsync(f.Id, c.Id, other.Id, new() { DefaultPrice = 1 }), 403); }

    [Fact, UT("UpdateCourtAsync", 'A', "", "courtId không tồn tại", "404", "Không tìm thấy sân con trong cơ sở này")]
    public async Task UpdateCourtAsync_03() { var (o, f, _, _) = await Venue(); Is(await S.UpdateCourtAsync(f.Id, Guid.NewGuid(), o.Id, new()), 404); }

    [Fact, UT("UpdateCourtAsync", 'A', "Chủ sân sở hữu sân con", "Status = \"BROKEN\"", "400", "Trạng thái sân con chỉ nhận: ...")]
    public async Task UpdateCourtAsync_04() { var (o, f, c, _) = await Venue(); Is(await S.UpdateCourtAsync(f.Id, c.Id, o.Id, new() { Status = "BROKEN" }), 400, "Trạng thái"); }

    [Fact, UT("UpdateCourtAsync", 'A', "Sân con có đơn đặt sắp tới", "Đổi CategoryId sang môn khác", "400", "Sân con đang có 1 đơn đặt sắp tới, không thể đổi môn thể thao")]
    public async Task UpdateCourtAsync_05()
    {
        var (o, f, c, _) = await Venue(); var p = await User(balance: 500_000); var slot = await Slot(c, Hour(30));
        Is(await Svc<IBookingService>().CreateBookingAsync(p.Id, new() { CourtSlotId = slot.Id }), 201);
        var other = await Sport();
        Is(await S.UpdateCourtAsync(f.Id, c.Id, o.Id, new() { CategoryId = other.Id }), 400, "đổi môn");
    }

    [Fact, UT("UpdateCourtAsync", 'A', "Cơ sở có 2 sân con A, B", "Đổi tên B thành A", "409", "Cơ sở đã có sân con tên \"A\"")]
    public async Task UpdateCourtAsync_06() { var (o, f, c, s) = await Venue(); var b = await Court(f, s); Is(await S.UpdateCourtAsync(f.Id, b.Id, o.Id, new() { Name = c.Name }), 409); }

    [Fact, UT("UpdateCourtAsync", 'N', "Sân con của chủ sân khác", "isAdmin = true", "200 (Admin được sửa)", "Cập nhật sân con thành công")]
    public async Task UpdateCourtAsync_07() { var (_, f, c, _) = await Venue(); var a = await User("Admin"); Is(await S.UpdateCourtAsync(f.Id, c.Id, a.Id, new() { DefaultPrice = 90_000 }, true), 200); }

    [Fact, UT("UpdateCourtAsync", 'B', "Chủ sân sở hữu sân con", "DefaultPrice = 0", "400", "Giá mặc định phải lớn hơn 0")]
    public async Task UpdateCourtAsync_08() { var (o, f, c, _) = await Venue(); Is(await S.UpdateCourtAsync(f.Id, c.Id, o.Id, new() { DefaultPrice = 0 }), 400); }

    [Fact, UT("DeleteCourtAsync", 'N', "Sân con không có đơn sắp tới", "courtId", "200; xóa sân và các ca tương lai", "Đã xóa sân con")]
    public async Task DeleteCourtAsync_01() { var (o, f, c, _) = await Venue(); await Slot(c, Hour(10)); Is(await S.DeleteCourtAsync(f.Id, c.Id, o.Id), 200); }

    [Fact, UT("DeleteCourtAsync", 'A', "Sân con có 1 đơn đặt sắp tới", "courtId", "400", "Sân con đang có 1 đơn đặt sắp tới.")]
    public async Task DeleteCourtAsync_02()
    {
        var (o, f, c, _) = await Venue(); var p = await User(balance: 500_000); var slot = await Slot(c, Hour(30));
        Is(await Svc<IBookingService>().CreateBookingAsync(p.Id, new() { CourtSlotId = slot.Id }), 201);
        Is(await S.DeleteCourtAsync(f.Id, c.Id, o.Id), 400, "đơn đặt sắp tới");
    }

    [Fact, UT("DeleteCourtAsync", 'A', "Sân con của chủ sân khác", "ownerId khác", "403", "Bạn không có quyền xóa sân con này")]
    public async Task DeleteCourtAsync_03() { var (_, f, c, _) = await Venue(); var other = await Owner(); Is(await S.DeleteCourtAsync(f.Id, c.Id, other.Id), 403); }

    [Fact, UT("DeleteCourtAsync", 'A', "", "courtId không tồn tại", "404", "Không tìm thấy sân con trong cơ sở này")]
    public async Task DeleteCourtAsync_04() { var (o, f, _, _) = await Venue(); Is(await S.DeleteCourtAsync(f.Id, Guid.NewGuid(), o.Id), 404); }
}

public class CourtSlotServiceTests(DbFixture fx) : TestBase(fx)
{
    ICourtSlotService S => Svc<ICourtSlotService>();
    static DateTime VnDay(int addDays) => DateTime.SpecifyKind(DateTime.UtcNow.AddHours(7).Date.AddDays(addDays), DateTimeKind.Unspecified);
    static GenerateCourtSlotsRequest Gen(int from = 1, int to = 1) => new() { DateFrom = VnDay(from), DateTo = VnDay(to), OpenTime = TimeSpan.FromHours(6), CloseTime = TimeSpan.FromHours(10), DurationMinutes = 60, Price = 100_000 };

    // ---------------- GenerateCourtSlotsAsync
    [Fact, UT("GenerateCourtSlotsAsync", 'N', "Sân con chưa có ca ngày mai", "1 ngày, 06:00-10:00, ca 60 phút", "201; tạo 4 ca", "Sinh ca thành công: tạo mới 4, cập nhật giá 0, bỏ qua 0 ca trùng/đã đặt")]
    public async Task GenerateCourtSlotsAsync_01() { var (o, _, c, _) = await Venue(); Is(await S.GenerateCourtSlotsAsync(c.Id, o.Id, Gen()), 201, "tạo mới 4"); }

    [Fact, UT("GenerateCourtSlotsAsync", 'N', "Đã sinh ca ngày mai giá 100.000đ", "Sinh lại cùng khung giờ, giá 120.000đ", "200; cập nhật giá 4 ca", "Sinh ca thành công: tạo mới 0, cập nhật giá 4")]
    public async Task GenerateCourtSlotsAsync_02() { var (o, _, c, _) = await Venue(); await S.GenerateCourtSlotsAsync(c.Id, o.Id, Gen()); var g = Gen(); g.Price = 120_000; Is(await S.GenerateCourtSlotsAsync(c.Id, o.Id, g), 200, "cập nhật giá 4"); }

    [Fact, UT("GenerateCourtSlotsAsync", 'N', "Sân con chưa có ca", "Bảng giá: 08:00-10:00 giá 150.000đ", "201; 2 ca cuối có giá 150.000đ", "Sinh ca thành công")]
    public async Task GenerateCourtSlotsAsync_03()
    {
        var (o, _, c, _) = await Venue(); var g = Gen();
        g.PriceRules = new() { new() { StartTime = TimeSpan.FromHours(8), EndTime = TimeSpan.FromHours(10), Price = 150_000 } };
        Is(await S.GenerateCourtSlotsAsync(c.Id, o.Id, g), 201);
        await using var db = Db();
        Assert.Equal(2, await db.CourtSlots.CountAsync(s => s.CourtId == c.Id && s.Price == 150_000));
    }

    [Fact, UT("GenerateCourtSlotsAsync", 'A', "", "DateFrom = hôm qua", "400", "Không thể sinh ca cho ngày đã qua")]
    public async Task GenerateCourtSlotsAsync_04() { var (o, _, c, _) = await Venue(); Is(await S.GenerateCourtSlotsAsync(c.Id, o.Id, Gen(-1, 1)), 400, "ngày đã qua"); }

    [Fact, UT("GenerateCourtSlotsAsync", 'A', "", "DateFrom sau DateTo", "400", "DateFrom không được lớn hơn DateTo")]
    public async Task GenerateCourtSlotsAsync_05() { var (o, _, c, _) = await Venue(); Is(await S.GenerateCourtSlotsAsync(c.Id, o.Id, Gen(3, 1)), 400, "DateFrom"); }

    [Fact, UT("GenerateCourtSlotsAsync", 'B', "", "Khoảng 93 ngày", "400", "Mỗi lần chỉ được thao tác tối đa 92 ngày")]
    public async Task GenerateCourtSlotsAsync_06() { var (o, _, c, _) = await Venue(); Is(await S.GenerateCourtSlotsAsync(c.Id, o.Id, Gen(1, 93)), 400, "92 ngày"); }

    [Fact, UT("GenerateCourtSlotsAsync", 'B', "", "DurationMinutes = 14", "400", "Thời lượng mỗi ca phải từ 15 đến 480 phút")]
    public async Task GenerateCourtSlotsAsync_07() { var (o, _, c, _) = await Venue(); var g = Gen(); g.DurationMinutes = 14; Is(await S.GenerateCourtSlotsAsync(c.Id, o.Id, g), 400, "Thời lượng"); }

    [Fact, UT("GenerateCourtSlotsAsync", 'B', "", "Price = 0", "400", "Giá ca phải lớn hơn 0 và không vượt quá 100,000,000 Điểm")]
    public async Task GenerateCourtSlotsAsync_08() { var (o, _, c, _) = await Venue(); var g = Gen(); g.Price = 0; Is(await S.GenerateCourtSlotsAsync(c.Id, o.Id, g), 400, "Giá ca"); }

    [Fact, UT("GenerateCourtSlotsAsync", 'A', "", "OpenTime 10:00 >= CloseTime 06:00", "400", "OpenTime phải nhỏ hơn CloseTime")]
    public async Task GenerateCourtSlotsAsync_09() { var (o, _, c, _) = await Venue(); var g = Gen(); g.OpenTime = TimeSpan.FromHours(10); g.CloseTime = TimeSpan.FromHours(6); Is(await S.GenerateCourtSlotsAsync(c.Id, o.Id, g), 400, "OpenTime"); }

    [Fact, UT("GenerateCourtSlotsAsync", 'B', "", "Giờ mở 06:00-06:30, ca 60 phút", "400", "Khoảng giờ mở cửa ngắn hơn thời lượng 1 ca")]
    public async Task GenerateCourtSlotsAsync_10() { var (o, _, c, _) = await Venue(); var g = Gen(); g.CloseTime = new TimeSpan(6, 30, 0); Is(await S.GenerateCourtSlotsAsync(c.Id, o.Id, g), 400, "ngắn hơn"); }

    [Fact, UT("GenerateCourtSlotsAsync", 'A', "", "Bảng giá StartTime 10:00 >= EndTime 08:00", "400", "Khung giờ của bảng giá không hợp lệ")]
    public async Task GenerateCourtSlotsAsync_11() { var (o, _, c, _) = await Venue(); var g = Gen(); g.PriceRules = new() { new() { StartTime = TimeSpan.FromHours(10), EndTime = TimeSpan.FromHours(8), Price = 1000 } }; Is(await S.GenerateCourtSlotsAsync(c.Id, o.Id, g), 400, "bảng giá"); }

    [Fact, UT("GenerateCourtSlotsAsync", 'A', "Sân con của chủ sân khác", "ownerId khác", "403", "Bạn không có quyền sinh ca cho sân con này")]
    public async Task GenerateCourtSlotsAsync_12() { var (_, _, c, _) = await Venue(); var other = await Owner(); Is(await S.GenerateCourtSlotsAsync(c.Id, other.Id, Gen()), 403); }

    [Fact, UT("GenerateCourtSlotsAsync", 'A', "", "courtId không tồn tại", "404", "Không tìm thấy sân con")]
    public async Task GenerateCourtSlotsAsync_13() { var o = await Owner(); Is(await S.GenerateCourtSlotsAsync(Guid.NewGuid(), o.Id, Gen()), 404); }

    [Fact, UT("GenerateCourtSlotsAsync", 'N', "Có 1 ca ngày mai đã được đặt (Booked)", "Sinh lại khung giờ đó", "200; bỏ qua ca đã đặt", "bỏ qua 1 ca trùng/đã đặt")]
    public async Task GenerateCourtSlotsAsync_14()
    {
        var (o, _, c, _) = await Venue();
        await Slot(c, new DateTimeOffset(VnDay(1).AddHours(6), TimeSpan.FromHours(7)), status: CourtSlotStatus.Booked);
        Is(await S.GenerateCourtSlotsAsync(c.Id, o.Id, Gen()), 201, "bỏ qua 1");
    }

    // ---------------- AutoGenerateUpcomingSlotsAsync
    [Fact, UT("AutoGenerateUpcomingSlotsAsync", 'N', "Cơ sở bật tự sinh ca, giờ mở 05:00-23:00, sân chưa có ca", "days = 2, courtId", "Số ca được tạo > 0")]
    public async Task AutoGenerateUpcomingSlotsAsync_01() { var (_, _, c, _) = await Venue(); Assert.True(await S.AutoGenerateUpcomingSlotsAsync(Now, 2, default, c.Id) > 0); }

    [Fact, UT("AutoGenerateUpcomingSlotsAsync", 'B', "", "days = 0", "0 (không sinh ca nào)")]
    public async Task AutoGenerateUpcomingSlotsAsync_02() { var (_, _, c, _) = await Venue(); Assert.Equal(0, await S.AutoGenerateUpcomingSlotsAsync(Now, 0, default, c.Id)); }

    [Fact, UT("AutoGenerateUpcomingSlotsAsync", 'N', "Đã tự sinh ca cho 2 ngày tới", "Chạy lại days = 2", "0 (không sinh trùng)")]
    public async Task AutoGenerateUpcomingSlotsAsync_03() { var (_, _, c, _) = await Venue(); await S.AutoGenerateUpcomingSlotsAsync(Now, 2, default, c.Id); Assert.Equal(0, await S.AutoGenerateUpcomingSlotsAsync(Now, 2, default, c.Id)); }

    // ---------------- GetTimeGridAsync
    [Fact, UT("GetTimeGridAsync", 'N', "Sân con có 4 ca ngày mai", "courtId, date = ngày mai", "200 + 4 ca")]
    public async Task GetTimeGridAsync_01() { var (o, _, c, _) = await Venue(); await S.GenerateCourtSlotsAsync(c.Id, o.Id, Gen()); var r = await S.GetTimeGridAsync(c.Id, VnDay(1)); Is(r, 200); Assert.Equal(4, r.Data!.Count()); }

    [Fact, UT("GetTimeGridAsync", 'A', "", "courtId không tồn tại", "404", "Không tìm thấy sân con")]
    public async Task GetTimeGridAsync_02() => Is(await S.GetTimeGridAsync(Guid.NewGuid(), VnDay(1)), 404);

    [Fact, UT("GetTimeGridAsync", 'B', "Sân con không có ca ngày mai", "date = ngày mai", "200 + rỗng")]
    public async Task GetTimeGridAsync_03() { var (_, _, c, _) = await Venue(); var r = await S.GetTimeGridAsync(c.Id, VnDay(1)); Is(r, 200); Assert.Empty(r.Data!); }

    // ---------------- UpdateSlotStatusAsync
    [Fact, UT("UpdateSlotStatusAsync", 'N', "Ca trống tương lai", "Status = Maintenance", "200; ca bị khóa", "Cập nhật ca sân thành công")]
    public async Task UpdateSlotStatusAsync_01() { var (o, _, c, _) = await Venue(); var sl = await Slot(c, Hour(10)); var r = await S.UpdateSlotStatusAsync(sl.Id, o.Id, new() { Status = CourtSlotStatus.Maintenance }); Is(r, 200); }

    [Fact, UT("UpdateSlotStatusAsync", 'N', "Ca đang bảo trì", "Status = Available, Price = 90.000", "200; ca mở lại, giá mới", "Cập nhật ca sân thành công")]
    public async Task UpdateSlotStatusAsync_02() { var (o, _, c, _) = await Venue(); var sl = await Slot(c, Hour(10), status: CourtSlotStatus.Maintenance); var r = await S.UpdateSlotStatusAsync(sl.Id, o.Id, new() { Status = CourtSlotStatus.Available, Price = 90_000 }); Is(r, 200); Assert.Equal(90_000, r.Data!.Price); }

    [Fact, UT("UpdateSlotStatusAsync", 'A', "Ca trống", "Status = Booked", "400", "Chỉ được chuyển ca sang Available (mở) hoặc Maintenance (khóa / bảo trì)")]
    public async Task UpdateSlotStatusAsync_03() { var (o, _, c, _) = await Venue(); var sl = await Slot(c, Hour(10)); Is(await S.UpdateSlotStatusAsync(sl.Id, o.Id, new() { Status = CourtSlotStatus.Booked }), 400, "Available"); }

    [Fact, UT("UpdateSlotStatusAsync", 'A', "Ca đã qua", "Status = Maintenance", "400", "Ca sân đã qua, không thể chỉnh sửa")]
    public async Task UpdateSlotStatusAsync_04() { var (o, _, c, _) = await Venue(); var sl = await Slot(c, Hour(-3)); Is(await S.UpdateSlotStatusAsync(sl.Id, o.Id, new() { Status = CourtSlotStatus.Maintenance }), 400, "đã qua"); }

    [Fact, UT("UpdateSlotStatusAsync", 'A', "Ca đang có khách đặt", "Status = Maintenance", "400", "Ca sân này đang có khách đặt.")]
    public async Task UpdateSlotStatusAsync_05() { var (o, _, c, _) = await Venue(); var sl = await Slot(c, Hour(10), status: CourtSlotStatus.Booked); Is(await S.UpdateSlotStatusAsync(sl.Id, o.Id, new() { Status = CourtSlotStatus.Maintenance }), 400, "có khách đặt"); }

    [Fact, UT("UpdateSlotStatusAsync", 'B', "Ca trống", "Price = 0", "400", "Giá ca sân phải lớn hơn 0 và không vượt quá 100,000,000 Điểm")]
    public async Task UpdateSlotStatusAsync_06() { var (o, _, c, _) = await Venue(); var sl = await Slot(c, Hour(10)); Is(await S.UpdateSlotStatusAsync(sl.Id, o.Id, new() { Status = CourtSlotStatus.Available, Price = 0 }), 400, "Giá ca"); }

    [Fact, UT("UpdateSlotStatusAsync", 'A', "Ca của chủ sân khác", "ownerId khác", "403", "Bạn không có quyền chỉnh sửa ca sân này")]
    public async Task UpdateSlotStatusAsync_07() { var (_, _, c, _) = await Venue(); var sl = await Slot(c, Hour(10)); var other = await Owner(); Is(await S.UpdateSlotStatusAsync(sl.Id, other.Id, new() { Status = CourtSlotStatus.Maintenance }), 403); }

    [Fact, UT("UpdateSlotStatusAsync", 'A', "", "slotId không tồn tại", "404", "Không tìm thấy ca sân")]
    public async Task UpdateSlotStatusAsync_08() { var o = await Owner(); Is(await S.UpdateSlotStatusAsync(Guid.NewGuid(), o.Id, new() { Status = CourtSlotStatus.Maintenance }), 404); }

    // ---------------- DeleteSlotAsync
    [Fact, UT("DeleteSlotAsync", 'N', "Ca trống tương lai", "slotId", "200", "Đã xóa ca sân")]
    public async Task DeleteSlotAsync_01() { var (o, _, c, _) = await Venue(); var sl = await Slot(c, Hour(10)); Is(await S.DeleteSlotAsync(sl.Id, o.Id), 200); }

    [Fact, UT("DeleteSlotAsync", 'A', "Ca đã bắt đầu", "slotId", "400", "Ca sân đã bắt đầu hoặc đã qua, không thể xóa")]
    public async Task DeleteSlotAsync_02() { var (o, _, c, _) = await Venue(); var sl = await Slot(c, Hour(-1)); Is(await S.DeleteSlotAsync(sl.Id, o.Id), 400, "đã bắt đầu"); }

    [Fact, UT("DeleteSlotAsync", 'A', "Ca đang có khách đặt", "slotId", "400", "Ca sân đang có khách đặt, không thể xóa")]
    public async Task DeleteSlotAsync_03() { var (o, _, c, _) = await Venue(); var sl = await Slot(c, Hour(10), status: CourtSlotStatus.Locking); Is(await S.DeleteSlotAsync(sl.Id, o.Id), 400, "có khách đặt"); }

    [Fact, UT("DeleteSlotAsync", 'A', "Ca của chủ sân khác", "ownerId khác", "403", "Bạn không có quyền xóa ca sân này")]
    public async Task DeleteSlotAsync_04() { var (_, _, c, _) = await Venue(); var sl = await Slot(c, Hour(10)); var other = await Owner(); Is(await S.DeleteSlotAsync(sl.Id, other.Id), 403); }

    [Fact, UT("DeleteSlotAsync", 'A', "", "slotId không tồn tại", "404", "Không tìm thấy ca sân")]
    public async Task DeleteSlotAsync_05() { var o = await Owner(); Is(await S.DeleteSlotAsync(Guid.NewGuid(), o.Id), 404); }

    // ---------------- BulkUpdateSlotsAsync / BulkDeleteSlotsAsync
    BulkUpdateSlotsRequest Bulk(string action, decimal? price = null) => new() { Action = action, Price = price, DateFrom = VnDay(1), DateTo = VnDay(1) };

    [Fact, UT("BulkUpdateSlotsAsync", 'N', "Cơ sở có 4 ca trống ngày mai", "Action = LOCK", "200; khóa 4/4 ca", "Đã khóa 4/4 ca")]
    public async Task BulkUpdateSlotsAsync_01() { var (o, f, c, _) = await Venue(); await S.GenerateCourtSlotsAsync(c.Id, o.Id, Gen()); var r = await S.BulkUpdateSlotsAsync(f.Id, o.Id, Bulk("LOCK")); Is(r, 200, "4/4"); }

    [Fact, UT("BulkUpdateSlotsAsync", 'N', "Có 4 ca đang khóa", "Action = UNLOCK", "200; mở 4/4 ca", "Đã mở khóa 4/4 ca")]
    public async Task BulkUpdateSlotsAsync_02() { var (o, f, c, _) = await Venue(); await S.GenerateCourtSlotsAsync(c.Id, o.Id, Gen()); await S.BulkUpdateSlotsAsync(f.Id, o.Id, Bulk("LOCK")); Is(await S.BulkUpdateSlotsAsync(f.Id, o.Id, Bulk("UNLOCK")), 200, "4/4"); }

    [Fact, UT("BulkUpdateSlotsAsync", 'N', "Có 4 ca trống", "Action = SET_PRICE, Price = 130.000", "200; đổi giá 4/4 ca", "4/4 ca")]
    public async Task BulkUpdateSlotsAsync_03() { var (o, f, c, _) = await Venue(); await S.GenerateCourtSlotsAsync(c.Id, o.Id, Gen()); Is(await S.BulkUpdateSlotsAsync(f.Id, o.Id, Bulk("SET_PRICE", 130_000)), 200, "4/4"); }

    [Fact, UT("BulkUpdateSlotsAsync", 'A', "", "Action = \"DELETE\"", "400", "action chỉ nhận: LOCK, UNLOCK, SET_PRICE")]
    public async Task BulkUpdateSlotsAsync_04() { var (o, f, _, _) = await Venue(); Is(await S.BulkUpdateSlotsAsync(f.Id, o.Id, Bulk("DELETE")), 400, "action"); }

    [Fact, UT("BulkUpdateSlotsAsync", 'A', "", "Action = SET_PRICE, không có Price", "400", "Vui lòng nhập giá mới lớn hơn 0")]
    public async Task BulkUpdateSlotsAsync_05() { var (o, f, _, _) = await Venue(); Is(await S.BulkUpdateSlotsAsync(f.Id, o.Id, Bulk("SET_PRICE")), 400, "giá mới"); }

    [Fact, UT("BulkUpdateSlotsAsync", 'B', "Không có ca nào trong khoảng ngày", "Action = LOCK", "200", "Không có ca nào khớp điều kiện")]
    public async Task BulkUpdateSlotsAsync_06() { var (o, f, _, _) = await Venue(); Is(await S.BulkUpdateSlotsAsync(f.Id, o.Id, Bulk("LOCK")), 200, "Không có ca nào"); }

    [Fact, UT("BulkUpdateSlotsAsync", 'A', "Cơ sở của chủ sân khác", "Action = LOCK", "403", "Bạn không có quyền quản lý cơ sở này")]
    public async Task BulkUpdateSlotsAsync_07() { var (_, f, _, _) = await Venue(); var other = await Owner(); Is(await S.BulkUpdateSlotsAsync(f.Id, other.Id, Bulk("LOCK")), 403); }

    [Fact, UT("BulkDeleteSlotsAsync", 'N', "Có 4 ca ngày mai, 1 ca đã đặt", "Khoảng ngày = ngày mai", "200; xóa 4 ca trống, giữ ca đã đặt", "Đã xóa 4/5 ca (ca đã có người đặt được giữ lại)")]
    public async Task BulkDeleteSlotsAsync_01()
    {
        var (o, f, c, _) = await Venue(); await S.GenerateCourtSlotsAsync(c.Id, o.Id, Gen());
        await Slot(c, new DateTimeOffset(VnDay(1).AddHours(12), TimeSpan.FromHours(7)), status: CourtSlotStatus.Booked);
        Is(await S.BulkDeleteSlotsAsync(f.Id, o.Id, new() { DateFrom = VnDay(1), DateTo = VnDay(1) }), 200, "4/5");
    }

    [Fact, UT("BulkDeleteSlotsAsync", 'A', "", "DateFrom sau DateTo", "400", "DateFrom không được lớn hơn DateTo")]
    public async Task BulkDeleteSlotsAsync_02() { var (o, f, _, _) = await Venue(); Is(await S.BulkDeleteSlotsAsync(f.Id, o.Id, new() { DateFrom = VnDay(3), DateTo = VnDay(1) }), 400); }

    [Fact, UT("BulkDeleteSlotsAsync", 'B', "Không có ca", "Khoảng ngày = ngày mai", "200", "Không có ca nào khớp điều kiện")]
    public async Task BulkDeleteSlotsAsync_03() { var (o, f, _, _) = await Venue(); Is(await S.BulkDeleteSlotsAsync(f.Id, o.Id, new() { DateFrom = VnDay(1), DateTo = VnDay(1) }), 200, "Không có ca"); }

    [Fact, UT("BulkDeleteSlotsAsync", 'A', "Cơ sở của chủ sân khác", "Khoảng ngày hợp lệ", "403", "Bạn không có quyền quản lý cơ sở này")]
    public async Task BulkDeleteSlotsAsync_04() { var (_, f, _, _) = await Venue(); var other = await Owner(); Is(await S.BulkDeleteSlotsAsync(f.Id, other.Id, new() { DateFrom = VnDay(1), DateTo = VnDay(1) }), 403); }

    // ---------------- GetFacilityCalendarAsync / GetFacilityCalendarRangeAsync / GetFacilityAvailabilityAsync
    [Fact, UT("GetFacilityCalendarAsync", 'N', "Cơ sở có 4 ca ngày mai", "date = ngày mai, chủ sân", "200 + lịch 1 ngày theo sân con")]
    public async Task GetFacilityCalendarAsync_01() { var (o, f, c, _) = await Venue(); await S.GenerateCourtSlotsAsync(c.Id, o.Id, Gen()); var r = await S.GetFacilityCalendarAsync(f.Id, o.Id, VnDay(1)); Is(r, 200); Assert.NotNull(r.Data); }

    [Fact, UT("GetFacilityCalendarAsync", 'A', "Cơ sở của chủ sân khác", "date = ngày mai", "403", "Bạn không có quyền xem lịch của cơ sở này")]
    public async Task GetFacilityCalendarAsync_02() { var (_, f, _, _) = await Venue(); var other = await Owner(); Is(await S.GetFacilityCalendarAsync(f.Id, other.Id, VnDay(1)), 403); }

    [Fact, UT("GetFacilityCalendarRangeAsync", 'N', "Cơ sở có ca 3 ngày tới", "from = mai, to = mai+2", "200 + lịch 3 ngày", "Success")]
    public async Task GetFacilityCalendarRangeAsync_01() { var (o, f, c, _) = await Venue(); await S.GenerateCourtSlotsAsync(c.Id, o.Id, Gen(1, 3)); var r = await S.GetFacilityCalendarRangeAsync(f.Id, o.Id, VnDay(1), VnDay(3)); Is(r, 200); Assert.Equal(3, r.Data!.Days.Count); }

    [Fact, UT("GetFacilityCalendarRangeAsync", 'A', "", "from sau to", "400", "Ngày bắt đầu không được sau ngày kết thúc")]
    public async Task GetFacilityCalendarRangeAsync_02() { var (o, f, _, _) = await Venue(); Is(await S.GetFacilityCalendarRangeAsync(f.Id, o.Id, VnDay(3), VnDay(1)), 400); }

    [Fact, UT("GetFacilityCalendarRangeAsync", 'B', "", "Khoảng 32 ngày", "400", "Chỉ xem được tối đa 31 ngày mỗi lần")]
    public async Task GetFacilityCalendarRangeAsync_03() { var (o, f, _, _) = await Venue(); Is(await S.GetFacilityCalendarRangeAsync(f.Id, o.Id, VnDay(1), VnDay(32)), 400, "31 ngày"); }

    [Fact, UT("GetFacilityCalendarRangeAsync", 'N', "Cơ sở của chủ sân khác", "isAdmin = true", "200 (Admin xem được)", "Success")]
    public async Task GetFacilityCalendarRangeAsync_04() { var (_, f, _, _) = await Venue(); var a = await User("Admin"); Is(await S.GetFacilityCalendarRangeAsync(f.Id, a.Id, VnDay(1), VnDay(2), true), 200); }

    [Fact, UT("GetFacilityCalendarRangeAsync", 'A', "", "facilityId không tồn tại", "404", "Không tìm thấy cơ sở thể thao")]
    public async Task GetFacilityCalendarRangeAsync_05() { var o = await Owner(); Is(await S.GetFacilityCalendarRangeAsync(Guid.NewGuid(), o.Id, VnDay(1), VnDay(2)), 404); }

    [Fact, UT("GetFacilityAvailabilityAsync", 'N', "Cơ sở có 4 ca trống ngày mai", "date = ngày mai", "200 + 4 ca trống", "Success")]
    public async Task GetFacilityAvailabilityAsync_01() { var (o, f, c, _) = await Venue(); await S.GenerateCourtSlotsAsync(c.Id, o.Id, Gen()); var r = await S.GetFacilityAvailabilityAsync(f.Id, VnDay(1), null); Is(r, 200); Assert.Equal(4, r.Data!.AvailableSlots); }

    [Fact, UT("GetFacilityAvailabilityAsync", 'A', "", "date = hôm qua", "400", "Không xem được lịch trống của ngày đã qua")]
    public async Task GetFacilityAvailabilityAsync_02() { var (_, f, _, _) = await Venue(); Is(await S.GetFacilityAvailabilityAsync(f.Id, VnDay(-1), null), 400); }

    [Fact, UT("GetFacilityAvailabilityAsync", 'B', "Cơ sở không còn ca trống ngày mai", "date = ngày mai", "200", "Không còn ca trống trong ngày này")]
    public async Task GetFacilityAvailabilityAsync_03() { var (_, f, _, _) = await Venue(); Is(await S.GetFacilityAvailabilityAsync(f.Id, VnDay(1), null), 200, "Không còn ca trống"); }

    [Fact, UT("GetFacilityAvailabilityAsync", 'A', "", "facilityId không tồn tại", "404", "Không tìm thấy cơ sở thể thao")]
    public async Task GetFacilityAvailabilityAsync_04() => Is(await S.GetFacilityAvailabilityAsync(Guid.NewGuid(), VnDay(1), null), 404);

    // ---------------- GenerateFacilitySlotsAsync
    GenerateFacilitySlotsRequest GenF(List<Guid>? ids = null) { var g = Gen(); return new() { DateFrom = g.DateFrom, DateTo = g.DateTo, OpenTime = g.OpenTime, CloseTime = g.CloseTime, DurationMinutes = 60, Price = 100_000, CourtIds = ids }; }

    [Fact, UT("GenerateFacilitySlotsAsync", 'N', "Cơ sở có 2 sân con", "Sinh ca cho mọi sân con", "201; mỗi sân 4 ca", "Sinh ca cho 2/2 sân con: tạo mới 8")]
    public async Task GenerateFacilitySlotsAsync_01() { var (o, f, _, s) = await Venue(); await Court(f, s); Is(await S.GenerateFacilitySlotsAsync(f.Id, o.Id, GenF()), 201, "2/2"); }

    [Fact, UT("GenerateFacilitySlotsAsync", 'A', "", "CourtIds chứa sân của cơ sở khác", "400", "Có sân con không thuộc cơ sở này hoặc đã bị xóa")]
    public async Task GenerateFacilitySlotsAsync_02() { var (o, f, _, _) = await Venue(); Is(await S.GenerateFacilitySlotsAsync(f.Id, o.Id, GenF(new() { Guid.NewGuid() })), 400, "không thuộc"); }

    [Fact, UT("GenerateFacilitySlotsAsync", 'A', "Cơ sở chưa có sân con", "Sinh ca", "400", "Cơ sở chưa có sân con nào để sinh ca")]
    public async Task GenerateFacilitySlotsAsync_03() { var o = await Owner(); var f = await Facility(o); Is(await S.GenerateFacilitySlotsAsync(f.Id, o.Id, GenF()), 400, "chưa có sân con"); }

    [Fact, UT("GenerateFacilitySlotsAsync", 'A', "Cơ sở của chủ sân khác", "Sinh ca", "403", "Bạn không có quyền sinh ca cho cơ sở này")]
    public async Task GenerateFacilitySlotsAsync_04() { var (_, f, _, _) = await Venue(); var other = await Owner(); Is(await S.GenerateFacilitySlotsAsync(f.Id, other.Id, GenF()), 403); }

    [Fact, UT("GenerateFacilitySlotsAsync", 'A', "", "facilityId không tồn tại", "404", "Không tìm thấy cơ sở thể thao")]
    public async Task GenerateFacilitySlotsAsync_05() { var o = await Owner(); Is(await S.GenerateFacilitySlotsAsync(Guid.NewGuid(), o.Id, GenF()), 404); }

    [Fact, UT("GenerateFacilitySlotsAsync", 'A', "Cơ sở có sân con", "DateFrom = hôm qua", "400", "Không thể sinh ca cho ngày đã qua")]
    public async Task GenerateFacilitySlotsAsync_06() { var (o, f, _, _) = await Venue(); var g = GenF(); g.DateFrom = VnDay(-1); Is(await S.GenerateFacilitySlotsAsync(f.Id, o.Id, g), 400, "ngày đã qua"); }
}

public class OwnerDashboardServiceTests(DbFixture fx) : TestBase(fx)
{
    IOwnerDashboardService S => Svc<IOwnerDashboardService>();

    [Fact, UT("GetDashboardAsync", 'N', "Chủ sân có 1 cơ sở với 1 đơn đã thanh toán", "Không truyền khoảng ngày", "200 + doanh thu, số đơn, tỷ lệ lấp đầy", "Success")]
    public async Task GetDashboardAsync_01()
    {
        var (o, f, c, _) = await Venue(); var p = await User(balance: 500_000); var sl = await Slot(c, Hour(5));
        Is(await Svc<IBookingService>().CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id }), 201);
        Is(await S.GetDashboardAsync(o.Id, new()), 200);
    }

    [Fact, UT("GetDashboardAsync", 'N', "Chủ sân có cơ sở", "FacilityId = cơ sở của mình, From/To 7 ngày", "200", "Success")]
    public async Task GetDashboardAsync_02() { var (o, f, _, _) = await Venue(); Is(await S.GetDashboardAsync(o.Id, new() { FacilityId = f.Id, From = DateTime.Today.AddDays(-6), To = DateTime.Today }), 200); }

    [Fact, UT("GetDashboardAsync", 'B', "Chủ sân chưa có cơ sở", "", "200", "Bạn chưa có cơ sở nào")]
    public async Task GetDashboardAsync_03() { var o = await Owner(); Is(await S.GetDashboardAsync(o.Id, new()), 200, "chưa có cơ sở"); }

    [Fact, UT("GetDashboardAsync", 'A', "", "From sau To", "400", "Ngày bắt đầu không được sau ngày kết thúc")]
    public async Task GetDashboardAsync_04() { var o = await Owner(); Is(await S.GetDashboardAsync(o.Id, new() { From = DateTime.Today, To = DateTime.Today.AddDays(-1) }), 400); }

    [Fact, UT("GetDashboardAsync", 'B', "", "Khoảng 367 ngày", "400", "Chỉ xem được tối đa 366 ngày mỗi lần")]
    public async Task GetDashboardAsync_05() { var o = await Owner(); Is(await S.GetDashboardAsync(o.Id, new() { From = DateTime.Today.AddDays(-366), To = DateTime.Today }), 400, "366"); }

    [Fact, UT("GetDashboardAsync", 'A', "Cơ sở của chủ sân khác", "FacilityId khác", "403", "Bạn không có quyền xem thống kê của cơ sở này")]
    public async Task GetDashboardAsync_06() { var (_, f, _, _) = await Venue(); var other = await Owner(); Is(await S.GetDashboardAsync(other.Id, new() { FacilityId = f.Id }), 403); }

    [Fact, UT("GetDashboardAsync", 'A', "", "FacilityId không tồn tại", "404", "Không tìm thấy cơ sở thể thao")]
    public async Task GetDashboardAsync_07() { var o = await Owner(); Is(await S.GetDashboardAsync(o.Id, new() { FacilityId = Guid.NewGuid() }), 404); }
}
