using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Luồng Pro-Shop: tranh chấp hủy / đổi trạng thái, cơ sở không mở, chỉ người chơi đặt, tự hủy đơn quá hạn, tồn kho khi sửa</summary>
public class ShopFlowTests(DbFixture fx) : TestBase(fx)
{
    IShopService S => Svc<IShopService>();

    async Task<(SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities.Account owner, Facility facility, Guid product)> Stocked(int stock = 5, bool approved = true, bool locked = false)
    {
        var o = await Owner(); var f = await Facility(o, approved, locked);
        Is(await S.CreateProductAsync(o.Id, f.Id, new() { Name = "Nước suối", Price = 10_000, Stock = stock }), 201);
        await using var db = Db(); return (o, f, await db.Products.Where(p => p.FacilityId == f.Id).Select(p => p.Id).FirstAsync());
    }

    async Task<int> StockOf(Guid product) { await using var db = Db(); return (await db.Products.AsNoTracking().FirstAsync(p => p.Id == product)).Stock; }
    async Task<ProductOrder> OrderOf(Guid userId) { await using var db = Db(); return await db.ProductOrders.AsNoTracking().FirstAsync(o => o.UserId == userId); }

    async Task<Guid> Order(Guid product, int qty = 2)
    {
        var u = await User();
        Is(await S.CreateOrderAsync(u.Id, new() { ProductId = product, Quantity = qty }), 201);
        return u.Id;
    }

    [Fact, UT("CancelMyOrderAsync", 'A', "Đơn 2 sản phẩm đang chờ, tồn 3", "Khách bấm Hủy 2 lần cùng lúc", "1 lần 200, 1 lần 409; tồn kho chỉ trả lại 1 lần (= 5)")]
    public async Task CancelMyOrder_doubleClick_restoresStockOnce()
    {
        var (_, _, p) = await Stocked(); var u = await Order(p); var id = (await OrderOf(u)).Id;
        var results = await Task.WhenAll(S.CancelMyOrderAsync(u, id), S.CancelMyOrderAsync(u, id));
        Assert.Contains(results, r => r.StatusCode == 200);
        Assert.Equal(5, await StockOf(p));
        Assert.Equal(ProductOrderStatuses.Cancelled, (await OrderOf(u)).Status);
    }

    [Fact, UT("CancelMyOrderAsync / UpdateOrderStatusAsync", 'A', "Đơn đang chờ", "Khách hủy cùng lúc chủ sân báo đã giao", "Chỉ 1 thao tác thắng; tồn kho khớp với trạng thái cuối")]
    public async Task Cancel_vs_pickup_consistent()
    {
        var (o, _, p) = await Stocked(); var u = await Order(p); var id = (await OrderOf(u)).Id;
        var results = await Task.WhenAll(S.CancelMyOrderAsync(u, id), S.UpdateOrderStatusAsync(o.Id, id, new() { Status = "PICKED_UP" }));
        Assert.Single(results, r => r.StatusCode == 200);
        var final = (await OrderOf(u)).Status;
        Assert.Equal(final == ProductOrderStatuses.Cancelled ? 5 : 3, await StockOf(p));
    }

    [Fact, UT("UpdateOrderStatusAsync", 'A', "Đơn đã bị khách hủy sau khi chủ sân tải danh sách", "Chủ sân bấm hủy", "400 (trạng thái hiện tại CANCELLED); tồn kho không cộng thêm")]
    public async Task OwnerCancel_afterCustomerCancel_noDoubleRestore()
    {
        var (o, _, p) = await Stocked(); var u = await Order(p); var id = (await OrderOf(u)).Id;
        Is(await S.CancelMyOrderAsync(u, id), 200);
        Is(await S.UpdateOrderStatusAsync(o.Id, id, new() { Status = "CANCELLED" }), 400);
        Assert.Equal(5, await StockOf(p));
    }

    [Fact, UT("UpdateOrderStatusAsync", 'N', "Đơn đang chờ", "Chủ sân hủy kèm lý do", "200; tồn trả lại; thông báo cho khách có lý do")]
    public async Task OwnerCancel_withReason_notifies()
    {
        var (o, _, p) = await Stocked(); var u = await Order(p); var id = (await OrderOf(u)).Id;
        Is(await S.UpdateOrderStatusAsync(o.Id, id, new() { Status = "CANCELLED", Reason = "Hết hàng thật" }), 200);
        Assert.Equal(5, await StockOf(p));
        await using var db = Db();
        Assert.True(await db.NotificationLogs.AnyAsync(n => n.UserId == u && n.Body.Contains("Lý do: Hết hàng thật")));
    }

    [Fact, UT("UpdateOrderStatusAsync", 'B', "Đơn đang chờ", "Reason dài 501 ký tự", "400", "Lý do tối đa 500 ký tự.")]
    public async Task OwnerCancel_reasonTooLong()
    {
        var (o, _, p) = await Stocked(); var u = await Order(p); var id = (await OrderOf(u)).Id;
        Is(await S.UpdateOrderStatusAsync(o.Id, id, new() { Status = "CANCELLED", Reason = new string('a', 501) }), 400, "Lý do");
    }

    [Fact, UT("CreateOrderAsync", 'A', "Cơ sở bị Admin khóa", "Khách đặt sản phẩm", "400; tồn kho không đổi", "Cơ sở hiện không nhận đơn.")]
    public async Task CreateOrder_lockedFacility()
    {
        var (_, _, p) = await Stocked(locked: true);
        Is(await S.CreateOrderAsync((await User()).Id, new() { ProductId = p, Quantity = 1 }), 400, "không nhận đơn");
        Assert.Equal(5, await StockOf(p));
    }

    [Fact, UT("CreateOrderAsync", 'A', "Cơ sở chưa được duyệt", "Khách đặt sản phẩm", "400", "Cơ sở hiện không nhận đơn.")]
    public async Task CreateOrder_unapprovedFacility()
    {
        var (_, _, p) = await Stocked(approved: false);
        Is(await S.CreateOrderAsync((await User()).Id, new() { ProductId = p, Quantity = 1 }), 400, "không nhận đơn");
    }

    [Fact, UT("GetProductsAsync", 'A', "Cơ sở bị khóa", "Khách xem shop / chủ sân xem shop", "Khách: 200 danh sách rỗng; chủ sân vẫn thấy sản phẩm")]
    public async Task GetProducts_lockedFacility_hiddenForCustomer()
    {
        var (o, f, _) = await Stocked(locked: true);
        var guest = await S.GetProductsAsync(f.Id);
        Is(guest, 200); Assert.Empty((System.Collections.IEnumerable)guest.Data!);
        var mine = await S.GetProductsAsync(f.Id, true, o.Id);
        Assert.NotEmpty((System.Collections.IEnumerable)mine.Data!);
    }

    [Fact, UT("CreateOrderAsync", 'A', "Tài khoản chủ sân", "Chủ sân đặt sản phẩm", "403", "Chỉ tài khoản người chơi mới đặt được sản phẩm.")]
    public async Task CreateOrder_ownerForbidden()
    {
        var (o, _, p) = await Stocked();
        Is(await S.CreateOrderAsync(o.Id, new() { ProductId = p, Quantity = 1 }), 403, "người chơi");
        Assert.Equal(5, await StockOf(p));
    }

    [Fact, UT("CreateOrderAsync", 'A', "Tồn 1", "2 khách cùng đặt món cuối", "1 khách 201, 1 khách 400; tồn 0")]
    public async Task CreateOrder_lastItemRace()
    {
        var (_, _, p) = await Stocked(1); var a = await User(); var b = await User();
        var results = await Task.WhenAll(S.CreateOrderAsync(a.Id, new() { ProductId = p, Quantity = 1 }), S.CreateOrderAsync(b.Id, new() { ProductId = p, Quantity = 1 }));
        Assert.Single(results, r => r.StatusCode == 201);
        Assert.Equal(0, await StockOf(p));
    }

    [Fact, UT("UpdateProductAsync", 'A', "Tồn 5, khách vừa đặt 2 (tồn 3)", "Chủ sân lưu form với expectedStock = 5, stock = 10", "409; tồn vẫn 3")]
    public async Task UpdateProduct_staleExpectedStock_conflict()
    {
        var (o, _, p) = await Stocked(); await Order(p);
        Is(await S.UpdateProductAsync(o.Id, p, new() { Name = "Nước suối", Price = 10_000, Stock = 10, ExpectedStock = 5 }), 409, "Tồn kho vừa thay đổi");
        Assert.Equal(3, await StockOf(p));
    }

    [Fact, UT("UpdateProductAsync", 'N', "Tồn 5", "expectedStock = 5, stock = 8", "200; tồn 8")]
    public async Task UpdateProduct_matchingExpectedStock()
    {
        var (o, _, p) = await Stocked();
        Is(await S.UpdateProductAsync(o.Id, p, new() { Name = "Nước 1L", Price = 12_000, Stock = 8, ExpectedStock = 5 }), 200);
        Assert.Equal(8, await StockOf(p));
    }

    [Fact, UT("ExpireStaleOrdersAsync", 'N', "Đơn READY tạo 25 giờ trước, đơn PENDING mới tạo", "Job chạy", "Đơn cũ CANCELLED, tồn trả lại, khách được báo; đơn mới giữ nguyên")]
    public async Task ExpireStaleOrders_cancelsOnlyOld()
    {
        var (o, _, p) = await Stocked(); var oldUser = await Order(p); var newUser = await Order(p, 1);
        var oldId = (await OrderOf(oldUser)).Id;
        Is(await S.UpdateOrderStatusAsync(o.Id, oldId, new() { Status = "READY" }), 200);
        await using (var db = Db())
            await db.ProductOrders.Where(x => x.Id == oldId).ExecuteUpdateAsync(s => s.SetProperty(x => x.CreatedAt, DateTimeOffset.UtcNow.AddHours(-25)));
        Assert.True(await S.ExpireStaleOrdersAsync(DateTimeOffset.UtcNow) >= 1);
        Assert.Equal(ProductOrderStatuses.Cancelled, (await OrderOf(oldUser)).Status);
        Assert.Equal(ProductOrderStatuses.Pending, (await OrderOf(newUser)).Status);
        Assert.Equal(4, await StockOf(p));
        await using var db2 = Db();
        Assert.True(await db2.NotificationLogs.AnyAsync(n => n.UserId == oldUser && n.Body.Contains("tự hủy")));
    }

    [Fact, UT("CloseFacilityAsync", 'A', "Cơ sở còn 1 đơn mua tại sân chưa giao", "Chủ sân đóng cơ sở", "400", "đơn mua tại sân chưa giao")]
    public async Task CloseFacility_blockedByShopOrders()
    {
        var (o, f, p) = await Stocked(); await Order(p);
        Is(await Svc<IFacilityService>().CloseFacilityAsync(f.Id, o.Id), 400, "đơn mua tại sân chưa giao");
    }

    [Fact, UT("GetMyOrdersAsync", 'N', "Khách có 3 đơn", "page = 2, pageSize = 2", "Trả 1 đơn")]
    public async Task GetMyOrders_paging()
    {
        var (_, _, p) = await Stocked(); var u = await User();
        for (int i = 0; i < 3; i++) Is(await S.CreateOrderAsync(u.Id, new() { ProductId = p, Quantity = 1 }), 201);
        var page2 = await S.GetMyOrdersAsync(u.Id, 2, 2);
        Assert.Single((System.Collections.IEnumerable)page2.Data!);
    }

    [Fact, UT("CancelMyOrderAsync", 'B', "Đơn đã READY", "Khách hủy", "400", "Chỉ hủy được đơn đang chờ chuẩn bị.")]
    public async Task CancelMyOrder_ready_rejected()
    {
        var (o, _, p) = await Stocked(); var u = await Order(p); var id = (await OrderOf(u)).Id;
        Is(await S.UpdateOrderStatusAsync(o.Id, id, new() { Status = "READY" }), 200);
        Is(await S.CancelMyOrderAsync(u, id), 400, "Chỉ hủy được");
    }

    [Fact, UT("DeleteProductAsync", 'B', "Sản phẩm còn đơn PENDING", "Chủ sân xóa", "400", "Sản phẩm còn đơn chưa giao")]
    public async Task DeleteProduct_withPendingOrder()
    {
        var (o, _, p) = await Stocked(); await Order(p);
        Is(await S.DeleteProductAsync(o.Id, p), 400, "còn đơn chưa giao");
    }
}
