using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Services.Implementations;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using Xunit;
using static SEP490_SPORTNEXUS_BE.Services.RequestModel.AccountRequest;

namespace SportNexus.ServiceTests;

/// <summary>Admin không khóa / xóa / hạ vai trò tài khoản Quản trị viên</summary>
public class AdminAccountProtectionTests(DbFixture fx) : TestBase(fx)
{
    IAccountService S => Svc<IAccountService>();

    [Fact, UT("DeleteAsync", 'A', "Tài khoản đích là Quản trị viên", "id Admin", "403", "Không thể khóa, xóa hoặc đổi vai trò tài khoản Quản trị viên.")]
    public async Task DeleteAsync_admin() { var a = await User("Admin"); Is(await S.DeleteAsync(a.Id), 403, "Quản trị viên"); }

    [Fact, UT("ToggleStatusAsync", 'A', "Tài khoản đích là Quản trị viên đang hoạt động", "id Admin", "403", "Không thể khóa, xóa hoặc đổi vai trò tài khoản Quản trị viên.")]
    public async Task ToggleStatusAsync_admin() { var a = await User("Admin"); Is(await S.ToggleStatusAsync(a.Id), 403, "Quản trị viên"); }

    [Fact, UT("ToggleStatusAsync", 'N', "Tài khoản người chơi đang hoạt động", "id Player", "200; bị khóa")]
    public async Task ToggleStatusAsync_player() { var u = await User(); var r = await S.ToggleStatusAsync(u.Id); Is(r, 200); Assert.False(r.Data!.IsActive); }

    [Fact, UT("UpdateAsync", 'A', "Tài khoản đích là Quản trị viên", "IsActive = false", "403")]
    public async Task UpdateAsync_lockAdmin() { var a = await User("Admin"); Is(await S.UpdateAsync(a.Id, new UpdateAccountRequest { IsActive = false }), 403, "Quản trị viên"); }

    [Fact, UT("UpdateAsync", 'A', "Tài khoản đích là Quản trị viên", "RoleId = Player", "403")]
    public async Task UpdateAsync_demoteAdmin() { var a = await User("Admin"); Is(await S.UpdateAsync(a.Id, new UpdateAccountRequest { RoleId = PlayerRole }), 403, "Quản trị viên"); }
}

/// <summary>Khóa cơ sở thì tạm hoãn giải chưa kết thúc; mở khóa cơ sở thì mở lại</summary>
public class FacilityLockTournamentTests(DbFixture fx) : TeamBase(fx)
{
    IAdminFacilityService S => Svc<IAdminFacilityService>();

    [Fact, UT("LockAsync", 'N', "Cơ sở có 1 giải đang mở đăng ký", "Khóa rồi mở khóa cơ sở", "Giải bị khóa (tạm hoãn) rồi mở lại")]
    public async Task Lock_postponesTournament()
    {
        var admin = await User("Admin");
        var (_, f, _, parent, _) = await Tour();
        Is(await S.LockAsync(admin.Id, f.Id, new() { Reason = "Bảo trì" }), 200, "tạm hoãn 1 giải");
        await using (var db = Db())
        {
            var t = await db.Tournaments.AsNoTracking().FirstAsync(x => x.Id == parent);
            Assert.True(t.IsLocked); Assert.StartsWith(AdminFacilityService.FacilityLockPrefix, t.LockReason);
        }
        Is(await S.UnlockAsync(admin.Id, f.Id), 200, "mở lại 1 giải");
        await using var db2 = Db();
        var after = await db2.Tournaments.AsNoTracking().FirstAsync(x => x.Id == parent);
        Assert.False(after.IsLocked); Assert.Null(after.LockReason);
    }

    [Fact, UT("UnlockAsync", 'B', "Giải bị Admin khóa riêng trước khi khóa cơ sở", "Mở khóa cơ sở", "Giải vẫn bị khóa (không mở theo cơ sở)")]
    public async Task Unlock_keepsManualTournamentLock()
    {
        var admin = await User("Admin");
        var (_, f, _, parent, _) = await Tour();
        Is(await Svc<IAdminTournamentService>().SetLockAsync(admin.Id, parent, true, "Vi phạm"), 200);
        Is(await S.LockAsync(admin.Id, f.Id, new() { Reason = "Bảo trì" }), 200);
        Is(await S.UnlockAsync(admin.Id, f.Id), 200);
        await using var db = Db();
        var t = await db.Tournaments.AsNoTracking().FirstAsync(x => x.Id == parent);
        Assert.True(t.IsLocked); Assert.Equal("Vi phạm", t.LockReason);
    }
}

/// <summary>Sửa nhân sự giải</summary>
public class TournamentStaffUpdateTests(DbFixture fx) : TeamBase(fx)
{
    static AddTournamentStaffRequest Staff(string name = "Trọng tài A", string role = "REFEREE", Guid? account = null) => new() { FullName = name, Phone = "0912345678", Role = role, AccountId = account };

    [Fact, UT("UpdateStaffAsync", 'N', "Giải có 1 trọng tài", "Đổi tên, vai trò SCORER", "200; thông tin mới được lưu")]
    public async Task UpdateStaffAsync_01()
    {
        var (o, _, _, p, _) = await Tour();
        var add = await Tours.AddStaffAsync(o.Id, p, Staff()); Is(add, 201);
        Guid staffId; await using (var db = Db()) staffId = (await db.TournamentStaffs.FirstAsync(s => s.TournamentId == p)).Id;
        Is(await Tours.UpdateStaffAsync(o.Id, p, staffId, Staff("Người nhập điểm B", "SCORER")), 200, "Đã cập nhật");
        await using var db2 = Db();
        var s = await db2.TournamentStaffs.AsNoTracking().FirstAsync(x => x.Id == staffId);
        Assert.Equal("Người nhập điểm B", s.FullName); Assert.Equal("SCORER", s.Role);
    }

    [Fact, UT("UpdateStaffAsync", 'A', "Người gọi không phải ban tổ chức", "staffId hợp lệ", "403")]
    public async Task UpdateStaffAsync_02()
    {
        var (o, _, _, p, _) = await Tour();
        Is(await Tours.AddStaffAsync(o.Id, p, Staff()), 201);
        Guid staffId; await using (var db = Db()) staffId = (await db.TournamentStaffs.FirstAsync(s => s.TournamentId == p)).Id;
        Is(await Tours.UpdateStaffAsync((await User()).Id, p, staffId, Staff()), 403);
    }

    [Fact, UT("UpdateStaffAsync", 'A', "", "Vai trò COACH", "400", "Vai trò chỉ nhận: REFEREE, SCORER, OTHER.")]
    public async Task UpdateStaffAsync_03()
    {
        var (o, _, _, p, _) = await Tour();
        Is(await Tours.AddStaffAsync(o.Id, p, Staff()), 201);
        Guid staffId; await using (var db = Db()) staffId = (await db.TournamentStaffs.FirstAsync(s => s.TournamentId == p)).Id;
        Is(await Tours.UpdateStaffAsync(o.Id, p, staffId, Staff(role: "COACH")), 400, "Vai trò");
    }
}

/// <summary>Đơn mua tại sân: báo chủ sân khi có đơn mới, báo khách khi đơn đổi trạng thái</summary>
public class ShopOrderNotificationTests(DbFixture fx) : TestBase(fx)
{
    IShopService S => Svc<IShopService>();

    [Fact, UT("CreateOrderAsync / UpdateOrderStatusAsync", 'N', "Sản phẩm còn hàng", "Khách đặt 1, chủ sân báo chuẩn bị xong", "Chủ sân nhận 'Có đơn mua tại sân mới'; khách nhận 'Cập nhật đơn mua tại sân'")]
    public async Task Order_notifies_owner_and_customer()
    {
        var o = await Owner(); var f = await Facility(o); var u = await User();
        Is(await S.CreateProductAsync(o.Id, f.Id, new() { Name = "Nước suối", Price = 10_000, Stock = 5 }), 201);
        Guid productId; await using (var db = Db()) productId = await db.Products.Where(p => p.FacilityId == f.Id).Select(p => p.Id).FirstAsync();
        Is(await S.CreateOrderAsync(u.Id, new() { ProductId = productId, Quantity = 1 }), 201);
        Guid orderId; await using (var db = Db()) orderId = await db.ProductOrders.Where(x => x.UserId == u.Id).Select(x => x.Id).FirstAsync();
        Is(await S.UpdateOrderStatusAsync(o.Id, orderId, new() { Status = "READY" }), 200);
        await using var db2 = Db();
        Assert.True(await db2.NotificationLogs.AnyAsync(n => n.UserId == o.Id && n.Title == "Có đơn mua tại sân mới"));
        Assert.True(await db2.NotificationLogs.AnyAsync(n => n.UserId == u.Id && n.Title == "Cập nhật đơn mua tại sân" && n.Body.Contains("chuẩn bị xong")));
    }
}
