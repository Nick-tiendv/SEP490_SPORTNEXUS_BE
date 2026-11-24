using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Shop đơn giản tại cơ sở (không qua ví): chủ sân thêm / sửa / ẩn sản phẩm; người chơi đặt trước (giữ tồn kho),
    /// chủ sân chuẩn bị (READY) rồi giao và thu tiền tại quầy (PICKED_UP). Hủy đơn chưa giao thì trả lại tồn kho
    /// </summary>
    public class ShopService : IShopService
    {
        private const int MaxQuantity = 50;
        private readonly ApplicationDbContext _context;
        private readonly INotificationService _notificationService;
        public ShopService(ApplicationDbContext context, INotificationService notificationService)
        {
            _context = context;
            _notificationService = notificationService;
        }

        /// <summary>Báo chủ sân có đơn mới / báo khách đơn đổi trạng thái (lỗi gửi không ảnh hưởng đơn)</summary>
        private async Task NotifyAsync(Guid userId, string title, string body, Guid facilityId)
        {
            try { await _notificationService.SendAndLogNotificationAsync(userId, title, body, NotificationTypes.System, NotificationReferenceTypes.Facility, facilityId); }
            catch { /* Thông báo là phụ */ }
        }

        private static ApiResponse<object?> Res(int status, string message, object? data = null) => new() { StatusCode = status, Message = message, Data = data };

        private Task<bool> OwnsFacilityAsync(Guid ownerId, Guid facilityId) =>
            _context.Facilities.AnyAsync(f => f.Id == facilityId && f.OwnerId == ownerId && !f.IsDeleted);

        private static string? Validate(UpsertProductRequest? r)
        {
            if (r == null || string.IsNullOrWhiteSpace(r.Name) || r.Name.Trim().Length > 100) return "Tên sản phẩm bắt buộc, tối đa 100 ký tự.";
            if (r.Description?.Length > 1000) return "Mô tả tối đa 1000 ký tự.";
            if (r.Price <= 0 || r.Price > 100_000_000) return "Giá phải lớn hơn 0 và không quá 100.000.000 Điểm.";
            if (r.Stock < 0 || r.Stock > 100_000) return "Tồn kho phải từ 0 đến 100.000.";
            return null;
        }

        public async Task<ApiResponse<object?>> GetProductsAsync(Guid facilityId, bool includeInactive = false, Guid? ownerId = null)
        {
            bool owner = ownerId.HasValue && await OwnsFacilityAsync(ownerId.Value, facilityId);
            var data = await _context.Products.AsNoTracking()
                .Where(p => p.FacilityId == facilityId && !p.IsDeleted && (p.IsActive || (includeInactive && owner)))
                .OrderBy(p => p.Name)
                .Select(p => new { p.Id, p.FacilityId, p.Name, p.Description, p.Price, p.Stock, p.ImageUrl, p.IsActive })
                .ToListAsync();
            return Res(200, data.Count == 0 ? "Cơ sở chưa có sản phẩm" : "Success", data);
        }

        public async Task<ApiResponse<object?>> CreateProductAsync(Guid ownerId, Guid facilityId, UpsertProductRequest request)
        {
            if (!await OwnsFacilityAsync(ownerId, facilityId)) return Res(403, "Bạn không có quyền quản lý cơ sở này.");
            var error = Validate(request);
            if (error != null) return Res(400, error);
            var p = new Product
            {
                Id = Guid.NewGuid(), FacilityId = facilityId, Name = request.Name.Trim(), Description = request.Description?.Trim(),
                Price = request.Price, Stock = request.Stock, ImageUrl = request.ImageUrl?.Trim(), IsActive = request.IsActive
            };
            _context.Products.Add(p);
            await _context.SaveChangesAsync();
            return Res(201, "Đã thêm sản phẩm.", new { p.Id });
        }

        public async Task<ApiResponse<object?>> UpdateProductAsync(Guid ownerId, Guid productId, UpsertProductRequest request)
        {
            var p = await _context.Products.FirstOrDefaultAsync(x => x.Id == productId && !x.IsDeleted);
            if (p == null) return Res(404, "Không tìm thấy sản phẩm.");
            if (!await OwnsFacilityAsync(ownerId, p.FacilityId)) return Res(403, "Bạn không có quyền quản lý cơ sở này.");
            var error = Validate(request);
            if (error != null) return Res(400, error);
            p.Name = request.Name.Trim(); p.Description = request.Description?.Trim(); p.Price = request.Price;
            p.Stock = request.Stock; p.ImageUrl = request.ImageUrl?.Trim(); p.IsActive = request.IsActive; p.UpdatedAt = DateTimeOffset.UtcNow;
            await _context.SaveChangesAsync();
            return Res(200, "Đã cập nhật sản phẩm.", new { p.Id });
        }

        public async Task<ApiResponse<object?>> DeleteProductAsync(Guid ownerId, Guid productId)
        {
            var p = await _context.Products.FirstOrDefaultAsync(x => x.Id == productId && !x.IsDeleted);
            if (p == null) return Res(404, "Không tìm thấy sản phẩm.");
            if (!await OwnsFacilityAsync(ownerId, p.FacilityId)) return Res(403, "Bạn không có quyền quản lý cơ sở này.");
            if (await _context.ProductOrders.AnyAsync(o => o.ProductId == productId && (o.Status == ProductOrderStatuses.Pending || o.Status == ProductOrderStatuses.Ready)))
                return Res(400, "Sản phẩm còn đơn chưa giao, hãy xử lý đơn trước khi xóa.");
            p.IsDeleted = true;
            await _context.SaveChangesAsync();
            return Res(200, "Đã xóa sản phẩm.");
        }

        public async Task<ApiResponse<object?>> CreateOrderAsync(Guid userId, CreateProductOrderRequest request)
        {
            int qty = request?.Quantity ?? 0;
            if (qty < 1 || qty > MaxQuantity) return Res(400, $"Số lượng phải từ 1 đến {MaxQuantity}.");
            if (request!.Note?.Length > 500) return Res(400, "Ghi chú tối đa 500 ký tự.");
            var p = await _context.Products.AsNoTracking().Where(x => x.Id == request.ProductId && !x.IsDeleted && x.IsActive)
                .Select(x => new { x.Id, x.FacilityId, x.Name, x.Price, OwnerId = x.Facility.OwnerId }).FirstOrDefaultAsync();
            if (p == null) return Res(404, "Sản phẩm không tồn tại hoặc đã ngừng bán.");

            // Giữ tồn kho có điều kiện để 2 đơn cùng lúc không bán quá số lượng
            int reserved = await _context.Products.Where(x => x.Id == p.Id && x.Stock >= qty).ExecuteUpdateAsync(s => s.SetProperty(x => x.Stock, x => x.Stock - qty));
            if (reserved == 0) return Res(400, "Sản phẩm không đủ số lượng.");

            var order = new ProductOrder
            {
                Id = Guid.NewGuid(), ProductId = p.Id, FacilityId = p.FacilityId, UserId = userId, Quantity = qty,
                UnitPrice = p.Price, TotalAmount = p.Price * qty, Note = request.Note?.Trim()
            };
            _context.ProductOrders.Add(order);
            await _context.SaveChangesAsync();
            var customer = await _context.Accounts.AsNoTracking().Where(a => a.Id == userId).Select(a => a.FullName).FirstOrDefaultAsync();
            await NotifyAsync(p.OwnerId, "Có đơn mua tại sân mới",
                $"{customer ?? "Khách"} vừa đặt {qty} x {p.Name} ({order.TotalAmount:N0} Điểm). Vào Shop tại sân > Đơn của khách để chuẩn bị.", p.FacilityId);
            return Res(201, $"Đã đặt {qty} x {p.Name}, tổng {order.TotalAmount:N0} Điểm. Nhận hàng và thanh toán tại quầy.", new { order.Id, order.Status, order.TotalAmount });
        }

        public async Task<ApiResponse<object?>> GetMyOrdersAsync(Guid userId)
        {
            var data = await _context.ProductOrders.AsNoTracking().Where(o => o.UserId == userId && !o.IsDeleted)
                .OrderByDescending(o => o.CreatedAt).Take(100)
                .Select(o => new { o.Id, o.ProductId, ProductName = o.Product.Name, o.FacilityId, FacilityName = o.Product.Facility.Name, o.Quantity, o.UnitPrice, o.TotalAmount, o.Status, o.Note, o.CreatedAt })
                .ToListAsync();
            return Res(200, data.Count == 0 ? "Bạn chưa có đơn nào" : "Success", data);
        }

        public async Task<ApiResponse<object?>> CancelMyOrderAsync(Guid userId, Guid orderId)
        {
            var o = await _context.ProductOrders.FirstOrDefaultAsync(x => x.Id == orderId && x.UserId == userId && !x.IsDeleted);
            if (o == null) return Res(404, "Không tìm thấy đơn.");
            if (o.Status != ProductOrderStatuses.Pending) return Res(400, "Chỉ hủy được đơn đang chờ chuẩn bị.");
            await CancelAsync(o);
            return Res(200, "Đã hủy đơn.");
        }

        public async Task<ApiResponse<object?>> GetFacilityOrdersAsync(Guid ownerId, Guid facilityId, string? status)
        {
            if (!await OwnsFacilityAsync(ownerId, facilityId)) return Res(403, "Bạn không có quyền quản lý cơ sở này.");
            var st = status?.Trim().ToUpperInvariant();
            var data = await _context.ProductOrders.AsNoTracking()
                .Where(o => o.FacilityId == facilityId && !o.IsDeleted && (st == null || st == "" || o.Status == st))
                .OrderByDescending(o => o.CreatedAt).Take(200)
                .Select(o => new { o.Id, o.ProductId, ProductName = o.Product.Name, o.UserId, CustomerName = o.User.FullName, CustomerPhone = o.User.Phone, o.Quantity, o.TotalAmount, o.Status, o.Note, o.CreatedAt })
                .ToListAsync();
            return Res(200, "Success", data);
        }

        public async Task<ApiResponse<object?>> UpdateOrderStatusAsync(Guid ownerId, Guid orderId, UpdateProductOrderStatusRequest request)
        {
            var o = await _context.ProductOrders.FirstOrDefaultAsync(x => x.Id == orderId && !x.IsDeleted);
            if (o == null) return Res(404, "Không tìm thấy đơn.");
            if (!await OwnsFacilityAsync(ownerId, o.FacilityId)) return Res(403, "Bạn không có quyền quản lý cơ sở này.");
            var next = request?.Status?.Trim().ToUpperInvariant();
            bool allowed = (o.Status, next) switch
            {
                (ProductOrderStatuses.Pending, ProductOrderStatuses.Ready) => true,
                (ProductOrderStatuses.Pending or ProductOrderStatuses.Ready, ProductOrderStatuses.PickedUp) => true,
                (ProductOrderStatuses.Pending or ProductOrderStatuses.Ready, ProductOrderStatuses.Cancelled) => true,
                _ => false
            };
            if (!allowed) return Res(400, $"Không chuyển được đơn từ {o.Status} sang {next}. Cho phép: PENDING → READY → PICKED_UP, hoặc hủy khi chưa giao.");
            if (next == ProductOrderStatuses.Cancelled) await CancelAsync(o);
            else
            {
                o.Status = next!;
                o.UpdatedAt = DateTimeOffset.UtcNow;
                await _context.SaveChangesAsync();
            }
            var info = await _context.ProductOrders.AsNoTracking().Where(x => x.Id == o.Id)
                .Select(x => new { ProductName = x.Product.Name, FacilityName = x.Product.Facility.Name }).FirstAsync();
            string body = next switch
            {
                ProductOrderStatuses.Ready => $"Đơn {o.Quantity} x {info.ProductName} tại {info.FacilityName} đã chuẩn bị xong, mời bạn ra quầy nhận và thanh toán.",
                ProductOrderStatuses.PickedUp => $"Bạn đã nhận {o.Quantity} x {info.ProductName} tại {info.FacilityName}. Cảm ơn bạn!",
                _ => $"Đơn {o.Quantity} x {info.ProductName} tại {info.FacilityName} đã bị cơ sở hủy.",
            };
            await NotifyAsync(o.UserId, "Cập nhật đơn mua tại sân", body, o.FacilityId);
            return Res(200, "Đã cập nhật đơn.", new { o.Id, o.Status });
        }

        /// <summary>Hủy đơn và trả lại tồn kho đã giữ</summary>
        private async Task CancelAsync(ProductOrder o)
        {
            o.Status = ProductOrderStatuses.Cancelled;
            o.UpdatedAt = DateTimeOffset.UtcNow;
            await _context.SaveChangesAsync();
            await _context.Products.Where(x => x.Id == o.ProductId).ExecuteUpdateAsync(s => s.SetProperty(x => x.Stock, x => x.Stock + o.Quantity));
        }
    }
}
