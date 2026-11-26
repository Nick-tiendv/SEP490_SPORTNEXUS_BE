using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    /// <summary>Shop tại cơ sở: chủ sân quản lý sản phẩm và đơn; người chơi đặt trước, nhận và trả tiền tại quầy</summary>
    public interface IShopService
    {
        Task<ApiResponse<object?>> GetProductsAsync(Guid facilityId, bool includeInactive = false, Guid? ownerId = null);
        Task<ApiResponse<object?>> CreateProductAsync(Guid ownerId, Guid facilityId, UpsertProductRequest request);
        Task<ApiResponse<object?>> UpdateProductAsync(Guid ownerId, Guid productId, UpsertProductRequest request);
        Task<ApiResponse<object?>> DeleteProductAsync(Guid ownerId, Guid productId);
        Task<ApiResponse<object?>> CreateOrderAsync(Guid userId, CreateProductOrderRequest request);
        Task<ApiResponse<object?>> GetMyOrdersAsync(Guid userId, int page = 1, int pageSize = 100);
        Task<ApiResponse<object?>> CancelMyOrderAsync(Guid userId, Guid orderId);
        Task<ApiResponse<object?>> GetFacilityOrdersAsync(Guid ownerId, Guid facilityId, string? status, int page = 1, int pageSize = 200);
        Task<ApiResponse<object?>> UpdateOrderStatusAsync(Guid ownerId, Guid orderId, UpdateProductOrderStatusRequest request);
        /// <summary>Tự hủy đơn PENDING / READY quá hạn giữ hàng, trả tồn kho và báo khách. Trả về số đơn đã hủy</summary>
        Task<int> ExpireStaleOrdersAsync(DateTimeOffset now, CancellationToken ct = default);
    }
}
